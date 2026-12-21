using System.Buffers.Binary;
using System.Text;

namespace OrgPlusChartReader.Rendering;

/// <summary>
/// A metafile picture as the program shows it on screen (docs/rendering/shapes.md#pictures): played over the
/// primitive's rectangle with the window origin at 0, 0 and the window extent <see cref="Width"/> by
/// <see cref="Height"/>, until the metafile sets its own.
/// </summary>
/// <param name="Data">The metafile: its <c>METAHEADER</c>, then its records.</param>
/// <param name="Width">The window extent's width: the width of the picture's <c>0x0085</c> rectangle.</param>
/// <param name="Height">The window extent's height.</param>
public readonly record struct DrawnMetafile(ReadOnlyMemory<byte> Data, int Width, int Height);

/// <summary>A clip rectangle in page view units, its right and bottom edges left out.</summary>
internal readonly record struct MetafileClip(double Left, double Top, double Right, double Bottom)
{
    public MetafileClip Intersect(double left, double top, double right, double bottom) => new(
        Math.Max(Left, Math.Min(left, right)), Math.Max(Top, Math.Min(top, bottom)),
        Math.Min(Right, Math.Max(left, right)), Math.Min(Bottom, Math.Max(top, bottom)));
}

/// <summary>The font of a metafile's string: the family it asks for, and the face and size it is drawn with.</summary>
internal readonly record struct MetafileFont(string Family, bool Bold, bool Italic, bool Underline, FontFace Face, FontSize Size);

/// <summary>What a metafile draws, in page view units, for a writer to paint.</summary>
internal interface IMetafileCanvas
{
    /// <summary>Fills the contours with a <c>COLORREF</c>, by the winding rule or else alternately.</summary>
    void Fill(List<(double X, double Y)[]> contours, int colour, bool winding, in MetafileClip clip);

    /// <summary>A pen along the points; a width of 0 is a cosmetic pen, one device pixel wide.</summary>
    void Stroke((double X, double Y)[] points, bool closed, double width, int colour, in MetafileClip clip);

    /// <summary>A string on its baseline, each character at its x, the last ending at <paramref name="end"/>.</summary>
    void Text(string text, double[] x, double end, double y, in MetafileFont font, int colour, in MetafileClip clip);

    /// <summary>A bitmap stretched over the rectangle, mirrored when its right is left of its left or its bottom above
    /// its top.</summary>
    void Image(in DrawnImage image, double left, double top, double right, double bottom, in MetafileClip clip);
}

/// <summary>
/// Plays a Windows metafile as <c>PlayMetaFile</c> does into a device context whose window maps the picture onto
/// its rectangle: the drawing records of the Windows 3.x metafile format, its objects, and the device context's state
/// that they use. Pens are drawn solid whatever their style, hatched brushes solid, pattern brushes grey, and rotated
/// text level. Passed over are the mapping mode and the viewport, whose units are the screen's pixels, and what needs
/// a device: raster operations other than copying, palettes, regions, flood fills and escapes.
/// </summary>
internal sealed class MetafilePlayer
{
    private static readonly Encoding s_ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    private abstract record GdiObject;
    private sealed record Pen(int Style, int Width, int Colour) : GdiObject;
    private sealed record Brush(int Style, int Colour) : GdiObject;
    private sealed record Font(int Height, int Weight, bool Italic, bool Underline, string Face) : GdiObject;
    private sealed record Other : GdiObject;

    private struct State
    {
        public double WindowX, WindowY, WindowWidth, WindowHeight;
        public Pen Pen;
        public Brush Brush;
        public Font Font;
        public int TextColour, BackColour, BackMode, TextAlign, FillMode;
        public double X, Y;
        public MetafileClip Clip;
    }

    private const int NullPen = 5, NullBrush = 1;
    private const int SourceCopy = 0x00CC0020;
    private const int MostPixels = 1 << 26; // a bitmap that claims more isn't drawn

    private readonly IMetafileCanvas _canvas;
    private readonly FontCatalog _fonts;
    private readonly double _left, _top, _width, _height;
    private GdiObject?[] _objects = [];
    private readonly Stack<State> _saved = new();
    private State _s;

