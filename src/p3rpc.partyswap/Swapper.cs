using System.Runtime.InteropServices;
namespace p3rpc.partyswap;

public sealed record Person(ushort Id, string Name, int Level, int Hp, int Sp, bool InParty, string? Blocked);

/// <summary>Replaces a party member in the middle of a battle. Everything here runs on the game thread.</summary>
public unsafe class Swapper
{
    // The battle ("core") object
    public const int Current = 0x2C8; private const int LastActorField = 0x2E0, Everyone = 0x2E8, Players = 0x2F8, Stock = 0x338, Ids = 0x350, Order = 0x3D0, Phase = 0x3D8, Loader = 0x448, EncountId = 0x298, PartyToRestore = 0x46A;
    // A character on the battlefield
    private const int Unit = 0x328, HomePositionId = 0x368, FromLeft = 0x36C, Control = 0x3D0, Excluded = 0x10A19, Absent = 0x10A46, ActionsDone = 0x378, ActionsPerTurn = 0x37C;
    // A character's saved stats
    private const int Hp = 0xC, Sp = 0x10, Status = 0x18; private const uint Ailments = 0x1FF, KnockedDown = 0x100000;
    private const byte Fighting = 1; public const byte Top = 1, Tactics = 10, Guard = 11;
    private const int Capacity = 16, SettleTicks = 20, GiveUpTicks = 900, FarewellTicks = 60;

    private static readonly Dictionary<ushort, string> Names = new() { [1] = "LEADER", [2] = "YUKARI", [3] = "JUNPEI", [4] = "AKIHIKO", [5] = "MITSURU", [7] = "AIGIS", [8] = "KEN", [9] = "KOROMARU", [10] = "SHINJIRO" };
    public static string NameOf(ushort id) => Names.TryGetValue(id, out var n) ? n : $"MEMBER {id}";

    private readonly Engine _e; private readonly Config _cfg; private readonly Action<string> _log;
    private readonly nint _nobody;          // an empty listener list: we look for ourselves instead of being called back
    private enum Step { Idle, Loading, Settling, Ready, AtTurnEnd }
    private Step _step; private nint _core, _menu, _old, _new, _leaving; private ushort _oldId, _newId; private int _ticks, _farewell; private bool _self;
    private readonly HashSet<ushort> _late = new(), _left = new();         // came in, stepped out during this battle
    public Followers? Followers;

    public delegate void LoadFn(nint core, short id, nint listeners);
    public LoadFn Load = null!;             // the wrapped loader

    public Swapper(Engine e, Config cfg, Action<string> log) { _e = e; _cfg = cfg; _log = log; _nobody = Marshal.AllocHGlobal(64); new Span<byte>((void*)_nobody, 64).Clear(); }

    public bool Busy => _step != Step.Idle || _leaving != 0;
    public bool IsReady => _step == Step.Ready;
    public bool Failed { get; private set; }
    public void MenuChanged(nint menu) => _menu = menu;
    public byte MenuState => _menu == 0 ? (byte)0 : *(byte*)(_menu + 0x278);

    private static nint P(nint o, int at) => *(nint*)(o + at);
    private static int I(nint o, int at) => *(int*)(o + at);
    private static ushort IdOf(nint actor) { nint u = P(actor, Unit); return u == 0 ? (ushort)0 : *(ushort*)(u + 8); }

    /// <summary>
    /// The game's loader sets its class list back to ONE slot on every load, then writes at the new member's own index. It only ever
    /// loads one person, so that is harmless there; with more it would write past the end. Keep the room, and the earlier entries.
    /// </summary>
    public void LoadWithRoom(nint core, short id, nint listeners, LoadFn original)
    {
        nint stock = core + Stock;
        bool pending = P(core, Loader) != 0;
        if (I(stock, 12) < Capacity && !pending) _e.SetNumZeroed(stock, Capacity, 0);
        bool room = I(stock, 12) >= Capacity;
        if (room) *(int*)(stock + 8) = 1;
        original(core, id, listeners);
        if (room) *(int*)(stock + 8) = Capacity;
    }

