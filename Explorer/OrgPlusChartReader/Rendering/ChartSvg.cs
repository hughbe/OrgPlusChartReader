using System.Buffers;
using System.Buffers.Text;
using System.Text;

namespace OrgPlusChartReader.Rendering;

/// <summary>
/// Writes a chart's primitives (<see cref="ChartDrawing.WriteSvg"/>) as an SVG document, in page view units (1/144 inch), so
/// the picture keeps its size when printed and scales without losing detail (docs/library.md#svg).
/// <list type="bullet">
/// <item>Shapes, lines and clips are the primitives' own geometry. Lines have GDI's round ends.</item>
/// <item>Text is SVG text, which can be selected and searched. Each character is placed at its GDI advance from the
/// last, measured with the fonts given, so the text lines up as the program draws it even where the viewer's font
/// differs.</item>
/// <item>Bitmaps are embedded as PNG images, stretched over their rectangles without smoothing, as
/// <c>StretchDIBits</c> draws them.</item>
/// <item>A metafile picture is a group of the shapes, text and bitmaps it draws.</item>
/// </list>
/// </summary>
internal static class ChartSvg
{
    public static void Write(ChartDrawing drawing, Stream output)
    {
        ArgumentNullException.ThrowIfNull(output);
        var layout = drawing.Layout;
        using var writer = new Utf8Writer(output);
        new Document(writer, layout.Fonts, layout.PagesAcross * layout.PageWidth, layout.PageHeight).Write(drawing);
    }

    public static string ToSvg(ChartDrawing drawing)
    {
        using var stream = new MemoryStream();
        Write(drawing, stream);
        return Encoding.UTF8.GetString(stream.GetBuffer(), 0, (int)stream.Length);
    }

    private sealed class Document(Utf8Writer w, FontCatalog fonts, int width, int height) : IMetafileCanvas
    {
        // The clip and exclusion rectangles in use, each written once as a clipPath after the picture.
        private readonly Dictionary<(int, int, int, int), int> _clips = [];
        private readonly Dictionary<(int, int, int, int), int> _excludes = [];
        private readonly Dictionary<MetafileClip, int> _metafileClips = [];

        public void Write(ChartDrawing drawing)
        {
            w.Raw("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<svg xmlns=\"http://www.w3.org/2000/svg\" width=\""u8);
            w.Number(width / 144.0);
            w.Raw("in\" height=\""u8);
            w.Number(height / 144.0);
            w.Raw("in\" viewBox=\"0 0 "u8);
            w.Int(width);
            w.Raw(" "u8);
            w.Int(height);
            w.Raw("\" stroke-linecap=\"round\" stroke-linejoin=\"round\">\n<rect width=\""u8);
            w.Int(width);
            w.Raw("\" height=\""u8);
            w.Int(height);
            w.Raw("\" fill=\"#ffffff\"/>\n"u8);
            foreach (var p in drawing.Primitives)
            {
                Primitive(p, drawing);
            }

            Definitions();
            w.Raw("</svg>\n"u8);
        }

