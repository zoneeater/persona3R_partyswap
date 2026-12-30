namespace p3rpc.partyswap;

/// <summary>A small software painter: anti-aliased filled polygons and angular cut-out lettering on a BGRA bitmap.</summary>
public sealed partial class Canvas
{
    public readonly int W, H;
    public readonly uint[] Pixels;              // premultiplied BGRA, top-down
    private readonly float[] _cover;
    public Canvas(int w, int h) { W = w; H = h; Pixels = new uint[w * h]; _cover = new float[w + 1]; }
    public void Clear() => Array.Clear(Pixels);

    // Current transform: scale, rotate, then move.
    private float _a = 1, _b, _c, _d = 1, _tx, _ty;
    public void Transform(float x, float y, float degrees = 0, float scale = 1, float slant = 0)
    {
        float r = degrees * MathF.PI / 180, co = MathF.Cos(r) * scale, si = MathF.Sin(r) * scale;
        _a = co; _b = si; _c = -si - slant * co; _d = co - slant * si; _tx = x; _ty = y;
        if (_big) { _a *= _view; _b *= _view; _c *= _view; _d *= _view; _tx = (x + ShakeX) * _view; _ty = (y + ShakeY) * _view; }
    }

    public void Poly(uint rgb, float alpha, params float[] xy)
    {
        int n = xy.Length / 2;
        if (n < 3 || alpha <= 0) return;
        if (_big) { Record(rgb, alpha, xy); return; }
        Span<float> px = stackalloc float[n], py = stackalloc float[n];
        float top = float.MaxValue, bot = float.MinValue;
        for (int i = 0; i < n; i++)
        {
            float x = xy[2 * i], y = xy[2 * i + 1];
            px[i] = x * _a + y * _c + _tx; py[i] = x * _b + y * _d + _ty;
            top = MathF.Min(top, py[i]); bot = MathF.Max(bot, py[i]);
        }
        const int Sub = 4;
        Span<float> xs = stackalloc float[n]; Span<int> dir = stackalloc int[n];
        int y0 = Math.Max(0, (int)MathF.Floor(top)), y1 = Math.Min(H - 1, (int)MathF.Ceiling(bot));
        for (int row = y0; row <= y1; row++)
        {
            int lo = W, hi = -1;
            for (int s = 0; s < Sub; s++)
            {
                float sy = row + (s + 0.5f) / Sub; int k = 0;
                for (int i = 0, j = n - 1; i < n; j = i++)
                    if (py[i] <= sy != py[j] <= sy)
                    {
                        xs[k] = px[i] + (sy - py[i]) * (px[j] - px[i]) / (py[j] - py[i]);
                        dir[k++] = py[i] <= sy ? 1 : -1;
                    }
                xs[..k].Sort(dir[..k]);
                int wind = 0;
                for (int i = 0; i + 1 < k; i++)
                {
                    wind += dir[i];
                    if (wind != 0) AddSpan(MathF.Max(0, xs[i]), MathF.Min(W, xs[i + 1]), 1f / Sub, ref lo, ref hi);
                }
            }
            for (int x = lo; x <= hi && x < W; x++)
            {
                float a = MathF.Min(1, _cover[x]) * alpha; _cover[x] = 0;
                if (a > 0.003f) Blend(row * W + x, rgb, a);
            }
            _cover[W] = 0;
        }
    }

    private void AddSpan(float a, float b, float w, ref int lo, ref int hi)
    {
        if (b <= a) return;
        int ia = (int)a, ib = Math.Min((int)b, W);
        lo = Math.Min(lo, ia); hi = Math.Max(hi, ib);
        if (ia == ib) { _cover[ia] += (b - a) * w; return; }
        _cover[ia] += (ia + 1 - a) * w;
        for (int x = ia + 1; x < ib; x++) _cover[x] += w;
        _cover[ib] += (b - ib) * w;
    }

    private void Blend(int i, uint rgb, float a)
    {
        uint d = Pixels[i]; float k = 1 - a;
        uint B = (uint)((rgb & 255) * a + (d & 255) * k + .5f), G = (uint)((rgb >> 8 & 255) * a + (d >> 8 & 255) * k + .5f),
             R = (uint)((rgb >> 16 & 255) * a + (d >> 16 & 255) * k + .5f), A = (uint)(255 * a + (d >> 24) * k + .5f);
        Pixels[i] = Math.Min(255, A) << 24 | Math.Min(255, R) << 16 | Math.Min(255, G) << 8 | Math.Min(255, B);
    }