    /// <summary>The battle is about to destroy everyone: take the characters along that aren't in the game's lists.</summary>
    public void BeforeDestroyAll(nint core)
    {
        if (core == _core)
        {
            if (_step >= Step.Settling && _new != 0) { _log("  Battle ended first; removing the newcomer."); _e.DestroyActor(_new); }
            if (_leaving != 0) { _e.DestroyActor(_leaving); _leaving = 0; }
        }
        Reset(); _menu = 0; _core = 0;
    }

    private void Reset() { _step = Step.Idle; _old = _new = 0; _ticks = 0; _self = false; }
    private void Fail(string why) { _log("  " + why); if (_new != 0) _e.DestroyActor(_new); Reset(); Failed = true; }

    /// <summary>Whose turn it is, if it is a party member's in an ordinary fight; else 0.</summary>
    public ushort Turn(nint core)
    {
        nint phase = P(core, Phase); if (phase == 0 || *(byte*)(phase + 0x278) != Fighting) return 0;
        nint now = P(core, Current); if (now == 0) return 0;
        nint list = P(core, Players); int n = I(core, Players + 8);
        for (int i = 0; i < n; i++) if (P(list, i * 8) == now) return IdOf(now);
        return 0;
    }
    public bool IsHero(ushort id) => id == _e.HeroId();

    /// <summary>Everyone for the Change screen: the party first, then the bench.</summary>
    public List<Person> People(nint core)
    {
        nint work = _e.GlobalWork(); int hero = _e.HeroId(); var all = new List<Person>();
        nint list = P(core, Players); int n = I(core, Players + 8);
        for (int slot = 0; slot < 4; slot++)
        {
            ushort id = _e.PartySlot(work, slot); if (id == 0 || id == hero) continue;
            nint a = 0; for (int i = 0; i < n; i++) if (IdOf(P(list, i * 8)) == id) a = P(list, i * 8);
            nint u = _e.UnitOf(work, id); uint st = (uint)I(u, Status);
            string? no = a == 0 || *(byte*)(a + Excluded) != 0 || *(byte*)(a + Absent) != 0 ? "AWAY" : _e.IsDown(u, 0) != 0 ? "KO" : (st & KnockedDown) != 0 ? "DOWN" : (st & Ailments) != 0 ? "AILING" : null;
            all.Add(Make(id, u, true, no));
        }
        ushort* ids = stackalloc ushort[32]; new Span<ushort>(ids, 32).Clear();
        int count = Math.Clamp(_e.Available(ids, 0, 0), 0, 16); var bench = new List<Person>();
        for (int i = 0; i < count; i++)
        {
            ushort id = ids[i]; if (id is 0 or 6 or > 10 || id == hero || all.Exists(p => p.Id == id) || bench.Exists(p => p.Id == id)) continue;
            nint u = _e.UnitOf(work, id); bench.Add(Make(id, u, false, _e.IsDown(u, 0) != 0 ? "KO" : null));
        }
        bench.Sort((x, y) => x.Id - y.Id); all.AddRange(bench);
        return all;
    }
    private Person Make(ushort id, nint u, bool inParty, string? no)
    {
        nint persona = _e.PersonaOf(id);
        return new Person(id, NameOf(id), persona == 0 ? 0 : _e.PersonaLevel(persona), I(u, Hp), I(u, Sp), inParty, no);
    }

    /// <summary>Starts bringing someone in. The exchange itself waits for <see cref="Exchange"/> or the end of the member's own turn.</summary>
    public bool Begin(nint core, ushort outId, ushort inId)
    {
        Failed = false; if (Busy) return false;
        _core = core; _oldId = outId; _newId = inId; _self = !IsHero(outId) && Turn(core) == outId; _old = 0;
        nint list = P(core, Players); int n = I(core, Players + 8);
        for (int i = 0; i < n; i++) if (IdOf(P(list, i * 8)) == outId) _old = P(list, i * 8);
        _log($"Swap in fight {I(core, EncountId)}: {NameOf(outId)} out, {NameOf(inId)} in{(_self ? " (own turn)" : "")}. Status of the one leaving: {(_old == 0 ? 0 : I(P(_old, Unit), Status)):X}");
        if (_old == 0) { Fail("They aren't in this battle."); return false; }
        if (ClassOf(core, inId) != 0) { Spawn(core); return !Failed; }
        if (IndexOf(core, inId) >= 0) { Fail("That member was asked for before but never loaded."); return false; }
        if (P(core, Loader) != 0) { Fail("The game is loading someone else."); return false; }
        if (I(core, Ids + 8) >= Capacity - 2) { Fail("Too many loaded."); return false; }
        _step = Step.Loading; _ticks = 0; Load(core, (short)inId, _nobody);
        return true;
    }

