using System.Runtime.InteropServices;
using Reloaded.Hooks.Definitions;
using Reloaded.Hooks.Definitions.X64;

namespace p3rpc.partyswap;

/// <summary>
/// Catches the moment the game hands a finished frame to Windows (IDXGISwapChain::Present) and lays our
/// picture on it. If anything about the drawing is not as expected it stops for good, and the overlay window takes over.
/// </summary>
public sealed unsafe class PresentHook
{
    [Function(CallingConventions.Microsoft)] public delegate int PresentFn(nint chain, uint sync, uint flags);
    [Function(CallingConventions.Microsoft)] public delegate int Present1Fn(nint chain, uint sync, uint flags, nint parameters);

    private readonly Action<string> _log;
    private readonly PresentFn _onPresent; private readonly Present1Fn _onPresent1;      // kept alive for the hooks
    private IHook<PresentFn>? _present; private IHook<Present1Fn>? _present1;
    private IHook<CreateChainFn>? _create; private IHook<CreateChainHwndFn>? _createHwnd;
    private readonly CreateChainFn _onCreate; private readonly CreateChainHwndFn _onCreateHwnd;
    [Function(CallingConventions.Microsoft)] public delegate int CreateChainFn(nint factory, nint device, nint desc, nint outChain);
    [Function(CallingConventions.Microsoft)] public delegate int CreateChainHwndFn(nint factory, nint device, nint wnd, nint desc, nint full, nint output, nint outChain);

    // ---- shared with the overlay thread ----
    private readonly string? _guard; private readonly string _version; private int _draws;
    private void Note(string word) { try { if (_guard != null) File.WriteAllText(_guard, $"{word} {_version}"); } catch { } }
    private volatile Layer? _layer; private volatile bool _dead; private long _lastFrame;
    public volatile int FrameW, FrameH;
    /// <summary>The picture to draw from now on; null for none.</summary>
    public Layer? Current { set => _layer = value; }
    /// <summary>True while frames are arriving that we can draw on.</summary>
    public bool Working => !_dead && _drawer != null && Environment.TickCount64 - Interlocked.Read(ref _lastFrame) < 1000;

    private readonly Dictionary<nint, nint> _queues = new();                 // swap chain -> the command queue it was made with
    private volatile InGameDrawer? _drawer; private nint _chain, _chain3; private bool _drew;

    private string _last = ""; private int _reports, _frames, _failures;

    public PresentHook(IReloadedHooks hooks, Action<string> log, string? guardFile = null, string version = "")
    {
        // A crash in the graphics driver can't be caught, so we leave a note before the first draw and tick it off once it went
        // well. A note still saying "trying" means the last run died there: this version then leaves the frame alone.
        _guard = guardFile; _version = version;
        try { if (_guard != null && File.Exists(_guard) && File.ReadAllText(_guard).Trim() == $"trying {version}") { _dead = true; log("The last run ended during the first in-game drawing, so the overlay window is used instead."); } } catch { }
        _log = log; _onPresent = OnPresent; _onPresent1 = OnPresent1; _onCreate = OnCreate; _onCreateHwnd = OnCreateHwnd;
        _hooks = hooks;
        var (present, present1) = FindPresent();
        HookPresent(present, present1);
        // DirectX 12 swap chains are created with the game's command queue, which we need in order to draw in step with the game
        nint factory = 0; Guid f2 = Factory2;
        if (CreateDXGIFactory1(&f2, &factory) >= 0 && factory != 0)
        {
            _create = hooks.CreateHook(_onCreate, Slot(factory, 10)); _createHwnd = hooks.CreateHook(_onCreateHwnd, Slot(factory, 15));
            _create.Activate(); _createHwnd.Activate(); Release(factory);
        }
    }

    private readonly IReloadedHooks _hooks; private long _presentAt;
    private void HookPresent(long present, long present1)
    {
        if (present == _presentAt) return;
        _presentAt = present;
        _present?.Disable(); _present1?.Disable();
        _present = _hooks.CreateHook(_onPresent, present); _present.Activate();
        if (present1 != 0) { _present1 = _hooks.CreateHook(_onPresent1, present1); _present1.Activate(); }
    }

