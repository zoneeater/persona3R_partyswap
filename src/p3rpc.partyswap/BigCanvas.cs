using System.Runtime.InteropServices;

namespace p3rpc.partyswap;

/// <summary>
/// Full-screen mode for the painter: shapes are collected first, then painted in parallel bands of rows, with long flat runs
/// filled in one go. The picture is laid out on a sheet 1920 units wide and scaled to the real size.
/// </summary>
public sealed partial class Canvas
{
    private readonly bool _big; private readonly float _view = 1;
    public float ShakeX, ShakeY;
    /// <summary>Height of the 1920-wide sheet.</summary>
    public float SheetH => H / _view;

    private struct Shape { public int Start, Count; public uint Rgb; public float Alpha, Top, Bottom; public bool Erase; public Mask? Pic; public float U, V, Du, Dv, Dv2, Du2, Sharp; }
    private readonly List<Shape> _shapes = new(); private float[] _pts = new float[8192]; private int _ptn;
    private bool _erase;

    public Canvas(int w, int h, bool big) : this(w, h) { _big = big; _view = w / 1920f; }

    /// <summary>Cuts a hole: whatever was painted under the shape becomes see-through.</summary>
    public void Erase(params float[] xy) { _erase = true; Poly(0, 1, xy); _erase = false; }

    private void Record(uint rgb, float alpha, float[] xy)
    {
        while (_ptn + xy.Length > _pts.Length) Array.Resize(ref _pts, _pts.Length * 2);
        var s = new Shape { Start = _ptn, Count = xy.Length / 2, Rgb = rgb, Alpha = MathF.Min(1, alpha), Top = float.MaxValue, Bottom = float.MinValue, Erase = _erase };
        for (int i = 0; i + 1 < xy.Length; i += 2)
        {
            float x = xy[i] * _a + xy[i + 1] * _c + _tx, y = xy[i] * _b + xy[i + 1] * _d + _ty;
            if (!float.IsFinite(x) || !float.IsFinite(y)) return;
            _pts[_ptn + i] = x; _pts[_ptn + i + 1] = y; s.Top = MathF.Min(s.Top, y); s.Bottom = MathF.Max(s.Bottom, y);
        }
        _ptn += s.Count * 2;
        if (s.Bottom > 0 && s.Top < H) _shapes.Add(s);
    }

    /// <summary>Paints everything collected since the last call onto a clear sheet.</summary>
    public void Paint()
    {
        const int Band = 24; var shapes = _shapes.ToArray(); var pts = _pts;
        Parallel.For(0, (H + Band - 1) / Band, () => new Scratch(W), (band, _, k) =>
        {
            int y0 = band * Band, y1 = Math.Min(H, y0 + Band);
            Array.Clear(Pixels, y0 * W, (y1 - y0) * W);
            foreach (ref readonly var s in shapes.AsSpan())
                for (int y = Math.Max(y0, (int)s.Top), end = Math.Min(y1 - 1, (int)s.Bottom); y <= end; y++) Row(y, s, pts, k);
            return k;
        }, _ => { });
        _shapes.Clear(); _ptn = 0; ShakeX = ShakeY = 0;
    }

    /// <summary>An outline filmed by the game, in one flat colour. (x, y) is where the middle of the picture goes; size is sheet units per picture dot.</summary>
    public void Sprite(Mask m, float x, float y, float size, uint rgb, float degrees = 0, bool erase = false)
    {
        x = (x + ShakeX) * _view; y = (y + ShakeY) * _view; float k = size * _view; if (k <= .01f || m.Empty) return;
        var (sn, cs) = MathF.SinCos(degrees * MathF.PI / 180); float reach = 0, top = float.MaxValue, bottom = float.MinValue;
        foreach (var (px, py) in new[] { (m.X0, m.Y0), (m.X1, m.Y0), (m.X0, m.Y1), (m.X1, m.Y1) })
        { float dy = ((px - m.W / 2f) * sn + (py - m.H / 2f) * cs) * k; top = MathF.Min(top, dy); bottom = MathF.Max(bottom, dy); reach = MathF.Max(reach, MathF.Abs(dy)); }
        // picture position = start + column * (Du, Dv) + row * (Du2, Dv2)
        float du = cs / k, dv = -sn / k, du2 = sn / k, dv2 = cs / k;
        var s = new Shape { Rgb = rgb, Alpha = 1, Top = y + top - 2, Bottom = y + bottom + 2, Pic = m, Erase = erase, Du = du, Dv = dv, Du2 = du2, Dv2 = dv2, U = m.W / 2f - x * du - y * du2, V = m.H / 2f - x * dv - y * dv2, Sharp = MathF.Max(1, 2.2f * k) };
        if (s.Bottom > 0 && s.Top < H) _shapes.Add(s);
    }

