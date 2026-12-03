namespace OrgPlusChartReader.Rendering;

/// <summary>
/// A TrueType face's glyph outlines (the <c>loca</c> and <c>glyf</c> tables), for drawing text: each glyph's
/// contours as polygons in font units, y up, with the quadratic curves flattened. Hinting isn't applied.
/// </summary>
internal sealed class GlyphOutlines
{
    private const int CurveSteps = 6; // straight pieces per quadratic curve

    private readonly byte[] _data;
    private readonly int _glyf;
    private readonly int _loca;
    private readonly bool _longOffsets;
    private readonly int _glyphCount;
    private readonly int[] _glyphByByte;
    private readonly Dictionary<int, IReadOnlyList<(double X, double Y)[]>> _cache = new();

    public GlyphOutlines(byte[] data, int glyf, int loca, bool longOffsets, int glyphCount, int[] glyphByByte,
        int underlinePosition, int underlineThickness)
    {
        _data = data;
        _glyf = glyf;
        _loca = loca;
        _longOffsets = longOffsets;
        _glyphCount = glyphCount;
        _glyphByByte = glyphByByte;
        UnderlinePosition = underlinePosition;
        UnderlineThickness = underlineThickness;
    }

    /// <summary>The <c>post</c> table's underline position (below the baseline when negative), in font units.</summary>
    public int UnderlinePosition { get; }

    /// <summary>The <c>post</c> table's underline thickness, in font units.</summary>
    public int UnderlineThickness { get; }

    /// <summary>The contours of the glyph a Windows-1252 byte is drawn with; empty for a space or a missing glyph.</summary>
    public IReadOnlyList<(double X, double Y)[]> Outline(byte value)
    {
        int glyph = _glyphByByte[value];
        if (glyph < 0)
        {
            return Array.Empty<(double, double)[]>();
        }

        lock (_cache)
        {
            if (!_cache.TryGetValue(glyph, out var contours))
            {
                var list = new List<(double X, double Y)[]>();
                Read(glyph, 1, 0, 0, 1, 0, 0, list, 0);
                contours = list;
                _cache[glyph] = contours;
            }

            return contours;
        }
    }

    private int GlyphOffset(int glyph, out int length)
    {
        int start, end;
        if (_longOffsets)
        {
            start = (int)U32(_loca + glyph * 4);
            end = (int)U32(_loca + glyph * 4 + 4);
        }
        else
        {
            start = U16(_loca + glyph * 2) * 2;
            end = U16(_loca + glyph * 2 + 2) * 2;
        }

        length = end - start;
        return _glyf + start;
    }

    /// <summary>Adds a glyph's contours, each point mapped by (a b; c d) and moved by (dx, dy).</summary>
    private void Read(int glyph, double a, double b, double c, double d, double dx, double dy,
        List<(double X, double Y)[]> into, int depth)
    {
        if (glyph < 0 || glyph >= _glyphCount || depth > 8)
        {
            return;
        }

        int at = GlyphOffset(glyph, out int length);
        if (length <= 0)
        {
            return; // no outline, as for a space
        }

        int contours = (short)U16(at);
        if (contours >= 0)
        {
            ReadSimple(at, contours, a, b, c, d, dx, dy, into);
            return;
        }

        // A composite glyph: its components, each with its offset and transform.
        int p = at + 10;
        int flags;
        do
        {
            flags = U16(p);
            int component = U16(p + 2);
            p += 4;
            double ox, oy;
            if ((flags & 1) != 0)
            {
                ox = (short)U16(p);
                oy = (short)U16(p + 2);
                p += 4;
            }
            else
            {
                ox = (sbyte)_data[p];
                oy = (sbyte)_data[p + 1];
                p += 2;
            }

            double ca = 1, cb = 0, cc = 0, cd = 1;
            if ((flags & 0x08) != 0)
            {
                ca = cd = F2Dot14(p);
                p += 2;
            }
            else if ((flags & 0x40) != 0)
            {
                ca = F2Dot14(p);
                cd = F2Dot14(p + 2);
                p += 4;
            }
            else if ((flags & 0x80) != 0)
            {
                ca = F2Dot14(p);
                cb = F2Dot14(p + 2);
                cc = F2Dot14(p + 4);
                cd = F2Dot14(p + 6);
                p += 8;
            }

            if ((flags & 2) == 0)
            {
                ox = oy = 0; // matching points rather than offsets: rare in the core fonts, and left in place
            }

            // The component's points go through its own transform, then the parent's.
            Read(component, a * ca + c * cb, b * ca + d * cb, a * cc + c * cd, b * cc + d * cd,
                a * ox + c * oy + dx, b * ox + d * oy + dy, into, depth + 1);
        }
        while ((flags & 0x20) != 0);
    }

