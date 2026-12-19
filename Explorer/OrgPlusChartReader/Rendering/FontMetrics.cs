using System.Text;

namespace OrgPlusChartReader.Rendering;

/// <summary>
/// A TrueType face's metrics, read once from the font file: what Windows GDI uses to measure text.
/// Widths are kept per Windows-1252 byte, so measuring a string is a table lookup per character.
/// </summary>
public sealed class FontFace
{
    private readonly int[] _widths; // advance width in font units for each byte, or -1
    private readonly Dictionary<int, FontSize> _sizes = new();

    public string Family { get; }

    public bool IsFixedPitch { get; }

    public int UnitsPerEm { get; }

    /// <summary><c>usWinAscent</c>, in font units.</summary>
    public int WinAscent { get; }

    /// <summary><c>usWinDescent</c>, in font units.</summary>
    public int WinDescent { get; }

    /// <summary><c>xAvgCharWidth</c>, in font units.</summary>
    public int AverageWidth { get; }

    /// <summary><c>advanceWidthMax</c>, in font units.</summary>
    public int MaxWidth { get; }

    /// <summary>The width used for a byte the font has no glyph for: the space's, or the average width.</summary>
    public int DefaultWidth { get; }

    internal FontFace(string family, bool fixedPitch, int unitsPerEm, int winAscent, int winDescent, int averageWidth,
        int maxWidth, int[] widths, GlyphOutlines? outlines = null)
    {
        Outlines = outlines;
        Family = family;
        IsFixedPitch = fixedPitch;
        UnitsPerEm = unitsPerEm;
        WinAscent = winAscent;
        WinDescent = winDescent;
        AverageWidth = averageWidth;
        MaxWidth = maxWidth;
        _widths = widths;
        DefaultWidth = widths[' '] >= 0 ? widths[' '] : averageWidth;
    }

    /// <summary>The glyph outlines, for drawing text, or null when the font file has none.</summary>
    internal GlyphOutlines? Outlines { get; }

    /// <summary>The advance width of a Windows-1252 byte, in font units.</summary>
    public int AdvanceWidth(byte value) => _widths[value] >= 0 ? _widths[value] : DefaultWidth;

    /// <summary>
    /// The metrics GDI reports for this face at a <c>LOGFONT</c> height: negative for the em size,
    /// positive for the cell height, 0 for the default (16). Sizes are made once and cached.
    /// </summary>
    public FontSize AtHeight(int logFontHeight)
    {
        lock (_sizes)
        {
            if (!_sizes.TryGetValue(logFontHeight, out var size))
            {
                size = new FontSize(this, logFontHeight);
                _sizes[logFontHeight] = size;
            }

            return size;
        }
    }
}

/// <summary>
/// A face at one size, with GDI's rounding: ascent and descent are each rounded, and each character's
/// width is its advance scaled to the em size and rounded (to even, as the program's GDI does). The widths are
/// scaled once, so measuring a string is a table lookup and an add per character.
/// </summary>
public sealed class FontSize
{
    private const int MaxHeight = 16384; // GDI's largest font height

    private readonly int[] _widths = new int[256];

    public FontFace Face { get; }

    /// <summary>The em size in logical units.</summary>
    public double Em { get; }

    public int Ascent { get; }

    public int Descent { get; }

    /// <summary>The cell height (<c>tmHeight</c>): ascent plus descent.</summary>
    public int Height => Ascent + Descent;

    /// <summary><c>tmAveCharWidth</c>: the face's average width scaled to the em size and rounded, at least 1.</summary>
    public int AverageWidth { get; }

    internal FontSize(FontFace face, int logFontHeight)
    {
        Face = face ?? throw new ArgumentNullException(nameof(face));
        int cell = face.WinAscent + face.WinDescent;
        logFontHeight = Math.Max(-MaxHeight, Math.Min(MaxHeight, logFontHeight));
        Em = logFontHeight < 0 ? -logFontHeight
            : logFontHeight > 0 ? (double)logFontHeight * face.UnitsPerEm / cell
            : 12 * 96 / 72.0;
        double scale = Em / face.UnitsPerEm;
        Ascent = (int)Math.Round(face.WinAscent * scale);
        Descent = (int)Math.Round(face.WinDescent * scale);
        AverageWidth = Math.Max(1, (int)Math.Round(face.AverageWidth * scale));
        for (int b = 0; b < 256; b++)
        {
            _widths[b] = (int)Math.Round(face.AdvanceWidth((byte)b) * Em / face.UnitsPerEm);
        }
    }

    /// <summary>The width of one Windows-1252 byte, in logical units.</summary>
    public int CharWidth(byte value) => _widths[value];

    /// <summary>The width of one character, drawn as its Windows-1252 byte.</summary>
    internal int CharWidth(char c) => _widths[FontCatalog.ToWindows1252(c)];

    /// <summary>The width of Windows-1252 bytes, as <c>GetTextExtentPoint</c> measures them.</summary>
    public int TextWidth(ReadOnlySpan<byte> text)
    {
        int width = 0;
        foreach (byte b in text)
        {
            width += _widths[b];
        }

        return width;
    }

    /// <summary>The width of a string, as <c>GetTextExtentPoint</c> measures it: the sum of its characters' widths.</summary>
    public int TextWidth(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        int width = 0;
        foreach (char c in text)
        {
            width += _widths[FontCatalog.ToWindows1252(c)];
        }

        return width;
    }
}

