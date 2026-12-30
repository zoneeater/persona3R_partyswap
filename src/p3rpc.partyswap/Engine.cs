namespace p3rpc.partyswap;

/// <summary>The game functions a swap needs. Made for the Steam build linked 2026-04-02.</summary>
public unsafe class Engine
{
    public const uint KnownStamp = 0x69CE3439;
    // Where things are in that build; on another one, Signatures finds them again
    public static uint CoreTickRva = 0x10461D0, DestroyAllRva = 0x102F870, SetMenuStateRva = 0x1004CC0, LoadAddedRva = 0x1035FA0, ListInitRva = 0xFFD030,
        ListUpdateRva = 0x10095F0, PollRva = 0x10594B0, PressedRva = 0x10A89B0, NextTurnRva = 0x103D2C0, PartyExpRva = 0xFE9800, FloorTickRva = 0x11BA1D0,
        MayEditRva = 0x1191330, MayEditPanelRva = 0x11AF840, LockInputRva = 0x109D700, UnlockInputRva = 0x10AAB00, RepeatingRva = 0x10A8920, HeroLevelRva = 0x1205DB0,
        PersonaOfRva = 0x1203FC0, PersonaLevelRva = 0x12055F0, GlobalWorkRva = 0x122AC90, AliveRva = 0x115F380, CounterRva = 0x12296E0, HolderSetRva = 0x114E300,
        HolderCompRva = 0x115C060, ReloadPartnersRva = 0x11A0EA0, InBattleRva = 0xFEBE80, ResumeFieldRva = 0x11A6A30, PartnerAtRva = 0x115B790, PartnerIdRva = 0x1131870,
        FieldManagerRva = 0x114B450, HeroIdRva = 0xFC83B0, UnitOfRva = 0x122B3A0, IsDownRva = 0x11EA3E0, PartySlotRva = 0x122B060, SetPartySlotRva = 0x1230CE0,
        AvailableRva = 0x12E17E0, SpawnAddedRva = 0x10439F0, NewControlRva = 0xFC66D0, SetupVoicesRva = 0x1042690, RelocateRva = 0x103D8B0, DestroyActorRva = 0xFDAA00,
        ShowPanelRva = 0x1004880, SetNumZeroedRva = 0xE04E80, OrderAddRva = 0xFE7EA0;
    public static uint GuiGlobalRva = 0x56682A0, FloorGlobalRva = 0x5687C10, LocksGlobalRva = 0x566C0D0, ConfirmPadGlobalRva = 0x5393E60, CancelPadGlobalRva = 0x5393E64;

    public delegate* unmanaged<nint> GlobalWork;                       // saved-game data
    public delegate* unmanaged<int> HeroId;
    public delegate* unmanaged<byte> InBattle;
    public delegate* unmanaged<int> ReloadPartners;                    // DUNGEON_PARTNER_RELOAD: call every frame until it returns 1
    public delegate* unmanaged<nint, void> ResumeField;
    public delegate* unmanaged<nint, nint> FieldManager, PartnerAt;
    public delegate* unmanaged<nint, int> PartnerId;
    public delegate* unmanaged<nint, byte> Alive;                      // is this game object still there
    public delegate* unmanaged<nint, int, int> Counter;                // one of the saved numbers
    public delegate* unmanaged<nint, byte> HolderSet;
    public delegate* unmanaged<nint, nint> HolderComp;
    public nint* FloorNow;                                             // the Tartarus floor you are on
    public delegate* unmanaged<nint, ushort, nint> UnitOf;             // (work, id): a character's saved stats
    public delegate* unmanaged<nint, int, byte> IsDown;                // (unit, 0)
    public delegate* unmanaged<nint, int, ushort> PartySlot;           // (work, index)
    public delegate* unmanaged<nint, int, ushort, void> SetPartySlot;  // (work, index, id)
    public delegate* unmanaged<ushort*, byte, byte, int> Available;    // (list, with navigator, filter): count
    public delegate* unmanaged<nint, short, nint> SpawnAdded;          // (core, id): actor
    public delegate* unmanaged<nint, nint, nint> NewControl;           // (actor, core): the object that picks its actions
    public delegate* unmanaged<nint, void> SetupVoices;                // (core): everyone in the player list
    public delegate* unmanaged<nint, byte, void> Relocate;             // (core, players only): all to their home spots
    public delegate* unmanaged<nint, void> DestroyActor;               // (actor): the game's own clean-up
    public delegate* unmanaged<nint, nint, void> OrderAdd;             // (order, actor)
    public delegate* unmanaged<nint, byte, byte, void> ShowPanel;      // (gui, visible, force)
    public delegate* unmanaged<nint, int, byte, void> SetNumZeroed;    // (array of pointers, count, may shrink)
    public delegate* unmanaged<int> LockInput;                         // the game stops reading buttons until this lock is given back
    public delegate* unmanaged<int, void> UnlockInput;
    public delegate* unmanaged<int, byte, byte> Pressed;               // (pad button, key): went down this frame
    public delegate* unmanaged<int, byte, byte> Repeating;             // the same, and again while held
    public delegate* unmanaged<ushort, ushort> HeroLevel;
    public delegate* unmanaged<ushort, nint> PersonaOf;
    public delegate* unmanaged<nint, short> PersonaLevel;
    public delegate* unmanaged<nint, byte, void> Hide;                 // (actor, hidden); null = through the actor itself
    public int* Locks;                                                 // how many input locks are held
    public int* ConfirmPad; public int* CancelPad;                     // which pad buttons those are
    public nint* Gui;