    private int OnCreate(nint factory, nint device, nint desc, nint outChain)
    {
        int hr = _create!.OriginalFunction(factory, device, desc, outChain); if (hr >= 0) Remember(device, outChain); return hr;
    }
    private int OnCreateHwnd(nint factory, nint device, nint wnd, nint desc, nint full, nint output, nint outChain)
    {
        int hr = _createHwnd!.OriginalFunction(factory, device, wnd, desc, full, output, outChain); if (hr >= 0) Remember(device, outChain); return hr;
    }
    private void Remember(nint device, nint outChain)
    {
        try
        {
            nint queue = 0; Guid q = Queue; if (outChain == 0 || *(nint*)outChain == 0 || device == 0) return;
            if (((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(device, 0))(device, &q, &queue) < 0 || queue == 0) return;
            lock (_queues) { _queues[*(nint*)outChain] = queue; _chain = 0; }                    // our reference keeps the queue alive
            nint chain = *(nint*)outChain, chain1 = 0; Guid i1 = SwapChain1;        // normally the functions we already caught
            if (Slot(chain, 8) != _presentAt && ((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(chain, 0))(chain, &i1, &chain1) >= 0)
            {
                _log("The game's swap chain has its own Present, catching that one.");
                HookPresent(Slot(chain, 8), Slot(chain1, 22)); Release(chain1);
            }
        }
        catch (Exception e) { _log("Swap chain check failed: " + e.Message); }
    }

    private void Paint(nint chain, uint flags)
    {
        if (_dead || (flags & 1) != 0) return;
        try
        {
            if (_drawer == null || chain != _chain)
            {
                nint queue; lock (_queues) if (!_queues.TryGetValue(chain, out queue)) return;
                var d = new SwapDesc(); if (((delegate* unmanaged[Stdcall]<nint, SwapDesc*, int>)Slot(chain, 12))(chain, &d) < 0) return;
                if (d.Width < 640 || d.Height < 360) return;
                if (!InGameDrawer.Supports(d.Format) || d.Samples != 1) throw new Exception($"picture format {d.Format} is not supported");
                nint dev = 0, c3 = 0; Guid i12 = D3D12Device, i3 = SwapChain3;
                if (((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(chain, 7))(chain, &i12, &dev) < 0) throw new Exception("not DirectX 12");
                try
                {
                    if (((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(chain, 0))(chain, &i3, &c3) < 0) throw new Exception("old swap chain");
                    Release(c3);                                                    // same object as chain, which the game keeps alive during Present
                    _drawer = new InGameDrawer(dev, queue, d.Format); _chain = chain; _chain3 = c3;
                }
                finally { Release(dev); }
                _log("In-game drawing is ready.");
            }
            Interlocked.Exchange(ref _lastFrame, Environment.TickCount64);
            var layer = _layer;
            if (layer == null && FrameW != 0 && _sizeAge++ % 60 != 0) return;
            var now = new SwapDesc(); if (((delegate* unmanaged[Stdcall]<nint, SwapDesc*, int>)Slot(chain, 12))(chain, &now) < 0) return;
            FrameW = (int)now.Width; FrameH = (int)now.Height;
            if (layer == null) return;
            if (_draws == 0) Note("trying");
            if (!_drawer.Draw(_chain3, layer, FrameW, FrameH)) return;
            if (!_drew) { _drew = true; _log("First picture drawn inside the game."); }
            if (_draws < 30 && ++_draws == 30) Note("ok");
        }
        catch (Exception e) { _dead = true; Note("failed"); _log("In-game drawing stopped, using the overlay window instead: " + e.Message); }
    }
    private int _sizeAge;

    private int OnPresent(nint chain, uint sync, uint flags) { Look(chain, sync, flags, "Present"); Paint(chain, flags); return _present!.OriginalFunction(chain, sync, flags); }
    private int OnPresent1(nint chain, uint sync, uint flags, nint p) { Look(chain, sync, flags, "Present1"); Paint(chain, flags); return _present1!.OriginalFunction(chain, sync, flags, p); }

    private void Look(nint chain, uint sync, uint flags, string via)
    {
        if ((flags & 1) != 0 || _reports >= 12 || _failures > 2) return;          // 1 = only a test, nothing is shown
        if (_frames++ % 30 != 0) return;
        try
        {
            var d = new SwapDesc();
            if (((delegate* unmanaged[Stdcall]<nint, SwapDesc*, int>)Slot(chain, 12))(chain, &d) < 0) return;
            string api = Has(chain, D3D12Device) ? "DirectX 12" : Has(chain, D3D11Device) ? "DirectX 11" : "unknown";
            int full = 0; ((delegate* unmanaged[Stdcall]<nint, int*, nint, int>)Slot(chain, 11))(chain, &full, 0);
            string now = $"{api}, {d.Width}x{d.Height}, format {d.Format}, {d.BufferCount} buffers, swap effect {d.SwapEffect}, flags {d.Flags:X}, samples {d.Samples}, exclusive fullscreen {full != 0}, via {via}, sync {sync}";
            if (now == _last) return;
            _last = now; _reports++; _log("Graphics: " + now);
        }
        catch (Exception e) { _failures++; _log("Graphics check failed: " + e.Message); }
    }

    private static bool Has(nint chain, Guid iid)
    {
        nint dev = 0;
        if (((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(chain, 7))(chain, &iid, &dev) < 0 || dev == 0) return false;
        Release(dev); return true;
    }

    internal static nint Slot(nint obj, int index) => (*(nint**)obj)[index];
    internal static void AddRef(nint obj) => ((delegate* unmanaged[Stdcall]<nint, uint>)Slot(obj, 1))(obj);
    internal static void Release(nint obj) { if (obj != 0) ((delegate* unmanaged[Stdcall]<nint, uint>)Slot(obj, 2))(obj); }

    /// <summary>Makes a tiny throwaway swap chain to read where Present lives; every swap chain shares the same functions.</summary>
    private static (long Present, long Present1) FindPresent()
    {
        nint wnd = CreateWindowExW(0, "STATIC", "", 0x80000000, 0, 0, 8, 8, 0, 0, 0, 0), chain = 0, dev = 0, ctx = 0, chain1 = 0;
        if (wnd == 0) throw new Exception("no window");
        try
        {
            var d = new SwapDesc { Width = 8, Height = 8, Format = 28, Samples = 1, Usage = 0x20, BufferCount = 1, Window = wnd, Windowed = 1 };
            int hr = 0;
            foreach (int driver in new[] { 1, 5 })                                   // graphics card, then software
                if ((hr = D3D11CreateDeviceAndSwapChain(0, driver, 0, 0, 0, 0, 7, &d, &chain, &dev, 0, &ctx)) >= 0) break;
            if (hr < 0 || chain == 0) throw new Exception($"no test swap chain (0x{hr:X8})");
            long present = Slot(chain, 8), present1 = 0; Guid iid = SwapChain1;
            if (((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(chain, 0))(chain, &iid, &chain1) >= 0 && chain1 != 0) present1 = Slot(chain1, 22);
            return (present, present1);
        }
        finally { Release(chain1); Release(chain); Release(ctx); Release(dev); DestroyWindow(wnd); }
    }

    private static readonly Guid D3D11Device = new("db6f6ddb-ac77-4e88-8253-819df9bbf140"), D3D12Device = new("189819f1-1db6-4b57-be54-1821339b85f7"), SwapChain1 = new("790a45f7-0d42-4876-983a-0a55cfe6f4aa"),
        SwapChain3 = new("94d99bdb-f1f8-4ab0-b236-7da0170edab1"), Factory2 = new("50c83a1c-e072-4c48-87b0-3630fa36a6d0"), Queue = new("0ec870a6-5d7e-4c22-8cfc-5baae07616ed");
    [DllImport("dxgi")] private static extern int CreateDXGIFactory1(Guid* iid, nint* factory);
    [StructLayout(LayoutKind.Sequential)] internal struct SwapDesc { public uint Width, Height, RefreshA, RefreshB, Format, Scanline, Scaling, Samples, Quality, Usage, BufferCount; public nint Window; public int Windowed; public uint SwapEffect, Flags; }
    [DllImport("d3d11")] private static extern int D3D11CreateDeviceAndSwapChain(nint adapter, int driver, nint sw, uint flags, nint levels, uint n, uint sdk, SwapDesc* desc, nint* chain, nint* dev, nint level, nint* ctx);
    [DllImport("user32", CharSet = CharSet.Unicode)] private static extern nint CreateWindowExW(uint ex, string cls, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint p);
    [DllImport("user32")] private static extern bool DestroyWindow(nint h);
}
