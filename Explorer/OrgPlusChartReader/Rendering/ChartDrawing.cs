using System.Buffers.Binary;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader.Rendering;

/// <summary>What a drawing primitive is.</summary>
public enum PrimitiveKind : byte
{
    /// <summary>A rectangle filled with <see cref="Primitive.Colour"/> and no outline: a box's fill or a drop shadow.</summary>
    FillRectangle,

    /// <summary>A straight line from (X1, Y1) to (X2, Y2) with a pen <see cref="Primitive.Width"/> wide.</summary>
    Line,

    /// <summary>A string: <see cref="ChartDrawing.Texts"/>[<see cref="Primitive.Item"/>].</summary>
    Text,

    /// <summary>
    /// A polygon filled with <see cref="Primitive.Colour"/> and no outline: an arrowhead, or an octagonal box's fill;
    /// its corners in <see cref="Primitive.Points"/>.
    /// </summary>
    Polygon,

    /// <summary>
    /// A rounded box's fill, as <c>RoundRect</c> takes it with a null pen: (X1, Y1) to (X2, Y2) with the right and
    /// bottom one past the outline, and the corners' ellipse's width and height in <see cref="Primitive.Points"/>.
    /// </summary>
    RoundRectangle,

    /// <summary>
    /// A quarter of a rounded box's outline, as <c>Arc</c> takes it: the ellipse's bounds (X1, Y1) to (X2, Y2), and
    /// the start and end points in <see cref="Primitive.Points"/>, drawn anticlockwise with a pen
    /// <see cref="Primitive.Width"/> wide.
    /// </summary>
    Arc,

    /// <summary>An octagonal box's outline: a closed polygon through <see cref="Primitive.Points"/>, with a pen and no fill.</summary>
    PolygonOutline,

    /// <summary>
    /// A bitmap, <see cref="ChartDrawing.Images"/>[<see cref="Primitive.Item"/>], stretched over (X1, Y1) to (X2, Y2)
    /// as <c>StretchDIBits</c> draws it: the whole bitmap, its right and bottom edges one past the last pixel.
    /// </summary>
    Image,

    /// <summary>
    /// A rectangle's outline, as <c>Rectangle</c> draws it with a pen <see cref="Primitive.Width"/> wide and a null
    /// brush: from (X1, Y1) to (X2, Y2), its right and bottom edges one past the outline. A picture's frame.
    /// </summary>
    Rectangle,

    /// <summary>
    /// A metafile picture, <see cref="ChartDrawing.Metafiles"/>[<see cref="Primitive.Item"/>], played over (X1, Y1) to
    /// (X2, Y2) and clipped to it, as the program shows it on screen. The program doesn't print metafiles, so a
    /// drawing made to match its print has none of these (docs/rendering/shapes.md#pictures).
    /// </summary>
    Metafile,
}

/// <summary>A clip rectangle in page view units, as <c>IntersectClipRect</c> takes it.</summary>
public readonly struct ClipRectangle
{
    public ClipRectangle(int left, int top, int right, int bottom)
    {
        Left = Math.Min(left, right);
        Top = Math.Min(top, bottom);
        Right = Math.Max(left, right);
        Bottom = Math.Max(top, bottom);
    }

    public int Left { get; }
    public int Top { get; }
    public int Right { get; }
    public int Bottom { get; }
}

/// <summary>
/// One thing the program draws, in page view units. A filled rectangle runs from (X1, Y1) to (X2, Y2) as its left, top,
/// right and bottom; a line runs from (X1, Y1) to (X2, Y2), centred on those points, with GDI's round ends, and is
/// only drawn inside <see cref="Clip"/> when it has one.
/// </summary>
public readonly struct Primitive
{
    public Primitive(PrimitiveKind kind, int box, int x1, int y1, int x2, int y2, int width, int colour,
        LineStyle style = LineStyle.Solid, int item = -1, ClipRectangle? clip = null, int shape = -1,
        int[]? points = null, int connector = -1)
    {
        Connector = connector;
        Shape = shape;
        Points = points;
        Clip = clip;
        Kind = kind;
        Box = box;
        X1 = x1;
        Y1 = y1;
        X2 = x2;
        Y2 = y2;
        Width = width;
        Colour = colour;
        Style = style;
        Item = item;
    }

    public PrimitiveKind Kind { get; }

    /// <summary>The box the primitive belongs to (a box's index in <see cref="Chart.Boxes"/>), or -1.</summary>
    public int Box { get; init; }

    public int X1 { get; }
    public int Y1 { get; }
    public int X2 { get; }
    public int Y2 { get; }

    /// <summary>A line's pen width in view units.</summary>
    public int Width { get; }

    /// <summary>The fill or pen colour as a Windows COLORREF (0x00BBGGRR).</summary>
    public int Colour { get; }

    /// <summary>A line's style. The program prints a dotted or dashed line as many short solid lines.</summary>
    public LineStyle Style { get; }

    /// <summary>For text, the index into <see cref="ChartDrawing.Texts"/>; for an image, into
    /// <see cref="ChartDrawing.Images"/>; otherwise -1.</summary>
    public int Item { get; }

    /// <summary>The clip rectangle a line is drawn in, or null.</summary>
    public ClipRectangle? Clip { get; }

    /// <summary>The drawing shape the primitive belongs to (an index in <see cref="Chart.Shapes"/>), or -1.</summary>
    public int Shape { get; }

    /// <summary>The connector the primitive belongs to (an index in <see cref="Chart.Connectors"/>), or -1.</summary>
    public int Connector { get; }

    /// <summary>A polygon's corners, as x, y pairs; a rounded rectangle's corner size; an arc's start and end; null for the other kinds.</summary>
    public int[]? Points { get; }

    /// <summary>
    /// A rectangle the primitive isn't drawn in, as <c>ExcludeClipRect</c> takes it, or null: the box a shadow is
    /// drawn under (docs/rendering/drawing.md#shadows).
    /// </summary>
    public ClipRectangle? Exclude { get; init; }
}

/// <summary>
/// A laid-out chart as the list of primitives the program draws, in the order it draws them when it prints
/// (docs/rendering/drawing.md#order): the title, the shadows of the drawing shapes and connectors, the groups'
/// shadows, the shapes and connectors, then the groups' lines and boxes.
/// </summary>
public sealed partial class ChartDrawing
{
    /// <summary>How far a clip reaches beyond a line's sides and its free ends.</summary>
    private const int Margin = 100;