    public void Fade(float k)
    {
        if (k >= 1) return;
        uint m = (uint)(Math.Max(0, k) * 256);
        for (int i = 0; i < Pixels.Length; i++)
        {
            uint p = Pixels[i]; if (p == 0) continue;
            Pixels[i] = ((p >> 8 & 0xFF00FF) * m & 0xFF00FF00) | ((p & 0xFF00FF) * m >> 8 & 0xFF00FF);
        }
    }

    // ---- lettering: each glyph is strokes on a 4 x 6 grid ("x,y x,y;..." as digit pairs) ----
    private static readonly Dictionary<char, string> Glyphs = new()
    {
        ['A'] = "06 20 46;1434", ['B'] = "00 06 36 45 44 33 03;33 42 41 30 00", ['C'] = "41 30 10 01 05 16 36 45", ['D'] = "00 06 26 44 42 20 00",
        ['E'] = "40 00 06 46;0333", ['F'] = "40 00 06;0333", ['G'] = "41 30 10 01 05 16 36 45 43 23", ['H'] = "0006;4046;0343", ['I'] = "2026",
        ['J'] = "40 45 36 16 05", ['K'] = "0006;40 03 46", ['L'] = "00 06 46", ['M'] = "06 00 23 40 46", ['N'] = "06 00 46 40",
        ['O'] = "10 01 05 16 36 45 41 30 10", ['P'] = "06 00 30 41 42 33 03", ['Q'] = "10 01 05 16 36 45 41 30 10;2446", ['R'] = "06 00 30 41 42 33 03;2346",
        ['S'] = "41 30 10 01 02 13 33 44 45 36 16 05", ['T'] = "0040;2026", ['U'] = "00 05 16 36 45 40", ['V'] = "00 26 40", ['W'] = "00 16 23 36 40",
        ['X'] = "0046;4006", ['Y'] = "00 23 40;2326", ['Z'] = "00 40 06 46",
        ['0'] = "10 01 05 16 36 45 41 30 10", ['1'] = "11 20 26", ['2'] = "01 10 30 41 42 06 46", ['3'] = "00 40 23 33 44 45 36 16 05",
        ['4'] = "36 30 04 44", ['5'] = "40 00 03 33 44 45 36 06", ['6'] = "30 10 01 05 16 36 45 44 33 03", ['7'] = "00 40 16",
        ['8'] = "10 01 02 13 33 44 45 36 16 05 04 13;33 42 41 30 10", ['9'] = "43 13 02 01 10 30 41 45 36 16",
        ['+'] = "2125;0343", ['-'] = "0343", ['!'] = "2024;2627", ['.'] = "1626", [':'] = "2122;2526", ['<'] = "41 03 45", ['>'] = "01 43 05", ['/'] = "4006",
        ['$'] = "00 23 40;2326;0343;0444",      // drawn as a yen sign
    };

    /// <summary>Width of a line of text at this letter height.</summary>
    public static float Measure(string s, float h) { float w = 0; foreach (char c in s) w += Advance(c) * h / 6; return w; }
    private static float Advance(char c) => c is 'I' or '!' or '.' or ':' ? 3.2f : c == ' ' ? 3f : c is 'M' or 'W' ? 6.1f : 5.7f;

    /// <summary>Text in the current transform; (x, y) is the top left of the letters, h their height.</summary>
    public float Text(string s, float x, float y, float h, uint rgb, float weight = 1.15f, float alpha = 1)
    {
        float u = h / 6;
        foreach (char ch in s)
        {
            char c = char.ToUpperInvariant(ch);
            float off = c is 'I' or '!' or '.' or ':' ? -1.2f * u : 0;
            if (c is 'M' or 'W') Glyph(c, x + .1f * u, y, u, u * 1.1f, rgb, weight, alpha); else Glyph(c, x + off, y, u, u, rgb, weight, alpha);
            x += Advance(c) * u;
        }
        return x;
    }

    // corners too sharp for one ribbon are built from separate strokes
    private static readonly Dictionary<char, string> HeavyGlyphs = new() { ['N'] = "0006;4046;0046", ['M'] = "0006;4046;00 23 40", ['Z'] = "0040;0646;4006", ['7'] = "0040;4016", ['2'] = "01 10 30 41 42 06;0646" };

