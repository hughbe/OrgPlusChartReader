namespace OrgPlusChartReader.Rendering;

/// <summary>What a drawing primitive is.</summary>
public enum PrimitiveKind : byte
{
    /// <summary>A rectangle filled with <see cref="Primitive.Colour"/> and no outline: a box's fill or a drop shadow.</summary>
    FillRectangle,

    /// <summary>A straight line from (X1, Y1) to (X2, Y2) with a pen <see cref="Primitive.Width"/> wide.</summary>
    Line,

    /// <summary>A string: <see cref="ChartDrawing.Texts"/>[<see cref="Primitive.Text"/>].</summary>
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

    /// <summary>For text, the index into <see cref="ChartDrawing.Texts"/>; otherwise -1.</summary>
    public int Text { get; }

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
/// A laid-out chart as the list of primitives the program draws, in the order it draws them (docs/rendering/drawing.md): the
/// title, then the chart from the top-level boxes down. A box is drawn after everything below it: first each of its
/// groups' connecting lines and that group's boxes, then its own shadow, fill, text and border.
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
    private Primitive[] _drawn = Array.Empty<Primitive>();
    private readonly List<ConnectingLine>[] _linesByGroup;
    private readonly List<int>[] _textsByBox;
    private readonly int[] _frameByGroup;
    private int _shape = -1; // the shape being drawn, which its primitives are tagged with
    private int _connector = -1; // likewise the connector
    private BorderRecord.BoxShape _boxShape; // the shape of the box being drawn, which its fill and outlines follow

    public IReadOnlyList<Primitive> Primitives => _drawn;

    /// <summary>The strings the text primitives draw, by <see cref="Primitive.Text"/>.</summary>
    public TextPlacement[] Texts { get; private set; } = [];

    private ChartDrawing(Chart chart, ChartLayout layout)
    {
        _chart = chart;
        _layout = layout;
        Texts = layout.Texts;
        _primitives = t_gathered ?? new List<Primitive>();
        t_gathered = null; // a drawing started while this one runs gets its own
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

        var gathered = drawing._primitives;
        drawing._drawn = gathered.ToArray();
        drawing._primitives = null!;
        if (gathered.Capacity <= MostKept)
        {
            gathered.Clear();
            t_gathered = gathered;
        }

        return drawing;
    }

