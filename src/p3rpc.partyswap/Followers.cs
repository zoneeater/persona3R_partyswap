namespace p3rpc.partyswap;

/// <summary>
/// Tartarus keeps the people who walk with you from floor to floor, so a swap in battle doesn't change them. The game's own
/// command for that, DUNGEON_PARTNER_RELOAD, holds the field still, makes them again from the party and lets go. It is run once you can move again.
/// </summary>
public unsafe class Followers
{
    private readonly Engine _e; private readonly Action<string> _log;
    private readonly Config _cfg;
    public Followers(Engine e, Config cfg, Action<string> log) { _e = e; _cfg = cfg; _log = log; }

    private const int Parts = 0x2E0, Encounter = 0x460, PartnersPart = 0x88, List = 0x148, Count = 0x150, Step = 0x1D0, Operator = 0x100, KeyState = 0x280, CanMove = 3;
    private bool _wanted, _running; private int _calm, _lastKey = -1; private long _since;
    public Func<long> Clock = () => Environment.TickCount64;
    private const int Longest = 3000;                                  // ms the field may be held still
    private nint _floor;
    public bool Running => _running;

    /// <summary>Someone was swapped; check who walks along after the battle.</summary>
    public void Check() { _wanted = true; _calm = 0; _lastKey = -1; }

    // ---- the pause menu ----
    // Stats has a Party button, but the game only switches it on at the entrance (saved mark 200005DA). The menu asks whether it may each
    // time; on a floor the mod says yes. The mark itself is left alone, so nothing of this ends up in a save.
    private bool? _said; private string _why = ""; private bool _afterMenu, _heldStill; private (float X, float Y) _stood; private bool _stoodSet;
    public bool MayEdit()
    {
        bool yes = Allowed(out string why);
        if (yes) { _wanted = _afterMenu = true; _stoodSet = _heldStill = false; _calm = 0; }
        if (yes != _said || why != _why) { _said = yes; _why = why; _log(yes ? "Pause menu: the Party button is on." : $"Pause menu: the Party button stays off ({why})."); }
        return yes;
    }
    private bool Allowed(out string why)
    {
        nint floor = *_e.FloorNow, work = _e.GlobalWork(), parts, partners;
        if (!_cfg.EditAnywhere) { why = "switched off in the settings"; return false; }
        if (floor == 0 || work == 0 || _e.Alive(floor) == 0) { why = "not in Tartarus"; return false; }
        if (*(int*)(floor + Room) == Entrance) { why = "at the entrance, where the game decides"; return false; }
        if (_e.InBattle() != 0 || *(int*)(floor + Encounter) != 0) { why = "in a battle"; return false; }
        if (_e.Counter(work, ScoutingMember) != 0) { why = "someone is out scouting"; return false; }
        if (_running || (parts = P(floor, Parts)) == 0 || (partners = P(parts, PartnersPart)) == 0) { why = "the followers are being made"; return false; }
        // Split up, or not together for another reason of the story: leave that to the game. While a change is under way, the screen stays on.
        if (!_afterMenu && !Now(partners).SetEquals(Party())) { why = $"the party is not together: {Names(Now(partners))} with you, {Names(Party())} in the party"; return false; }
        why = ""; return true;
    }
    private const int Room = 0x2A4, Entrance = 0x66, ScoutingMember = 0xF5, Hero = 0x248;

    /// <summary>The field stands still behind the menu, so the first step you take means that it is closed.</summary>
    private bool Walked(nint op)
    {
        if (_e.HolderSet(op + Hero) == 0) return false;
        nint comp = _e.HolderComp(op + Hero), body = comp == 0 ? 0 : P(comp, 0xA0), root = body == 0 ? 0 : P(body, 0x130); if (root == 0) return false;
        var at = (*(float*)(root + 0x1D0), *(float*)(root + 0x1D4)); if (!_stoodSet) { _stood = at; _stoodSet = true; return false; }
        return Math.Abs(at.Item1 - _stood.X) + Math.Abs(at.Item2 - _stood.Y) > 3;
    }

    /// <summary>Every frame on a Tartarus floor, after the game's own work.</summary>
    public void Tick(nint floor)
    {
        if (!_wanted) return;
        if (floor != _floor) { _floor = floor; _running = false; _calm = 0; }
        if (_e.InBattle() != 0) { _calm = 0; return; }
        nint manager = _e.FieldManager(_e.GlobalWork()), parts = P(floor, Parts), partners = parts == 0 ? 0 : P(parts, PartnersPart);
        if (manager == 0 || partners == 0) return;
        if (_running)
        {
            if (_e.ReloadPartners() != 0) { _running = _wanted = false; _log($"  Walking along now: {Names(Now(partners))} ({Clock() - _since} ms)."); }
            else if (Clock() - _since > Longest) { *(int*)(partners + Step) = 0; _e.ResumeField(manager); _running = _wanted = false; _log("  Making the followers again took too long; the field was let go."); }
            return;
        }
        nint op = P(manager, Operator); int key = op == 0 ? 0 : *(int*)(op + KeyState);
        if (key != _lastKey) { _lastKey = key; _log($"  On the floor, control {key}, encounter {*(int*)(floor + Encounter)}."); }
        if (key != CanMove || *(int*)(floor + Encounter) != 0 || *(int*)(partners + Step) != 0) { _calm = 0; if (key != CanMove) _heldStill = true; return; }
        // The game takes control away while the pause menu is open; getting it back means that the menu is closed. If that was missed, the first step tells
        if (_afterMenu && !_heldStill) { if (!Walked(op)) return; } else if (++_calm < (_afterMenu ? 5 : 15)) return;
        _afterMenu = false;
        var now = Now(partners); var party = Party();
        if (now.SetEquals(party)) { _wanted = false; if (_said == null) _log($"  Walking along: {Names(now)}; right already."); _said = null; return; }
        _said = null;
        _log($"  Walking along: {Names(now)}, but the party is {Names(party)}; asking the game to make them again."); _running = true; _since = Clock();
    }

    private HashSet<int> Now(nint partners)
    {
        var ids = new HashSet<int>(); nint list = P(partners, List); int n = Math.Clamp(*(int*)(partners + Count), 0, 8);
        for (int i = 0; i < n && list != 0; i++) { nint c = _e.PartnerAt(list + i * 16); if (c != 0) ids.Add(_e.PartnerId(c)); }
        return ids;
    }
    private HashSet<int> Party() { nint w = _e.GlobalWork(); int hero = _e.HeroId(); var ids = new HashSet<int>(); for (int i = 0; i < 4; i++) { int id = _e.PartySlot(w, i); if (id != 0 && id != hero) ids.Add(id); } return ids; }
    private static string Names(IEnumerable<int> ids) => string.Join(",", ids.OrderBy(i => i).Select(i => Swapper.NameOf((ushort)i)));
    private static nint P(nint a, int at) => *(nint*)(a + at);
}