    /// <summary>Heavy display lettering: each stroke is one outline with true sharp corners.</summary>
    public float Heavy(string s, float x, float y, float h, uint rgb, float weight = 1.9f, float alpha = 1)
    {
        float u = h / 6;
        foreach (char ch in s)
        {
            char c = char.ToUpperInvariant(ch); float off = c is 'I' or '!' or '.' or ':' ? -1.2f * u : 0;
            if (HeavyGlyphs.TryGetValue(c, out var def) || Glyphs.TryGetValue(c, out def)) foreach (var stroke in def.Split(';')) Ribbon(stroke.Replace(" ", ""), x + off, y, u, weight * u / 2, rgb, alpha);
            x += (Advance(c) + (weight - 1.4f) * 1.25f) * u;
        }
        return x;
    }
    public static float HeavyWidth(string s, float h, float weight = 1.9f) { float w = 0; foreach (char c in s) w += (Advance(char.ToUpperInvariant(c)) + (weight - 1.4f) * 1.25f) * h / 6; return w; }

    private void Ribbon(string pts, float x, float y, float u, float t, uint rgb, float alpha)
    {
        int n = pts.Length / 2; if (n < 2) return;
        var p = new (float X, float Y)[n]; for (int i = 0; i < n; i++) p[i] = (x + (pts[2 * i] - '0') * u, y + (pts[2 * i + 1] - '0') * u);
        float cap = n == 2 && pts[0] != pts[2] && pts[1] != pts[3] ? 0 : t;                 // a lone diagonal ends flush
        bool loop = n > 3 && p[0] == p[n - 1]; int m = loop ? n - 1 : n;
        (float X, float Y) Dir(int i, int j) { float dx = p[j].X - p[i].X, dy = p[j].Y - p[i].Y, l = MathF.Max(.001f, MathF.Sqrt(dx * dx + dy * dy)); return (dx / l, dy / l); }
        var left = new List<float>(); var right = new List<(float, float)>();
        for (int i = 0; i < m; i++)
        {
            bool first = !loop && i == 0, last = !loop && i == m - 1;
            var a = first ? Dir(0, 1) : Dir((i + m - 1) % m, i); var b = last ? a : Dir(i, (i + 1) % m); if (first) a = b;
            float nx = -a.Y - b.Y, ny = a.X + b.X, d = 1 + a.X * b.X + a.Y * b.Y; d = MathF.Max(d, .45f); nx *= t / d; ny *= t / d;     // mitre, held back on tight corners
            float ex = first ? -b.X * cap : last ? a.X * cap : 0, ey = first ? -b.Y * cap : last ? a.Y * cap : 0;                                // square ends
            left.Add(p[i].X + nx + ex); left.Add(p[i].Y + ny + ey); right.Add((p[i].X - nx + ex, p[i].Y - ny + ey));
        }
        if (loop) { left.Add(left[0]); left.Add(left[1]); right.Add(right[0]); }
        for (int i = right.Count - 1; i >= 0; i--) { left.Add(right[i].Item1); left.Add(right[i].Item2); }
        Poly(rgb, alpha, left.ToArray());
    }

    private void Glyph(char c, float x, float y, float u, float ux, uint rgb, float weight, float alpha)
    {
        if (!Glyphs.TryGetValue(c, out var def)) return;
        float t = weight * u / 2;
        foreach (var stroke in def.Split(';'))
        {
            var pts = stroke.Replace(" ", "");
            for (int i = 0; i + 3 < pts.Length; i += 2)
            {
                float x0 = x + (pts[i] - '0') * ux, y0 = y + (pts[i + 1] - '0') * u, x1 = x + (pts[i + 2] - '0') * ux, y1 = y + (pts[i + 3] - '0') * u;
                float dx = x1 - x0, dy = y1 - y0, len = MathF.Max(.001f, MathF.Sqrt(dx * dx + dy * dy));
                dx *= t / len; dy *= t / len;
                // Square line ends; an eight-sided patch on each inner corner joins the strokes.
                bool first = i == 0, last = i + 5 >= pts.Length;
                float ex = first ? dx : 0, ey = first ? dy : 0, fx = last ? dx : 0, fy = last ? dy : 0;
                if (!first)
                {
                    float k = t * .414f;
                    Poly(rgb, alpha, x0 - t, y0 - k, x0 - k, y0 - t, x0 + k, y0 - t, x0 + t, y0 - k, x0 + t, y0 + k, x0 + k, y0 + t, x0 - k, y0 + t, x0 - t, y0 + k);
                }
                Poly(rgb, alpha, x0 - ex - dy, y0 - ey + dx, x1 + fx - dy, y1 + fy + dx, x1 + fx + dy, y1 + fy - dx, x0 - ex + dy, y0 - ey - dx);
            }
        }
    }
}