        private void Primitive(in Primitive p, ChartDrawing drawing)
        {
            bool clipped = p.Clip is { } clip && !Covers(clip);
            if (clipped)
            {
                w.Raw("<g clip-path=\"url(#c"u8);
                w.Int(Id(_clips, p.Clip!.Value));
                w.Raw(")\">"u8);
            }

            if (p.Exclude is { } exclude)
            {
                w.Raw("<g clip-path=\"url(#x"u8);
                w.Int(Id(_excludes, exclude));
                w.Raw(")\">"u8);
            }

            switch (p.Kind)
            {
                case PrimitiveKind.FillRectangle:
                    w.Raw("<rect"u8);
                    Box(Math.Min(p.X1, p.X2), Math.Min(p.Y1, p.Y2), Math.Abs(p.X2 - p.X1), Math.Abs(p.Y2 - p.Y1));
                    Fill(p.Colour);
                    w.Raw("/>"u8);
                    break;
                case PrimitiveKind.Line:
                    w.Raw("<line x1=\""u8);
                    w.Int(p.X1);
                    w.Raw("\" y1=\""u8);
                    w.Int(p.Y1);
                    w.Raw("\" x2=\""u8);
                    w.Int(p.X2);
                    w.Raw("\" y2=\""u8);
                    w.Int(p.Y2);
                    w.Raw("\""u8);
                    Stroke(p.Colour, p.Width);
                    w.Raw("/>"u8);
                    break;
                case PrimitiveKind.Polygon:
                    w.Raw("<polygon fill-rule=\"evenodd\""u8);
                    Points(p.Points!);
                    Fill(p.Colour);
                    w.Raw("/>"u8);
                    break;
                case PrimitiveKind.PolygonOutline:
                    // The program draws the polygon's sides from point to point, as given.
                    w.Raw("<polyline fill=\"none\""u8);
                    Points(p.Points!);
                    Stroke(p.Colour, p.Width);
                    w.Raw("/>"u8);
                    break;
                case PrimitiveKind.RoundRectangle:
                {
                    int left = Math.Min(p.X1, p.X2), top = Math.Min(p.Y1, p.Y2);
                    int across = Math.Abs(p.X2 - p.X1), down = Math.Abs(p.Y2 - p.Y1);
                    w.Raw("<rect"u8);
                    Box(left, top, across, down);
                    w.Raw(" rx=\""u8);
                    w.Number(Math.Min(p.Points![0] / 2.0, across / 2.0));
                    w.Raw("\" ry=\""u8);
                    w.Number(Math.Min(p.Points[1] / 2.0, down / 2.0));
                    w.Raw("\""u8);
                    Fill(p.Colour);
                    w.Raw("/>"u8);
                    break;
                }

                case PrimitiveKind.Arc:
                    Arc(p);
                    break;
                case PrimitiveKind.Rectangle:
                {
                    // A pen inside the rectangle's edges, as Rectangle draws one: centred half its width in.
                    int pen = Math.Max(1, p.Width);
                    int left = Math.Min(p.X1, p.X2), top = Math.Min(p.Y1, p.Y2);
                    w.Raw("<rect fill=\"none\""u8);
                    w.Raw(" x=\""u8);
                    w.Number(left + pen / 2.0);
                    w.Raw("\" y=\""u8);
                    w.Number(top + pen / 2.0);
                    w.Raw("\" width=\""u8);
                    w.Number(Math.Max(0, Math.Abs(p.X2 - p.X1) - pen));
                    w.Raw("\" height=\""u8);
                    w.Number(Math.Max(0, Math.Abs(p.Y2 - p.Y1) - pen));
                    w.Raw("\" stroke-linejoin=\"miter\""u8);
                    Stroke(p.Colour, pen);
                    w.Raw("/>"u8);
                    break;
                }

                case PrimitiveKind.Text:
                    Text(drawing.Texts[p.Item]);
                    break;
                case PrimitiveKind.Image:
                    Image(drawing.Images[p.Item], p.X1, p.Y1, p.X2, p.Y2);
                    break;
                case PrimitiveKind.Metafile:
                    w.Raw("<g class=\"metafile\">"u8);
                    // The primitive's own clip is round the group already.
                    MetafilePlayer.Play(drawing.Metafiles[p.Item], p.X1, p.Y1, p.X2, p.Y2,
                        new MetafileClip(0, 0, width, height), fonts, this);
                    w.Raw("</g>"u8);
                    break;
            }

            if (p.Exclude is not null)
            {
                w.Raw("</g>"u8);
            }

            if (clipped)
            {
                w.Raw("</g>"u8);
            }

            w.Raw("\n"u8);
        }

        private bool Covers(ClipRectangle clip) => clip.Left <= 0 && clip.Top <= 0 && clip.Right >= width && clip.Bottom >= height;

        private static int Id(Dictionary<(int, int, int, int), int> ids, ClipRectangle r)
        {
            var key = (r.Left, r.Top, r.Right, r.Bottom);
            if (!ids.TryGetValue(key, out int id))
            {
                id = ids.Count;
                ids.Add(key, id);
            }

            return id;
        }