    private void PicRow(int y, in Shape s)
    {
        var m = s.Pic!; float u = s.U + (y + .5f) * s.Du2 + .5f * s.Du - .5f, v = s.V + (y + .5f) * s.Dv2 + .5f * s.Dv - .5f; var row = Pixels.AsSpan(y * W, W); var a = m.Soft;
        // only the columns whose picture position falls inside the figure's box
        float lo = 0, hi = W; void Clip(float at, float step, float min, float max)
        {
            if (MathF.Abs(step) < 1e-6f) { if (at < min || at > max) hi = -1; return; }
            float p = (min - at) / step, q = (max - at) / step; lo = MathF.Max(lo, MathF.Min(p, q)); hi = MathF.Min(hi, MathF.Max(p, q));
        }
        Clip(u, s.Du, MathF.Max(0, m.X0 - 2), MathF.Min(m.W - 2, m.X1 + 2)); Clip(v, s.Dv, MathF.Max(0, m.Y0 - 2), MathF.Min(m.H - 2, m.Y1 + 2));
        int run = -1, end = (int)hi; uint solid = s.Erase ? 0 : 0xFF000000 | s.Rgb;
        for (int x = Math.Max(0, (int)MathF.Ceiling(lo)); x < end; x++)
        {
            float pu = u + x * s.Du, pv = v + x * s.Dv; int iu = (int)pu, iv = (int)pv; float fu = pu - iu, fv = pv - iv; int o = iv * m.W + iu;
            float c = ((a[o] * (1 - fu) + a[o + 1] * fu) * (1 - fv) + (a[o + m.W] * (1 - fu) + a[o + m.W + 1] * fu) * fv) / 255f;
            c = (c - .5f) * s.Sharp + .5f;
            if (c >= .997f) { if (run < 0) run = x; continue; }
            if (run >= 0) { row[run..x].Fill(solid); run = -1; }
            if (c > .003f) Fill(row.Slice(x, 1), s, c);
        }
        if (run >= 0) row[run..end].Fill(solid);
    }

    private sealed class Scratch
    {
        public readonly float[] Edge, Step; public readonly int[] At = new int[4096]; public int N; public float[] X = new float[256]; public int[] Dir = new int[256];
        public Scratch(int w) { Edge = new float[w + 2]; Step = new float[w + 2]; }
    }

    private void Row(int y, in Shape s, float[] pts, Scratch k)
    {
        if (s.Pic != null) { PicRow(y, s); return; }
        const int Sub = 4; int n = s.Count; k.N = 0;
        if (k.X.Length < n) { k.X = new float[n]; k.Dir = new int[n]; }
        for (int q = 0; q < Sub; q++)
        {
            float sy = y + (q + .5f) / Sub; int m = 0;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                float yi = pts[s.Start + 2 * i + 1], yj = pts[s.Start + 2 * j + 1];
                if (yi <= sy == yj <= sy) continue;
                float xi = pts[s.Start + 2 * i], xj = pts[s.Start + 2 * j];
                k.X[m] = xi + (sy - yi) * (xj - xi) / (yj - yi); k.Dir[m++] = yi <= sy ? 1 : -1;
            }
            if (m > 2) Array.Sort(k.X, k.Dir, 0, m);
            else if (m == 2 && k.X[0] > k.X[1]) { (k.X[0], k.X[1]) = (k.X[1], k.X[0]); (k.Dir[0], k.Dir[1]) = (k.Dir[1], k.Dir[0]); }
            for (int i = 0, wind = 0; i + 1 < m; i++)
            {
                wind += k.Dir[i]; if (wind == 0) continue;
                float a = MathF.Max(0, k.X[i]), b = MathF.Min(W, k.X[i + 1]); if (b <= a) continue;
                int ia = (int)a, ib = (int)b; const float w = 1f / Sub;
                if (k.N > k.At.Length - 8) return;
                if (ia == ib) { k.Edge[ia] += (b - a) * w; k.At[k.N++] = ia; k.At[k.N++] = ia + 1; continue; }
                k.Edge[ia] += (ia + 1 - a) * w; k.Step[ia + 1] += w; k.Step[ib] -= w; k.Edge[ib] += (b - ib) * w;
                k.At[k.N++] = ia; k.At[k.N++] = ia + 1; k.At[k.N++] = ib; k.At[k.N++] = ib + 1;
            }
        }
        if (k.N == 0) return;
        Array.Sort(k.At, 0, k.N);
        float run = 0; var row = Pixels.AsSpan(y * W, W);
        for (int i = 0; i < k.N; i++)
        {
            int x = k.At[i]; if (i > 0 && x == k.At[i - 1]) continue;
            int next = W; for (int j = i + 1; j < k.N; j++) if (k.At[j] != x) { next = k.At[j]; break; }
            run += k.Step[x]; k.Step[x] = 0; float e = k.Edge[x]; k.Edge[x] = 0;
            if (x >= W) continue;
            if (e > 0) { Fill(row.Slice(x, 1), s, run + e); x++; }
            next = Math.Min(next, W);
            if (run > .002f && next > x) Fill(row[x..next], s, run);
        }
    }

    private static void Fill(Span<uint> to, in Shape s, float cover)
    {
        float a = MathF.Min(1, cover) * s.Alpha; if (a < .003f) return;
        if (a > .997f) { to.Fill(s.Erase ? 0 : 0xFF000000 | s.Rgb); return; }
        uint m = (uint)(256 - a * 256), g = (uint)(a * 256);                         // two channels at a time
        uint rb = s.Erase ? 0 : (s.Rgb & 0xFF00FF) * g, ag = s.Erase ? 0 : ((s.Rgb >> 8 & 0xFF) | 0xFF0000) * g;
        for (int i = 0; i < to.Length; i++)
        {
            uint p = to[i];
            to[i] = ((p & 0xFF00FF) * m + rb >> 8 & 0xFF00FF) | ((p >> 8 & 0xFF00FF) * m + ag & 0xFF00FF00);
        }
    }
}
