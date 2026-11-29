namespace OrgPlusChartReader.Rendering;

/// <summary>What a drawing primitive is.</summary>
public enum PrimitiveKind : byte
{
    /// <summary>A rectangle filled with <see cref="Primitive.Colour"/> and no outline: a box's fill or a drop shadow.</summary>
    FillRectangle,

    /// <summary>A straight line from (X1, Y1) to (X2, Y2) with a pen <see cref="Primitive.Width"/> wide.</summary>
    Line,

    /// <summary>A string: <see cref="ChartLayout.Texts"/>[<see cref="Primitive.Text"/>].</summary>
    Text,

    /// <summary>A polygon filled with <see cref="Primitive.Colour"/>: an arrowhead, its corners in <see cref="Primitive.Points"/>.</summary>
    Polygon,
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
        LineStyle style = LineStyle.Solid, int text = -1, ClipRectangle? clip = null, int shape = -1,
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
        Text = text;
    }

    public PrimitiveKind Kind { get; }

    /// <summary>The box the primitive belongs to (a box's index in <see cref="Chart.Boxes"/>), or -1.</summary>
    public int Box { get; }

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

    /// <summary>For text, the index into <see cref="ChartLayout.Texts"/>; otherwise -1.</summary>
    public int Text { get; }

    /// <summary>The clip rectangle a line is drawn in, or null.</summary>
    public ClipRectangle? Clip { get; }

    /// <summary>The drawing shape the primitive belongs to (an index in <see cref="Chart.Shapes"/>), or -1.</summary>
    public int Shape { get; }

    /// <summary>The connector the primitive belongs to (an index in <see cref="Chart.Connectors"/>), or -1.</summary>
    public int Connector { get; }

    /// <summary>A polygon's corners, as x, y pairs; null for the other kinds.</summary>
    public int[]? Points { get; }
}

/// <summary>
/// A laid-out chart as the list of primitives the program draws, in the order it draws them (Display.md §10): the
/// title, then the chart from the top-level boxes down. A box is drawn after everything below it: first each of its
/// groups' connecting lines and that group's boxes, then its own shadow, fill, text and border.
/// </summary>
public sealed class ChartDrawing
{
    /// <summary>How far a clip reaches beyond a line's sides and its free ends.</summary>
    private const int Margin = 100;

    private readonly Chart _chart;
    private readonly ChartLayout _layout;
    private readonly List<Primitive> _primitives = new();
    private readonly List<ConnectingLine>[] _linesByGroup;
    private readonly List<int>[] _textsByBox;
    private readonly int[] _frameByGroup;
    private int _shape = -1; // the shape being drawn, which its primitives are tagged with
    private int _connector = -1; // likewise the connector

    public IReadOnlyList<Primitive> Primitives => _primitives;

    private ChartDrawing(Chart chart, ChartLayout layout)
    {
        _chart = chart;
        _layout = layout;
        _linesByGroup = new List<ConnectingLine>[chart.Groups.Length];
        foreach (var line in layout.Lines)
        {
            (_linesByGroup[line.Group] ??= new List<ConnectingLine>()).Add(line);
        }

        _frameByGroup = new int[chart.Groups.Length];
        _frameByGroup.AsSpan().Fill(-1);
        for (int f = 0; f < layout.Frames.Length; f++)
        {
            _frameByGroup[layout.Frames[f].Group] = f;
        }

        _textsByBox = new List<int>[chart.Boxes.Length];
        for (int t = 0; t < layout.Texts.Length; t++)
        {
            int box = layout.Texts[t].Box;
            if (box >= 0)
            {
                (_textsByBox[box] ??= new List<int>()).Add(t);
            }
            else if (layout.Texts[t].Shape < 0)
            {
                _primitives.Add(new Primitive(PrimitiveKind.Text, -1, layout.Texts[t].X, layout.Texts[t].Y, 0, 0, 0,
                    layout.Texts[t].Colour, text: t));
            }
        }
    }

    public static ChartDrawing Draw(Chart chart, ChartLayout layout)
    {
        var drawing = new ChartDrawing(chart ?? throw new ArgumentNullException(nameof(chart)),
            layout ?? throw new ArgumentNullException(nameof(layout)));
        if (chart.RootGroup >= 0)
        {
            drawing.DrawGroup(chart.RootGroup);
        }

        for (int s = 0; s < chart.Shapes.Length; s++)
        {
            drawing.DrawShape(s);
        }

        foreach (var path in layout.Connectors)
        {
            drawing.DrawConnector(path);
        }

        return drawing;
    }