        // Each clip is its rectangle; each exclusion the page with its rectangle cut out of it.
        private void Definitions()
        {
            if (_clips.Count == 0 && _excludes.Count == 0 && _metafileClips.Count == 0)
            {
                return;
            }

            w.Raw("<defs>\n"u8);
            foreach (var ((left, top, right, bottom), id) in _clips)
            {
                w.Raw("<clipPath id=\"c"u8);
                w.Int(id);
                w.Raw("\"><rect"u8);
                Box(left, top, right - left, bottom - top);
                w.Raw("/></clipPath>\n"u8);
            }

            foreach (var ((left, top, right, bottom), id) in _excludes)
            {
                w.Raw("<clipPath id=\"x"u8);
                w.Int(id);
                w.Raw("\"><path clip-rule=\"evenodd\" d=\"M"u8);
                int outerLeft = Math.Min(0, left), outerTop = Math.Min(0, top);
                int outerRight = Math.Max(width, right), outerBottom = Math.Max(height, bottom);
                Rectangle(outerLeft, outerTop, outerRight, outerBottom);
                w.Raw("M"u8);
                Rectangle(left, top, right, bottom);
                w.Raw("\"/></clipPath>\n"u8);
            }

            foreach (var (clip, id) in _metafileClips)
            {
                w.Raw("<clipPath id=\"m"u8);
                w.Int(id);
                w.Raw("\"><rect"u8);
                Corners(clip.Left, clip.Top, clip.Right, clip.Bottom);
                w.Raw("/></clipPath>\n"u8);
            }

            w.Raw("</defs>\n"u8);
        }

        private void Rectangle(int left, int top, int right, int bottom)
        {
            w.Int(left);
            w.Raw(","u8);
            w.Int(top);
            w.Raw("H"u8);
            w.Int(right);
            w.Raw("V"u8);
            w.Int(bottom);
            w.Raw("H"u8);
            w.Int(left);
            w.Raw("Z"u8);
        }

        private void Box(int x, int y, int across, int down)
        {
            w.Raw(" x=\""u8);
            w.Int(x);
            w.Raw("\" y=\""u8);
            w.Int(y);
            w.Raw("\" width=\""u8);
            w.Int(across);
            w.Raw("\" height=\""u8);
            w.Int(down);
            w.Raw("\""u8);
        }

        private void Points(int[] points)
        {
            w.Raw(" points=\""u8);
            for (int i = 0; i + 1 < points.Length; i += 2)
            {
                if (i > 0)
                {
                    w.Raw(" "u8);
                }

                w.Int(points[i]);
                w.Raw(","u8);
                w.Int(points[i + 1]);
            }

            w.Raw("\""u8);
        }

        private void Fill(int colour)
        {
            w.Raw(" fill=\""u8);
            w.Colour(colour);
            w.Raw("\""u8);
        }

        private void Stroke(int colour, int pen)
        {
            w.Raw(" stroke=\""u8);
            w.Colour(colour);
            w.Raw("\" stroke-width=\""u8);
            w.Int(Math.Max(1, pen));
            w.Raw("\""u8);
        }

        /// <summary>
        /// An <c>Arc</c>: anticlockwise round the ellipse in its bounds, from where the ray through the start point
        /// meets it to where the ray through the end point does. The same two points draw the whole ellipse.
        /// </summary>
        private void Arc(in Primitive p)
        {
            double left = Math.Min(p.X1, p.X2), top = Math.Min(p.Y1, p.Y2), right = Math.Max(p.X1, p.X2), bottom = Math.Max(p.Y1, p.Y2);
            double cx = (left + right) / 2, cy = (top + bottom) / 2, rx = (right - left) / 2, ry = (bottom - top) / 2;
            double from = Math.Atan2(-(p.Points![1] - cy), p.Points[0] - cx);
            double to = Math.Atan2(-(p.Points[3] - cy), p.Points[2] - cx);
            if (to <= from)
            {
                to += 2 * Math.PI;
            }

            w.Raw("<path fill=\"none\" d=\"M"u8);
            Point(cx + rx * Math.Cos(from), cy - ry * Math.Sin(from));
            // A sweep of 0 goes anticlockwise as the page is seen; one of a whole turn is drawn as two halves.
            double middle = to - from >= 2 * Math.PI ? from + Math.PI : to;
            ArcTo(rx, ry, middle - from > Math.PI, cx + rx * Math.Cos(middle), cy - ry * Math.Sin(middle));
            if (middle != to)
            {
                ArcTo(rx, ry, false, cx + rx * Math.Cos(to), cy - ry * Math.Sin(to));
            }

            w.Raw("\""u8);
            Stroke(p.Colour, p.Width);
            w.Raw("/>"u8);
        }

