namespace p3rpc.partyswap;

/// <summary>The extra row in the Tactics menu and the screen behind it: who shows, what the buttons do, and handing the turn over afterwards.</summary>
public unsafe class ChangeMenu
{
    public enum Page { Closed, Leaves, Enters, Settings, Working }
    private readonly Engine _e; private readonly Swapper _swap; private readonly Config _cfg; private readonly Action<string> _log;
    public ChangeMenu(Engine e, Swapper swap, Config cfg, Action<string> log) { _e = e; _swap = swap; _cfg = cfg; _log = log; }

    // ---- the Tactics list ----
    private nint _list; private int _ownRow = -1, _now, _seen = -100, _since; private int _cur, _top, _index;
    public bool RowShows => _ownRow >= 0 && View == Page.Closed && !_closing && _now - _seen <= 2 && _now - _since > 5 && _swap.MenuState == Swapper.Tactics;
    public bool OnRow => _index == _ownRow;
    public int OwnRow => _ownRow;

    /// <summary>The game sets up the Tactics list; returns how many rows it should have.</summary>
    public int RowsFor(nint list, nint core, int count)
    {
        _list = list; _ownRow = -1; _index = 0; if (core == 0) return count;
        ushort turn = _swap.Turn(core); if (turn == 0 || _swap.Busy || (!_swap.IsHero(turn) && !_cfg.SelfSwap)) return count;
        var people = _swap.People(core);
        bool someoneOut = _swap.IsHero(turn) ? people.Exists(p => p.InParty) : people.Exists(p => p.InParty && p.Id == turn);
        if (!someoneOut || !people.Exists(p => !p.InParty)) return count;
        _ownRow = count; return count + 1;
    }
    /// <summary>False = our screen is open; the list underneath must hold still.</summary>
    public bool ListMoves(nint list) => list != _list || (View == Page.Closed && !_closing);
    public void ListMoved(nint list, int cursor, int top, int current) { if (list != _list) return; if (_now - _seen > 2) _since = _now; _seen = _now; _cur = cursor; _top = top; _index = current; }
    public (int, int, int) ListAt => (_cur, _top, _index);

    // ---- our screen ----
    public Page View { get; private set; } = Page.Closed;
    public List<Person> People { get; private set; } = new();
    public int At { get; private set; }
    public ushort Out { get; private set; }
    public ushort In { get; private set; }
    public bool Own { get; private set; }               // a member swapping themselves
    public int Changes { get; private set; }            // goes up when the picture must be drawn again
    public int OpenFor => _now - _opened;
    public string? Message { get; private set; }
    private int _opened, _lock = -1, _closing2; private bool _closing; private Page _back;
    public static readonly string[] Options = { "KEEP PARTY AFTER BATTLE", "MEMBERS SWAP THEMSELVES", "SWAP USES THE TURN", "SWAPPED PEOPLE EARN HALF", "CHANGE PARTY ON ANY FLOOR" };
    public bool Option(int i) => i switch { 0 => _cfg.KeepParty, 1 => _cfg.SelfSwap, 2 => _cfg.UseTurn, 3 => _cfg.HalfExp, _ => _cfg.EditAnywhere };

    private const byte KConfirm = 0x15, KCancel = 0x17, KUp = 0x1F, KDown = 0x20, KLeft = 0x21, KRight = 0x22;

    /// <summary>Right before the game reads the buttons: was our row just chosen?</summary>
    public void BeforePoll(nint core)
    {
        if (core == 0 || !RowShows || !OnRow || *_e.Locks > 0 || _e.Pressed(*_e.ConfirmPad, KConfirm) == 0) return;
        Open(core);
    }

    private void Open(nint core)
    {
        ushort turn = _swap.Turn(core); if (turn == 0) return;
        _lock = _e.LockInput(); _opened = _now; Own = !_swap.IsHero(turn); Out = Own ? turn : (ushort)0; In = 0; Message = null;
        People = _swap.People(core); View = Own ? Page.Enters : Page.Leaves; At = -1; Move(1);     // on their own turn only they can step out, so there is nothing to pick
        var me = People.Find(p => p.Id == turn); if (Own && me?.Blocked != null) Message = $"{me.Name} CANNOT LEAVE NOW";
        _log($"Change screen opened on {Swapper.NameOf(turn)}'s turn: " + string.Join(", ", People.Select(p => $"{p.Name} L{p.Level} {p.Hp}/{p.Sp}{(p.InParty ? " party" : "")}{(p.Blocked != null ? " " + p.Blocked : "")}")));
    }

    private void Close() { View = Page.Closed; _closing = true; _closing2 = 0; Changes++; }
    private void Unlock() { if (_lock >= 0) _e.UnlockInput(_lock); _lock = -1; _closing = false; _fake = 0; }

    /// <summary>The battle is over, or something went wrong: give the buttons back at once.</summary>
    public void Drop() { View = Page.Closed; Unlock(); _ownRow = -1; _drive = Drive.None; Changes++; }

    private bool Fits(int i) => View switch { Page.Leaves => People[i].InParty, Page.Enters => !People[i].InParty, _ => false };
    private void Move(int by)
    {
        int n = View == Page.Settings ? Options.Length : People.Count; if (n == 0) return;
        for (int i = 0, at = At; i < n; i++) { at = ((at + by) % n + n) % n; if (View == Page.Settings || Fits(at)) { At = at; Changes++; return; } }
    }

