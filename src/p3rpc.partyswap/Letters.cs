namespace p3rpc.partyswap;

/// <summary>Lettering from Inter Display ExtraBold Italic (SIL Open Font License, see FONT-LICENSE.txt), stored as outlines in letters.txt.</summary>
public static class Letters
{
    private static readonly Dictionary<char, (float Wide, float[] Path)> Glyphs = Read();
    private static Dictionary<char, (float, float[])> Read()
    {
        var all = new Dictionary<char, (float, float[])>(); using var s = new StreamReader(typeof(Letters).Assembly.GetManifestResourceStream("letters.txt")!);
        while (s.ReadLine() is { Length: > 0 } line)
        {
            var part = line.Split(' '); var path = new float[(part.Length - 2) * 2];
            for (int i = 2; i < part.Length; i++) { int c = part[i].IndexOf(','); path[(i - 2) * 2] = int.Parse(part[i].AsSpan(0, c)) / 1000f; path[(i - 2) * 2 + 1] = int.Parse(part[i].AsSpan(c + 1)) / 1000f; }
            all[part[0][0]] = (int.Parse(part[1]) / 1000f, path);
        }
        return all;
    }
    public static float Width(string s, float h, float tight = 0) { float w = 0; foreach (char c in s) w += (Glyphs.TryGetValue(c, out var g) ? g.Wide : .34f) * h - tight * h; return w; }

    /// <summary>(x, y) is the top left of the capitals, h their height.</summary>
    public static float Write(this Canvas c, string s, float x, float y, float h, uint rgb, float tight = 0)
    {
        foreach (char ch in s)
        {
            if (!Glyphs.TryGetValue(ch, out var g)) { x += (.34f - tight) * h; continue; }
            var p = new float[g.Path.Length]; for (int i = 0; i < p.Length; i += 2) { p[i] = x + g.Path[i] * h; p[i + 1] = y + g.Path[i + 1] * h; }
            c.Poly(rgb, 1, p); x += (g.Wide - tight) * h;
        }
        return x;
    }
}