    private readonly Chart _chart;
    private readonly ChartLayout _layout;
    // The primitives are gathered in a list kept per thread from one drawing to the next, then copied out at their
    // exact count, so a drawing allocates its primitives once (docs/library.md#performance).
    [ThreadStatic]
    private static List<Primitive>? t_gathered;

    private const int MostKept = 4096;
    private List<Primitive> _primitives;
    private Primitive[] _drawn = [];
    private int _shape = -1; // the shape being drawn, which its primitives are tagged with
    private int _connector = -1; // likewise the connector
    private Part _part; // which of a shape's or connector's primitives this pass draws

    /// <summary>The parts of a drawing shape or connector a pass of the page painter draws.</summary>
    private enum Part : byte
    {
        Pictures,
        Shadow,
        Body,
    }

    /// <summary>The layout drawn.</summary>
    public ChartLayout Layout => _layout;

    /// <summary>The primitives, in the order the program draws them.</summary>
    public IReadOnlyList<Primitive> Primitives => _drawn;

    /// <summary>The strings the text primitives draw, by <see cref="Primitive.Item"/>.</summary>
    public TextPlacement[] Texts { get; private set; } = [];

    /// <summary>The bitmaps the image primitives draw, by <see cref="Primitive.Item"/>.</summary>
    public DrawnImage[] Images { get; private set; } = [];

    private List<DrawnImage>? _images;

    /// <summary>The metafiles the metafile primitives play, by <see cref="Primitive.Item"/>.</summary>
    public DrawnMetafile[] Metafiles { get; private set; } = [];

    private List<DrawnMetafile>? _metafiles;
    private bool _printed; // drawn as the program prints, so without metafiles

    /// <summary>
    /// Paints the drawing at <paramref name="dpi"/> pixels per inch by GDI's rules (docs/rendering/rasterising.md):
    /// every page across, as wide as <see cref="ChartLayout.PagesAcross"/> pages and as tall as one.
    /// </summary>
    public ChartRaster Rasterize(double dpi = 96) => ChartRaster.Render(this, dpi);

    /// <summary>Paints the drawing as <see cref="Rasterize"/> does and encodes it as a PNG.</summary>
    public byte[] ToPng(double dpi = 96) => Rasterize(dpi).ToPng();

    /// <summary>
    /// Writes the drawing to <paramref name="output"/> as an SVG document in UTF-8, in view units, with text that
    /// can be selected (docs/library.md#svg).
    /// </summary>
    public void WriteSvg(Stream output) => ChartSvg.Write(this, output);

    /// <summary>The drawing as an SVG document, as <see cref="WriteSvg"/> writes it.</summary>
    public string ToSvg() => ChartSvg.ToSvg(this);

    private ChartDrawing(Chart chart, ChartLayout layout)
    {
        _chart = chart;
        _layout = layout;
        _groups = layout.Groups;
        _primitives = t_gathered ?? new List<Primitive>();
        t_gathered = null; // a drawing started while this one runs gets its own
    }

    /// <summary>
    /// Draws a chart as the program prints it over <paramref name="area"/>, in page view units, by the page painter's
    /// passes (<c>0x4AB1FA</c>): the title; the chart frame's shadow; each drawing shape's and connector's shadow; the
    /// groups' shadows; the chart frame; the shapes and connectors; then the groups' second shadows, lines and boxes.
    /// Picture shapes (types 6 and 8) are drawn in a pass of their own after the title, before everything else
    /// (docs/rendering/shapes.md#pictures).
    /// </summary>
    internal static ChartDrawing Draw(ChartLayout layout, in Bounds area, bool printed)
    {
        ArgumentNullException.ThrowIfNull(layout);
        if (layout.IsReused)
            throw new InvalidOperationException("The layout's storage was given to another layout.");
        var drawing = new ChartDrawing(layout.Chart, layout) { _printed = printed };
        drawing.PaintTitle(layout.Pages, layout.Read.Title, area);
        drawing._part = Part.Pictures;
        for (int s = 0; s < layout.Chart.Shapes.Length; s++)
            drawing.DrawShape(s);
        var read = layout.Read;
        if (read.Frame.ShadowType != 0)
            drawing.PaintFrame(layout.Pages, Walk.Shadows);
        drawing._part = Part.Shadow;
        drawing.DrawShapesAndConnectors();
        Group? top = (uint)read.Root < (uint)read.Groups.Length ? read.Groups[read.Root] : null;
        if (top != null)
            drawing.PaintShadows(top, layout.Pages.AnchorX, layout.Pages.AnchorY, area);
        if (read.Frame.ShadowType is > 4 and < 9)
            drawing.PaintFrame(layout.Pages, Walk.SecondShadows);
        drawing.PaintFrame(layout.Pages, Walk.Chart);
        drawing._part = Part.Body;
        drawing.DrawShapesAndConnectors();
        if (top != null)
            drawing.PaintRest(top, layout.Pages.AnchorX, layout.Pages.AnchorY, area);
        drawing.Finish();
        return drawing;
    }

    private void DrawShapesAndConnectors()
    {
        for (int s = 0; s < _chart.Shapes.Length; s++)
            DrawShape(s);
        foreach (var path in _layout.Connectors)
            DrawConnector(path);
    }

    private bool Shadows => _part == Part.Shadow;

    private bool Bodies => _part == Part.Body;

    /// <summary>
    /// A border's pattern: its line style when dotted or dashed; border style 3 is always dashed
    /// (docs/format/records/0x0053-border.md#border-style).
    /// </summary>
    private static LineStyle Pattern(BorderRecord border) =>
        (int)border.Style == 3 ? LineStyle.Dashed : IsPatterned(border.LineStyle) ? border.LineStyle : LineStyle.Solid;

    internal const double OctagonCorner = 0.2;

    /// <summary>
    /// The size of a shaped box's corner (the program's <c>0x42D580</c>): the shorter side × the factor (at most
    /// 0.4), truncated, then rounded up to even. A rounded corner's ellipse is twice it; an octagon's cut is it.
    /// </summary>
    internal static int Corner(int width, int height, double factor)
    {
        int size = (int)(Math.Min(Math.Abs(width), Math.Abs(height)) * Math.Min(factor, 0.4));
        return size % 2 != 0 ? size + 1 : size;
    }