        private void ArcTo(double rx, double ry, bool large, double x, double y)
        {
            w.Raw("A"u8);
            w.Number(rx);
            w.Raw(","u8);
            w.Number(ry);
            w.Raw(large ? " 0 1 0 "u8 : " 0 0 0 "u8);
            Point(x, y);
        }

        private void Point(double x, double y)
        {
            w.Number(x);
            w.Raw(","u8);
            w.Number(y);
        }

        private void Text(in TextPlacement text)
        {
            var face = fonts.GetFace(text.Face, text.Bold, text.Italic);
            var size = face.AtHeight(text.Height);
            OpenText(text.Face, text.Bold, text.Italic, face, size);
            Fill(text.Colour);
            // Each character at its GDI advance from the last, on the baseline.
            w.Raw(" y=\""u8);
            w.Int(text.Y);
            w.Raw("\" x=\""u8);
            int x = text.X;
            for (int i = 0; i < text.Text.Length; i++)
            {
                if (i > 0)
                {
                    w.Raw(" "u8);
                }

                w.Int(x);
                x += size.CharWidth(FontCatalog.ToWindows1252(text.Text[i]));
            }

            w.Raw("\">"u8);
            w.Escaped(text.Text);
            w.Raw("</text>"u8);

            if (text.Underline)
            {
                Underline(face, size, text.X, x, text.Y, text.Colour);
            }
        }

        // A text element up to its font, the family asked for first and then the one its advances were measured with.
        private void OpenText(string family, bool bold, bool italic, FontFace face, FontSize size)
        {
            w.Raw("<text xml:space=\"preserve\" font-family=\""u8);
            w.Escaped(family);
            if (!string.Equals(face.Family, family, StringComparison.OrdinalIgnoreCase))
            {
                w.Raw(", "u8);
                w.Escaped(face.Family);
            }

            w.Raw("\" font-size=\""u8);
            w.Number(size.Em);
            w.Raw("\""u8);
            if (bold)
            {
                w.Raw(" font-weight=\"bold\""u8);
            }

            if (italic)
            {
                w.Raw(" font-style=\"italic\""u8);
            }
        }

        // The font's own underline, across the advances, as the rasteriser draws it.
        private void Underline(FontFace face, FontSize size, double left, double right, double y, int colour)
        {
            var outlines = face.Outlines;
            double unit = size.Em / face.UnitsPerEm;
            double thickness = outlines != null ? Math.Max(1, outlines.UnderlineThickness * unit) : Math.Max(1, size.Em / 14);
            double below = outlines != null ? -outlines.UnderlinePosition * unit : size.Em / 9;
            w.Raw("<rect"u8);
            Corners(left, y + below - thickness / 2, right, y + below + thickness / 2);
            Fill(colour);
            w.Raw("/>"u8);
        }

        private void Image(in DrawnImage image, double x1, double y1, double x2, double y2)
        {
            int across = image.Width, rows = Math.Abs(image.Height);
            if (across <= 0 || rows <= 0)
            {
                return;
            }

            var rgb = image.ToRgb();
            var pixels = ArrayPool<uint>.Shared.Rent(across * rows);
            try
            {
                for (int i = 0; i < across * rows; i++)
                {
                    pixels[i] = 0xFF000000u | (uint)rgb[3 * i] << 16 | (uint)rgb[3 * i + 1] << 8 | rgb[3 * i + 2];
                }

                byte[] png = Png.Encode(across, rows, pixels.AsSpan(0, across * rows));
                w.Raw("<image preserveAspectRatio=\"none\" image-rendering=\"pixelated\""u8);
                Corners(x1, y1, x2, y2);
                w.Raw(" href=\"data:image/png;base64,"u8);
                w.Base64(png);
                w.Raw("\"/>"u8);
            }
            finally
            {
                ArrayPool<uint>.Shared.Return(pixels);
            }
        }