    private static int IndexOf(nint core, ushort id)
    {
        nint ids = P(core, Ids); int n = I(core, Ids + 8);
        for (int i = 0; i < n; i++) if (*(ushort*)(ids + i * 2) == id) return i;
        return -1;
    }
    private static nint ClassOf(nint core, ushort id) { int i = IndexOf(core, id); return i < 0 || i >= I(core, Stock + 8) ? 0 : P(P(core, Stock), i * 8); }

    public void Tick(nint core)
    {
        if (core != _core) { if (_step != Step.Idle) _log("  A different battle started; swap dropped."); Reset(); _leaving = 0; _late.Clear(); _left.Clear(); _core = core; }
        if (_leaving != 0 && ++_farewell > FarewellTicks) { _e.DestroyActor(_leaving); _leaving = 0; _log("  Old member removed."); }
        _ticks++;
        if (_step == Step.Loading)
        {
            if (P(core, Loader) == 0 && ClassOf(core, _newId) != 0) { _log($"  Loaded after {_ticks} frames."); Spawn(core); }
            else if (_ticks > GiveUpTicks) Fail("Loading never finished.");
        }
        else if (_step == Step.Settling && _ticks >= SettleTicks) _step = Step.Ready;
    }

    private void Spawn(nint core)
    {
        _new = _e.SpawnAdded(core, (short)_newId);
        if (_new == 0) { Fail("The game didn't create the character."); return; }
        // The two things the game gives its normal members after creating them, which this route leaves out
        nint control = _e.NewControl(_new, core);
        *(nint*)(_new + Control) = control; *(nint*)(control + 0xAE8) = core; *(nint*)(control + 0xAE0) = _new;
        nint one = _new, list = P(core, Players); int n = I(core, Players + 8);
        *(nint*)(core + Players) = (nint)(&one); *(int*)(core + Players + 8) = 1;
        try { _e.SetupVoices(core); }
        finally { *(nint*)(core + Players) = list; *(int*)(core + Players + 8) = n; }
        _log("  Created, with control and voice.");
        _step = Step.Settling; _ticks = 0;
    }

    /// <summary>The member's own turn is being spent: trade places when it ends.</summary>
    public void WaitForTurnEnd() { if (_step == Step.Ready) _step = Step.AtTurnEnd; }
    public bool Waiting => _step == Step.AtTurnEnd;
    public void CallOff(string why) { if (_step != Step.Idle) Fail(why); }

    /// <summary>The game is about to pick whose turn is next.</summary>
    public void BeforeNextTurn(nint core) { if (_step == Step.AtTurnEnd && core == _core) Exchange(core); }
    public void AfterNextTurn(nint core)
    {
        if (_check == 0 || core != _core) return;
        nint order = P(core, Order), who = _check; _check = 0;
        if (P(core, Current) != who && !Has(order + 0x38, who) && !Has(order + 0x28, who)) { _e.OrderAdd(order, who); _log("  Put the newcomer in the turn order."); }
    }
    private nint _check;

    private static bool Has(nint array, nint who) { nint d = P(array, 0); int n = I(array, 8); for (int i = 0; i < n; i++) if (P(d, i * 8) == who) return true; return false; }
    private static int Replace(nint array, nint old, nint with)
    {
        nint data = P(array, 0); int n = I(array, 8), done = 0;
        for (int i = 0; i < n; i++) if (P(data, i * 8) == old) { *(nint*)(data + i * 8) = with; done++; }
        return done;
    }