    private MetafilePlayer(IMetafileCanvas canvas, FontCatalog fonts, double left, double top, double right, double bottom,
        in DrawnMetafile metafile, MetafileClip clip)
    {
        _canvas = canvas;
        _fonts = fonts;
        (_left, _top, _width, _height) = (left, top, right - left, bottom - top);
        _s = new State
        {
            WindowWidth = metafile.Width,
            WindowHeight = metafile.Height,
            Pen = new Pen(0, 0, 0),
            Brush = new Brush(0, 0xFFFFFF),
            Font = new Font(0, 400, false, false, "System"),
            BackColour = 0xFFFFFF,
            BackMode = 2, // OPAQUE
            FillMode = 1, // ALTERNATE
            Clip = clip.Intersect(left, top, right, bottom),
        };
    }

    /// <summary>Plays <paramref name="metafile"/> over (left, top) to (right, bottom), clipped to that and to
    /// <paramref name="clip"/>.</summary>
    public static void Play(in DrawnMetafile metafile, double left, double top, double right, double bottom,
        MetafileClip clip, FontCatalog fonts, IMetafileCanvas canvas)
    {
        if (metafile.Width == 0 || metafile.Height == 0 || right == left || bottom == top)
            return;
        new MetafilePlayer(canvas, fonts, left, top, right, bottom, metafile, clip).Play(metafile.Data.Span);
    }

    private void Play(ReadOnlySpan<byte> data)
    {
        // A placeable metafile's own header comes first in a .WMF file, though not in what GetMetaFileBitsEx gives.
        if (data.Length >= 22 && BinaryPrimitives.ReadUInt32LittleEndian(data) == 0x9AC6CDD7)
            data = data[22..];
        if (data.Length < 18)
            return;
        int headerWords = BinaryPrimitives.ReadUInt16LittleEndian(data[2..]);
        _objects = new GdiObject?[BinaryPrimitives.ReadUInt16LittleEndian(data[10..])];
        int at = headerWords * 2;
        while (at + 6 <= data.Length)
        {
            long words = BinaryPrimitives.ReadUInt32LittleEndian(data[at..]);
            int function = BinaryPrimitives.ReadUInt16LittleEndian(data[(at + 4)..]);
            if (function == 0 || words < 3 || at + words * 2 > data.Length)
                break;
            Record(function, data.Slice(at + 6, (int)words * 2 - 6));
            at += (int)words * 2;
        }
    }

    private static short W(ReadOnlySpan<byte> p, int word) => 2 * word + 2 <= p.Length ? BinaryPrimitives.ReadInt16LittleEndian(p[(2 * word)..]) : (short)0;

    private static int Colour(ReadOnlySpan<byte> p, int word) => 2 * word + 4 <= p.Length ? BinaryPrimitives.ReadInt32LittleEndian(p[(2 * word)..]) & 0xFFFFFF : 0;

    private static int Long(ReadOnlySpan<byte> p, int word) => 2 * word + 4 <= p.Length ? BinaryPrimitives.ReadInt32LittleEndian(p[(2 * word)..]) : 0;

    private double X(double x) => _left + (x - _s.WindowX) * _width / _s.WindowWidth;

    private double Y(double y) => _top + (y - _s.WindowY) * _height / _s.WindowHeight;

    private (double X, double Y) Point(double x, double y) => (X(x), Y(y));

    private double ScaleX => Math.Abs(_width / _s.WindowWidth);

    private double ScaleY => Math.Abs(_height / _s.WindowHeight);

