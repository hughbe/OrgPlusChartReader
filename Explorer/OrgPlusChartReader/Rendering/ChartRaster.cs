namespace OrgPlusChartReader.Rendering;

/// <summary>
/// Turns a chart's primitives (<see cref="ChartDrawing"/>) into pixels the way Windows GDI draws them, from GDI's
/// documented rules (docs/rendering/rasterising.md). No Windows pixels have been compared yet: the harness records GDI calls, not
/// what they paint.
/// <list type="bullet">
/// <item>The page is mapped to the device as <c>MM_ANISOTROPIC</c> maps it: each coordinate scaled and rounded to the
/// nearest pixel, halves away from zero.</item>
/// <item>A filled shape paints the pixels whose centres are inside it, so a rectangle from (l, t) to (r, b) paints
/// l to r − 1 across and t to b − 1 down: its right and bottom edges are left out.</item>
/// <item>A pen one pixel wide or less is cosmetic: the line is stepped pixel by pixel and its last pixel isn't drawn.
/// A wider pen is geometric, with round ends and joins, centred on the line: it paints the pixels whose centres are
/// within half its width of the line.</item>
/// <item>A clip rectangle, as <c>IntersectClipRect</c> takes it, leaves out its right and bottom edges.</item>
/// <item>Text is drawn from its glyph outlines, unhinted, each character at its GDI advance from the last, on the
/// baseline (<c>TA_BASELINE</c>).</item>
/// </list>
/// </summary>
public sealed class ChartRaster
{
    private readonly uint[] _pixels;

    private ChartRaster(int width, int height, double scale)
    {
        Width = width;
        Height = height;
        Scale = scale;
        _pixels = new uint[width * height];
        _pixels.AsSpan().Fill(0xFFFFFFFF);
    }

    /// <summary>The width in pixels.</summary>
    public int Width { get; }

    /// <summary>The height in pixels.</summary>
    public int Height { get; }

    /// <summary>Pixels per view unit.</summary>
    public double Scale { get; }

    /// <summary>The pixels, row by row from the top, each 0xAARRGGBB.</summary>
    public ReadOnlySpan<uint> Pixels => _pixels;

    /// <summary>The colour of one pixel, as 0xAARRGGBB.</summary>
    public uint this[int x, int y] => _pixels[y * Width + x];