    /// <summary>A shape's fill, or a drop shadow, over its outline from (l, t) to (r, b).</summary>
    private void Fill(int box, int l, int t, int r, int b, int colour) =>
        _primitives.Add(new Primitive(PrimitiveKind.FillRectangle, box, l, t, r, b, 0, colour, shape: _shape, connector: _connector));

    /// <summary>An octagon's corners, from the top of its left edge clockwise and back: each corner cut <see cref="Corner"/> along both edges.</summary>
    private static int[] Octagon(int l, int t, int r, int b, double ratio = OctagonCorner)
    {
        int c = Corner(r - l, b - t, ratio);
        return new[] { l, t + c, l + c, t, r - c, t, r, t + c, r, b - c, r - c, b, l + c, b, l, b - c, l, t + c };
    }

    /// <summary>
    /// The shadow under a shape (docs/rendering/drawing.md): a drop shadow is a filled copy of the outline one unit further out
    /// than its offsets; a block, tapered or flared shadow is n stepped outlines in the shadow colour, nearest first.
    /// </summary>
    private void DrawShadow(int b, ShadowRecord? shadow, BoxPlacement p, int outer)
    {
        if (shadow == null)
        {
            return;
        }

        int h = shadow.OffsetX, v = shadow.OffsetY;
        int sh = Math.Sign(h), sv = Math.Sign(v);
        int n = Math.Max(Math.Abs(h), Math.Abs(v));
        int colour = ToColorRef(shadow.Color);
        int width = Math.Max(outer, 1);
        int l = p.OutlineLeft, t = p.OutlineTop, r = p.OutlineRight, bottom = p.OutlineBottom;
        switch (shadow.Type)
        {
            case ShadowRecord.ShadowType.Drop:
                Fill(b, l + h + sh, t + v + sv, r + h + sh, bottom + v + sv, colour);
                break;
            case ShadowRecord.ShadowType.Block:
                for (int k = 1; k <= n; k++)
                {
                    int dx = k * h / n, dy = k * v / n;
                    Loop(b, l + dx, t + dy, r + dx, bottom + dy, width, colour, LineStyle.Solid);
                }

                break;
            case ShadowRecord.ShadowType.Tapered:
                for (int k = 1; k <= n; k++)
                {
                    int dx = k * Math.Abs(h) / n, dy = k * v / n;
                    Loop(b, l + dx, t + dy, r - dx, bottom + dy, width, colour, LineStyle.Solid);
                }

                break;
            case ShadowRecord.ShadowType.Flared:
                for (int k = 1; k <= n; k++)
                {
                    int dx = k * Math.Abs(h) / n, dy = k * v / n;
                    Loop(b, l - dx, t + dy, r + dx, bottom + dy, width, colour, LineStyle.Solid);
                }

                break;
            case ShadowRecord.ShadowType.Raised:
            case ShadowRecord.ShadowType.Sunken:
            {
                // n outlines moved towards the offsets and n away, each step's offsets truncated: the shadow colour
                // towards them for raised, the highlight for sunken.
                bool raised = shadow.Type == ShadowRecord.ShadowType.Raised;
                int highlight = ToColorRef(shadow.HighlightColor);
                for (int k = 1; k <= n; k++)
                {
                    int dx = k * h / n, dy = k * v / n;
                    int towards = raised ? colour : highlight, away = raised ? highlight : colour;
                    Loop(b, l + dx, t + dy, r + dx, bottom + dy, width, towards, LineStyle.Solid);
                    Loop(b, l - dx, t - dy, r - dx, bottom - dy, width, away, LineStyle.Solid);
                }

                break;
            }

            case ShadowRecord.ShadowType.RaisedFrame:
            case ShadowRecord.ShadowType.SunkenFrame:
            {
                // n outlines grown by each step on the sides the offsets point to, and n grown on the other sides.
                bool raised = shadow.Type == ShadowRecord.ShadowType.RaisedFrame;
                int highlight = ToColorRef(shadow.HighlightColor);
                for (int k = 1; k <= n; k++)
                {
                    int dx = k * h / n, dy = k * v / n;
                    int towards = raised ? colour : highlight, away = raised ? highlight : colour;
                    Loop(b, l + Math.Min(dx, 0), t + Math.Min(dy, 0), r + Math.Max(dx, 0), bottom + Math.Max(dy, 0), width, towards, LineStyle.Solid);
                    Loop(b, l - Math.Max(dx, 0), t - Math.Max(dy, 0), r - Math.Min(dx, 0), bottom - Math.Min(dy, 0), width, away, LineStyle.Solid);
                }

                break;
            }

            case ShadowRecord.ShadowType.Outline:
                Loop(b, l + h, t + v, r + h, bottom + v, width, colour, LineStyle.Solid);
                break;
        }
    }

    /// <summary>
    /// A drawing shape (docs/rendering/shapes.md), where the layout placed it. A rectangle's or text box's fill, shadow and
    /// border follow its outline as a box's do. A line is drawn with its own pen or the canvas default, horizontal and vertical lines
    /// through the middle of their stored edges and clipped to their length, free lines corner to corner. Pictures
    /// are a bitmap only.
    /// </summary>
    private void DrawShape(int s)
    {
        if (_layout.HiddenShapes.Length > s && _layout.HiddenShapes[s])
        {
            return; // wholly off the page (docs/rendering/shapes.md)
        }

        var shape = _chart.Shapes[s];
        bool picture = shape.Type is ShapeRecord.ShapeType.BitmapPicture or ShapeRecord.ShapeType.DataPicture;
        if (picture != (_part == Part.Pictures))
            return;
        _shape = s;
        var placed = _layout.Shapes[s];
        int left = placed.Left, top = placed.Top, right = placed.Right, bottom = placed.Bottom;
        switch (shape.Type)
        {
            case ShapeRecord.ShapeType.Rectangle:
            case ShapeRecord.ShapeType.Text:
            {
                var border = shape.Border ?? _chart.DefaultBorder;
                int outer = ChartLayout.ShapeOuter(shape, border);
                var o = _layout.Shapes[s];
                if (Shadows)
                {
                    DrawShadow(-1, shape.Shadow, o, outer);
                    break;
                }

                if (shape.Fill is { IsDefault: false } fill)
                {
                    _primitives.Add(new Primitive(PrimitiveKind.FillRectangle, -1, o.OutlineLeft, o.OutlineTop,
                        o.OutlineRight, o.OutlineBottom, 0, ToColorRef(fill.Color), shape: s));
                }

                if (outer > 0)
                {
                    Loop(-1, o.OutlineLeft, o.OutlineTop, o.OutlineRight, o.OutlineBottom, outer, ToColorRef(border.Color),
                        Pattern(border));
                }

                for (int t = 0; t < _layout.Texts.Length; t++)
                {
                    if (_layout.Texts[t].Shape == s)
                    {
                        var text = _layout.Texts[t];
                        var texts = _groupTexts ??= [];
                        texts.Add(text);
                        _primitives.Add(new Primitive(PrimitiveKind.Text, -1, text.X, text.Y, 0, 0, 0, text.Colour,
                            item: texts.Count - 1, shape: s));
                    }
                }

                break;
            }

            case ShapeRecord.ShapeType.HorizontalLine:
            case ShapeRecord.ShapeType.VerticalLine:
            case ShapeRecord.ShapeType.FreeLine:
                DrawLineShape(shape, left, top, right, bottom);
                break;

            // A picture shape is its picture alone (0x45D075, 0x45CD20), over the shape's rectangle less the inset a
            // text shape's text has (its +0x3C). On a screen a rounded or octagonal shape clips it; into a metafile
            // nothing does.
            case ShapeRecord.ShapeType.BitmapPicture or ShapeRecord.ShapeType.DataPicture when shape.Picture != null:
            {
                const int inset = ChartLayout.ShapeInset;
                DrawPicture(shape.Picture, left + inset, top + inset, right - inset, bottom - inset, null);
                break;
            }
        }

        _shape = -1;
    }