    private void Record(int function, ReadOnlySpan<byte> p)
    {
        switch (function)
        {
            case 0x020B: // SetWindowOrg(y, x)
                (_s.WindowY, _s.WindowX) = (W(p, 0), W(p, 1));
                break;
            case 0x020C: // SetWindowExt(y, x)
                if (W(p, 0) != 0 && W(p, 1) != 0)
                    (_s.WindowHeight, _s.WindowWidth) = (W(p, 0), W(p, 1));
                break;
            case 0x020F: // OffsetWindowOrg(y, x)
                _s.WindowY += W(p, 0);
                _s.WindowX += W(p, 1);
                break;
            case 0x0410: // ScaleWindowExt(yDenom, yNum, xDenom, xNum)
                if (W(p, 0) != 0 && W(p, 2) != 0 && W(p, 1) != 0 && W(p, 3) != 0)
                {
                    _s.WindowHeight = _s.WindowHeight * W(p, 1) / W(p, 0);
                    _s.WindowWidth = _s.WindowWidth * W(p, 3) / W(p, 2);
                }
                break;
            case 0x001E: // SaveDC
                _saved.Push(_s);
                break;
            case 0x0127: // RestoreDC(n): back -n saves, or to the nth save
            {
                int n = W(p, 0);
                int left = n < 0 ? _saved.Count + n : n - 1;
                if (n == 0 || left < 0)
                    break; // no such save: RestoreDC fails
                while (_saved.Count > left)
                    _s = _saved.Pop();
                break;
            }
            case 0x02FA: // CreatePenIndirect(style, width.x, width.y, colour)
                Add(new Pen(W(p, 0) & 0xFF, W(p, 1), Colour(p, 3)));
                break;
            case 0x02FC: // CreateBrushIndirect(style, colour, hatch)
                Add(new Brush(W(p, 0), Colour(p, 1)));
                break;
            case 0x0142: // DIBCreatePatternBrush
            case 0x01F9: // CreatePatternBrush
                Add(new Brush(0, 0x808080));
                break;
            case 0x02FB: // CreateFontIndirect(LOGFONT16)
            {
                var face = p.Length > 18 ? p[18..Math.Min(p.Length, 18 + 32)] : [];
                int end = face.IndexOf((byte)0);
                Add(new Font(W(p, 0), W(p, 4), p.Length > 10 && p[10] != 0, p.Length > 11 && p[11] != 0,
                    s_ansi.GetString(end >= 0 ? face[..end] : face)));
                break;
            }
            case 0x00F7: // CreatePalette
            case 0x06FF: // CreateRegion
                Add(new Other());
                break;
            case 0x012D: // SelectObject(index)
                switch (Get(W(p, 0)))
                {
                    case Pen pen: _s.Pen = pen; break;
                    case Brush brush: _s.Brush = brush; break;
                    case Font font: _s.Font = font; break;
                }
                break;
            case 0x01F0: // DeleteObject(index)
                if ((uint)W(p, 0) < (uint)_objects.Length)
                    _objects[W(p, 0)] = null;
                break;
            case 0x0201: // SetBkColor
                _s.BackColour = Colour(p, 0);
                break;
            case 0x0102: // SetBkMode
                _s.BackMode = W(p, 0);
                break;
            case 0x0209: // SetTextColor
                _s.TextColour = Colour(p, 0);
                break;
            case 0x012E: // SetTextAlign
                _s.TextAlign = W(p, 0);
                break;
            case 0x0106: // SetPolyFillMode
                _s.FillMode = W(p, 0);
                break;
            case 0x0416: // IntersectClipRect(bottom, right, top, left)
                _s.Clip = _s.Clip.Intersect(X(W(p, 3)), Y(W(p, 2)), X(W(p, 1)), Y(W(p, 0)));
                break;
            case 0x0214: // MoveTo(y, x)
                (_s.Y, _s.X) = (W(p, 0), W(p, 1));
                break;
            case 0x0213: // LineTo(y, x)
            {
                var from = Point(_s.X, _s.Y);
                (_s.Y, _s.X) = (W(p, 0), W(p, 1));
                Outline([from, Point(_s.X, _s.Y)], closed: false);
                break;
            }
            case 0x041B: // Rectangle(bottom, right, top, left)
            {
                double l = X(W(p, 3)), t = Y(W(p, 2)), r = X(W(p, 1)), b = Y(W(p, 0));
                Shape([(l, t), (r, t), (r, b), (l, b)]);
                break;
            }
            case 0x061C: // RoundRect(height, width, bottom, right, top, left)
                Shape(RoundRectangle(X(W(p, 5)), Y(W(p, 4)), X(W(p, 3)), Y(W(p, 2)), W(p, 1) * ScaleX, W(p, 0) * ScaleY));
                break;
            case 0x0418: // Ellipse(bottom, right, top, left)
                Shape(Ellipse(X(W(p, 3)), Y(W(p, 2)), X(W(p, 1)), Y(W(p, 0))));
                break;
            case 0x0817: // Arc
            case 0x081A: // Pie
            case 0x0830: // Chord
                Curve(function, p);
                break;
            case 0x0324: // Polygon(count, points)
                Shape(Points(p, 1, W(p, 0)));
                break;
            case 0x0325: // Polyline(count, points)
                Outline(Points(p, 1, W(p, 0)), closed: false);
                break;
            case 0x0538: // PolyPolygon(polygons, counts, points)
            {
                int polygons = Math.Clamp((int)W(p, 0), 0, p.Length / 2), at = 1 + polygons;
                var contours = new List<(double X, double Y)[]>(polygons);
                for (int i = 0; i < polygons; i++)
                {
                    int count = W(p, 1 + i);
                    contours.Add(Points(p, at, count));
                    at += 2 * Math.Max(0, count);
                }

                if (_s.Brush.Style != NullBrush)
                    _canvas.Fill(contours, _s.Brush.Colour, _s.FillMode == 2, _s.Clip);
                foreach (var contour in contours)
                    Outline(contour, closed: true);
                break;
            }
            case 0x041F: // SetPixel(colour, y, x)
            {
                double x = X(W(p, 3)), y = Y(W(p, 2));
                _canvas.Fill([[(x, y), (x + ScaleX, y), (x + ScaleX, y + ScaleY), (x, y + ScaleY)]], Colour(p, 0), false, _s.Clip);
                break;
            }
            case 0x061D: // PatBlt(rop, height, width, y, x)
                Blit(Long(p, 0), W(p, 2), W(p, 3), W(p, 4), W(p, 5));
                break;
            case 0x0521: // TextOut(count, string, y, x)
            {
                int count = W(p, 0), words = (count + 1) / 2;
                if (count > 0 && 2 + count <= p.Length)
                    TextOut(W(p, 2 + words), W(p, 1 + words), p.Slice(2, count), [], 0, default);
                break;
            }
            case 0x0A32: // ExtTextOut(y, x, count, options, [rectangle], string, [advances])
            {
                int count = W(p, 2), options = W(p, 3), at = 8;
                (double, double, double, double) rect = default;
                if ((options & 6) != 0)
                {
                    rect = (X(W(p, 4)), Y(W(p, 5)), X(W(p, 6)), Y(W(p, 7)));
                    at += 8;
                }

                if (count < 0 || at + count > p.Length)
                    break;
                int advances = at + (count + 1) / 2 * 2;
                TextOut(W(p, 1), W(p, 0), p.Slice(at, count),
                    advances + 2 * count <= p.Length ? p.Slice(advances, 2 * count) : [], options, rect);
                break;
            }
            case 0x0F43: // StretchDIBits(rop, usage, srcHeight, srcWidth, ySrc, xSrc, height, width, y, x, bitmap)
                if (p.Length >= 22 + 40 && Long(p, 0) == SourceCopy && W(p, 2) == 0)
                    Bitmap(p[22..], (W(p, 6), W(p, 5), W(p, 4), W(p, 3)), (W(p, 10), W(p, 9), W(p, 8), W(p, 7)), fromBottom: true);
                break;
            case 0x0B41: // DIBStretchBlt(rop, srcHeight, srcWidth, ySrc, xSrc, height, width, y, x, bitmap)
                if (p.Length >= 20 + 40)
                {
                    if (Long(p, 0) == SourceCopy)
                        Bitmap(p[20..], (W(p, 5), W(p, 4), W(p, 3), W(p, 2)), (W(p, 9), W(p, 8), W(p, 7), W(p, 6)), fromBottom: false);
                }
                else if (p.Length >= 22) // without a bitmap there is a reserved word before the destination
                    Blit(Long(p, 0), W(p, 7), W(p, 8), W(p, 9), W(p, 10));
                break;
            case 0x0940: // DIBBitBlt(rop, ySrc, xSrc, height, width, y, x, bitmap)
                if (p.Length >= 16 + 40)
                {
                    if (Long(p, 0) == SourceCopy)
                        Bitmap(p[16..], (W(p, 3), W(p, 2), W(p, 5), W(p, 4)), (W(p, 7), W(p, 6), W(p, 5), W(p, 4)), fromBottom: false);
                }
                else if (p.Length >= 18)
                    Blit(Long(p, 0), W(p, 5), W(p, 6), W(p, 7), W(p, 8));
                break;
        }
    }

