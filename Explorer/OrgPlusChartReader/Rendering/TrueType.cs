namespace OrgPlusChartReader.Rendering;

/// <summary>
/// Reads the few TrueType tables text measurement needs: head, hhea, hmtx, OS/2 and the character map; and, for
/// drawing text, loca, glyf, maxp and post.
/// </summary>
internal static class TrueType
{
    public static FontFace Read(byte[] data, string family, bool fixedPitch, bool symbol)
    {
        int tableCount = U16(data, 4);
        int head = -1, hhea = -1, hmtx = -1, os2 = -1, cmap = -1, loca = -1, glyf = -1, maxp = -1, post = -1;
        for (int i = 0; i < tableCount; i++)
        {
            int entry = 12 + i * 16;
            string tag = System.Text.Encoding.ASCII.GetString(data, entry, 4);
            int offset = (int)U32(data, entry + 8);
            switch (tag)
            {
                case "head": head = offset; break;
                case "hhea": hhea = offset; break;
                case "hmtx": hmtx = offset; break;
                case "OS/2": os2 = offset; break;
                case "cmap": cmap = offset; break;
                case "loca": loca = offset; break;
                case "glyf": glyf = offset; break;
                case "maxp": maxp = offset; break;
                case "post": post = offset; break;
            }
        }

        if (head < 0 || hhea < 0 || hmtx < 0 || os2 < 0 || cmap < 0)
        {
            throw new InvalidDataException($"The {family} font file is missing a table text measurement needs.");
        }

        int unitsPerEm = U16(data, head + 18);
        int maxWidth = U16(data, hhea + 10);
        int metricsCount = U16(data, hhea + 34);
        int averageWidth = (short)U16(data, os2 + 2);
        int winAscent = U16(data, os2 + 74);
        int winDescent = U16(data, os2 + 76);

        var characterMap = ReadCharacterMap(data, cmap);
        var cp1252 = FontCatalog.Encoding;
        var widths = new int[256];
        var glyphs = new int[256];
        for (int b = 0; b < 256; b++)
        {
            widths[b] = -1;
            glyphs[b] = -1;
            if (b < 32)
            {
                continue;
            }

            char c = cp1252.GetChars(new[] { (byte)b })[0];
            if (b >= 0x80 && c < 0x100 && c == b && b < 0xA0)
            {
                continue; // a byte Windows-1252 leaves undefined (0x81, 0x8D, 0x8F, 0x90, 0x9D)
            }

            int glyph = -1;
            if (symbol && characterMap.TryGetValue(0xF000 + b, out int g))
            {
                glyph = g;
            }
            else if (characterMap.TryGetValue(c, out g))
            {
                glyph = g;
            }

            if (glyph >= 0)
            {
                int index = Math.Min(glyph, metricsCount - 1);
                widths[b] = U16(data, hmtx + index * 4);
                glyphs[b] = glyph;
            }
        }

        GlyphOutlines? outlines = null;
        if (loca >= 0 && glyf >= 0 && maxp >= 0)
        {
            int underlinePosition = post >= 0 ? (short)U16(data, post + 8) : -unitsPerEm / 10;
            int underlineThickness = post >= 0 ? (short)U16(data, post + 10) : unitsPerEm / 20;
            outlines = new GlyphOutlines(data, glyf, loca, U16(data, head + 50) != 0, U16(data, maxp + 4), glyphs,
                underlinePosition, underlineThickness);
        }

        return new FontFace(family, fixedPitch, unitsPerEm, winAscent, winDescent, averageWidth, maxWidth, widths, outlines);
    }

    /// <summary>
    /// The best Unicode character map, chosen in the order fontTools' getBestCmap uses, as the harness does:
    /// (3, 10), (0, 6), (0, 4), (3, 1), (0, 3), (0, 2), (0, 1), (0, 0). A symbol font with only a (3, 0) map gets none.
    /// </summary>
    private static Dictionary<int, int> ReadCharacterMap(byte[] data, int cmap)
    {
        var preferences = new[] { (3, 10), (0, 6), (0, 4), (3, 1), (0, 3), (0, 2), (0, 1), (0, 0) };
        int count = U16(data, cmap + 2);
        foreach (var (platform, encoding) in preferences)
        {
            for (int i = 0; i < count; i++)
            {
                int record = cmap + 4 + i * 8;
                if (U16(data, record) == platform && U16(data, record + 2) == encoding)
                {
                    var map = ReadSubtable(data, cmap + (int)U32(data, record + 4));
                    if (map != null)
                    {
                        return map;
                    }
                }
            }
        }

        return new Dictionary<int, int>();
    }

    private static Dictionary<int, int>? ReadSubtable(byte[] data, int offset)
    {
        var map = new Dictionary<int, int>();
        switch (U16(data, offset))
        {
            case 4:
            {
                int segments = U16(data, offset + 6) / 2;
                int ends = offset + 14, starts = ends + segments * 2 + 2, deltas = starts + segments * 2, ranges = deltas + segments * 2;
                for (int s = 0; s < segments; s++)
                {
                    int end = U16(data, ends + s * 2), start = U16(data, starts + s * 2);
                    int delta = (short)U16(data, deltas + s * 2), range = U16(data, ranges + s * 2);
                    for (int c = start; c <= end && c != 0xFFFF; c++)
                    {
                        int glyph;
                        if (range == 0)
                        {
                            glyph = (c + delta) & 0xFFFF;
                        }
                        else
                        {
                            int at = ranges + s * 2 + range + (c - start) * 2;
                            glyph = U16(data, at);
                            if (glyph != 0)
                            {
                                glyph = (glyph + delta) & 0xFFFF;
                            }
                        }

                        if (glyph != 0)
                        {
                            map[c] = glyph;
                        }
                    }
                }

                return map;
            }
            case 12:
            {
                long groups = U32(data, offset + 12);
                for (long g = 0; g < groups; g++)
                {
                    int at = offset + 16 + (int)g * 12;
                    long start = U32(data, at), end = U32(data, at + 4), glyph = U32(data, at + 8);
                    for (long c = start; c <= end && c <= 0xFFFF; c++)
                    {
                        map[(int)c] = (int)(glyph + c - start);
                    }
                }

                return map;
            }
            default:
                return null;
        }
    }

    private static int U16(byte[] data, int offset) => (data[offset] << 8) | data[offset + 1];

    private static long U32(byte[] data, int offset) =>
        ((long)data[offset] << 24) | ((long)data[offset + 1] << 16) | ((long)data[offset + 2] << 8) | data[offset + 3];
}