    /// <summary>
    /// A picture stretched over (<paramref name="l"/>, <paramref name="t"/>) to (<paramref name="r"/>,
    /// <paramref name="b"/>), as the program prints it (docs/rendering/shapes.md#pictures). A bitmap is drawn a band
    /// at a time (<c>0x46246D</c>); a packed bitmap whole (<c>0x4622A3</c>); a metafile isn't drawn into a metafile
    /// (<c>0x4620B0</c>).
    /// </summary>
    private void DrawPicture(ChartPicture picture, int l, int t, int r, int b, ClipRectangle? clip)
    {
        switch (picture.Format)
        {
            case PictureFormat.PackedBitmap:
            {
                var data = picture.Data;
                if (data.Length < 40)
                    return;
                // The pixels start after a colour table of 2, 16 or 256 entries by the bit count alone, whatever
                // biClrUsed says (0x4622A3).
                int bits = BinaryPrimitives.ReadUInt16LittleEndian(data.Span[14..]);
                int at = Math.Min(40 + 4 * (bits switch { 1 => 2, 4 => 16, 8 => 256, _ => 0 }), data.Length);
                Image(new DrawnImage(data, data[at..], picture.Width, picture.Height), l, t, r, b, clip);
                break;
            }

            case PictureFormat.Metafile when !_printed:
            {
                // On screen the program plays the metafile over the rectangle, clipped to it (0x4620B0); into the
                // metafile it prints to, it draws nothing.
                var metafiles = _metafiles ??= [];
                metafiles.Add(new DrawnMetafile(picture.Data, picture.Width, picture.Height));
                _primitives.Add(new Primitive(PrimitiveKind.Metafile, -1, l, t, r, b, 0, 0, item: metafiles.Count - 1,
                    clip: clip, shape: _shape));
                break;
            }

            case PictureFormat.Bitmap:
            {
                // Each band is as tall as its share of the rows so far, less what is drawn: at least 1, and no more
                // than is left, the last taking the rest.
                int height = b - t, total = picture.Height, drawn = 0, rows = 0;
                if (total == 0)
                    return;
                var info = picture.Data;
                int width = info.Length >= 8 ? BinaryPrimitives.ReadInt32LittleEndian(info.Span[4..]) : 0;
                for (int k = 0; k < picture.Bands.Count; k++)
                {
                    var band = picture.Bands[k];
                    int h = height * (band.Rows + rows) / total - drawn;
                    if (h == 0)
                        h = 1;
                    if (height - drawn < h)
                        h = height - drawn;
                    if (k == picture.Bands.Count - 1)
                        h = height - drawn;
                    Image(new DrawnImage(info, band.Pixels, width, band.Rows), l, t + drawn, r, t + drawn + h, clip);
                    drawn += h;
                    rows += band.Rows;
                }

                break;
            }
        }
    }

    private void Image(DrawnImage image, int l, int t, int r, int b, ClipRectangle? clip)
    {
        var images = _images ??= [];
        images.Add(image);
        _primitives.Add(new Primitive(PrimitiveKind.Image, -1, l, t, r, b, 0, 0, item: images.Count - 1, clip: clip,
            shape: _shape));
    }