    private void Add(GdiObject o)
    {
        // A new object takes the lowest free slot of the table.
        for (int i = 0; i < _objects.Length; i++)
        {
            if (_objects[i] is null)
            {
                _objects[i] = o;
                return;
            }
        }
    }

    private GdiObject? Get(int index) => (uint)index < (uint)_objects.Length ? _objects[index] : null;

    private (double X, double Y)[] Points(ReadOnlySpan<byte> p, int word, int count)
    {
        count = Math.Max(0, Math.Min(count, (p.Length / 2 - word) / 2));
        var points = new (double X, double Y)[count];
        for (int i = 0; i < count; i++)
            points[i] = Point(W(p, word + 2 * i), W(p, word + 2 * i + 1));
        return points;
    }

    // A closed shape: filled with the brush, then outlined with the pen.
    private void Shape((double X, double Y)[] points)
    {
        if (_s.Brush.Style != NullBrush)
            _canvas.Fill([points], _s.Brush.Colour, _s.FillMode == 2, _s.Clip);
        Outline(points, closed: true);
    }

    private void Outline((double X, double Y)[] points, bool closed)
    {
        if (_s.Pen.Style != NullPen && points.Length > 1)
            _canvas.Stroke(points, closed, _s.Pen.Width * ScaleX, _s.Pen.Colour, _s.Clip);
    }

