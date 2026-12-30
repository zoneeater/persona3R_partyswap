namespace p3rpc.partyswap;

/// <summary>One filmed outline: 255 where the figure is. Made on the game's thread, softened by whoever draws it.</summary>
public sealed class Mask
{
    public readonly int W, H; private byte[]? _raw; public byte[] Raw => _raw ??= new byte[W * H]; public int X0, Y0, X1 = -1, Y1 = -1;
    private byte[]? _soft, _half; private volatile bool _ready; private readonly object _once = new();
    public bool Empty => X1 < X0;
    /// <summary>How the shot was framed: centimetres from top to bottom, and how far above the floor its middle is.</summary>
    public float Tall = 200, Middle = 90;
    public Mask(int w, int h) { W = w; H = h; }

    /// <summary>From the camera's picture, whose alpha is 0 where something solid was seen.</summary>
    public static Mask From(ReadOnlySpan<byte> bgra, int w, int h) { var m = new Mask(w, h); m.Fill(bgra); return m; }

    public void Fill(ReadOnlySpan<byte> bgra)
    {
        int w = W, h = H; Array.Clear(Raw); _ready = false; int x0 = w, y0 = h, x1 = -1, y1 = -1;
        for (int y = 0; y < h; y++)
        {
            var line = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(bgra.Slice(y * w * 4, w * 4)); var to = Raw.AsSpan(y * w, w); int first = -1, last = -1;
            for (int x = 0; x < w; x++) if (line[x] < 0x80000000u) { to[x] = 255; if (first < 0) first = x; last = x; }
            if (first >= 0) { x0 = Math.Min(x0, first); x1 = Math.Max(x1, last); y0 = Math.Min(y0, y); y1 = y; }
        }
        X0 = x0; Y0 = y0; X1 = x1; Y1 = y1;
    }

    /// <summary>Finished for good: works out the smooth version and lets the rest go.</summary>
    public void Settle() { _ = Soft; lock (_once) { _raw = null; _half = null; } }

    /// <summary>A smooth shape given as a height map: 128 is its edge.</summary>
    public void FillSoft(Func<int, int, float> level)
    {
        _soft ??= new byte[W * H]; X0 = Y0 = 0; X1 = W - 1; Y1 = H - 1; var to = _soft;
        Parallel.For(0, H, y => { for (int x = 0; x < W; x++) to[y * W + x] = (byte)Math.Clamp(127.5f + level(x, y) * 127.5f, 0, 255); }); _ready = true;
    }

    /// <summary>Slightly blurred, so that the edge can be redrawn smooth at any size.</summary>
    public byte[] Soft
    {
        get
        {
            if (_ready) return _soft!;
            lock (_once)
            {
                if (_ready) return _soft!;
                var Raw = this.Raw; var a = _half ??= new byte[W * H]; var b = _soft ??= new byte[W * H]; if (Empty) { _ready = true; return b; } int xa = Math.Max(2, X0 - 3), xb = Math.Min(W - 3, X1 + 3), ya = Math.Max(2, Y0 - 3), yb = Math.Min(H - 3, Y1 + 3), w = W;
                for (int y = Math.Max(0, ya - 2); y <= Math.Min(H - 1, yb + 2); y++)
                {
                    int o = y * w; for (int x = xa; x <= xb; x++) a[o + x] = (byte)((Raw[o + x - 2] + 4 * Raw[o + x - 1] + 6 * Raw[o + x] + 4 * Raw[o + x + 1] + Raw[o + x + 2]) >> 4);
                    for (int x = 0; x < xa; x++) a[o + x] = Raw[o + x]; for (int x = xb + 1; x < w; x++) a[o + x] = Raw[o + x];
                }
                Array.Copy(a, b, a.Length);
                for (int y = ya; y <= yb; y++) { int o = y * w; for (int x = 0; x < w; x++) b[o + x] = (byte)((a[o + x - 2 * w] + 4 * a[o + x - w] + 6 * a[o + x] + 4 * a[o + x + w] + a[o + x + 2 * w]) >> 4); }
                _ready = true; return b;
            }
        }
    }
}