    /// <summary>
    /// A connector (docs/rendering/connectors.md): its pieces with its own pen or the canvas default, each piece that meets a box
    /// clipped at the box's edge with the margin beyond, as a connecting line is; the pieces between aren't clipped.
    /// </summary>
    private void DrawConnector(ConnectorPath path)
    {
        _connector = path.Connector;
        var connector = _chart.Connectors[path.Connector];
        var pen = connector.Line ?? _chart.DefaultLine;
        int width = PenWidth(pen);
        int colour = pen != null ? ToColorRef(pen.Color) : 0;
        var style = pen?.Style ?? LineStyle.Solid;
        if (style == LineStyle.None)
        {
            return;
        }

        var pattern = style == LineStyle.Dotted || style == LineStyle.Dashed ? style : LineStyle.Solid;
        var p = (int[])path.Points.Clone();
        int pieces = p.Length / 2 - 1;

        // Arrowheads at the stored start (end 0) and end (end 1): the line stops a pen width short of a headed end.
        foreach (var end in connector.Arrows)
        {
            bool first = (end == ArrowRecord.ArrowEnd.Start) != (path.Reversed != path.HeadsSwapped);
            int k = first ? 0 : p.Length - 2, j = first ? 2 : p.Length - 4;
            int tx = p[k], ty = p[k + 1];
            int dx = Math.Sign(p[j] - tx), dy = Math.Sign(p[j + 1] - ty);
            if (Shadows && connector.LineShadow is { } headShadow)
            {
                // The shadow's copies of the head, moved as the line's end is (a frame's not along the end's piece).
                foreach (var (sx, sy, shade, frame) in ShadowSteps(headShadow))
                {
                    int hx = tx + (frame && dx != 0 ? 0 : sx), hy = ty + (frame && dy != 0 ? 0 : sy);
                    Head(hx, hy, hx + dx, hy + dy, false, width, shade);
                }
            }

            if (Bodies)
                Head(tx, ty, tx + dx, ty + dy, false, width, colour);
            p[k] += dx * width;
            p[k + 1] += dy * width;
        }

        // Its shadow's copies in the shadow pass, each the whole path moved (a frame's keep the ends on the boxes;
        // docs/rendering/connectors.md).
        if (Shadows && connector.LineShadow is { } shadow)
        {
            foreach (var (dx, dy, shade, frame) in ShadowSteps(shadow))
            {
                var q = new int[p.Length];
                for (int i = 0; i < p.Length; i += 2)
                {
                    bool end = frame && (i == 0 || i == p.Length - 2);
                    int along = i == 0 ? 2 : p.Length - 4; // the neighbouring point, along the end's piece
                    bool vertical = end && p[i] == p[along];
                    q[i] = p[i] + (end && !vertical ? 0 : dx);
                    q[i + 1] = p[i + 1] + (end && vertical ? 0 : dy);
                }

                DrawPath(q, shade);
            }
        }

        if (Bodies)
            DrawPath(p, colour);
        _connector = -1;

        void DrawPath(int[] points, int stroke)
        {
            for (int i = 0; i < pieces; i++)
            {
                DrawPiece(points, i, stroke);
            }
        }

        void DrawPiece(int[] p, int i, int colour)
        {
            int x1 = p[2 * i], y1 = p[2 * i + 1], x2 = p[2 * i + 2], y2 = p[2 * i + 3];
            bool atStart = i == 0, atEnd = i == pieces - 1;
            ClipRectangle? clip = null;
            if (atStart || atEnd)
            {
                // From the box's edge (an end on a box) to the margin past the other end.
                int lo, hi;
                if (x1 == x2)
                {
                    lo = atStart ? y1 : y1 < y2 ? y1 - Margin : y1 + Margin;
                    hi = atEnd ? y2 : y2 > y1 ? y2 + Margin : y2 - Margin;
                    clip = new ClipRectangle(x1 - Margin, lo, x1 + Margin, hi);
                }
                else
                {
                    lo = atStart ? x1 : x1 < x2 ? x1 - Margin : x1 + Margin;
                    hi = atEnd ? x2 : x2 > x1 ? x2 + Margin : x2 - Margin;
                    clip = new ClipRectangle(lo, y1 - Margin, hi, y1 + Margin);
                }
            }

            Edge(-1, x1, y1, x2, y2, width, colour, pattern, clip);
        }
    }

    /// <summary>
    /// A line shadow's copies (docs/rendering/connecting-lines.md), as offsets and a colour, in drawing order: one at the offsets for a
    /// drop, tapered, flared, raised, sunken or outline shadow; for a block, a step at a time up to the offsets (k/n of
    /// them, truncated, n the larger); for a raised frame those steps in the shadow colour, then the steps the other
    /// way in the second colour, swapped for a sunken frame. <c>Frame</c> says the copies keep the ends on boxes.
    /// </summary>
    internal static IEnumerable<(int Dx, int Dy, int Colour, bool Frame)> ShadowSteps(ShadowRecord shadow)
    {
        int h = shadow.OffsetX, v = shadow.OffsetY;
        int n = Math.Max(1, Math.Max(Math.Abs(h), Math.Abs(v)));
        int dark = ToColorRef(shadow.Color), light = ToColorRef(shadow.HighlightColor);
        switch (shadow.Type)
        {
            case ShadowRecord.ShadowType.Block:
                for (int k = 1; k <= n; k++)
                {
                    yield return (k * h / n, k * v / n, dark, false);
                }

                break;
            case ShadowRecord.ShadowType.RaisedFrame:
            case ShadowRecord.ShadowType.SunkenFrame:
                bool raised = shadow.Type == ShadowRecord.ShadowType.RaisedFrame;
                for (int k = 1; k <= n; k++)
                {
                    yield return (k * h / n, k * v / n, raised ? dark : light, true);
                }

                for (int k = 1; k <= n; k++)
                {
                    yield return (-k * h / n, -k * v / n, raised ? light : dark, true);
                }

                break;
            default:
                yield return (h, v, dark, false);
                break;
        }
    }

    /// <summary>
    /// A drawn line: a horizontal one at its top + half the pen width, from its left to its right, a vertical one at
    /// its left + half the pen width, from its top down, each clipped to its length with the margin to the sides; a
    /// free line from its top left to its bottom right (diagonal flag 0) or bottom left to top right (1), unclipped.
    /// An arrowhead is a triangle whose corners are 5 pen widths from its tip, 30° either side (see <see cref="Head"/>), its tip
    /// on the end, and the line stops ⌊2.5 × the pen width⌋ short of that end (docs/rendering/connecting-lines.md).
    /// </summary>
    private void DrawLineShape(ChartShape shape, int left, int top, int right, int bottom)
    {
        var pen = shape.Line ?? _chart.DefaultLine;
        int width = PenWidth(pen);
        int colour = pen != null ? ToColorRef(pen.Color) : 0;
        var style = pen?.Style ?? LineStyle.Solid;
        if (style == LineStyle.None)
        {
            return;
        }

        int x1, y1, x2, y2;
        switch (shape.Type)
        {
            case ShapeRecord.ShapeType.HorizontalLine:
                (x1, y1, x2, y2) = (left, top + width / 2, right, top + width / 2);
                break;
            case ShapeRecord.ShapeType.VerticalLine:
                (x1, y1, x2, y2) = (left + width / 2, top, left + width / 2, bottom);
                break;
            default:
                (x1, y1, x2, y2) = shape.Record.DiagonalDirection == 1 ? (left, bottom, right, top) : (left, top, right, bottom);
                break;
        }

        double length = Math.Sqrt((double)(x2 - x1) * (x2 - x1) + (double)(y2 - y1) * (y2 - y1));
        double ux = length > 0 ? (x2 - x1) / length : 0, uy = length > 0 ? (y2 - y1) / length : 0;
        int sx1 = x1, sy1 = y1, sx2 = x2, sy2 = y2;
        int back = (int)(2.5 * width);
        foreach (var end in shape.Arrows)
        {
            bool start = end == ArrowRecord.ArrowEnd.Start;
            int tx = start ? x1 : x2, ty = start ? y1 : y2;
            double dx = start ? ux : -ux, dy = start ? uy : -uy; // from the tip into the line
            if (start)
            {
                (sx1, sy1) = (x1 + (int)(back * dx), y1 + (int)(back * dy));
            }
            else
            {
                (sx2, sy2) = (x2 + (int)(back * dx), y2 + (int)(back * dy));
            }

            if (Shadows && shape.LineShadow is { } headShadow)
            {
                foreach (var (sx, sy, shade, _) in ShadowSteps(headShadow))
                {
                    Head(x1 + sx, y1 + sy, x2 + sx, y2 + sy, !start, width, shade); // the shadow's copies, moved as the line is
                }
            }

            if (Bodies)
                Head(x1, y1, x2, y2, !start, width, colour);
        }

        ClipRectangle? clip = shape.Type switch
        {
            ShapeRecord.ShapeType.HorizontalLine => new ClipRectangle(sx1, sy1 - Margin, sx2, sy2 + Margin),
            ShapeRecord.ShapeType.VerticalLine => new ClipRectangle(sx1 - Margin, sy1, sx2 + Margin, sy2),
            _ => null,
        };
        var pattern = style == LineStyle.Dotted || style == LineStyle.Dashed ? style : LineStyle.Solid;
        if (Shadows && shape.LineShadow is { } shadow)
        {
            // Copies of the line, clip and all, each moved by its step, in the shadow pass (docs/rendering/connecting-lines.md).
            foreach (var (dx, dy, shade, _) in ShadowSteps(shadow))
            {
                var moved = clip is { } c ? new ClipRectangle(c.Left + dx, c.Top + dy, c.Right + dx, c.Bottom + dy) : (ClipRectangle?)null;
                Edge(-1, sx1 + dx, sy1 + dy, sx2 + dx, sy2 + dy, width, shade, pattern, moved);
            }
        }

        if (Bodies)
            Edge(-1, sx1, sy1, sx2, sy2, width, colour, pattern, clip);
    }