    // First 12 bytes of every function used, so a changed game is refused
    public static (uint Rva, string Bytes)[] Expected => new (uint, string)[] {
        (CoreTickRva, "405741574883ec380f297424"), (DestroyAllRva, "40574883ec2048895c243033"), (SetMenuStateRva, "48895c241048896c24184889"), (LoadAddedRva, "4055415441554157488dac24"),
        (ListInitRva, "48895c240848897424104889"), (ListUpdateRva, "48895c241048896c24184889"),
        (LockInputRva, "40534883ec2048631dc3e95c"), (UnlockInputRva, "4883ec284c8b15bd155c044c"), (PollRva, "48895c241855488d6c24a948"), (RepeatingRva, "48895c2408574883ec200fb6"), (PressedRva, "48895c2408574883ec200fb6"), (NextTurnRva, "48895c24205556574883ec30"), (PartyExpRva, "488bc453554883ec7833db48"), (HeroLevelRva, "40534883ec200fb7d96683f9"), (PersonaOfRva, "40534883ec200fb7d9e8c26c"), (PersonaLevelRva, "4885c974050fb64104c333c0"), (0x1040220, "48895c2408574883ec2033db"),
        (GlobalWorkRva, "48895c2408574883ec20488b"), (FloorTickRva, "40574883ec300f2974242048"), (MayEditRva, "e94b191709f5be6f6e6466e9"), (MayEditPanelRva, "4883ec28e847b407004885c0"), (AliveRva, "4885c974448b410c3b05a659"), (CounterRva, "4863c28b8481a4480000c3cc"), (HolderSetRva, "48895c240848897424105748"), (HolderCompRva, "48895c2408574883ec204c8b"), (ReloadPartnersRva, "4883ec284c8b0d656d4e044d"), (InBattleRva, "488b0511c467044885c07444"), (ResumeFieldRva, "40534883ec20488bd9488b89"), (PartnerAtRva, "488d5108488b09e954fafeff"), (PartnerIdRva, "4883ec28e8d7f8ffff4885c0"), (FieldManagerRva, "48895c2408574883ec20488b"), (HeroIdRva, "4883ec28e8d72826004885c0"), (UnitOfRva, "0fb7c24869d0b4020000488d"), (IsDownRva, "48895c2408574883ec208bfa"),
        (PartySlotRva, "4863c20fb78441d4240000c3"), (SetPartySlotRva, "4863c26644898441d4240000"), (AvailableRva, "48895c240848896c24104889"), (SpawnAddedRva, "4c8bdc49895b1849896b2056"),
        (NewControlRva, "488bc4555357488d68a14881"), (SetupVoicesRva, "488bc45541544155488d68a1"), (RelocateRva, "440fb6c233d2e955000000cc"), (DestroyActorRva, "48895c2418554883ec204889"),
        (ShowPanelRva, "48895c241048896c24184889"), (SetNumZeroedRva, "48895c2410574883ec204863"), (OrderAddRva, "48895c240848897424105748") };