    private void DrawGroup(int group)
    {
        if (_frameByGroup[group] >= 0)
        {
            // A stack's frame has its first box's shadow, under everything in it.
            var frame = _layout.Frames[_frameByGroup[group]];
            var border = _chart.Boxes[_chart.Groups[group].Boxes[0]].Border;
            DrawShadow(-1, _chart.Boxes[_chart.Groups[group].Boxes[0]].Shadow,
                new BoxPlacement(frame.Left, frame.Top, frame.Right, frame.Bottom, frame.Left, frame.Top, frame.Right, frame.Bottom),
                ChartLayout.BorderWidths(border.Style).Outer);
        }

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
                    ConnectingLinePart.Link => new ClipRectangle(Math.Min(line.X1, line.X2), line.Y1 - Margin, Math.Max(line.X1, line.X2), line.Y1 + Margin),
                    // From the box's side to the margin beyond the line, away from the box.
                    ConnectingLinePart.Branch => new ClipRectangle(
                        line.BoxLeft ? Math.Min(line.X2, line.X1 + Margin) : line.X1 - Margin, line.Y1 - Margin,
                        line.BoxLeft ? Math.Max(line.X2, line.X1 + Margin) : line.X2, line.Y1 + Margin),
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
            var (outer, gap, inner) = ChartLayout.BorderWidths(border.Style);
            int top = frame.Top, colour = ToColorRef(border.Color);
            var cuts = frame.Cuts;
            for (int c = 0; cuts != null && c < cuts.Length; c += 2)
            {
                // Hidden boxes cut the frame in pieces, with a hairline down its middle across each cut
                // (docs/rendering/drawing.md#hidden-boxes).
                FramePiece(frame, top, cuts[c], outer, gap, inner, colour, Pattern(border));
                int x = (frame.Left + frame.Right + outer % 2) / 2; // the middle of the frame's rectangle, its lines ⌊o/2⌋ and ⌈o/2⌉ in
                Edge(-1, x, cuts[c] + outer - outer / 2, x, cuts[c + 1] - outer / 2, 0, colour, LineStyle.Solid);
                top = cuts[c + 1];
            }

            FramePiece(frame, top, frame.Bottom, outer, gap, inner, colour, Pattern(border));
        }
    }

    /// <summary>A stack's frame, or a piece of it from <paramref name="top"/> to <paramref name="bottom"/>.</summary>
    private void FramePiece(GroupFrame frame, int top, int bottom, int outer, int gap, int inner, int colour, LineStyle pattern)
    {
        Loop(-1, frame.Left, top, frame.Right, bottom, outer, colour, pattern);
        if (inner > 0)
        {
            // A double border's inner line, as a box's is drawn.
            int inset = outer / 2 + gap + inner / 2;
            Loop(-1, frame.Left + inset, top + inset, frame.Right - inset, bottom - inset, inner, colour, pattern);
        }
    }

    /// <summary>
    /// A border's pattern: its line style when dotted or dashed; border style 3 is always dashed
    /// (docs/format/records/0x0053-border.md#border-style).
    /// </summary>
    private static LineStyle Pattern(BorderRecord border) =>
        (int)border.Style == 3 ? LineStyle.Dashed : IsPatterned(border.LineStyle) ? border.LineStyle : LineStyle.Solid;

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

        var p = _layout.DrawnBox(b);
        if (box.Record.IsHidden)
        {
            // Nor is a hidden box, but for the hairline under its own part when it encloses a group
            // (docs/rendering/drawing.md#hidden-boxes).
            if (p.Divider != int.MinValue && !Encloses33(b))
            {
                Edge(b, p.DividerLeft, p.Divider, p.DividerRight, p.Divider, 1, ToColorRef(box.Border.Color), LineStyle.Solid);
            }

            return;
        }

        if (p.OutlineTop > p.OutlineBottom)
        {
            // A frame drawn upside down fills and borders the span between its lines (docs/rendering/text.md#lines-outside-the-markers).
            p = new BoxPlacement(p.Left, p.Bottom, p.Right, p.Top, p.OutlineLeft, p.OutlineBottom, p.OutlineRight, p.OutlineTop,
                p.Divider, p.OwnBottom, p.DividerLeft, p.DividerRight);
        }

        int style = _chart.Groups[box.Group].LaidOutStyle;
        bool textList = ChartLayout.IsTextListStyle(style) && p.Divider == int.MinValue; // drawn as text alone
        // A fill and text, in its stack's frame or its parent's box, unless it encloses a group itself; but a box of a
        // style 33 group is drawn with its border, ⌊o/2⌋ inside its rectangle (docs/rendering/lists-and-stacks.md#style-33).
        bool bordered33 = style == 33 && !_chart.Groups[box.Group].IsAssistant && (p.Divider == int.MinValue || !Encloses33(b))
            && box.ChildGroups.Count > 0 && _chart.Groups[box.Group].Boxes.Count == 1;
        bool stacked = ChartLayout.IsStackStyle(style) && p.Divider == int.MinValue && !bordered33;
        var (outer, gap, inner) = textList || stacked ? (0, 0, 0) : ChartLayout.BorderWidths(box.Border.Style);
        bool encloses33 = p.Divider != int.MinValue && Encloses33(b);
        _boxShape = textList || stacked || (p.Divider != int.MinValue && !encloses33) ? BorderRecord.BoxShape.Rectangle : box.Border.Shape;
        if (bordered33)
        {
            // Its outline is its rectangle less half its outer width, the larger half on the right and bottom.
            // One enclosing a style 19 group keeps its outline, down to its own part.
            p = p.Divider != int.MinValue
                ? new BoxPlacement(p.Left, p.Top, p.Right, p.Bottom, p.OutlineLeft, p.OutlineTop, p.OutlineRight,
                    p.OwnBottom - (outer - outer / 2), p.Divider, p.OwnBottom, p.DividerLeft, p.DividerRight)
                : new BoxPlacement(p.Left, p.Top, p.Right, p.Bottom, p.OutlineLeft + outer / 2, p.OutlineTop + outer / 2,
                    p.OutlineRight - (outer - outer / 2), p.OutlineBottom - (outer - outer / 2));
        }
        else if (encloses33)
        {
            // A box enclosing a style 33 group is drawn as a box of its own width, centred, down to its own part; only
            // the divider spans the enclosure (docs/rendering/lists-and-stacks.md#style-33).
            DrawDivider33(b, p);
            p = new BoxPlacement(p.Left, p.Top, p.Right, p.OwnBottom, p.OutlineLeft, p.OutlineTop, p.OutlineRight,
                p.Divider - (outer - outer / 2), p.Divider, p.OwnBottom);
        }

        int borderColour = ToColorRef(box.Border.Color);
        if (!textList && !stacked && outer > 0)
        {
            DrawShadow(b, p, outer, gap, inner); // a box with no border has no shadow (docs/rendering/drawing.md#shadows)
        }

        // A text list's box is never filled, even one enclosing a group (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
        if (!box.Record.IsDefaultFill && !ChartLayout.IsTextListStyle(style))
        {
            // A box enclosing a style 19 group fills only its own part, down to the larger half of its outer width
            // above its own rectangle's bottom (docs/rendering/lists-and-stacks.md#enclosed-stacks).
            // A shadow's room below shortens it too.
            var room = ChartLayout.ShadowRoom(box.Shadow);
            int fillBottom = p.Divider != int.MinValue ? p.OwnBottom - (outer - outer / 2) - room.Bottom : p.OutlineBottom;
            // One with no border, whose shadow takes no room in the layout, keeps that room inside its fill at the sides.
            int fillLeft = p.OutlineLeft, fillRight = p.OutlineRight;
            if (p.Divider != int.MinValue && outer == 0)
            {
                fillLeft += room.Left;
                fillRight -= room.Right;
            }

            Fill(b, outer, fillLeft, p.OutlineTop, fillRight, fillBottom, ToColorRef(box.Record.FillColor));
        }

        // A box of a style 33 group shows no text (docs/rendering/lists-and-stacks.md#style-33).
        if (_textsByBox[b] != null && !bordered33)
        {
            foreach (int t in _textsByBox[b])
            {
                var text = _layout.Texts[t];
                _primitives.Add(new Primitive(PrimitiveKind.Text, b, text.X, text.Y, 0, 0, 0, text.Colour, text: t));
            }
        }

        // The lines inside it between its fields, after its text (docs/rendering/drawing.md#lines-inside-boxes).
        if (!bordered33)
        {
            foreach (var rule in _layout.Rules)
            {
                if (rule.Box == b)
                {
                    Edge(b, rule.X1, rule.Y1, rule.X2, rule.Y2, 1, borderColour, LineStyle.Solid,
                        new ClipRectangle(rule.ClipLeft, rule.ClipTop, rule.ClipRight, rule.ClipBottom));
                }
            }
        }

        if (bordered33 && outer == 0)
        {
            // Its border is drawn even when it has no width.
            Loop(b, p.OutlineLeft, p.OutlineTop, p.OutlineRight, p.OutlineBottom, 0, borderColour, Pattern(box.Border));
        }

        if (outer > 0)
        {
            var pattern = Pattern(box.Border);
            if (inner == 0)
            {
                Loop(b, p.OutlineLeft, p.OutlineTop, p.OutlineRight, p.OutlineBottom, outer, borderColour, pattern);
            }
            else
            {
                // The inner line's centre is half of each line and the gap inside the outer line's centre. A rounded
                // box's inner line is drawn first, and its outer line's corners are the inner's, grown by that.
                // A pattern's unit is the wider line's (docs/rendering/drawing.md#double-borders).
                int inset = outer / 2 + gap + inner / 2, unit = PatternUnit(Math.Max(outer, inner));
                int l = p.OutlineLeft + inset, t = p.OutlineTop + inset, r = p.OutlineRight - inset, bottom = p.OutlineBottom - inset;
                if (_boxShape == BorderRecord.BoxShape.Rounded)
                {
                    int diameter = 2 * Corner(r - l, bottom - t, RoundedCorner);
                    Loop(b, l, t, r, bottom, inner, borderColour, pattern, unit: unit);
                    Loop(b, p.OutlineLeft, p.OutlineTop, p.OutlineRight, p.OutlineBottom, outer, borderColour, pattern,
                        diameter + 2 * inset, unit);
                }
                else
                {
                    Loop(b, p.OutlineLeft, p.OutlineTop, p.OutlineRight, p.OutlineBottom, outer, borderColour, pattern,
                        unit: unit, inset: inset);
                    Loop(b, l, t, r, bottom, inner, borderColour, pattern, unit: unit);
                }
            }
        }

        if (p.Divider != int.MinValue && !encloses33)
        {
            // The hairline under its own part, across the innermost line of its border: one to the right for a
            // hairline border (docs/rendering/lists-and-stacks.md#enclosed-stacks).
            Edge(b, p.DividerLeft, p.Divider, p.DividerRight, p.Divider, 1, borderColour, LineStyle.Solid);
        }

        _boxShape = BorderRecord.BoxShape.Rectangle;
    }

    /// <summary>
    /// Under a box enclosing a style 33 group, the divider across the enclosure, in the group's line pen
    /// (docs/rendering/lists-and-stacks.md#style-33).
    /// </summary>
    private void DrawDivider33(int box, in BoxPlacement p)
    {
        foreach (int group in _chart.Boxes[box].ChildGroups)
        {
            if (_chart.Groups[group].LaidOutStyle == 33 && !_chart.Groups[group].IsAssistant)
            {
                var pens = new ChartLayout.GroupPens(_chart, _chart.Groups[group]);
                Edge(box, p.DividerLeft, p.Divider, p.DividerRight, p.Divider,
                    pens.Thickness, pens.Colour, LineStyle.Solid);
                return;
            }
        }
    }

    /// <summary>Whether a box encloses a group of the Org Plus style 33 of boxes other than assistants.</summary>
    private bool Encloses33(int box)
    {
        foreach (int group in _chart.Boxes[box].ChildGroups)
        {
            if (_chart.Groups[group].LaidOutStyle == 33 && !_chart.Groups[group].IsAssistant)
            {
                return true;
            }
        }

        return false;
    }

    internal const double RoundedCorner = 0.25, OctagonCorner = 0.2;

    /// <summary>
    /// The size of a shaped box's corner (the program's <c>0x42D580</c>): the shorter side × the factor (at most
    /// 0.4), truncated, then rounded up to even. A rounded corner's ellipse is twice it; an octagon's cut is it.
    /// </summary>
    internal static int Corner(int width, int height, double factor)
    {
        int size = (int)(Math.Min(Math.Abs(width), Math.Abs(height)) * Math.Min(factor, 0.4));
        return size % 2 != 0 ? size + 1 : size;
    }

    /// <summary>
    /// A box's fill, or a drop shadow, over its outline from (l, t) to (r, b): a rectangle, a rounded rectangle whose
    /// corners are sized from the outline grown by half the border's outer width each side, or an octagon cut from
    /// the outline.
    /// </summary>
    private void Fill(int box, int outer, int l, int t, int r, int b, int colour)
    {
        switch (_boxShape)
        {
            case BorderRecord.BoxShape.Rounded:
                int diameter = 2 * Corner(r - l + outer, b - t + outer, RoundedCorner);
                _primitives.Add(new Primitive(PrimitiveKind.RoundRectangle, box, l, t, r + 1, b + 1, 0, colour,
                    points: new[] { diameter, diameter }, shape: _shape, connector: _connector));
                break;
            case BorderRecord.BoxShape.Octagon:
                _primitives.Add(new Primitive(PrimitiveKind.Polygon, box, l, t, r, b, 0, colour,
                    points: Octagon(l, t, r, b), shape: _shape, connector: _connector));
                break;
            default:
                _primitives.Add(new Primitive(PrimitiveKind.FillRectangle, box, l, t, r, b, 0, colour, shape: _shape,
                    connector: _connector));
                break;
        }
    }

    /// <summary>An octagon's corners, from the top of its left edge clockwise and back: each corner cut <see cref="Corner"/> along both edges.</summary>
    private static int[] Octagon(int l, int t, int r, int b, double ratio = OctagonCorner)
    {
        int c = Corner(r - l, b - t, ratio);
        return new[] { l, t + c, l + c, t, r - c, t, r, t + c, r, b - c, r - c, b, l + c, b, l, b - c, l, t + c };
    }

    /// <summary>
    /// The shadow under a box (docs/rendering/drawing.md): a drop shadow is a filled copy of the outline one unit further out
    /// than its offsets; a block, tapered or flared shadow is n stepped outlines in the shadow colour, nearest first.
    /// </summary>
    private void DrawShadow(int b, BoxPlacement p, int outer, int gap, int inner) =>
        DrawShadow(b, _chart.Boxes[b].Shadow, p, outer, gap, inner);

    private void DrawShadow(int b, ShadowRecord? shadow, BoxPlacement p, int outer, int gap = 0, int inner = 0)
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
                Fill(b, outer, l + h + sh, t + v + sv, r + h + sh, bottom + v + sv, colour);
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
                    BorderOutline(b, l + dx, t + dy, r + dx, bottom + dy, width, gap, inner, towards, towards);
                    BorderOutline(b, l - dx, t - dy, r - dx, bottom - dy, width, gap, inner, away, away);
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
                    BorderOutline(b, l + Math.Min(dx, 0), t + Math.Min(dy, 0), r + Math.Max(dx, 0), bottom + Math.Max(dy, 0),
                        width, gap, inner, towards, towards);
                    BorderOutline(b, l - Math.Max(dx, 0), t - Math.Max(dy, 0), r - Math.Min(dx, 0), bottom - Math.Min(dy, 0),
                        width, gap, inner, away, away);
                }

                break;
            }

            case ShadowRecord.ShadowType.Outline:
                BorderOutline(b, l + h, t + v, r + h, bottom + v, width, gap, inner, colour, ToColorRef(shadow.HighlightColor));
                break;
        }
    }

    /// <summary>
    /// One of a shadow's outlines as the box's border is drawn: for a double border, its inner line too, in
    /// <paramref name="innerColour"/>, a rounded box's outer corners grown from the inner line's
    /// (docs/rendering/drawing.md#shadows).
    /// </summary>
    private void BorderOutline(int b, int l, int t, int r, int bottom, int outer, int gap, int inner, int colour, int innerColour)
    {
        if (inner == 0)
        {
            Loop(b, l, t, r, bottom, outer, colour, LineStyle.Solid);
            return;
        }

        int inset = outer / 2 + gap + inner / 2;
        if (_boxShape == BorderRecord.BoxShape.Rounded)
        {
            int diameter = 2 * Corner(r - l - 2 * inset, bottom - t - 2 * inset, RoundedCorner);
            Loop(b, l + inset, t + inset, r - inset, bottom - inset, inner, innerColour, LineStyle.Solid);
            Loop(b, l, t, r, bottom, outer, colour, LineStyle.Solid, diameter + 2 * inset);
            return;
        }

        Loop(b, l, t, r, bottom, outer, colour, LineStyle.Solid);
        Loop(b, l + inset, t + inset, r - inset, bottom - inset, inner, innerColour, LineStyle.Solid);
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
                int outer = ChartLayout.ShapeOuter(shape, border);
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
            if (connector.LineShadow is { } headShadow)
            {
                // The shadow's copies of the head, moved as the line's end is (a frame's not along the end's piece).
                foreach (var (sx, sy, shade, frame) in ShadowSteps(headShadow))
                {
                    int hx = tx + (frame && dx != 0 ? 0 : sx), hy = ty + (frame && dy != 0 ? 0 : sy);
                    Head(hx, hy, hx + dx, hy + dy, false, width, shade);
                }
            }

            Head(tx, ty, tx + dx, ty + dy, false, width, colour);
            p[k] += dx * width;
            p[k + 1] += dy * width;
        }

        // Its shadow's copies first, each the whole path moved (a frame's keep the ends on the boxes; docs/rendering/connectors.md).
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

            if (shape.LineShadow is { } headShadow)
            {
                foreach (var (sx, sy, shade, _) in ShadowSteps(headShadow))
                {
                    Head(x1 + sx, y1 + sy, x2 + sx, y2 + sy, !start, width, shade); // the shadow's copies, moved as the line is
                }
            }

            Head(x1, y1, x2, y2, !start, width, colour);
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
            // Copies of the line, clip and all, each moved by its step, drawn first (docs/rendering/connecting-lines.md).
            foreach (var (dx, dy, shade, _) in ShadowSteps(shadow))
            {
                var moved = clip is { } c ? new ClipRectangle(c.Left + dx, c.Top + dy, c.Right + dx, c.Bottom + dy) : (ClipRectangle?)null;
                Edge(-1, sx1 + dx, sy1 + dy, sx2 + dx, sy2 + dy, width, shade, pattern, moved);
            }
        }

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
    /// line's (docs/rendering/drawing.md#double-borders).
    /// </summary>
    private void Loop(int box, int l, int t, int r, int b, int width, int colour, LineStyle style, int diameter = -1,
        int unit = 0, int inset = 0)
    {
        switch (_boxShape)
        {
            case BorderRecord.BoxShape.Rounded:
                Rounded(box, l, t, r, b, width, colour, style, diameter >= 0 ? diameter : 2 * Corner(r - l, b - t, RoundedCorner), unit);
                return;
            case BorderRecord.BoxShape.Octagon:
                OctagonLoop(box, l, t, r, b, width, colour, style, unit, inset);
                return;
        }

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
        // (docs/rendering/drawing.md#double-borders).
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