/// <summary>
/// Finds the TrueType face Windows would use for a face name, bold and italic, from font files on disk,
/// as Windows 95 with the core fonts would: proportional faces it doesn't have become Arial, fixed-pitch ones
/// (Courier, Fixedsys, Terminal) Courier New. Faces are read once and cached.
/// </summary>
public sealed class FontCatalog
{
    internal static readonly Encoding Encoding = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    // Windows-1252 byte for each character up to U+2122 (the highest it encodes).
    private static readonly byte[] s_toWindows1252 = BuildWindows1252Table();

    /// <summary>Where macOS keeps the Microsoft core fonts, in search order.</summary>
    public static readonly IReadOnlyList<string> MacFontDirectories =
        new[] { "/System/Library/Fonts/Supplemental", "/Library/Fonts", "/System/Library/Fonts" };

    private static readonly (string Name, bool Fixed)[] s_families =
    {
        ("Arial", false), ("Arial Black", false), ("Arial Narrow", false), ("Comic Sans MS", false),
        ("Courier New", true), ("Georgia", false), ("Impact", false), ("Tahoma", false), ("Times New Roman", false),
        ("Trebuchet MS", false), ("Verdana", false), ("Wingdings", false),
    };

    private static readonly HashSet<string> s_fixed =
        new(StringComparer.OrdinalIgnoreCase) { "COURIER", "COURIER NEW", "FIXEDSYS", "TERMINAL", "LUCIDA CONSOLE" };

    private readonly IReadOnlyList<string> _directories;
    private readonly Dictionary<(string, bool, bool), FontFace> _cache = new();
    private readonly Dictionary<(string, bool, bool), FontFace> _byRequest = new();

    public FontCatalog(IReadOnlyList<string> directories)
    {
        _directories = directories ?? throw new ArgumentNullException(nameof(directories));
    }

    /// <summary>A catalog of the fonts installed on macOS.</summary>
    public static FontCatalog Mac() => new(MacFontDirectories);

    /// <summary>The font families offered to the program, in the order GDI lists them (as the harness offers them).</summary>
    public IReadOnlyList<string> Families => InstalledFamilies;

    /// <summary>The font families offered to the program, in the order GDI lists them: the program's list of fonts.</summary>
    public static IReadOnlyList<string> InstalledFamilies { get; } = Array.ConvertAll(s_families, f => f.Name);

    /// <summary>The font families offered to the program, as Windows-1252 bytes.</summary>
    internal static byte[][] InstalledFamilyNames { get; } = Array.ConvertAll(s_families, f => Encoding.GetBytes(f.Name));

    /// <summary>The character set of an installed family (<c>LOGFONT.lfCharSet</c>): 2 for the symbol font, else 0.</summary>
    internal static int CharacterSet(int family) => s_families[family].Name == "Wingdings" ? 2 : 0;


    /// <summary>Whether a family is offered.</summary>
    public bool HasFamily(string name)
    {
        foreach (var (family, _) in s_families)
        {
            if (string.Equals(family, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The face the program puts in place of one that isn't installed: the last family listed that isn't a symbol
    /// font (docs/rendering/text.md).
    /// </summary>
    public string Substitute => Array.FindLast(s_families, f => f.Name != "Wingdings").Name;

    public FontFace GetFace(string name, bool bold, bool italic)
    {
        name ??= "";
        lock (_byRequest)
        {
            if (_byRequest.TryGetValue((name, bold, italic), out var known))
            {
                return known;
            }
        }

        var face = ResolveFace(name, bold, italic);
        lock (_byRequest)
        {
            _byRequest[(name, bold, italic)] = face;
        }

        return face;
    }

    /// <summary>The Windows-1252 byte GDI would draw a character as.</summary>
    internal static byte ToWindows1252(char c)
    {
        if (c < s_toWindows1252.Length)
        {
            byte b = s_toWindows1252[c];
            if (b != 0 || c == 0)
            {
                return b;
            }
        }

        return Encoding.GetBytes(new[] { c })[0];
    }

    private static byte[] BuildWindows1252Table()
    {
        var table = new byte[0x2123];
        var bytes = new byte[1];
        for (int b = 1; b < 256; b++)
        {
            bytes[0] = (byte)b;
            char c = Encoding.GetChars(bytes)[0];
            if (c < table.Length && table[c] == 0)
            {
                table[c] = (byte)b;
            }
        }

        return table;
    }

    private FontFace ResolveFace(string name, bool bold, bool italic)
    {
        string key = name.Trim();
        string family = "Arial";
        bool found = false;
        foreach (var (familyName, _) in s_families)
        {
            if (string.Equals(familyName, key, StringComparison.OrdinalIgnoreCase))
            {
                family = familyName;
                found = true;
                break;
            }
        }

        if (!found && s_fixed.Contains(key))
        {
            family = "Courier New";
        }

        lock (_cache)
        {
            if (_cache.TryGetValue((family, bold, italic), out var face))
            {
                return face;
            }

            string path = FindFile(family, bold, italic) ?? FindFile("Arial", bold, italic)
                ?? throw new FileNotFoundException($"No font file for {family} or Arial in {string.Join(", ", _directories)}.");
            bool fixedPitch = Array.Find(s_families, f => f.Name == family).Fixed;
            face = TrueType.Read(File.ReadAllBytes(path), family, fixedPitch, family == "Wingdings");
            _cache[(family, bold, italic)] = face;
            return face;
        }
    }

    private string? FindFile(string family, bool bold, bool italic)
    {
        foreach (string suffix in new[] { Suffix(bold, italic), Suffix(bold, false), "" })
        {
            foreach (string directory in _directories)
            {
                string path = Path.Combine(directory, family + suffix + ".ttf");
                if (File.Exists(path))
                {
                    return path;
                }
            }
        }

        return null;
    }

    private static string Suffix(bool bold, bool italic) =>
        bold && italic ? " Bold Italic" : bold ? " Bold" : italic ? " Italic" : "";
}