        // The rectangle between two corners, as x, y, width and height.
        private void Corners(double x1, double y1, double x2, double y2)
        {
            w.Raw(" x=\""u8);
            w.Number(Math.Min(x1, x2));
            w.Raw("\" y=\""u8);
            w.Number(Math.Min(y1, y2));
            w.Raw("\" width=\""u8);
            w.Number(Math.Abs(x2 - x1));
            w.Raw("\" height=\""u8);
            w.Number(Math.Abs(y2 - y1));
            w.Raw("\""u8);
        }

        // What a metafile draws. Each element names its clip, which the metafile may narrow as it goes; nothing is
        // written when the clip is empty.
        private bool Clipped(in MetafileClip clip)
        {
            if (clip.Right <= clip.Left || clip.Bottom <= clip.Top)
            {
                return false;
            }

            if (!_metafileClips.TryGetValue(clip, out int id))
            {
                id = _metafileClips.Count;
                _metafileClips.Add(clip, id);
            }

            w.Raw("<g clip-path=\"url(#m"u8);
            w.Int(id);
            w.Raw(")\">"u8);
            return true;
        }

        private void Path((double X, double Y)[] points, bool closed)
        {
            for (int i = 0; i < points.Length; i++)
            {
                w.Raw(i == 0 ? "M"u8 : "L"u8);
                Point(points[i].X, points[i].Y);
            }

            if (closed && points.Length > 0)
            {
                w.Raw("Z"u8);
            }
        }

        void IMetafileCanvas.Fill(List<(double X, double Y)[]> contours, int colour, bool winding, in MetafileClip clip)
        {
            if (!Clipped(clip))
            {
                return;
            }

            w.Raw("<path d=\""u8);
            foreach (var contour in contours)
            {
                Path(contour, closed: true);
            }

            w.Raw(winding ? "\""u8 : "\" fill-rule=\"evenodd\""u8);
            Fill(colour);
            w.Raw("/></g>"u8);
        }

        void IMetafileCanvas.Stroke((double X, double Y)[] points, bool closed, double pen, int colour, in MetafileClip clip)
        {
            if (!Clipped(clip))
            {
                return;
            }

            w.Raw("<path fill=\"none\" d=\""u8);
            Path(points, closed);
            w.Raw("\" stroke=\""u8);
            w.Colour(colour);
            // A cosmetic pen stays one pixel wide at any scale.
            w.Raw(pen > 0 ? "\" stroke-width=\""u8 : "\" vector-effect=\"non-scaling-stroke\" stroke-width=\""u8);
            w.Number(pen > 0 ? pen : 1);
            w.Raw("\"/></g>"u8);
        }

        void IMetafileCanvas.Text(string text, double[] x, double end, double y, in MetafileFont font, int colour, in MetafileClip clip)
        {
            if (!Clipped(clip))
            {
                return;
            }

            OpenText(font.Family, font.Bold, font.Italic, font.Face, font.Size);
            Fill(colour);
            w.Raw(" y=\""u8);
            w.Number(y);
            w.Raw("\" x=\""u8);
            for (int i = 0; i < x.Length; i++)
            {
                if (i > 0)
                {
                    w.Raw(" "u8);
                }

                w.Number(x[i]);
            }

            w.Raw("\">"u8);
            w.Escaped(text);
            w.Raw("</text>"u8);
            if (font.Underline)
            {
                Underline(font.Face, font.Size, x[0], end, y, colour);
            }

            w.Raw("</g>"u8);
        }

        void IMetafileCanvas.Image(in DrawnImage image, double left, double top, double right, double bottom, in MetafileClip clip)
        {
            if (!Clipped(clip))
            {
                return;
            }

            // An image element can't be mirrored by its size, so its group mirrors it about its middle.
            bool mirrored = right < left, upended = bottom < top;
            if (mirrored || upended)
            {
                w.Raw("<g transform=\"matrix("u8);
                w.Raw(mirrored ? "-1 0 0 "u8 : "1 0 0 "u8);
                w.Raw(upended ? "-1 "u8 : "1 "u8);
                w.Number(mirrored ? left + right : 0);
                w.Raw(" "u8);
                w.Number(upended ? top + bottom : 0);
                w.Raw(")\">"u8);
            }

            Image(image, left, top, right, bottom);
            w.Raw(mirrored || upended ? "</g></g>"u8 : "</g>"u8);
        }
    }