    public bool Exchange(nint core)
    {
        nint work = _e.GlobalWork(); int slot = -1; for (int i = 0; i < 4; i++) if (_e.PartySlot(work, i) == _oldId) slot = i;
        if (_new == 0 || slot < 0 || !Has(core + Players, _old) || _e.IsDown(P(_old, Unit), 0) != 0) { Fail("The member going out fell or left; swap called off."); return false; }
        nint order = P(core, Order);
        *(int*)(_new + HomePositionId) = I(_old, HomePositionId); *(int*)(_new + FromLeft) = I(_old, FromLeft);
        int a = Replace(core + Everyone, _old, _new), b = Replace(core + Players, _old, _new), c = Replace(order + 0x38, _old, _new), d = Replace(order + 0x28, _old, _new);
        // The one leaving has just spent this turn; without this the game sees a newcomer who hasn't acted yet and lets them go at once
        if (_self) *(int*)(_new + ActionsDone) = Math.Max(1, I(_new, ActionsPerTurn));
        if (_self) _check = _new; else if (c + d == 0) _e.OrderAdd(order, _new);
        for (int f = Current; f <= LastActorField; f += 8) if (P(core, f) == _old) *(nint*)(core + f) = _new;
        _e.SetPartySlot(work, slot, _newId);
        if (_cfg.KeepParty)
        {
            *(ushort*)(core + PartyToRestore + slot * 2) = _newId;                           // what the game puts back after the battle
            Followers?.Check();
        }
        _late.Add(_newId); _left.Add(_oldId);
        // On their own turn something may still look at the old one for a moment, so they only go out of sight first
        if (_self) { Hide(_old); _leaving = _old; _farewell = 0; } else _e.DestroyActor(_old);
        _e.Relocate(core, 1);
        if (*_e.Gui != 0) _e.ShowPanel(*_e.Gui, 1, 0);
        _log($"  DONE: {NameOf(_oldId)} -> {NameOf(_newId)}, party slot {slot}, lists ({a},{b},{c},{d}){(_self ? ", turn already used" : "")}.");
        Reset(); return true;
    }

    private void Hide(nint actor) { if (_e.Hide != null) _e.Hide(actor, 1); else ((delegate* unmanaged<nint, byte, void>)P(P(actor, 0), 0x308))(actor, 1); }

    /// <summary>The game is about to work out everyone's EXP: the ones who stepped out fought too, so they go on its list (as Fuuka does without being in the party).</summary>
    public void BeforePartyExp(nint result)
    {
        short* n = (short*)(result + PaidCount), ids = (short*)(result + Paid);
        foreach (ushort id in _left)
        {
            if (id is < 2 or > 11 || *n < 0 || *n >= 10) continue;
            bool there = false; for (int i = 0; i < *n; i++) there |= ids[i] == id;
            if (!there) ids[(*n)++] = (short)id;
        }
    }

    /// <summary>The game has worked out everyone's EXP for the battle; it is handed out next. As in Persona 5, both sides of a swap earn less.</summary>
    public void AfterPartyExp(nint result)
    {
        foreach (ushort id in _late.Union(_left))
        {
            if (id > 12) continue;
            int* exp = (int*)(result + Earned + id * 4); if (*exp <= 0) continue; int had = *exp;
            // Only this battle's share is halved: another mod may already have added something of its own on top
            int own = OwnShare(result, id); if (own <= 0 || own > had) own = had;
            if (_cfg.HalfExp && own > 1) *exp = had - (own - own / 2);
            _log($"{NameOf(id)} {(_late.Contains(id) ? "came in late" : "stepped out")}: EXP {had} -> {*exp}");
        }
    }
    private const int Paid = 0x2B2, PaidCount = 0x2C6, Earned = 0x2CC;
    private static int OwnShare(nint r, int id)
    {
        // The game's sum at FE9DE4
        int share = (int)(I(r, 0x2A8) * *(float*)(r + 0x3C8 + id * 4));
        return (int)((share * *(float*)(r + 0x420 + id * 4) + I(r, 0x330 + id * 4)) * *(float*)(r + 0x3F4 + id * 4) + I(r, 0x478 + id * 4));
    }

}