    private static (double X, double Y)[] Ellipse(double l, double t, double r, double b)
    {
        const int steps = 72;
        double cx = (l + r) / 2, cy = (t + b) / 2, rx = Math.Abs(r - l) / 2, ry = Math.Abs(b - t) / 2;
        var points = new (double X, double Y)[steps];
        for (int i = 0; i < steps; i++)
        {
            double a = 2 * Math.PI * i / steps;
            points[i] = (cx + rx * Math.Cos(a), cy - ry * Math.Sin(a));
        }

        return points;
    }

    private static (double X, double Y)[] RoundRectangle(double l, double t, double r, double b, double w, double h)
    {
        (l, r) = (Math.Min(l, r), Math.Max(l, r));
        (t, b) = (Math.Min(t, b), Math.Max(t, b));
        double rx = Math.Min(w / 2, (r - l) / 2), ry = Math.Min(h / 2, (b - t) / 2);
        const int quarter = 12;
        var points = new List<(double X, double Y)>(4 * (quarter + 1));
        void Corner(double cx, double cy, double from)
        {
            for (int i = 0; i <= quarter; i++)
            {
                double a = from + Math.PI / 2 * i / quarter;
                points.Add((cx + rx * Math.Cos(a), cy - ry * Math.Sin(a)));
            }
        }

        Corner(r - rx, t + ry, 0);
        Corner(l + rx, t + ry, Math.PI / 2);
        Corner(l + rx, b - ry, Math.PI);
        Corner(r - rx, b - ry, 3 * Math.PI / 2);
        return points.ToArray();
    }

    // Arc, Pie and Chord: anticlockwise round the ellipse, from where the ray to the start point meets it to where the
    // ray to the end point does.
    private void Curve(int function, ReadOnlySpan<byte> p)
    {
        double l = X(W(p, 7)), t = Y(W(p, 6)), r = X(W(p, 5)), b = Y(W(p, 4));
        double cx = (l + r) / 2, cy = (t + b) / 2, rx = Math.Abs(r - l) / 2, ry = Math.Abs(b - t) / 2;
        double from = Math.Atan2(-(Y(W(p, 2)) - cy), X(W(p, 3)) - cx);
        double to = Math.Atan2(-(Y(W(p, 0)) - cy), X(W(p, 1)) - cx);
        if (to <= from)
            to += 2 * Math.PI;
        int steps = Math.Max(2, (int)Math.Ceiling((to - from) / (2 * Math.PI) * 72));
        var arc = new List<(double X, double Y)>(steps + 2);
        for (int i = 0; i <= steps; i++)
        {
            double a = from + (to - from) * i / steps;
            arc.Add((cx + rx * Math.Cos(a), cy - ry * Math.Sin(a)));
        }

        if (function == 0x0817)
        {
            Outline(arc.ToArray(), closed: false);
            return;
        }

        if (function == 0x081A)
            arc.Add((cx, cy));
        Shape(arc.ToArray());
    }

    private void Blit(int rop, double height, double width, double y, double x)
    {
        int colour = rop switch
        {
            0x00F00021 => _s.Brush.Style == NullBrush ? -1 : _s.Brush.Colour, // PATCOPY
            0x00FF0062 => 0xFFFFFF, // WHITENESS
            0x00000042 => 0, // BLACKNESS
            _ => -1,
        };
        if (colour < 0)
            return;
        double l = X(x), t = Y(y), r = X(x + width), b = Y(y + height);
        _canvas.Fill([[(l, t), (r, t), (r, b), (l, b)]], colour, false, _s.Clip);
    }