    private void DrawGroup(int group)
    {
        var lines = _linesByGroup[group];
        if (lines != null)
        {
            lines.Sort((a, b) => a.Index != b.Index ? a.Index.CompareTo(b.Index) : a.Layer.CompareTo(b.Layer));
            foreach (var line in lines)
            {
                if (line.Style == LineStyle.None)
                {
                    continue;
                }

                // A line that meets a box is clipped at the box's outline, so its round end stays out of the box;
                // its other end and its sides get the margin.
                ClipRectangle? clip = line.Part switch
                {
                    ConnectingLinePart.Single => new ClipRectangle(line.X1 - Margin, line.Y1, line.X1 + Margin, line.Y2),
                    ConnectingLinePart.Stem or ConnectingLinePart.Rise =>
                        new ClipRectangle(line.X1 - Margin, line.Y1, line.X1 + Margin, line.Y2 + Margin),
                    ConnectingLinePart.Drop => new ClipRectangle(line.X1 - Margin, line.Y1 - Margin, line.X1 + Margin, line.Y2),
                    ConnectingLinePart.Branch => new ClipRectangle(
                        line.X2 > line.X1 ? line.X1 - Margin : line.X2, line.Y1 - Margin,
                        line.X2 > line.X1 ? line.X2 : line.X1 + Margin, line.Y1 + Margin),
                    _ => null,
                };

                Edge(-1, line.X1, line.Y1, line.X2, line.Y2, line.Thickness, line.Colour, line.Style, clip);
            }
        }

        foreach (int box in _chart.Groups[group].Boxes)
        {
            DrawBox(box);
        }

        foreach (int below in _chart.Groups[group].CoManagerChildren)
        {
            DrawGroup(below);
        }

        if (_frameByGroup[group] >= 0)
        {
            // A stack's frame is drawn with its first box's border.
            var frame = _layout.Frames[_frameByGroup[group]];
            var border = _chart.Boxes[_chart.Groups[group].Boxes[0]].Border;
            int outer = ChartLayout.BorderWidths(border.Style).Outer;
            Loop(-1, frame.Left, frame.Top, frame.Right, frame.Bottom, outer, ToColorRef(border.Color), Pattern(border));
        }
    }

    private static LineStyle Pattern(BorderRecord border) =>
        border.LineStyle == LineStyle.Dotted || border.LineStyle == LineStyle.Dashed ? border.LineStyle : LineStyle.Solid;

    private void DrawBox(int b)
    {
        foreach (int group in _chart.Boxes[b].ChildGroups)
        {
            DrawGroup(group);
        }

        var box = _chart.Boxes[b];
        if (box.Type == BoxRecord.BoxType.SilentPosition)
        {
            return; // a silent position isn't drawn
        }

        var p = _layout.Boxes[b];
        int style = _chart.Groups[box.Group].Style;
        bool textList = style == 5; // drawn as text alone
        bool stacked = style == 6; // a fill and text, in its stack's frame
        var (outer, gap, inner) = textList || stacked ? (0, 0, 0) : ChartLayout.BorderWidths(box.Border.Style);
        int borderColour = ToColorRef(box.Border.Color);
        if (!textList && !stacked)
        {
            DrawShadow(b, p, outer);
        }

        if (!box.Record.IsDefaultFill && !textList)
        {
            _primitives.Add(new Primitive(PrimitiveKind.FillRectangle, b, p.OutlineLeft, p.OutlineTop, p.OutlineRight,
                p.OutlineBottom, 0, ToColorRef(box.Record.FillColor)));
        }

        if (_textsByBox[b] != null)
        {
            foreach (int t in _textsByBox[b])
            {
                var text = _layout.Texts[t];
                _primitives.Add(new Primitive(PrimitiveKind.Text, b, text.X, text.Y, 0, 0, 0, text.Colour, text: t));
            }
        }

        if (outer > 0)
        {
            var pattern = Pattern(box.Border);
            Loop(b, p.OutlineLeft, p.OutlineTop, p.OutlineRight, p.OutlineBottom, outer, borderColour, pattern);
            if (inner > 0)
            {
                // The inner line's centre is half of each line and the gap inside the outer line's centre.
                int inset = outer / 2 + gap + inner / 2;
                Loop(b, p.OutlineLeft + inset, p.OutlineTop + inset, p.OutlineRight - inset, p.OutlineBottom - inset,
                    inner, borderColour, pattern);
            }
        }
    }