    // Pad buttons 5-8 are the D-pad; the game pairs each with its key in the same way
    private bool Key(byte key, int pad) => _e.Pressed(pad, key) != 0;
    private bool Held(byte key, int pad) => _e.Repeating(pad, key) != 0;

    public void Tick(nint core)
    {
        _now++; _fake = 0;
        if (_closing && _drive == Drive.None) { if (++_closing2 > 2) Unlock(); return; }
        if (View == Page.Working || _drive != Drive.None) { Work(core); return; }
        if (View == Page.Closed) return;
        if (OpenFor < 12) Changes++;                                            // sliding in
        if (_swap.Turn(core) == 0) { Drop(); return; }

        // The press that opened the screen must not choose anything on it
        if (OpenFor < 8) return;
        // Read the buttons ourselves for a moment; if the game has a lock of its own, wait
        if (*_e.Locks != 1) return;
        bool up, down, side, yes, no; *_e.Locks = 0;
        try { up = Held(KUp, 5); down = Held(KDown, 6); side = Key(KLeft, 8) | Key(KRight, 7); yes = Key(KConfirm, *_e.ConfirmPad); no = Key(KCancel, *_e.CancelPad); }
        finally { *_e.Locks = 1; }

        if (no)
        {
            if (View == Page.Settings) { View = _back; At = -1; Move(1); }
            else if (View == Page.Enters && !Own) { View = Page.Leaves; At = People.FindIndex(p => p.Id == Out); Out = 0; Message = null; Changes++; }
            else Close();
        }
        else if (side) { if (View == Page.Settings) { View = _back; At = -1; } else { _back = View; View = Page.Settings; At = -1; Message = null; } Move(1); }
        else if (up) { Message = null; Move(-1); }
        else if (down) { Message = null; Move(1); }
        else if (yes) Choose(core);
    }

    private void Choose(nint core)
    {
        Changes++;
        if (View == Page.Settings)
        {
            switch (At) { case 0: _cfg.KeepParty ^= true; break; case 1: _cfg.SelfSwap ^= true; break; case 2: _cfg.UseTurn ^= true; break; case 3: _cfg.HalfExp ^= true; break; default: _cfg.EditAnywhere ^= true; break; }
            _cfg.Write(); _log("Settings changed: " + _cfg); return;
        }
        if (At < 0 || At >= People.Count) return;
        var p = People[At];
        if (p.Blocked != null) { Message = p.InParty ? $"{p.Name} CANNOT LEAVE NOW" : $"{p.Name} CANNOT FIGHT NOW"; return; }
        if (View == Page.Leaves) { Out = p.Id; View = Page.Enters; At = -1; Move(1); return; }
        if (Own && People.Find(x => x.Id == Out)?.Blocked != null) return;
        In = p.Id;
        if (!_swap.Begin(core, Out, In)) { Message = "NOT POSSIBLE RIGHT NOW"; return; }
        View = Page.Working; _pushes = 0; Go(Drive.ToTop);
    }

    // ---- afterwards: back to the main commands, swap, and spend the turn by guarding, all with the game's own buttons ----
    private enum Drive { None, ToTop, Swap, ToGuard, Confirm }
    private Drive _drive; private int _driveTicks, _tries, _pushes; private int _fake;
    /// <summary>The pad button the game should believe was pressed this frame; 0 = none.</summary>
    public int Fake => _fake;
    private void Go(Drive d) { _drive = d; _driveTicks = 0; _tries = 0; }
    private void Finish(string? why = null) { if (why != null) _log("  " + why); _drive = Drive.None; Close(); }
    private bool Push(int pad) { if (_driveTicks % 20 != 5) return true; if (++_tries > 6 || ++_pushes > 16) return false; _fake = pad; _log($"  Pressing {(pad == *_e.CancelPad ? "back/guard" : "confirm")} (menu {_swap.MenuState})."); return true; }

    private void Work(nint core)
    {
        _driveTicks++;
        if (_swap.Failed) { Finish("Swap failed; the turn goes on as normal."); return; }
        byte state = _swap.MenuState;
        switch (_drive)
        {
            case Drive.ToTop:
                if (state == Swapper.Top) { View = Page.Closed; Changes++; Go(Drive.Swap); }
                else if (!Push(*_e.CancelPad)) { _swap.CallOff($"Could not get back to the main commands (menu {state})."); }
                break;
            case Drive.Swap:
                if (!_swap.IsReady) break;
                if (Own) { _swap.WaitForTurnEnd(); Go(Drive.ToGuard); break; }
                if (!_swap.Exchange(core)) break;
                if (_cfg.UseTurn) Go(Drive.ToGuard); else Finish();
                break;
            case Drive.ToGuard:
                if (_driveTicks < 12) break;
                if (state == 0) Finish("Turn spent.");
                else if (state == Swapper.Guard) Go(Drive.Confirm);
                else if (!Push(*_e.CancelPad)) Stuck(state);
                break;
            case Drive.Confirm:
                if (state != Swapper.Guard) { if (state == 0) Finish("Turn spent by guarding."); else Go(Drive.ToGuard); break; }
                if (!Push(_tries < 2 ? *_e.ConfirmPad : *_e.CancelPad)) Stuck(state);         // confirm first; if that does nothing, guard again
                break;
        }
    }
    private void Stuck(byte state) { if (_swap.Waiting) _swap.CallOff("Could not end the turn."); Finish($"Could not end the turn by itself (menu {state}); it is yours again."); }
}