    /// <summary>Functions that aren't what we expect. One that another mod has already hooked starts with a jump; hooks can be stacked, so that is fine.</summary>
    public static List<uint> Wrong(byte* exe, List<uint>? shared = null)
    {
        var wrong = new List<uint>();
        foreach (var (rva, bytes) in Expected)
        {
            byte* f = exe + rva; if (Convert.ToHexString(new ReadOnlySpan<byte>(f, 12)).ToLowerInvariant() == bytes) continue;
            if (IsHook(f)) shared?.Add(rva); else wrong.Add(rva);
        }
        return wrong;
    }
    public static bool IsHook(byte* f) => f[0] == 0xE9 || (f[0] == 0xFF && f[1] == 0x24 && f[2] == 0x25) || (f[0] == 0xFF && f[1] == 0x25) || (f[0] == 0x48 && f[1] == 0xFF && f[2] == 0x25) || (f[0] is 0x48 or 0x49 && f[1] is >= 0xB8 and <= 0xBF);
    public static byte* Pe(byte* exe) => exe + *(int*)(exe + 0x3C);
    public static uint Stamp(byte* exe) => *(uint*)(Pe(exe) + 8);

    public Engine() { }
    public Engine(byte* exe)
    {
        GlobalWork = (delegate* unmanaged<nint>)(exe + GlobalWorkRva);
        Alive = (delegate* unmanaged<nint, byte>)(exe + AliveRva);
        Counter = (delegate* unmanaged<nint, int, int>)(exe + CounterRva);
        HolderSet = (delegate* unmanaged<nint, byte>)(exe + HolderSetRva);
        HolderComp = (delegate* unmanaged<nint, nint>)(exe + HolderCompRva);
        FloorNow = (nint*)(exe + FloorGlobalRva);
        InBattle = (delegate* unmanaged<byte>)(exe + InBattleRva);
        ReloadPartners = (delegate* unmanaged<int>)(exe + ReloadPartnersRva);
        ResumeField = (delegate* unmanaged<nint, void>)(exe + ResumeFieldRva);
        FieldManager = (delegate* unmanaged<nint, nint>)(exe + FieldManagerRva);
        PartnerAt = (delegate* unmanaged<nint, nint>)(exe + PartnerAtRva);
        PartnerId = (delegate* unmanaged<nint, int>)(exe + PartnerIdRva);
        HeroId = (delegate* unmanaged<int>)(exe + HeroIdRva);
        UnitOf = (delegate* unmanaged<nint, ushort, nint>)(exe + UnitOfRva);
        IsDown = (delegate* unmanaged<nint, int, byte>)(exe + IsDownRva);
        PartySlot = (delegate* unmanaged<nint, int, ushort>)(exe + PartySlotRva);
        SetPartySlot = (delegate* unmanaged<nint, int, ushort, void>)(exe + SetPartySlotRva);
        Available = (delegate* unmanaged<ushort*, byte, byte, int>)(exe + AvailableRva);
        SpawnAdded = (delegate* unmanaged<nint, short, nint>)(exe + SpawnAddedRva);
        NewControl = (delegate* unmanaged<nint, nint, nint>)(exe + NewControlRva);
        SetupVoices = (delegate* unmanaged<nint, void>)(exe + SetupVoicesRva);
        Relocate = (delegate* unmanaged<nint, byte, void>)(exe + RelocateRva);
        DestroyActor = (delegate* unmanaged<nint, void>)(exe + DestroyActorRva);
        OrderAdd = (delegate* unmanaged<nint, nint, void>)(exe + OrderAddRva);
        ShowPanel = (delegate* unmanaged<nint, byte, byte, void>)(exe + ShowPanelRva);
        SetNumZeroed = (delegate* unmanaged<nint, int, byte, void>)(exe + SetNumZeroedRva);
        LockInput = (delegate* unmanaged<int>)(exe + LockInputRva);
        UnlockInput = (delegate* unmanaged<int, void>)(exe + UnlockInputRva);
        Pressed = (delegate* unmanaged<int, byte, byte>)(exe + PressedRva);
        Repeating = (delegate* unmanaged<int, byte, byte>)(exe + RepeatingRva);
        HeroLevel = (delegate* unmanaged<ushort, ushort>)(exe + HeroLevelRva);
        PersonaOf = (delegate* unmanaged<ushort, nint>)(exe + PersonaOfRva);
        PersonaLevel = (delegate* unmanaged<nint, short>)(exe + PersonaLevelRva);
        Locks = (int*)(exe + LocksGlobalRva); ConfirmPad = (int*)(exe + ConfirmPadGlobalRva); CancelPad = (int*)(exe + CancelPadGlobalRva);
        Gui = (nint*)(exe + GuiGlobalRva);
    }
}