    /// <summary>
    /// An arrowhead on the line from (x1, y1) to (x2, y2), at its start or its end, as the program's <c>0x458126</c>
    /// draws it (docs/rendering/connecting-lines.md): with w the pen width but at least 2, a triangle whose two corners are 5w from the tip,
    /// at the angle asin(⌊5w/2⌋ / 5w) (30° for even w) either side of the line, each offset truncated. Listed tip, then
    /// the corner on the line's angle + that, then the one on the angle − that, the line's angle being
    /// atan2(y2 − y1, x1 − x2).
    /// </summary>
    private void Head(int x1, int y1, int x2, int y2, bool atEnd, int width, int colour)
    {
        int w = Math.Max(width, 2), length = 5 * w;
        double spread = Math.Asin((double)(5 * w / 2) / length);
        double angle = Math.Atan2(y2 - y1, x1 - x2);
        int ax = Truncate(Math.Cos(angle + spread) * length), ay = Truncate(Math.Sin(angle + spread) * length);
        int bx = Truncate(Math.Cos(angle - spread) * length), by = Truncate(Math.Sin(angle - spread) * length);
        var corners = atEnd
            ? new[] { x2, y2, x2 + ax, y2 - ay, x2 + bx, y2 - by }
            : new[] { x1, y1, x1 - ax, y1 + ay, x1 - bx, y1 + by };
        _primitives.Add(new Primitive(PrimitiveKind.Polygon, -1, corners[0], corners[1], 0, 0, 0, colour, shape: _shape,
            points: corners, connector: _connector));
    }

    /// <summary>
    /// Truncated towards zero, as the program's <c>_ftol</c> does; a value within 1e-9 of a whole number is taken as
    /// it, since the program works in the FPU's extended precision, where sin 210° × 10 is −5 and not −4.999….
    /// </summary>
    private static int Truncate(double value)
    {
        double whole = Math.Round(value);
        return Math.Abs(value - whole) < 1e-9 ? (int)whole : (int)value;
    }

    /// <summary>
    /// A rectangle's outline as the box painter draws it: top, right, bottom, then left. A double border's lines share
    /// one <paramref name="unit"/> of pattern; its outer line, the inner line <paramref name="inset"/> inside it, draws each
    /// patterned side's first <paramref name="inset"/> as a line of its own, so its pattern starts level with the inner
    /// line's (docs/rendering/drawing.md#border).
    /// </summary>
    private void Loop(int box, int l, int t, int r, int b, int width, int colour, LineStyle style,
        int unit = 0, int inset = 0)
    {
        if (inset > 0 && IsPatterned(style))
        {
            Edge(box, l, t, l + inset, t, width, colour, style, exact: Exact.Start, unit: unit);
            Edge(box, l + inset, t, r, t, width, colour, style, exact: Exact.End, unit: unit);
            Edge(box, r, t, r, t + inset, width, colour, style, exact: Exact.Start, unit: unit);
            Edge(box, r, t + inset, r, b, width, colour, style, exact: Exact.End, unit: unit);
            Edge(box, l, b, l + inset, b, width, colour, style, exact: Exact.Start, unit: unit);
            Edge(box, l + inset, b, r, b, width, colour, style, exact: Exact.End, unit: unit);
            Edge(box, l, t, l, t + inset, width, colour, style, exact: Exact.Start, unit: unit);
            Edge(box, l, t + inset, l, b, width, colour, style, exact: Exact.End, unit: unit);
            return;
        }

        Edge(box, l, t, r, t, width, colour, style, unit: unit);
        Edge(box, r, t, r, b, width, colour, style, unit: unit);
        Edge(box, r, b, l, b, width, colour, style, unit: unit);
        Edge(box, l, b, l, t, width, colour, style, unit: unit);
    }

    private static bool IsPatterned(LineStyle style) => style == LineStyle.Dotted || style == LineStyle.Dashed;

    /// <summary>A pattern's unit: the pen's width, kept between 2 and 6 (docs/rendering/connecting-lines.md#line-patterns).</summary>
    private static int PatternUnit(int width) => Math.Max(2, Math.Min(6, width));

    /// <summary>Which ends of a patterned line the line painter clips exactly, its flag bits 1 and 2.</summary>
    [Flags]
    private enum Exact
    {
        None = 0,
        Start = 1,
        End = 2,
        Both = Start | End,
    }