    /// <summary>
    /// Draws the whole chart, every page across, at <paramref name="dpi"/> pixels per inch (a view unit is 1/144 inch).
    /// </summary>
    internal static ChartRaster Render(ChartDrawing drawing, double dpi)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dpi);
        var layout = drawing.Layout;
        var fonts = layout.Fonts;

        double scale = dpi / 144;
        var raster = new ChartRaster(Math.Max(1, Device(layout.PagesAcross * layout.PageWidth, scale)),
            Math.Max(1, Device(layout.PageHeight, scale)), scale);
        foreach (var p in drawing.Primitives)
        {
            raster.Draw(p, drawing, fonts);
        }

        return raster;
    }

    /// <summary>The picture as a PNG file: 8-bit RGB, unfiltered.</summary>
    public byte[] ToPng() => Png.Encode(Width, Height, _pixels);

    private void Draw(Primitive p, ChartDrawing drawing, FontCatalog fonts)
    {
        var clip = ClipOf(p.Clip);
        _exclude = p.Exclude is { } e ? (D(e.Left), D(e.Top), D(e.Right), D(e.Bottom)) : default;
        uint colour = Argb(p.Colour);
        switch (p.Kind)
        {
            case PrimitiveKind.FillRectangle:
                FillRectangle(D(p.X1), D(p.Y1), D(p.X2), D(p.Y2), colour, clip);
                break;
            case PrimitiveKind.Polygon:
                FillPolygon(new[] { DevicePoints(p.Points!) }, colour, clip, winding: false);
                break;
            case PrimitiveKind.PolygonOutline:
            {
                var points = DevicePoints(p.Points!);
                for (int i = 0; i + 1 < points.Length; i++)
                {
                    Stroke(points[i], points[i + 1], p.Width, colour, clip);
                }

                break;
            }

            case PrimitiveKind.RoundRectangle:
                FillPolygon(new[] { RoundRectangle(D(p.X1), D(p.Y1), D(p.X2), D(p.Y2), p.Points![0] * Scale, p.Points[1] * Scale) },
                    colour, clip, winding: false);
                break;
            case PrimitiveKind.Arc:
                StrokeArc(p, colour, clip);
                break;
            case PrimitiveKind.Line:
                Stroke((D(p.X1), D(p.Y1)), (D(p.X2), D(p.Y2)), p.Width, colour, clip);
                break;
            case PrimitiveKind.Text:
                DrawText(drawing.Texts[p.Item], fonts, colour, clip);
                break;
            case PrimitiveKind.Image:
                DrawImage(drawing.Images[p.Item], D(p.X1), D(p.Y1), D(p.X2), D(p.Y2), clip);
                break;
            case PrimitiveKind.Metafile:
            {
                var c = p.Clip is { } r ? new MetafileClip(r.Left, r.Top, r.Right, r.Bottom) : new MetafileClip(0, 0, Width / Scale, Height / Scale);
                MetafilePlayer.Play(drawing.Metafiles[p.Item], p.X1, p.Y1, p.X2, p.Y2, c, fonts, new MetafileCanvas(this));
                break;
            }

            case PrimitiveKind.Rectangle:
            {
                // A pen of the primitive's width inside the rectangle's edges, as Rectangle draws one.
                int l = D(p.X1), t = D(p.Y1), r = D(p.X2), b = D(p.Y2), w = Math.Max(1, D(p.Width));
                FillRectangle(l, t, r, Math.Min(b, t + w), colour, clip);
                FillRectangle(l, Math.Max(t, b - w), r, b, colour, clip);
                FillRectangle(l, t, Math.Min(r, l + w), b, colour, clip);
                FillRectangle(Math.Max(l, r - w), t, r, b, colour, clip);
                break;
            }
        }
    }

    /// <summary>
    /// A bitmap stretched over (left, top) to (right, bottom), each pixel taking the colour of the source pixel under
    /// its centre, as <c>StretchDIBits</c> does in the <c>COLORONCOLOR</c> mode.
    /// </summary>
    private void DrawImage(DrawnImage image, int left, int top, int right, int bottom, (int Left, int Top, int Right, int Bottom) clip)
    {
        int width = image.Width, rows = Math.Abs(image.Height);
        bool mirrored = right < left, upended = bottom < top;
        if (mirrored)
            (left, right) = (right, left);
        if (upended)
            (top, bottom) = (bottom, top);
        if (width <= 0 || rows <= 0 || right <= left || bottom <= top)
            return;
        var rgb = image.ToRgb();
        int across = right - left, down = bottom - top;
        int x0 = Math.Max(left, clip.Left), x1 = Math.Min(right, clip.Right);
        for (int y = Math.Max(top, clip.Top); y < Math.Min(bottom, clip.Bottom); y++)
        {
            int sy = (int)((2L * (y - top) + 1) * rows / (2L * down));
            if (upended)
                sy = rows - 1 - sy;
            for (int x = x0; x < x1; x++)
            {
                if (Excluded(x, y))
                    continue;
                int sx = (int)((2L * (x - left) + 1) * width / (2L * across));
                if (mirrored)
                    sx = width - 1 - sx;
                int at = 3 * (sy * width + sx);
                _pixels[y * Width + x] = 0xFF000000u | (uint)rgb[at] << 16 | (uint)rgb[at + 1] << 8 | rgb[at + 2];
            }
        }
    }

    private static int Device(double value, double scale) =>
        (int)Math.Round(value * scale, MidpointRounding.AwayFromZero);

    private int D(int value) => Device(value, Scale);

    private (double X, double Y)[] DevicePoints(int[] points)
    {
        var result = new (double, double)[points.Length / 2];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = (D(points[2 * i]), D(points[2 * i + 1]));
        }

        return result;
    }

    // The rectangle the primitive being drawn leaves out, in device pixels; empty for none.
    private (int Left, int Top, int Right, int Bottom) _exclude;

    private bool Excluded(int x, int y) =>
        x >= _exclude.Left && x < _exclude.Right && y >= _exclude.Top && y < _exclude.Bottom;

    private (int Left, int Top, int Right, int Bottom) ClipOf(ClipRectangle? clip)
    {
        if (clip is not { } c)
        {
            return (0, 0, Width, Height);
        }

        return (Math.Max(0, D(c.Left)), Math.Max(0, D(c.Top)), Math.Min(Width, D(c.Right)), Math.Min(Height, D(c.Bottom)));
    }

    private static uint Argb(int colourRef) =>
        0xFF000000u | (uint)(colourRef & 0xFF) << 16 | (uint)(colourRef >> 8 & 0xFF) << 8 | (uint)(colourRef >> 16 & 0xFF);

    private void Set(int x, int y, uint colour, (int Left, int Top, int Right, int Bottom) clip)
    {
        if (x >= clip.Left && x < clip.Right && y >= clip.Top && y < clip.Bottom && !Excluded(x, y))
        {
            _pixels[y * Width + x] = colour;
        }
    }

    private void FillRectangle(int left, int top, int right, int bottom, uint colour, (int, int, int, int) clip)
    {
        for (int y = Math.Min(top, bottom); y < Math.Max(top, bottom); y++)
        {
            for (int x = Math.Min(left, right); x < Math.Max(left, right); x++)
            {
                Set(x, y, colour, clip);
            }
        }
    }

    /// <summary>
    /// Fills polygons by their pixels' centres: alternately (<c>ALTERNATE</c>, as the program sets for arrowheads) or
    /// by winding (non-zero, as TrueType outlines are filled).
    /// </summary>
    private void FillPolygon(IReadOnlyList<(double X, double Y)[]> contours, uint colour,
        (int Left, int Top, int Right, int Bottom) clip, bool winding)
    {
        double minY = double.MaxValue, maxY = double.MinValue;
        foreach (var contour in contours)
        {
            foreach (var (_, y) in contour)
            {
                minY = Math.Min(minY, y);
                maxY = Math.Max(maxY, y);
            }
        }

        if (minY > maxY)
        {
            return;
        }

        var crossings = new List<(double X, int Direction)>();
        int fromRow = Math.Max(clip.Top, (int)Math.Ceiling(minY - 0.5));
        int toRow = Math.Min(clip.Bottom - 1, (int)Math.Floor(maxY - 0.5));
        for (int row = fromRow; row <= toRow; row++)
        {
            double yc = row + 0.5;
            crossings.Clear();
            foreach (var contour in contours)
            {
                for (int i = 0; i < contour.Length; i++)
                {
                    var a = contour[i];
                    var b = contour[(i + 1) % contour.Length];
                    if (a.Y <= yc && yc < b.Y || b.Y <= yc && yc < a.Y)
                    {
                        double x = a.X + (yc - a.Y) * (b.X - a.X) / (b.Y - a.Y);
                        crossings.Add((x, b.Y > a.Y ? 1 : -1));
                    }
                }
            }

            crossings.Sort((p, q) => p.X.CompareTo(q.X));
            int count = 0;
            for (int i = 0; i + 1 < crossings.Count; i++)
            {
                count += winding ? crossings[i].Direction : 1;
                bool inside = winding ? count != 0 : (count & 1) == 1;
                if (!inside)
                {
                    continue;
                }

                // The pixels whose centres fall in [from, to).
                int first = Math.Max(clip.Left, (int)Math.Ceiling(crossings[i].X - 0.5));
                int last = Math.Min(clip.Right, (int)Math.Ceiling(crossings[i + 1].X - 0.5));
                for (int x = first; x < last; x++)
                {
                    if (!Excluded(x, row))
                        _pixels[row * Width + x] = colour;
                }
            }
        }
    }

    /// <summary>A rounded rectangle's outline for <c>RoundRect</c>: the box with each corner a quarter of a w × h ellipse.</summary>
    private static (double X, double Y)[] RoundRectangle(int left, int top, int right, int bottom, double w, double h)
    {
        double rx = Math.Min(w / 2, (right - left) / 2.0), ry = Math.Min(h / 2, (bottom - top) / 2.0);
        const int steps = 12;
        var points = new List<(double, double)>();
        void Corner(double cx, double cy, double from)
        {
            for (int s = 0; s <= steps; s++)
            {
                double angle = from + Math.PI / 2 * s / steps;
                points.Add((cx + rx * Math.Cos(angle), cy - ry * Math.Sin(angle)));
            }
        }

        Corner(right - rx, top + ry, 0);
        Corner(left + rx, top + ry, Math.PI / 2);
        Corner(left + rx, bottom - ry, Math.PI);
        Corner(right - rx, bottom - ry, 3 * Math.PI / 2);
        return points.ToArray();
    }

    /// <summary>A line with a pen of the given width in view units: cosmetic when it maps to a pixel or less.</summary>
    private void Stroke((double X, double Y) a, (double X, double Y) b, int width, uint colour,
        (int Left, int Top, int Right, int Bottom) clip) => StrokePixels(a, b, Math.Max(1, D(width)), colour, clip);

    /// <summary>A line with a pen <paramref name="pen"/> pixels wide: cosmetic when 1.</summary>
    private void StrokePixels((double X, double Y) a, (double X, double Y) b, int pen, uint colour,
        (int Left, int Top, int Right, int Bottom) clip)
    {
        if (pen <= 1)
        {
            StepLine((int)a.X, (int)a.Y, (int)b.X, (int)b.Y, colour, clip);
            return;
        }

        // A geometric pen: the pixels whose centres are within half the width of the segment, so its ends are round.
        double r = pen / 2.0;
        int x0 = Math.Max(clip.Left, (int)Math.Floor(Math.Min(a.X, b.X) - r)), x1 = Math.Min(clip.Right - 1, (int)Math.Ceiling(Math.Max(a.X, b.X) + r));
        int y0 = Math.Max(clip.Top, (int)Math.Floor(Math.Min(a.Y, b.Y) - r)), y1 = Math.Min(clip.Bottom - 1, (int)Math.Ceiling(Math.Max(a.Y, b.Y) + r));
        double dx = b.X - a.X, dy = b.Y - a.Y, length2 = dx * dx + dy * dy;
        for (int y = y0; y <= y1; y++)
        {
            for (int x = x0; x <= x1; x++)
            {
                // Sampled at the pixel's centre, a hair down and right, so a centre exactly on the pen's edge counts
                // on its top and left and not on its bottom and right, as GDI fills the widened line: along y = 10 a
                // 2-wide pen paints rows 9 and 10, and a 3-wide one rows 8 to 10.
                double px = x + 0.5 + 1e-7, py = y + 0.5 + 1e-7;
                double t = length2 == 0 ? 0 : Math.Max(0, Math.Min(1, ((px - a.X) * dx + (py - a.Y) * dy) / length2));
                double ex = a.X + t * dx - px, ey = a.Y + t * dy - py;
                if (ex * ex + ey * ey <= r * r && !Excluded(x, y))
                {
                    _pixels[y * Width + x] = colour;
                }
            }
        }
    }

    /// <summary>A one-pixel line, stepped as Bresenham does, without its last pixel (as <c>LineTo</c> leaves it).</summary>
    private void StepLine(int x0, int y0, int x1, int y1, uint colour, (int, int, int, int) clip)
    {
        int dx = Math.Abs(x1 - x0), sx = x0 < x1 ? 1 : -1;
        int dy = -Math.Abs(y1 - y0), sy = y0 < y1 ? 1 : -1;
        int error = dx + dy;
        while (x0 != x1 || y0 != y1)
        {
            Set(x0, y0, colour, clip);
            int e2 = 2 * error;
            if (e2 >= dy)
            {
                error += dy;
                x0 += sx;
            }

            if (e2 <= dx)
            {
                error += dx;
                y0 += sy;
            }
        }
    }

    /// <summary>
    /// An <c>Arc</c>: anticlockwise round the ellipse in its bounds, from the ray through the start point to the ray
    /// through the end point, as a chain of short lines.
    /// </summary>
    private void StrokeArc(Primitive p, uint colour, (int, int, int, int) clip)
    {
        double left = D(p.X1), top = D(p.Y1), right = D(p.X2), bottom = D(p.Y2);
        double cx = (left + right) / 2, cy = (top + bottom) / 2, rx = (right - left) / 2, ry = (bottom - top) / 2;
        // Angles measured with y up, so anticlockwise on the page is increasing.
        double from = Math.Atan2(-(D(p.Points![1]) - cy), D(p.Points[0]) - cx);
        double to = Math.Atan2(-(D(p.Points[3]) - cy), D(p.Points[2]) - cx);
        if (to <= from)
        {
            to += 2 * Math.PI;
        }

        int steps = Math.Max(4, (int)((to - from) * Math.Max(rx, ry) / 2));
        (double, double) At(double angle) => (cx + rx * Math.Cos(angle), cy - ry * Math.Sin(angle));
        var previous = At(from);
        for (int s = 1; s <= steps; s++)
        {
            var next = At(from + (to - from) * s / steps);
            Stroke(previous, next, p.Width, colour, clip);
            previous = next;
        }
    }

    private void DrawText(TextPlacement text, FontCatalog fonts, uint colour, (int, int, int, int) clip)
    {
        var face = fonts.GetFace(text.Face, text.Bold, text.Italic);
        var size = face.AtHeight(text.Height);
        var outlines = face.Outlines;
        double unit = size.Em / face.UnitsPerEm * Scale; // pixels per font unit
        double baseline = D(text.Y);
        int x = text.X; // the pen, in view units
        var contours = new List<(double X, double Y)[]>();
        foreach (char c in text.Text)
        {
            byte value = FontCatalog.ToWindows1252(c);
            if (outlines != null)
            {
                double origin = D(x);
                foreach (var contour in outlines.Outline(value))
                {
                    var placed = new (double X, double Y)[contour.Length];
                    for (int i = 0; i < contour.Length; i++)
                    {
                        placed[i] = (origin + contour[i].X * unit, baseline - contour[i].Y * unit);
                    }

                    contours.Add(placed);
                }
            }

            x += size.CharWidth(value);
        }

        FillPolygon(contours, colour, clip, winding: true);
        if (text.Underline && outlines != null)
        {
            int thickness = Math.Max(1, (int)Math.Round(outlines.UnderlineThickness * unit));
            int top = (int)Math.Round(baseline - outlines.UnderlinePosition * unit - thickness / 2.0);
            FillRectangle(D(text.X), top, D(x), top + thickness, colour, clip);
        }
    }

    /// <summary>Paints what a metafile draws (<see cref="MetafilePlayer"/>), its view units scaled to pixels.</summary>
    private sealed class MetafileCanvas(ChartRaster raster) : IMetafileCanvas
    {
        private readonly double _scale = raster.Scale;

        private (int, int, int, int) Clip(in MetafileClip c) => (
            Math.Max(0, (int)Math.Round(c.Left * _scale)), Math.Max(0, (int)Math.Round(c.Top * _scale)),
            Math.Min(raster.Width, (int)Math.Round(c.Right * _scale)), Math.Min(raster.Height, (int)Math.Round(c.Bottom * _scale)));

        private (double X, double Y)[] Device((double X, double Y)[] points)
        {
            var device = new (double X, double Y)[points.Length];
            for (int i = 0; i < points.Length; i++)
                device[i] = (points[i].X * _scale, points[i].Y * _scale);
            return device;
        }

        public void Fill(List<(double X, double Y)[]> contours, int colour, bool winding, in MetafileClip clip)
        {
            var device = new List<(double X, double Y)[]>(contours.Count);
            foreach (var contour in contours)
                device.Add(Device(contour));
            raster.FillPolygon(device, Argb(colour), Clip(clip), winding);
        }

        public void Stroke((double X, double Y)[] points, bool closed, double width, int colour, in MetafileClip clip)
        {
            var device = Device(points);
            int pen = Math.Max(1, (int)Math.Round(width * _scale));
            var c = Clip(clip);
            uint argb = Argb(colour);
            for (int i = 0; i + 1 < device.Length; i++)
                raster.StrokePixels(device[i], device[i + 1], pen, argb, c);
            if (closed && device.Length > 2)
                raster.StrokePixels(device[^1], device[0], pen, argb, c);
        }

        public void Text(string text, double[] x, double end, double y, in MetafileFont font, int colour, in MetafileClip clip)
        {
            var face = font.Face;
            var size = font.Size;
            var outlines = face.Outlines;
            if (outlines == null)
                return;
            double unit = size.Em / face.UnitsPerEm * _scale, baseline = y * _scale;
            var contours = new List<(double X, double Y)[]>();
            for (int i = 0; i < text.Length; i++)
            {
                double origin = x[i] * _scale;
                foreach (var contour in outlines.Outline(FontCatalog.ToWindows1252(text[i])))
                {
                    var placed = new (double X, double Y)[contour.Length];
                    for (int k = 0; k < contour.Length; k++)
                        placed[k] = (origin + contour[k].X * unit, baseline - contour[k].Y * unit);
                    contours.Add(placed);
                }
            }

            var c = Clip(clip);
            raster.FillPolygon(contours, Argb(colour), c, winding: true);
            if (font.Underline)
            {
                int thickness = Math.Max(1, (int)Math.Round(outlines.UnderlineThickness * unit));
                int top = (int)Math.Round(baseline - outlines.UnderlinePosition * unit - thickness / 2.0);
                raster.FillRectangle((int)Math.Round(x[0] * _scale), top, (int)Math.Round(end * _scale), top + thickness, Argb(colour), c);
            }
        }

        public void Image(in DrawnImage image, double left, double top, double right, double bottom, in MetafileClip clip) =>
            raster.DrawImage(image, (int)Math.Round(left * _scale), (int)Math.Round(top * _scale),
                (int)Math.Round(right * _scale), (int)Math.Round(bottom * _scale), Clip(clip));
    }
}
