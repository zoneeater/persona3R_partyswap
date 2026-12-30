using System.Diagnostics;
using System.Drawing;
using System.Runtime.InteropServices;
using Reloaded.Hooks.Definitions;
using Reloaded.Hooks.Definitions.X64;
using Reloaded.Mod.Interfaces;
using Reloaded.Mod.Interfaces.Internal;
using IReloadedHooks = Reloaded.Hooks.ReloadedII.Interfaces.IReloadedHooks;

[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
namespace p3rpc.partyswap;

public unsafe class Mod : IMod
{
    [Function(CallingConventions.Microsoft)] public delegate void CoreTickFn(nint core, float dt);
    [Function(CallingConventions.Microsoft)] public delegate void OneFn(nint a);
    [Function(CallingConventions.Microsoft)] public delegate byte AskFn();
    [Function(CallingConventions.Microsoft)] public delegate byte AskPanelFn(nint a);
    [Function(CallingConventions.Microsoft)] public delegate nint NextTurnFn(nint core, nint b, nint c, nint d);
    [Function(CallingConventions.Microsoft)] public delegate nint PollFn(nint input, float dt, nint c, nint d);
    [Function(CallingConventions.Microsoft)] public delegate byte PressedFn(int pad, byte key);
    [Function(CallingConventions.Microsoft)] public delegate void SetMenuStateFn(nint menu, byte state, byte send, int number);
    [Function(CallingConventions.Microsoft)] public delegate void LoadAddedFn(nint core, short id, nint listeners);
    [Function(CallingConventions.Microsoft)] public delegate void ListInitFn(nint list, int min, int max, int count, byte screen, int cursor, int top, int move);
    [Function(CallingConventions.Microsoft)] public delegate void ListUpdateFn(nint list, int* cursor, int* top, int* current);

    private ILogger? _logger; private string _path = ""; private readonly List<Delegate> _keep = new();
    private IHook<CoreTickFn>? _tick; private IHook<OneFn>? _destroy, _exp; private IHook<NextTurnFn>? _next; private IHook<PollFn>? _poll; private IHook<PressedFn>? _pressed;
    private IHook<SetMenuStateFn>? _menuState; private IHook<LoadAddedFn>? _load; private IHook<ListInitFn>? _listInit; private IHook<ListUpdateFn>? _listUpdate;
    private Swapper _swap = null!; private ChangeMenu _menu = null!; private readonly Screen _screen = new(); private PresentHook? _present;
    private Followers _walk = null!; private IHook<CoreTickFn>? _floor; private IHook<AskFn>? _mayEdit; private IHook<AskPanelFn>? _mayEditPanel; private nint _core; private byte _lastState = 255; private bool _broken;

    public void StartEx(IModLoaderV1 loaderApi, IModConfigV1 config)
    {
        var loader = (IModLoader)loaderApi; _logger = (ILogger)loader.GetLogger();
        string folder = loader.GetDirectoryForModId(config.ModId); _path = Path.Combine(folder, "partyswap-log.txt");
        try { if (File.Exists(_path)) File.Move(_path, Path.Combine(folder, "partyswap-log-previous.txt"), true); } catch { }
        try { Install(loader, config, folder); } catch (Exception e) { Log($"Failed to start: {e}"); }
    }

    private void Install(IModLoader loader, IModConfigV1 config, string folder)
    {
        using var process = Process.GetCurrentProcess(); byte* exe = (byte*)process.MainModule!.BaseAddress;
        uint stamp = Engine.Stamp(exe); bool known = stamp == Engine.KnownStamp; var shared = new List<uint>();
        Log($"Party Swap {config.ModVersion}. Game build 0x{stamp:X8}{(known ? "" : $" (made for 0x{Engine.KnownStamp:X8})")}.");
        if (known)
        {
            var wrong = Engine.Wrong(exe, shared);
            if (shared.Count > 0) Log($"Also used by another mod: {string.Join(" ", shared.Select(w => $"{w:X}"))}");
            foreach (uint w in wrong) Log($"  {w:X}: {Convert.ToHexString(new ReadOnlySpan<byte>(exe + w, 16))}");
            if (wrong.Count > 0) { Log("Some functions are not where they should be; nothing was changed and the game plays as normal."); return; }
        }
        else
        {
            var watch = Stopwatch.StartNew(); string? trouble = Signatures.Locate(exe);
            Log($"Another version of the game. Looked everything up by its code in {watch.ElapsedMilliseconds} ms: {(trouble == null ? "all found." : "not usable: " + trouble)}");
            if (trouble != null) { Log("The mod needs an update for this version; nothing was changed and the game plays as normal."); return; }
        }
        IReloadedHooks? hooks = null; loader.GetController<IReloadedHooks>()?.TryGetTarget(out hooks);
        if (hooks == null) { Log("Reloaded.Hooks is missing; nothing was changed."); return; }
        var settings = Config.Load(Path.Combine(loader.GetModConfigDirectory(config.ModId), Configurator.FileName)); Log("Settings: " + settings);

        var engine = new Engine(exe);
        _swap = new Swapper(engine, settings, Log) { Load = (c, id, l) => OnLoad(c, id, l) }; _walk = new Followers(engine, settings, Log); _swap.Followers = _walk; _menu = new ChangeMenu(engine, _swap, settings, Log);
        _load = Hook<LoadAddedFn>(hooks, exe, Engine.LoadAddedRva, OnLoad); _destroy = Hook<OneFn>(hooks, exe, Engine.DestroyAllRva, OnDestroyAll); _exp = Hook<OneFn>(hooks, exe, Engine.PartyExpRva, OnExp);
        _menuState = Hook<SetMenuStateFn>(hooks, exe, Engine.SetMenuStateRva, OnMenu); _next = Hook<NextTurnFn>(hooks, exe, Engine.NextTurnRva, OnNextTurn);
        _poll = Hook<PollFn>(hooks, exe, Engine.PollRva, OnPoll); _pressed = Hook<PressedFn>(hooks, exe, Engine.PressedRva, OnPressed);
        _listInit = Hook<ListInitFn>(hooks, exe, Engine.ListInitRva, OnListInit); _listUpdate = Hook<ListUpdateFn>(hooks, exe, Engine.ListUpdateRva, OnListUpdate);
        _tick = Hook<CoreTickFn>(hooks, exe, Engine.CoreTickRva, OnTick); _floor = Hook<CoreTickFn>(hooks, exe, Engine.FloorTickRva, OnFloor);
        _mayEdit = Hook<AskFn>(hooks, exe, Engine.MayEditRva, () => MayEdit(_mayEdit!.OriginalFunction())); _mayEditPanel = Hook<AskPanelFn>(hooks, exe, Engine.MayEditPanelRva, a => MayEdit(_mayEditPanel!.OriginalFunction(a)));
        _load.Activate(); _destroy.Activate(); _exp.Activate(); _menuState.Activate(); _next.Activate(); _poll.Activate(); _pressed.Activate(); _listInit.Activate(); _listUpdate.Activate(); _tick.Activate(); _floor.Activate(); _mayEdit.Activate(); _mayEditPanel.Activate();
        try { _present = new PresentHook(hooks, Log, Path.Combine(folder, "drawing-check.txt"), config.ModVersion); } catch (Exception e) { Log("Drawing is off: " + e.Message); }
        Log("Ready. In battle: Tactics, then CHANGE.");
    }

    private IHook<T> Hook<T>(IReloadedHooks hooks, byte* exe, uint rva, T detour) where T : Delegate { _keep.Add(detour); return hooks.CreateHook(detour, (long)exe + rva); }

    private void OnLoad(nint core, short id, nint listeners) => _swap.LoadWithRoom(core, id, listeners, (c, i, l) => _load!.OriginalFunction(c, i, l));
    private void OnMenu(nint menu, byte state, byte send, int number)
    {
        if (state != _lastState) Log($"Menu {_lastState} -> {state}"); _lastState = state;
        _swap.MenuChanged(menu); _menuState!.OriginalFunction(menu, state, send, number);
    }
    private void OnDestroyAll(nint core)
    {
        Do(() => { _menu.Drop(); _swap.BeforeDestroyAll(core); }); _core = 0; Show(); _destroy!.OriginalFunction(core);
    }
    private void OnExp(nint result) { Do(() => _swap.BeforePartyExp(result)); _exp!.OriginalFunction(result); Do(() => _swap.AfterPartyExp(result)); }
    private nint OnNextTurn(nint core, nint b, nint c, nint d)
    {
        Do(() => _swap.BeforeNextTurn(core)); nint r = _next!.OriginalFunction(core, b, c, d); Do(() => _swap.AfterNextTurn(core)); return r;
    }
    private nint OnPoll(nint input, float dt, nint c, nint d) { if (_core != 0 && !_broken) Do(() => _menu.BeforePoll(_core)); return _poll!.OriginalFunction(input, dt, c, d); }
    private byte OnPressed(int pad, byte key) { int fake = _broken || _menu == null ? 0 : _menu.Fake; return fake != 0 && pad == fake ? (byte)1 : _pressed!.OriginalFunction(pad, key); }

    private void OnListInit(nint list, int min, int max, int count, byte screen, int cursor, int top, int move)
    {
        if (screen == 3 && !_broken)
        {
            int rows = count; Do(() => rows = _menu.RowsFor(list, _core, count));
            Log($"Tactics: {count} rows, now {rows}; cursor {cursor}/{top}");
            if (rows > count) { count = rows; max = Math.Max(max, rows); }
        }
        _listInit!.OriginalFunction(list, min, max, count, screen, cursor, top, move);
    }
    private void OnListUpdate(nint list, int* cursor, int* top, int* current)
    {
        if (!_broken && !_menu.ListMoves(list)) { (*cursor, *top, *current) = _menu.ListAt; return; }
        _listUpdate!.OriginalFunction(list, cursor, top, current);
        if (!_broken) _menu.ListMoved(list, *cursor, *top, *current);
    }

    private void OnTick(nint core, float dt)
    {
        _tick!.OriginalFunction(core, dt); if (_broken) return;
        Do(() => { _core = core; _swap.Tick(core); _menu.Tick(core); Show(); });
    }
    private byte MayEdit(byte game) { if (game != 0 || _core != 0 || _broken) return game; bool yes = false; Do(() => yes = _walk.MayEdit()); return (byte)(yes ? 1 : 0); }
    private void OnFloor(nint floor, float dt) { _floor!.OriginalFunction(floor, dt); if (_core == 0) Do(() => _walk.Tick(floor)); }
    private void Show() { if (_present == null || _broken) return; try { _present.Current = _screen.Render(_menu, _present.FrameW, _present.FrameH); } catch (Exception e) { Log("Drawing stopped: " + e); _present.Current = null; _present = null; } }

    private void Do(Action a)
    {
        if (_broken) return;
        try { a(); }
        catch (Exception e) { _broken = true; Log($"Stopped because of an error: {e}"); try { _menu.Drop(); } catch { } if (_present != null) _present.Current = null; }
    }

    // Written straight to disk, so that the last line shows where it was if the game crashes
    private void Log(string text)
    {
        try { File.AppendAllText(_path, $"{DateTime.Now:HH:mm:ss.fff} {text}{Environment.NewLine}"); } catch { }
        try { _logger?.WriteLineAsync($"[Party Swap] {text}", Color.LightSkyBlue); } catch { }
    }

    public void Suspend() { } public void Resume() { } public void Unload() { }
    public bool CanUnload() => false; public bool CanSuspend() => false;
    public Action Disposing => () => { };
}