    /// <summary>
    /// A rounded outline (docs/rendering/drawing.md): four quarter arcs of a circle <paramref name="d"/> across, then the four
    /// straight edges between them. Solid edges run from one arc's end to a unit or two short of the next; a dotted or
    /// dashed outline draws each arc solid in a clip on its corner, and each edge patterned a unit clear of the arcs.
    /// </summary>
    private void Rounded(int box, int l, int t, int r, int b, int width, int colour, LineStyle style, int d, int unit = 0)
    {
        int h = d / 2;
        bool patterned = style == LineStyle.Dotted || style == LineStyle.Dashed;
        void Arc(int x1, int y1, int x2, int y2, int[] ends, ClipRectangle clip) =>
            _primitives.Add(new Primitive(PrimitiveKind.Arc, box, x1, y1, x2, y2, width, colour, points: ends,
                clip: patterned ? clip : null, shape: _shape, connector: _connector));
        Arc(l, t, l + d, t + d, new[] { l + h, t, l, t + h }, new ClipRectangle(l - Margin, t - Margin, l + h, t + h));
        Arc(r - d, t, r, t + d, new[] { r, t + h - 1, r - h, t }, new ClipRectangle(r - h, t - Margin, r + Margin, t + h - 1));
        Arc(l, b - d, l + d, b, new[] { l, b - h, l + h, b }, new ClipRectangle(l - Margin, b - h, l + h, b + Margin));
        Arc(r - d, b - d, r, b, new[] { r - h, b, r, b - h }, new ClipRectangle(r - h, b - h, r + Margin, b + Margin));
        if (!patterned)
        {
            Edge(box, r - h, t, l + h - 1, t, width, colour, style);
            Edge(box, r, b - h, r, t + h - 2, width, colour, style);
            Edge(box, r - h, b, l + h - 1, b, width, colour, style);
            Edge(box, l, b - h, l, t + h - 1, width, colour, style);
            return;
        }

        unit = PatternUnit(unit > 0 ? unit : width);
        Edge(box, l + h, t, r - h, t, width, colour, style, unit: unit, trim: true);
        Edge(box, r, t + h, r, b - h, width, colour, style, unit: unit, trim: true);
        Edge(box, l + h, b, r - h, b, width, colour, style, unit: unit, trim: true);
        Edge(box, l, t + h, l, b - h, width, colour, style, unit: unit, trim: true);
    }

    /// <summary>No offset given to <see cref="OctagonLoop"/>.</summary>
    private const int NoOffset = int.MinValue;

    /// <summary>
    /// An octagonal outline (docs/rendering/drawing.md): one polygon with a null brush; a dotted or dashed one is drawn side by
    /// side, each cut corner solid in a clip on its corner and each straight edge patterned a unit clear of them.
    /// </summary>
    /// <param name="offset">How much further along the patterned edges start than the outline's own corners, before or
    /// after them, or <see cref="NoOffset"/> to work it out from <paramref name="inset"/>: where a double border's inner
    /// line's edges start (<c>0x42E3B4</c>).</param>
    private void OctagonLoop(int box, int l, int t, int r, int b, int width, int colour, LineStyle style, int unit = 0, int inset = 0,
        double ratio = OctagonCorner, int offset = NoOffset)
    {
        var points = Octagon(l, t, r, b, ratio);
        if (style != LineStyle.Dotted && style != LineStyle.Dashed)
        {
            _primitives.Add(new Primitive(PrimitiveKind.PolygonOutline, box, l, t, r, b, width, colour, points: points,
                shape: _shape, connector: _connector));
            return;
        }

        int c = points[1] - t;
        unit = PatternUnit(unit > 0 ? unit : width);
        // A double border's outer line runs its pattern level with the inner line's, back to its own corners
        // (docs/rendering/drawing.md#border).
        int from = offset != NoOffset ? c + offset + unit
            : inset > 0 ? inset + Corner(r - l - 2 * inset, b - t - 2 * inset, ratio) + unit : c + unit;
        if (from != c + unit)
        {
            // Each edge's run between its corner and where the pattern starts, with both ends exact: the program's
            // offset is negative when the inner line's corner starts nearer the box's corner.
            int to = from - unit;
            Edge(box, l + c, t, l + to, t, width, colour, style, exact: Exact.Both, unit: unit);
            Edge(box, r, t + c, r, t + to, width, colour, style, exact: Exact.Both, unit: unit);
            Edge(box, l + c, b, l + to, b, width, colour, style, exact: Exact.Both, unit: unit);
            Edge(box, l, t + c, l, t + to, width, colour, style, exact: Exact.Both, unit: unit);
        }

        void Cut(int x1, int y1, int x2, int y2, ClipRectangle clip) =>
            _primitives.Add(new Primitive(PrimitiveKind.Line, box, x1, y1, x2, y2, width, colour, clip: clip,
                shape: _shape, connector: _connector));
        Cut(l, t + c, l + c, t, new ClipRectangle(l - Margin, t - Margin, l + c, t + c));
        Edge(box, l + from - unit, t, r - c, t, width, colour, style, unit: unit, trim: true);
        Cut(r - c, t, r, t + c, new ClipRectangle(r - c, t - Margin, r + Margin, t + c));
        Edge(box, r, t + from - unit, r, b - c, width, colour, style, unit: unit, trim: true);
        Cut(r, b - c, r - c, b, new ClipRectangle(r - c, b - c, r + Margin, b + Margin));
        Edge(box, l + from - unit, b, r - c, b, width, colour, style, unit: unit, trim: true);
        Cut(l + c, b, l, b - c, new ClipRectangle(l - Margin, b - c, l + c, b + Margin));
        Edge(box, l, t + from - unit, l, b - c, width, colour, style, unit: unit, trim: true);
    }