    /// <summary>Writes UTF-8 to a stream through a pooled buffer.</summary>
    private sealed class Utf8Writer(Stream stream) : IDisposable
    {
        private byte[] _buffer = ArrayPool<byte>.Shared.Rent(1 << 16);
        private int _used;

        public void Raw(ReadOnlySpan<byte> bytes)
        {
            if (bytes.Length > _buffer.Length - _used)
            {
                Flush();
                if (bytes.Length > _buffer.Length)
                {
                    stream.Write(bytes);
                    return;
                }
            }

            bytes.CopyTo(_buffer.AsSpan(_used));
            _used += bytes.Length;
        }

        public void Int(int value)
        {
            Ensure(11);
            value.TryFormat(_buffer.AsSpan(_used), out int written, default, System.Globalization.CultureInfo.InvariantCulture);
            _used += written;
        }

        // A number to two decimal places, without a trailing zero or point.
        public void Number(double value)
        {
            Ensure(32);
            value = Math.Round(value, 2, MidpointRounding.AwayFromZero);
            if (value == 0)
            {
                value = 0; // not -0
            }

            value.TryFormat(_buffer.AsSpan(_used), out int written, "0.##", System.Globalization.CultureInfo.InvariantCulture);
            _used += written;
        }

        // A COLORREF (0x00BBGGRR) as #rrggbb.
        public void Colour(int colourRef)
        {
            Ensure(7);
            var span = _buffer.AsSpan(_used);
            span[0] = (byte)'#';
            Hex(span[1..], colourRef & 0xFF);
            Hex(span[3..], colourRef >> 8 & 0xFF);
            Hex(span[5..], colourRef >> 16 & 0xFF);
            _used += 7;

            static void Hex(Span<byte> to, int value)
            {
                to[0] = (byte)"0123456789abcdef"[value >> 4];
                to[1] = (byte)"0123456789abcdef"[value & 0xF];
            }
        }

        // Text for an attribute or element, with the characters XML reserves escaped; characters XML 1.0 can't hold
        // are left out.
        public void Escaped(string text)
        {
            foreach (char c in text)
            {
                switch (c)
                {
                    case '<': Raw("&lt;"u8); break;
                    case '>': Raw("&gt;"u8); break;
                    case '&': Raw("&amp;"u8); break;
                    case '"': Raw("&quot;"u8); break;
                    case < ' ' and not ('\t' or '\n' or '\r'):
                    case '\uFFFE' or '\uFFFF':
                        break;
                    default:
                        if (char.IsSurrogate(c))
                        {
                            Raw("\uFFFD"u8);
                            break;
                        }

                        Ensure(3);
                        _used += Encoding.UTF8.GetBytes(new ReadOnlySpan<char>(in c), _buffer.AsSpan(_used));
                        break;
                }
            }
        }

        public void Base64(ReadOnlySpan<byte> data)
        {
            const int Chunk = 3 * 4096;
            for (int at = 0; at < data.Length; at += Chunk)
            {
                var part = data.Slice(at, Math.Min(Chunk, data.Length - at));
                Ensure(Base64Length(part.Length));
                System.Buffers.Text.Base64.EncodeToUtf8(part, _buffer.AsSpan(_used), out _, out int written);
                _used += written;
            }

            static int Base64Length(int length) => (length + 2) / 3 * 4;
        }

        private void Ensure(int bytes)
        {
            if (bytes > _buffer.Length - _used)
            {
                Flush();
            }
        }

        private void Flush()
        {
            stream.Write(_buffer, 0, _used);
            _used = 0;
        }

        public void Dispose()
        {
            if (_buffer.Length == 0)
            {
                return;
            }

            Flush();
            ArrayPool<byte>.Shared.Return(_buffer);
            _buffer = [];
        }
    }
}