    /// <summary>
    /// The shadow under a box (Display.md §10): a drop shadow is a filled copy of the outline one unit further out
    /// than its offsets; a block, tapered or flared shadow is n stepped outlines in the shadow colour, nearest first.
    /// </summary>
    private void DrawShadow(int b, BoxPlacement p, int outer) => DrawShadow(b, _chart.Boxes[b].Shadow, p, outer);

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
                _primitives.Add(new Primitive(PrimitiveKind.FillRectangle, b, l + h + sh, t + v + sv, r + h + sh,
                    bottom + v + sv, 0, colour, shape: _shape, connector: _connector));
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
                    Loop(b, l + dx, t + dy, r + dx, bottom + dy, width, raised ? colour : highlight, LineStyle.Solid);
                    Loop(b, l - dx, t - dy, r - dx, bottom - dy, width, raised ? highlight : colour, LineStyle.Solid);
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
                    Loop(b, l + Math.Min(dx, 0), t + Math.Min(dy, 0), r + Math.Max(dx, 0), bottom + Math.Max(dy, 0),
                        width, raised ? colour : highlight, LineStyle.Solid);
                    Loop(b, l - Math.Max(dx, 0), t - Math.Max(dy, 0), r - Math.Min(dx, 0), bottom - Math.Min(dy, 0),
                        width, raised ? highlight : colour, LineStyle.Solid);
                }

                break;
            }

            case ShadowRecord.ShadowType.Outline:
                Loop(b, l + h, t + v, r + h, bottom + v, width, colour, LineStyle.Solid);
                break;
        }
    }

    /// <summary>
    /// A drawing shape (Display.md §10), where the layout placed it. A rectangle's or text box's fill, shadow and
    /// border follow its outline as a box's do. A line is drawn with its own pen or the canvas default, horizontal and vertical lines
    /// through the middle of their stored edges and clipped to their length, free lines corner to corner. Pictures
    /// are a bitmap only.
    /// </summary>
    private void DrawShape(int s)
    {
        _shape = s;
        var shape = _chart.Shapes[s];
        var placed = _layout.Shapes[s];
        int left = placed.Left, top = placed.Top, right = placed.Right, bottom = placed.Bottom;
        switch (shape.Type)
        {
            case ShapeRecord.ShapeType.Rectangle:
            case ShapeRecord.ShapeType.Text:
            {
                var border = shape.Border ?? _chart.DefaultBorder;
                int outer = ChartLayout.BorderWidths(border.Style).Outer;
                var o = _layout.Shapes[s];
                DrawShadow(-1, shape.Shadow, o, outer);
                if (shape.Fill is { IsDefault: false } fill)
                {
                    _primitives.Add(new Primitive(PrimitiveKind.FillRectangle, -1, o.OutlineLeft, o.OutlineTop,
                        o.OutlineRight, o.OutlineBottom, 0, ToColorRef(fill.Color), shape: s));
                }

                for (int t = 0; t < _layout.Texts.Length; t++)
                {
                    if (_layout.Texts[t].Shape == s)
                    {
                        var text = _layout.Texts[t];
                        _primitives.Add(new Primitive(PrimitiveKind.Text, -1, text.X, text.Y, 0, 0, 0, text.Colour, text: t, shape: s));
                    }
                }

                if (outer > 0)
                {
                    Loop(-1, o.OutlineLeft, o.OutlineTop, o.OutlineRight, o.OutlineBottom, outer, ToColorRef(border.Color),
                        Pattern(border));
                }

                break;
            }

            case ShapeRecord.ShapeType.HorizontalLine:
            case ShapeRecord.ShapeType.VerticalLine:
            case ShapeRecord.ShapeType.FreeLine:
                DrawLineShape(shape, left, top, right, bottom);
                break;
        }

        _shape = -1;
    }

    /// <summary>
    /// A connector (Display.md §9): its pieces with its own pen or the canvas default, each piece that meets a box
    /// clipped at the box's edge with the margin beyond, as a connecting line is; the pieces between aren't clipped.
    /// </summary>
    private void DrawConnector(ConnectorPath path)
    {
        _connector = path.Connector;
        var connector = _chart.Connectors[path.Connector];
        var pen = connector.Line ?? _chart.DefaultLine;
        int width = pen?.Thickness ?? 2;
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
            bool first = (end == ArrowRecord.ArrowEnd.Start) != path.Reversed;
            int k = first ? 0 : p.Length - 2, j = first ? 2 : p.Length - 4;
            int tx = p[k], ty = p[k + 1];
            int dx = Math.Sign(p[j] - tx), dy = Math.Sign(p[j + 1] - ty);
            Head(tx, ty, dx, dy, width, colour);
            p[k] += dx * width;
            p[k + 1] += dy * width;
        }

        // Its shadow's copies first, each the whole path moved (a frame's keep the ends on the boxes; Display.md §9).
        if (connector.LineShadow is { } shadow)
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
    /// A line shadow's copies (Display.md §9), as offsets and a colour, in drawing order: one at the offsets for a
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
    /// An arrowhead is a triangle 4.25 × the pen width long and 2.5 × wide each side (the width at least 2), its tip
    /// on the end, and the line stops ⌊2.5 × the pen width⌋ short of that end (Display.md §9).
    /// </summary>
    private void DrawLineShape(ChartShape shape, int left, int top, int right, int bottom)
    {
        var pen = shape.Line ?? _chart.DefaultLine;
        int width = pen?.Thickness ?? 2;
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

            Head(tx, ty, dx, dy, width, colour);
        }

        ClipRectangle? clip = shape.Type switch
        {
            ShapeRecord.ShapeType.HorizontalLine => new ClipRectangle(sx1, sy1 - Margin, sx2, sy2 + Margin),
            ShapeRecord.ShapeType.VerticalLine => new ClipRectangle(sx1 - Margin, sy1, sx2 + Margin, sy2),
            _ => null,
        };
        var pattern = style == LineStyle.Dotted || style == LineStyle.Dashed ? style : LineStyle.Solid;
        if (shape.LineShadow is { } shadow)
        {
            // Copies of the line, clip and all, each moved by its step, drawn first (Display.md §9).
            foreach (var (dx, dy, shade, _) in ShadowSteps(shadow))
            {
                var moved = clip is { } c ? new ClipRectangle(c.Left + dx, c.Top + dy, c.Right + dx, c.Bottom + dy) : (ClipRectangle?)null;
                Edge(-1, sx1 + dx, sy1 + dy, sx2 + dx, sy2 + dy, width, shade, pattern, moved);
            }
        }

        Edge(-1, sx1, sy1, sx2, sy2, width, colour, pattern, clip);
    }

    /// <summary>
    /// An arrowhead: a triangle with its tip at (tx, ty), its base ⌊4.25 × w⌋ back along (dx, dy) (from the tip into
    /// the line) and its corners ⌊2.5 × w⌋ to each side, with w the pen width but at least 2 (Display.md §9).
    /// </summary>
    private void Head(int tx, int ty, double dx, double dy, int width, int colour)
    {
        int head = Math.Max(width, 2);
        // Each offset truncated: exact for horizontal and vertical lines, which are all the samples have.
        // 🟡 On a slope the program rounds a unit differently.
        int bx = tx + (int)(4.25 * head * dx), by = ty + (int)(4.25 * head * dy);
        int wx = (int)(2.5 * head * dy), wy = (int)(2.5 * head * dx);
        var corners = new[] { tx, ty, bx + wx, by - wy, bx - wx, by + wy };
        _primitives.Add(new Primitive(PrimitiveKind.Polygon, -1, tx, ty, 0, 0, 0, colour, shape: _shape, points: corners,
            connector: _connector));
    }

    /// <summary>A rectangle's outline as the box painter draws it: top, right, bottom, then left.</summary>
    private void Loop(int box, int l, int t, int r, int b, int width, int colour, LineStyle style)
    {
        Edge(box, l, t, r, t, width, colour, style);
        Edge(box, r, t, r, b, width, colour, style);
        Edge(box, r, b, l, b, width, colour, style);
        Edge(box, l, b, l, t, width, colour, style);
    }

    /// <summary>
    /// A straight line, solid or patterned (Display.md §9). The line painter draws a dotted or dashed line as one
    /// line per dash, each from the line's start to the dash's end and clipped to the dash, with the unit the pen
    /// width (kept between 2 and 6): a dash is 3 units and a dot 1, each followed by 1 unit off. The pattern stops one
    /// unit short of the end, and a last solid unit closes the line. The pattern runs from the line's left or top
    /// end, whichever way the line goes. The clips reach 100 to the sides, before the start and past the end, so the
    /// round ends stay.
    /// </summary>
    private void Edge(int box, int x1, int y1, int x2, int y2, int width, int colour, LineStyle style,
        ClipRectangle? outer = null)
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

        if (x2 < x1 || y2 < y1)
        {
            // A patterned line is always cut from its left or top end.
            (x1, y1, x2, y2) = (x2, y2, x1, y1);
        }

        int unit = Math.Max(2, Math.Min(6, width));
        int on = style == LineStyle.Dashed ? 3 * unit : unit, period = on + unit;
        int dx = Math.Sign(x2 - x1), dy = Math.Sign(y2 - y1);
        int length = Math.Abs(x2 - x1) + Math.Abs(y2 - y1);
        int stop = length - unit;
        for (int s = 0; s < stop; s += period)
        {
            int end = Math.Min(s + on, stop);
            int from = s == 0 ? -Margin : s;
            _primitives.Add(new Primitive(PrimitiveKind.Line, box, x1, y1, x1 + dx * end, y1 + dy * end, width, colour,
                LineStyle.Solid, clip: Intersect(Band(x1, y1, dx, dy, from, end), outer), shape: _shape, connector: _connector));
        }

        _primitives.Add(new Primitive(PrimitiveKind.Line, box, x1 + dx * stop, y1 + dy * stop, x2, y2, width, colour,
            LineStyle.Solid, clip: Intersect(Band(x1, y1, dx, dy, stop, length + Margin), outer), shape: _shape, connector: _connector));
    }

    /// <summary>
    /// A patterned line on a slope (measured 1 to 12 wide): the unit is the pen width, a dash 3 units and
    /// a dot 1, each followed by 2 off; each piece is drawn on its own, unclipped, its ends placed along the line with
    /// their offsets truncated; once a whole piece no longer fits, the rest of the line is drawn solid.
    /// </summary>
    private void Slope(int box, int x1, int y1, int x2, int y2, int width, int colour, LineStyle style)
    {
        double length = Math.Sqrt((double)(x2 - x1) * (x2 - x1) + (double)(y2 - y1) * (y2 - y1));
        double ux = (x2 - x1) / length, uy = (y2 - y1) / length;
        int unit = Math.Max(1, width);
        int on = style == LineStyle.Dashed ? 3 * unit : unit, period = on + 2 * unit;
        (int, int) At(int along) => (x1 + (int)(along * ux), y1 + (int)(along * uy));
        int done = 0;
        for (int at = 0; at + on <= length; at += period)
        {
            var (ax, ay) = At(at);
            var (bx, by) = At(at + on);
            _primitives.Add(new Primitive(PrimitiveKind.Line, box, ax, ay, bx, by, width, colour, shape: _shape, connector: _connector));
            done = at + on;
        }

        var (cx, cy) = At(done);
        var (ex, ey) = At((int)length); // the end too is placed along the line, a unit short of it on this slope
        if ((cx, cy) != (ex, ey))
        {
            _primitives.Add(new Primitive(PrimitiveKind.Line, box, cx, cy, ex, ey, width, colour, shape: _shape, connector: _connector));
        }
    }

    /// <summary>A dash's clip within the line's own (a connecting line clipped at a box): the program narrows one by the other.</summary>
    private static ClipRectangle Intersect(ClipRectangle a, ClipRectangle? b) => b is { } c
        ? new ClipRectangle(Math.Max(a.Left, c.Left), Math.Max(a.Top, c.Top), Math.Min(a.Right, c.Right), Math.Min(a.Bottom, c.Bottom))
        : a;

    /// <summary>The clip for the part of a line from <paramref name="from"/> to <paramref name="to"/> along it.</summary>
    private static ClipRectangle Band(int x, int y, int dx, int dy, int from, int to) => dx != 0
        ? new ClipRectangle(x + dx * from, y - Margin, x + dx * to, y + Margin)
        : new ClipRectangle(x - Margin, y + dy * from, x + Margin, y + dy * to);

    internal static int ToColorRef(System.Drawing.Color colour) => colour.R | colour.G << 8 | colour.B << 16;
}