    /// <summary>
    /// A straight line, solid or patterned (docs/rendering/connecting-lines.md). The line painter draws a dotted or dashed line as one
    /// line per dash, each from the line's start to the dash's end and clipped to the dash, with the unit the pen
    /// width (kept between 2 and 6): a dash is 3 units and a dot 1, each followed by 1 unit off. The pattern stops one
    /// unit short of the end, and a last solid unit closes the line. The pattern runs from the line's left or top
    /// end, whichever way the line goes. The clips reach 100 to the sides, before the start and past the end, so the
    /// round ends stay.
    /// </summary>
    /// <param name="trim">Whether the pattern starts a unit after the start and stops a unit before the end, both
    /// then exact, as a shaped box's edges are drawn (<c>0x42C754</c>'s last argument but one). The line's direction
    /// is taken from its ends before they are moved.</param>
    private void Edge(int box, int x1, int y1, int x2, int y2, int width, int colour, LineStyle style,
        ClipRectangle? outer = null, Exact exact = Exact.None, int unit = 0, bool trim = false)
    {
        if (style != LineStyle.Dotted && style != LineStyle.Dashed)
        {
            _primitives.Add(new Primitive(PrimitiveKind.Line, box, x1, y1, x2, y2, width, colour, style, clip: outer, shape: _shape, connector: _connector));
            return;
        }

        if (x1 != x2 && y1 != y2)
        {
            Slope(box, x1, y1, x2, y2, width, colour, style);
            return;
        }

        // The painter takes a line with equal x ends as upright, even one of no length.
        int dx = x1 == x2 ? 0 : 1, dy = 1 - dx;
        if (x2 < x1 || y2 < y1)
        {
            // A patterned line is always cut from its left or top end.
            (x1, y1, x2, y2) = (x2, y2, x1, y1);
        }

        unit = PatternUnit(unit > 0 ? unit : width);
        if (trim)
        {
            (x1, y1, x2, y2) = (x1 + dx * unit, y1 + dy * unit, x2 - dx * unit, y2 - dy * unit);
            exact = Exact.Both;
        }

        int on = style == LineStyle.Dashed ? 3 * unit : unit, period = on + unit;
        int length = x2 - x1 + y2 - y1;
        int stop = length - unit;
        if (stop <= 0)
        {
            // Too short for a dash: drawn whole, clipped only at an exact end, and one past it across
            // (docs/rendering/connecting-lines.md#line-patterns).
            bool startExact = (exact & Exact.Start) != 0 || outer is { } o && (dx != 0 ? o.Left == x1 : o.Top == y1);
            bool endExact = (exact & Exact.End) != 0 || outer is { } e && (dx != 0 ? e.Right == x2 : e.Bottom == y2);
            var whole = startExact ? Intersect(Band(x1, y1, dx, dy, 0, length + (endExact ? 0 : Margin)), outer)
                : endExact ? Band(x1, y1, dx, dy, -Margin, length + Math.Abs(dx))
                : outer;
            _primitives.Add(new Primitive(PrimitiveKind.Line, box, x1, y1, x2, y2, width, colour, LineStyle.Solid, clip: whole, shape: _shape, connector: _connector));
            return;
        }

        for (int s = 0; s < stop; s += period)
        {
            int end = Math.Min(s + on, stop);
            int from = s == 0 && (exact & Exact.Start) == 0 ? -Margin : s; // a shaped box's edges are clipped to their length
            _primitives.Add(new Primitive(PrimitiveKind.Line, box, x1, y1, x1 + dx * end, y1 + dy * end, width, colour,
                LineStyle.Solid, clip: Intersect(Band(x1, y1, dx, dy, from, end), outer), shape: _shape, connector: _connector));
        }

        _primitives.Add(new Primitive(PrimitiveKind.Line, box, x1 + dx * stop, y1 + dy * stop, x2, y2, width, colour,
            LineStyle.Solid, clip: Intersect(Band(x1, y1, dx, dy, stop, length + ((exact & Exact.End) != 0 ? 0 : Margin)), outer), shape: _shape, connector: _connector));
    }

    /// <summary>
    /// A patterned line on a slope, as the program's line painter (<c>0x42C754</c>) draws it: with w the pen width, a
    /// dot w long or a dash 3w, each followed by 2w off, along a line of length L truncated to n. Each piece's ends are
    /// placed along the line with their offsets truncated. A piece is started only while n less the piece (less 3 when
    /// w is under 3) is beyond where it would start, and the line is ended once a gap runs past that. Then one more
    /// line runs from where the pen is, the next piece's start or the last piece's end, to n along the line, even if
    /// that is no length at all (docs/rendering/connecting-lines.md).
    /// </summary>
    private void Slope(int box, int x1, int y1, int x2, int y2, int width, int colour, LineStyle style)
    {
        double length = Math.Sqrt((double)(x2 - x1) * (x2 - x1) + (double)(y2 - y1) * (y2 - y1));
        double ux = (x2 - x1) / length, uy = (y2 - y1) / length;
        int unit = Math.Max(1, width);
        int on = style == LineStyle.Dashed ? 3 * unit : unit, off = 2 * unit;
        int whole = (int)length, keep = unit < 3 ? 3 : on;
        (int, int) At(int along) => (x1 + (int)(along * ux), y1 + (int)(along * uy));
        var (cx, cy) = (x1, y1);
        int at = 0;
        while (whole - keep > at)
        {
            at += on;
            var (ex, ey) = At(at);
            _primitives.Add(new Primitive(PrimitiveKind.Line, box, cx, cy, ex, ey, width, colour, shape: _shape, connector: _connector));
            (cx, cy) = (ex, ey);
            at += off;
            if (whole - keep < at)
            {
                break;
            }

            (cx, cy) = At(at);
        }

        var (fx, fy) = At(whole);
        _primitives.Add(new Primitive(PrimitiveKind.Line, box, cx, cy, fx, fy, width, colour, shape: _shape, connector: _connector));
    }

    /// <summary>A dash's clip within the line's own (a connecting line clipped at a box): the program narrows one by the other.</summary>
    private static ClipRectangle Intersect(ClipRectangle a, ClipRectangle? b) => b is { } c
        ? new ClipRectangle(Math.Max(a.Left, c.Left), Math.Max(a.Top, c.Top), Math.Min(a.Right, c.Right), Math.Min(a.Bottom, c.Bottom))
        : a;

    /// <summary>The clip for the part of a line from <paramref name="from"/> to <paramref name="to"/> along it.</summary>
    private static ClipRectangle Band(int x, int y, int dx, int dy, int from, int to) => dx != 0
        ? new ClipRectangle(x + dx * from, y - Margin, x + dx * to, y + Margin)
        : new ClipRectangle(x - Margin, y + dy * from, x + Margin, y + dy * to);

    /// <summary>
    /// The pen a drawn line or connector is drawn with: its thickness rounded down to even, at least 1 and at most 12
    /// (docs/rendering/shapes.md). A group's connecting lines take their thickness as it is.
    /// </summary>
    internal static int PenWidth(LineRecord? line)
    {
        int thickness = line?.Thickness ?? 2;
        return thickness < 2 ? 1 : Math.Min(12, thickness & ~1);
    }

    internal static int ToColorRef(System.Drawing.Color colour) => colour.R | colour.G << 8 | colour.B << 16;
}
