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
