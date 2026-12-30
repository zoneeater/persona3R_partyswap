namespace p3rpc.partyswap;

/// <summary>Paints the CHANGE row and the Change screen in the manner of the game's own Tactics menu.</summary>
public sealed class Screen
{
    private const uint Blue = 0x1433FF, Deep = 0x07104A, Navy = 0x03072A, White = 0xFFFFFF, Black = 0x000000, Pink = 0xFF66F0, Cyan = 0x4DF5FF, Yellow = 0xFFF04D, Dim = 0x93A6E8, Red = 0xF0102A;
    private readonly Canvas?[] _pages = new Canvas?[3]; private int _page; private long _version;
    private (int, int, int, int) _drawn = (-1, 0, 0, 0); private Layer? _last;

    /// <summary>The picture to lay over the frame, or null for nothing.</summary>
    public Layer? Render(ChangeMenu m, int frameW, int frameH)
    {
        if (frameW < 640 || frameH < 360) return null;
        int kind = m.View != ChangeMenu.Page.Closed ? 2 : m.RowShows ? 1 : 0;
        if (kind == 0) { _drawn = (0, 0, 0, 0); return _last = null; }
        var now = (kind, kind == 1 ? (m.OnRow ? 1 : 0) + m.OwnRow * 2 : m.Changes, frameW, frameH);
        if (now == _drawn) return _last;
        _drawn = now;
        float k = MathF.Min(1, MathF.Min((float)InGameDrawer.TexW / frameW, (float)InGameDrawer.TexH / frameH));
        int w = (int)(frameW * k), h = (int)(frameH * k);
        _page = (_page + 1) % _pages.Length; var c = _pages[_page]; if (c == null || c.W != w || c.H != h) _pages[_page] = c = new Canvas(w, h, true);
        // The game keeps its picture 16:9; ours goes on the same area. Sheet units: 1920 across
        float wide = MathF.Min(1, c.SheetH / 1080f), top = (c.SheetH - 1080 * wide) / 2, left = (1920 - 1920 * wide) / 2;
        if (kind == 1) Row(c, m.OnRow, m.OwnRow, left, top, wide); else Main(c, m, left, top, wide);
        c.Paint();
        return _last = new Layer { Pixels = c.Pixels, W = w, H = h, X = 0, Y = 0, ShowW = frameW, ShowH = frameH, Version = ++_version };
    }

    private static void Say(Canvas c, string s, float x, float y, float h, uint rgb, float deg, float left, float top, float k, float slant = 0)
    { c.Transform(left + x * k, top + y * k, deg, k, slant); c.Write(s, 0, 0, h, rgb, .03f); }

    // The protagonist has ORDER and ESCAPE, so CHANGE is the third row; party members only have ESCAPE, so it is the second
    public static void Row(Canvas c, bool on, int row, float left, float top, float k)
    {
        if (row >= 2)
        {
            if (on) Plain(c, "ESCAPE", 0, 0, left, top, k);         // the game takes our row for ESCAPE and shows that one picked
            c.Transform(left, top, 0, k);
            if (on) { c.Poly(Pink, 1, 352, 686, 690, 517, 836, 560); c.Poly(White, 1, 352, 686, 684, 530, 826, 578); }
            else c.Poly(Blue, 1, 446, 575, 806, 521, 782, 602, 430, 652);
            Say(c, "CHANGE", 466, 591, 50, on ? Black : White, -8.5f, left, top, k, .1f);
        }
        else if (on) { Plain(c, "ESCAPE", -18, -86, left, top, k); Say(c, "CHANGE", 446, 491, 50, Black, -8.5f, left, top, k, .1f); }  // the game puts its own highlight on the second row
        else Plain(c, "CHANGE", 6, 2, left, top, k);
    }
    private static void Plain(Canvas c, string s, float dx, float dy, float left, float top, float k)
    {
        c.Transform(left + dx * k, top + dy * k, 0, k); c.Poly(Blue, 1, 424, 470, 746, 424, 724, 500, 404, 548);
        Say(c, s, 440 + dx, 489 + dy, 50, White, -8.5f, left, top, k, .1f);
    }