    private void ReadSimple(int at, int contours, double a, double b, double c, double d, double dx, double dy,
        List<(double X, double Y)[]> into)
    {
        var ends = new int[contours];
        for (int i = 0; i < contours; i++)
        {
            ends[i] = U16(at + 10 + i * 2);
        }

        int points = contours == 0 ? 0 : ends[contours - 1] + 1;
        int p = at + 10 + contours * 2;
        p += 2 + U16(p); // the instructions

        var flags = new byte[points];
        for (int i = 0; i < points;)
        {
            byte f = _data[p++];
            flags[i++] = f;
            if ((f & 8) != 0)
            {
                int repeat = _data[p++];
                while (repeat-- > 0 && i < points)
                {
                    flags[i++] = f;
                }
            }
        }

        var xs = new int[points];
        var ys = new int[points];
        int value = 0;
        for (int i = 0; i < points; i++)
        {
            byte f = flags[i];
            if ((f & 2) != 0)
            {
                value += (f & 0x10) != 0 ? _data[p] : -_data[p];
                p++;
            }
            else if ((f & 0x10) == 0)
            {
                value += (short)U16(p);
                p += 2;
            }

            xs[i] = value;
        }

        value = 0;
        for (int i = 0; i < points; i++)
        {
            byte f = flags[i];
            if ((f & 4) != 0)
            {
                value += (f & 0x20) != 0 ? _data[p] : -_data[p];
                p++;
            }
            else if ((f & 0x20) == 0)
            {
                value += (short)U16(p);
                p += 2;
            }

            ys[i] = value;
        }

        int start = 0;
        for (int k = 0; k < contours; k++)
        {
            int end = ends[k];
            var polygon = Flatten(xs, ys, flags, start, end);
            for (int i = 0; i < polygon.Count; i++)
            {
                var (x, y) = polygon[i];
                polygon[i] = (a * x + c * y + dx, b * x + d * y + dy);
            }

            if (polygon.Count > 2)
            {
                into.Add(polygon.ToArray());
            }

            start = end + 1;
        }
    }

    /// <summary>One contour as a polygon: on-curve points kept, each quadratic piece split into straight steps.</summary>
    private static List<(double X, double Y)> Flatten(int[] xs, int[] ys, byte[] flags, int start, int end)
    {
        int n = end - start + 1;
        var result = new List<(double, double)>();
        if (n <= 0)
        {
            return result;
        }

        bool On(int i) => (flags[start + (i % n + n) % n] & 1) != 0;
        (double, double) Point(int i)
        {
            int k = start + (i % n + n) % n;
            return (xs[k], ys[k]);
        }

        // Start at an on-curve point, or at the midpoint of two off-curve ones.
        int first = -1;
        for (int i = 0; i < n; i++)
        {
            if (On(i))
            {
                first = i;
                break;
            }
        }

        (double X, double Y) current;
        if (first < 0)
        {
            var (ax, ay) = Point(0);
            var (bx, by) = Point(1);
            current = ((ax + bx) / 2, (ay + by) / 2);
            first = 0;
        }
        else
        {
            current = Point(first);
        }

        result.Add(current);
        (double X, double Y)? control = null;
        for (int step = 1; step <= n; step++)
        {
            int i = first + step;
            var point = Point(i);
            if (On(i))
            {
                if (control is { } q)
                {
                    AddCurve(result, current, q, point);
                }
                else
                {
                    result.Add(point);
                }

                current = point;
                control = null;
            }
            else if (control is { } q)
            {
                var middle = ((q.X + point.Item1) / 2, (q.Y + point.Item2) / 2);
                AddCurve(result, current, q, middle);
                current = middle;
                control = point;
            }
            else
            {
                control = point;
            }
        }

        if (control is { } last)
        {
            AddCurve(result, current, last, result[0]);
        }

        return result;
    }

    private static void AddCurve(List<(double, double)> into, (double X, double Y) from, (double X, double Y) control,
        (double X, double Y) to)
    {
        for (int s = 1; s <= CurveSteps; s++)
        {
            double t = (double)s / CurveSteps, u = 1 - t;
            into.Add((u * u * from.X + 2 * u * t * control.X + t * t * to.X, u * u * from.Y + 2 * u * t * control.Y + t * t * to.Y));
        }
    }

    private double F2Dot14(int offset) => (short)U16(offset) / 16384.0;

    private int U16(int offset) => (_data[offset] << 8) | _data[offset + 1];

    private long U32(int offset) =>
        ((long)_data[offset] << 24) | ((long)_data[offset + 1] << 16) | ((long)_data[offset + 2] << 8) | _data[offset + 3];
}
