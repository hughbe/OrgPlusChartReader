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
        LineStyle style = LineStyle.Solid, int text = -1, ClipRectangle? clip = null)
    {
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

        _textsByBox = new List<int>[chart.Boxes.Length];
        for (int t = 0; t < layout.Texts.Length; t++)
        {
            int box = layout.Texts[t].Box;
            if (box >= 0)
            {
                (_textsByBox[box] ??= new List<int>()).Add(t);
            }
            else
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

        return drawing;
    }

    private void DrawGroup(int group)
    {
        var lines = _linesByGroup[group];
        if (lines != null)
        {
            lines.Sort((a, b) => a.Index.CompareTo(b.Index));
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
                    ConnectingLinePart.Stem => new ClipRectangle(line.X1 - Margin, line.Y1, line.X1 + Margin, line.Y2 + Margin),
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
    }

    private void DrawBox(int b)
    {
        foreach (int group in _chart.Boxes[b].ChildGroups)
        {
            DrawGroup(group);
        }

        var box = _chart.Boxes[b];
        var p = _layout.Boxes[b];
        bool textList = _chart.Groups[box.Group].Style == 5; // drawn as text alone
        var (outer, gap, inner) = textList ? (0, 0, 0) : ChartLayout.BorderWidths(box.Border.Style);
        int borderColour = ToColorRef(box.Border.Color);
        if (!textList)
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
            var style = box.Border.LineStyle == LineStyle.Dotted || box.Border.LineStyle == LineStyle.Dashed
                ? box.Border.LineStyle : LineStyle.Solid;
            Loop(b, p.OutlineLeft, p.OutlineTop, p.OutlineRight, p.OutlineBottom, outer, borderColour, style);
            if (inner > 0)
            {
                // The inner line's centre is half of each line and the gap inside the outer line's centre.
                int inset = outer / 2 + gap + inner / 2;
                Loop(b, p.OutlineLeft + inset, p.OutlineTop + inset, p.OutlineRight - inset, p.OutlineBottom - inset,
                    inner, borderColour, style);
            }
        }
    }

    /// <summary>
    /// The shadow under a box (Display.md §10): a drop shadow is a filled copy of the outline one unit further out
    /// than its offsets; a block, tapered or flared shadow is n stepped outlines in the shadow colour, nearest first.
    /// </summary>
    private void DrawShadow(int b, BoxPlacement p, int outer)
    {
        var shadow = _chart.Boxes[b].Shadow;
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
                    bottom + v + sv, 0, colour));
                break;
            case ShadowRecord.ShadowType.Block:
                for (int k = 1; k <= n; k++)
                {
                    int dx = Step(h, k, n), dy = Step(v, k, n);
                    Loop(b, l + dx, t + dy, r + dx, bottom + dy, width, colour, LineStyle.Solid);
                }

                break;
            case ShadowRecord.ShadowType.Tapered:
                for (int k = 1; k <= n; k++)
                {
                    Loop(b, l + k, t + k * sv, r - k, bottom + k * sv, width, colour, LineStyle.Solid);
                }

                break;
            case ShadowRecord.ShadowType.Flared:
                for (int k = 1; k <= n; k++)
                {
                    Loop(b, l - k, t + k * sv, r + k, bottom + k * sv, width, colour, LineStyle.Solid);
                }

                break;
        }
    }

    /// <summary>The k-th of n steps towards an offset: one unit a step when the offsets are equal.</summary>
    private static int Step(int offset, int k, int n) => n == 0 ? 0 : (int)Math.Round((double)offset * k / n);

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
            _primitives.Add(new Primitive(PrimitiveKind.Line, box, x1, y1, x2, y2, width, colour, style, clip: outer));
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
                LineStyle.Solid, clip: Intersect(Band(x1, y1, dx, dy, from, end), outer)));
        }

        _primitives.Add(new Primitive(PrimitiveKind.Line, box, x1 + dx * stop, y1 + dy * stop, x2, y2, width, colour,
            LineStyle.Solid, clip: Intersect(Band(x1, y1, dx, dy, stop, length + Margin), outer)));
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