    public static void Main(Canvas c, ChangeMenu m, float left, float top, float k)
    {
        float t = 1 - MathF.Pow(1 - Math.Clamp((m.OpenFor + 1) / 10f, 0, 1), 3), slide = (1 - t) * 900; var set = m.View == ChangeMenu.Page.Settings;
        c.Transform(left, top, 0, k);
        c.Poly(Navy, .72f, -400, -400, 2320, -400, 2320, 1500, -400, 1500);
        c.Transform(left + slide * k, top, 0, k);
        c.Poly(Black, 1, 880, -400, 2400, -400, 2400, 1500, 560, 1500); c.Poly(Blue, 1, 905, -400, 2400, -400, 2400, 1500, 585, 1500);
        c.Poly(Deep, 1, 1010, -400, 2400, -400, 2400, 1500, 690, 1500);
        c.Transform(left - slide * k, top, 0, k);
        c.Poly(Black, 1, -400, 330, 1100, -20, 1100, 18, -400, 368);

        Say(c, "CHANGE", 34 - slide, 150, 118, White, -13.1f, left, top, k, .1f);
        string ask = set ? "SETTINGS" : m.View == ChangeMenu.Page.Leaves ? "WHO STEPS OUT?" : m.View == ChangeMenu.Page.Enters ? "WHO STEPS IN?" : "SWITCHING";
        Say(c, ask, 90 - slide, 300, 36, Cyan, -13.1f, left, top, k);

        if (set) { Settings(c, m, left, top, k); }
        else
        {
            var going = m.People.Find(p => p.Id == m.Out);        // blank until someone is chosen
            var coming = m.People.Find(p => p.Id == m.In) ?? (m.View == ChangeMenu.Page.Enters ? Cur(m) : null);
            Card(c, "OUT", going, 70 - slide, 440, Blue, White, left, top, k); Card(c, "IN", coming, 110 - slide, 690, White, Black, left, top, k);
            int n = m.People.Count; float step = MathF.Min(98, 830f / Math.Max(1, n));
            for (int i = 0; i < n; i++) Line(c, m, i, 985 - i * step * .284f + slide, 74 + i * step, step - 10, left, top, k);
        }
        if (m.Message != null) { c.Transform(left + 60 * k, top + 912 * k, -4, k); c.Poly(Red, 1, 0, 0, Letters.Width(m.Message, 28) + 60, 0, Letters.Width(m.Message, 28) + 40, 56, -14, 56); c.Write(m.Message, 22, 14, 28, White); }
        Say(c, set ? "LEFT/RIGHT: BACK" : "LEFT/RIGHT: SETTINGS", 850, 1016, 22, Dim, 0, left, top, k);
    }
    private static Person? Cur(ChangeMenu m) => m.At >= 0 && m.At < m.People.Count ? m.People[m.At] : null;

    private static void Card(Canvas c, string tag, Person? p, float x, float y, uint back, uint ink, float left, float top, float k)
    {
        c.Transform(left + x * k, top + y * k, -5, k);
        c.Poly(Black, 1, -14, -12, 560, -12, 530, 178, -44, 178); c.Poly(back, 1, 0, 0, 545, 0, 519, 166, -26, 166);
        c.Poly(back == White ? Blue : White, 1, -6, -40, 128, -40, 118, 14, -16, 14);
        Say2(c, tag, 14, -32, 36, back == White ? White : Blue, 2f);
        if (p == null) { Say2(c, "- - -", 40, 62, 44, ink, 1.8f); return; }
        Say2(c, p.Name, 34, 32, 52, ink, 2.1f); Say2(c, $"LV {p.Level}", 24, 114, 26, ink, 1); Say2(c, $"HP {p.Hp}", 168, 114, 26, ink, 1); Say2(c, $"SP {p.Sp}", 338, 114, 26, ink, 1);
    }
    private static void Say2(Canvas c, string s, float x, float y, float h, uint rgb, float weight) => c.Write(s, x, y, h, rgb);

    private static void Line(Canvas c, ChangeMenu m, int i, float x, float y, float h, float left, float top, float k)
    {
        var p = m.People[i]; bool on = i == m.At && m.View != ChangeMenu.Page.Working, picked = p.Id == m.Out || p.Id == m.In, turn = m.View == ChangeMenu.Page.Leaves ? p.InParty : !p.InParty;
        if (on) x -= 40; uint back = on ? White : picked ? Blue : turn ? 0x1A2BB8u : 0x0C1552u, ink = on ? Black : turn && p.Blocked == null || picked ? White : Dim; float s = h * .284f, w = on ? 850 : 810;
        c.Transform(left + x * k, top + y * k, 0, k);
        if (on) c.Poly(Pink, 1, 10, -8, w + 12, -8, w + 12 - s, h - 4, 10 - s, h - 4);
        c.Poly(back, 1, 0, 0, w, 0, w - s, h, -s, h);
        float mid = h / 2;
        c.Write(p.Name, 26, mid - 17, 34, ink); c.Write($"{p.Level}", 345, mid - 14, 28, ink);
        c.Write($"{p.Hp}", 440, mid - 21, 26, ink); c.Poly(on ? 0x0AA5B8u : Cyan, p.Hp > 0 ? 1 : .2f, 430, mid + 14, 528, mid + 14, 526, mid + 22, 428, mid + 22);
        c.Write($"{p.Sp}", 564, mid - 21, 26, ink); c.Poly(on ? 0xC9A800u : Yellow, 1, 554, mid + 14, 652, mid + 14, 650, mid + 22, 552, mid + 22);
        string tag = p.Blocked ?? (p.InParty ? "PARTY" : ""); if (tag != "") c.Write(tag, 684, mid - 11, 22, p.Blocked != null ? (on ? Red : 0xFF7A8Cu) : on ? Blue : Cyan);
    }

    private static void Settings(Canvas c, ChangeMenu m, float left, float top, float k)
    {
        for (int i = 0; i < ChangeMenu.Options.Length; i++)
        {
            bool on = i == m.At; float y = 170 + i * 150, x = 955 - i * 150 * .284f - (on ? 40 : 0); uint ink = on ? Black : White;
            c.Transform(left + x * k, top + y * k, 0, k);
            if (on) c.Poly(Pink, 1, 10, -8, 902, -8, 871, 102, -21, 102);
            c.Poly(on ? White : 0x1A2BB8u, 1, 0, 0, 890, 0, 859, 110, -31, 110);
            c.Write(ChangeMenu.Options[i], 26, 42, 28, ink);
            bool v = m.Option(i); c.Poly(v ? Blue : 0x5A6078u, 1, 742, 24, 852, 24, 836, 86, 726, 86); c.Write(v ? "ON" : "OFF", v ? 764 : 755, 41, 30, White);
        }
    }
}