    // The source rectangle of a packed bitmap (a BITMAPINFO and its pixels) stretched over the destination: the whole
    // bitmap is stretched as much, and clipped to the destination. Of a bitmap stored bottom row first,
    // StretchDIBits counts the source's y from the bottom.
    private void Bitmap(ReadOnlySpan<byte> bitmap, (int X, int Y, int Width, int Height) source,
        (int X, int Y, int Width, int Height) to, bool fromBottom)
    {
        int headerSize = Long(bitmap, 0), width = Long(bitmap, 2), height = Long(bitmap, 4);
        int bits = W(bitmap, 7), compression = Long(bitmap, 8), used = Long(bitmap, 16);
        long rows = Math.Abs((long)height);
        long colours = used > 0 ? used : bits is 1 or 4 or 8 ? 1 << bits : 0;
        long at = headerSize + 4 * colours + (compression == 3 && headerSize == 40 ? 12 : 0);
        if (headerSize < 40 || at > bitmap.Length || width <= 0 || rows == 0 || width * rows > MostPixels
            || source.Width == 0 || source.Height == 0)
            return;
        if (fromBottom && height > 0)
            source.Y = (int)rows - source.Y - source.Height;
        double acrossEach = (double)to.Width / source.Width, downEach = (double)to.Height / source.Height;
        double left = to.X - source.X * acrossEach, top = to.Y - source.Y * downEach;
        var data = bitmap.ToArray();
        _canvas.Image(new DrawnImage(data, data.AsMemory((int)at), width, height), X(left), Y(top),
            X(left + width * acrossEach), Y(top + rows * downEach),
            _s.Clip.Intersect(X(to.X), Y(to.Y), X(to.X + to.Width), Y(to.Y + to.Height)));
    }

    private void TextOut(double x, double y, ReadOnlySpan<byte> bytes, ReadOnlySpan<byte> advances, int options,
        (double L, double T, double R, double B) rect)
    {
        var font = _s.Font;
        var clip = _s.Clip;
        if ((options & 2) != 0) // ETO_OPAQUE
            _canvas.Fill([[(rect.L, rect.T), (rect.R, rect.T), (rect.R, rect.B), (rect.L, rect.B)]], _s.BackColour, false, clip);
        if ((options & 4) != 0) // ETO_CLIPPED
            clip = clip.Intersect(rect.L, rect.T, rect.R, rect.B);

        // A height the picture shrinks to nothing is still a height; 0 asks for the default font's.
        int height = (int)Math.Round(font.Height * ScaleY);
        if (height == 0)
            height = Math.Sign(font.Height);
        var face = _fonts.GetFace(font.Face, font.Weight >= 600, font.Italic);
        var size = face.AtHeight(height);
        string text = s_ansi.GetString(bytes);
        var at = new double[text.Length];
        double pen = 0;
        for (int i = 0; i < text.Length; i++)
        {
            at[i] = pen;
            pen += 2 * i + 2 <= advances.Length
                ? BinaryPrimitives.ReadInt16LittleEndian(advances[(2 * i)..]) * ScaleX
                : size.CharWidth(FontCatalog.ToWindows1252(text[i]));
        }

        if ((_s.TextAlign & 1) != 0) // TA_UPDATECP: from the current position, not the record's
            (x, y) = (_s.X, _s.Y);
        // TA_RIGHT (2) and TA_CENTER (6) across; TA_BOTTOM (8) and TA_BASELINE (24) down, else the top.
        double left = (_s.TextAlign & 6) switch { 6 => X(x) - pen / 2, 2 => X(x) - pen, _ => X(x) };
        double baseline = (_s.TextAlign & 24) switch { 24 => Y(y), 8 => Y(y) - size.Descent, _ => Y(y) + size.Ascent };
        if (_s.BackMode == 2 && (options & 2) == 0)
        {
            double top = baseline - size.Ascent, bottom = baseline + size.Descent;
            _canvas.Fill([[(left, top), (left + pen, top), (left + pen, bottom), (left, bottom)]], _s.BackColour, false, clip);
        }

        for (int i = 0; i < at.Length; i++)
            at[i] += left;
        if (text.Length > 0)
        {
            _canvas.Text(text, at, left + pen, baseline,
                new MetafileFont(font.Face, font.Weight >= 600, font.Italic, font.Underline, face, size), _s.TextColour, clip);
        }

        // It moves on across the text, or back when that was right aligned; centred text leaves it.
        if ((_s.TextAlign & 1) != 0 && (_s.TextAlign & 6) != 6)
            _s.X += ((_s.TextAlign & 6) == 2 ? -pen : pen) * _s.WindowWidth / _width;
    }
}
