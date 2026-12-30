namespace p3rpc.partyswap;

/// <summary>The game functions a swap needs. Addresses are for the Steam build linked 2026-04-02 only.</summary>
public unsafe class Engine
{
    public const uint KnownStamp = 0x69CE3439;
    public const uint CoreTickRva = 0x10461D0, DestroyAllRva = 0x102F870, SetMenuStateRva = 0x1004CC0, LoadAddedRva = 0x1035FA0, ListInitRva = 0xFFD030, ListUpdateRva = 0x10095F0,
        PollRva = 0x10594B0, PressedRva = 0x10A89B0, NextTurnRva = 0x103D2C0, PartyExpRva = 0xFE9800;
    private const uint GuiGlobalRva = 0x56682A0;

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
    public const uint FloorTickRva = 0x11BA1D0, MayEditRva = 0x1191330, MayEditPanelRva = 0x11AF840;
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
    public static readonly (uint Rva, string Bytes)[] Expected = {
        (CoreTickRva, "405741574883ec380f297424"), (DestroyAllRva, "40574883ec2048895c243033"), (SetMenuStateRva, "48895c241048896c24184889"), (LoadAddedRva, "4055415441554157488dac24"),
        (ListInitRva, "48895c240848897424104889"), (ListUpdateRva, "48895c241048896c24184889"),
        (0x109D700, "40534883ec2048631dc3e95c"), (0x10AAB00, "4883ec284c8b15bd155c044c"), (0x10594B0, "48895c241855488d6c24a948"), (0x10A8920, "48895c2408574883ec200fb6"), (0x10A89B0, "48895c2408574883ec200fb6"), (0x103D2C0, "48895c24205556574883ec30"), (0xFE9800, "488bc453554883ec7833db48"), (0x1205DB0, "40534883ec200fb7d96683f9"), (0x1203FC0, "40534883ec200fb7d9e8c26c"), (0x12055F0, "4885c974050fb64104c333c0"), (0x1040220, "48895c2408574883ec2033db"),
        (0x122AC90, "48895c2408574883ec20488b"), (FloorTickRva, "40574883ec300f2974242048"), (MayEditRva, "e94b191709f5be6f6e6466e9"), (MayEditPanelRva, "4883ec28e847b407004885c0"), (0x115F380, "4885c974448b410c3b05a659"), (0x12296E0, "4863c28b8481a4480000c3cc"), (0x114E300, "48895c240848897424105748"), (0x115C060, "48895c2408574883ec204c8b"), (0x11A0EA0, "4883ec284c8b0d656d4e044d"), (0xFEBE80, "488b0511c467044885c07444"), (0x11A6A30, "40534883ec20488bd9488b89"), (0x115B790, "488d5108488b09e954fafeff"), (0x1131870, "4883ec28e8d7f8ffff4885c0"), (0x114B450, "48895c2408574883ec20488b"), (0xFC83B0, "4883ec28e8d72826004885c0"), (0x122B3A0, "0fb7c24869d0b4020000488d"), (0x11EA3E0, "48895c2408574883ec208bfa"),
        (0x122B060, "4863c20fb78441d4240000c3"), (0x1230CE0, "4863c26644898441d4240000"), (0x12E17E0, "48895c240848896c24104889"), (0x10439F0, "4c8bdc49895b1849896b2056"),
        (0xFC66D0, "488bc4555357488d68a14881"), (0x1042690, "488bc45541544155488d68a1"), (0x103D8B0, "440fb6c233d2e955000000cc"), (0xFDAA00, "48895c2418554883ec204889"),
        (0x1004880, "48895c241048896c24184889"), (0xE04E80, "48895c2410574883ec204863"), (0xFE7EA0, "48895c240848897424105748") };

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
    public static uint Stamp(byte* exe) => *(uint*)(exe + *(int*)(exe + 0x3C) + 8);

    public Engine() { }
    public Engine(byte* exe)
    {
        GlobalWork = (delegate* unmanaged<nint>)(exe + 0x122AC90);
        Alive = (delegate* unmanaged<nint, byte>)(exe + 0x115F380);
        Counter = (delegate* unmanaged<nint, int, int>)(exe + 0x12296E0);
        HolderSet = (delegate* unmanaged<nint, byte>)(exe + 0x114E300);
        HolderComp = (delegate* unmanaged<nint, nint>)(exe + 0x115C060);
        FloorNow = (nint*)(exe + 0x5687C10);
        InBattle = (delegate* unmanaged<byte>)(exe + 0xFEBE80);
        ReloadPartners = (delegate* unmanaged<int>)(exe + 0x11A0EA0);
        ResumeField = (delegate* unmanaged<nint, void>)(exe + 0x11A6A30);
        FieldManager = (delegate* unmanaged<nint, nint>)(exe + 0x114B450);
        PartnerAt = (delegate* unmanaged<nint, nint>)(exe + 0x115B790);
        PartnerId = (delegate* unmanaged<nint, int>)(exe + 0x1131870);
        HeroId = (delegate* unmanaged<int>)(exe + 0xFC83B0);
        UnitOf = (delegate* unmanaged<nint, ushort, nint>)(exe + 0x122B3A0);
        IsDown = (delegate* unmanaged<nint, int, byte>)(exe + 0x11EA3E0);
        PartySlot = (delegate* unmanaged<nint, int, ushort>)(exe + 0x122B060);
        SetPartySlot = (delegate* unmanaged<nint, int, ushort, void>)(exe + 0x1230CE0);
        Available = (delegate* unmanaged<ushort*, byte, byte, int>)(exe + 0x12E17E0);
        SpawnAdded = (delegate* unmanaged<nint, short, nint>)(exe + 0x10439F0);
        NewControl = (delegate* unmanaged<nint, nint, nint>)(exe + 0xFC66D0);
        SetupVoices = (delegate* unmanaged<nint, void>)(exe + 0x1042690);
        Relocate = (delegate* unmanaged<nint, byte, void>)(exe + 0x103D8B0);
        DestroyActor = (delegate* unmanaged<nint, void>)(exe + 0xFDAA00);
        OrderAdd = (delegate* unmanaged<nint, nint, void>)(exe + 0xFE7EA0);
        ShowPanel = (delegate* unmanaged<nint, byte, byte, void>)(exe + 0x1004880);
        SetNumZeroed = (delegate* unmanaged<nint, int, byte, void>)(exe + 0xE04E80);
        LockInput = (delegate* unmanaged<int>)(exe + 0x109D700);
        UnlockInput = (delegate* unmanaged<int, void>)(exe + 0x10AAB00);
        Pressed = (delegate* unmanaged<int, byte, byte>)(exe + PressedRva);
        Repeating = (delegate* unmanaged<int, byte, byte>)(exe + 0x10A8920);
        HeroLevel = (delegate* unmanaged<ushort, ushort>)(exe + 0x1205DB0);
        PersonaOf = (delegate* unmanaged<ushort, nint>)(exe + 0x1203FC0);
        PersonaLevel = (delegate* unmanaged<nint, short>)(exe + 0x12055F0);
        Locks = (int*)(exe + 0x566C0D0); ConfirmPad = (int*)(exe + 0x5393E60); CancelPad = (int*)(exe + 0x5393E64);
        Gui = (nint*)(exe + GuiGlobalRva);
    }
}
