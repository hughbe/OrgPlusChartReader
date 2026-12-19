namespace OrgPlusChartReader.Rendering;

public sealed partial class ChartLayout
{

    /// <summary>
    /// Places the drawing shapes (docs/rendering/shapes.md) and the text boxes' lines, in the order the open does. The
    /// reader converts each stored edge as a measurement (<c>0x495134</c>), unsigned, so an edge stored below 0 lands far
    /// past the page, and puts the edges in order (<c>0x4920FD</c>). A text box is then sized to its text
    /// (<c>0x44C91D</c>), an anchored shape placed by its box, and every shape kept on the page (<c>0x4D4060</c>).
    /// </summary>
    private void PlaceShapes(List<TextPlacement> texts, (int X, int Y)[]? opened)
    {
        if (_chart.Shapes.Length == 0)
        {
            return;
        }

        Shapes = new BoxPlacement[_chart.Shapes.Length];
        HiddenShapes = new bool[_chart.Shapes.Length];
        ShapeMoves = new (int, int)[_chart.Shapes.Length];
        Anchors = new (int, int, int, int)[_chart.Shapes.Length];
        int viewUnits = ViewUnits();
        for (int s = 0; s < _chart.Shapes.Length; s++)
        {
            var shape = _chart.Shapes[s];
            var r = shape.Record;
            int left = Measure(r.Left, viewUnits), top = Measure(r.Top, viewUnits);
            int right = Measure(r.Right, viewUnits), bottom = Measure(r.Bottom, viewUnits);
            if (right < left)
            {
                (left, right) = (right, left);
            }

            if (bottom < top)
            {
                (top, bottom) = (bottom, top);
            }

            if (shape.Type == ShapeRecord.ShapeType.FreeLine)
            {
                // The loader (0x44803B) gives a diagonal line at least 10 each way, from its top left.
                right = Math.Max(right, left + MinimumShapeSize);
                bottom = Math.Max(bottom, top + MinimumShapeSize);
            }
            else if (shape.Type is ShapeRecord.ShapeType.HorizontalLine or ShapeRecord.ShapeType.VerticalLine)
            {
                // The loader makes a straight line as thick as its pen from its top or left edge, whatever the file
                // stores for the other (0x44803B, then the line record's handler 0x44BD68; a pen of 0 is 1).
                int pen = Math.Max(1, (int)((shape.Line ?? _chart.DefaultLine)?.Thickness ?? 2));
                if (shape.Type == ShapeRecord.ShapeType.HorizontalLine)
                    bottom = top + pen;
                else
                    right = left + pen;
            }

            int readLeft = left, readTop = top;
            var room = PageRoom(shape);
            if (shape.Anchor == null && opened is { } moves && s < moves.Length)
            {
                // A chart from another edition's shapes start where the open kept them before the conversion.
                (left, top, right, bottom) = (left + moves[s].X, top + moves[s].Y, right + moves[s].X, bottom + moves[s].Y);
            }

            var lines = new List<string>();
            var size = FontFor(shape.TextStyle);
            int inset = 0;
            if (shape.Type == ShapeRecord.ShapeType.Text)
            {
                inset = SizeText(shape, size, room, lines, ref left, ref top, ref right, ref bottom);

                // A text box sized wholly above or left of the page, as stored, isn't drawn at all (docs/rendering/shapes.md).
                if ((int)r.Left + right - left <= 0 || (int)r.Top + bottom - top <= 0)
                {
                    HiddenShapes[s] = true;
                    lines.Clear();
                }
            }

            if (shape.Anchor is { } anchor)
            {
                var shadow = shape.Type is ShapeRecord.ShapeType.Rectangle or ShapeRecord.ShapeType.Text ? shape.Shadow : null;
                var (centreX, centreY, width, height) = Anchor(shape.AnchorBox, anchor, shadow, ref left, ref top, ref right, ref bottom);
                KeepOnPage(room, ref left, ref top, ref right, ref bottom);
                // The open keeps the offsets the shape is drawn at, once on the page, and the box's size now, which
                // the save writes (docs/format/records/0x0097-anchor.md#saving).
                var (rl, rt, rr, rb) = ShadowRoom(shadow);
                Anchors[s] = (left - rl + (right - left + rl + rr) / 2 - centreX, top - rt + (bottom - top + rt + rb) / 2 - centreY,
                    width, height);
            }
            else
            {
                KeepOnPage(room, ref left, ref top, ref right, ref bottom);
                ShapeMoves[s] = (left - readLeft, top - readTop);
            }

            var border = shape.Border ?? _chart.DefaultBorder;
            int outer = ShapeOuter(shape, border);
            int larger = outer - outer / 2;
            // A rectangle's border is drawn inside its edges; a text box's outside, as a box's is.
            Shapes[s] = shape.Type == ShapeRecord.ShapeType.Rectangle
                ? new BoxPlacement(left, top, right, bottom, left + outer / 2, top + outer / 2, right - larger, bottom - larger)
                : new BoxPlacement(left, top, right, bottom, left - larger, top - larger, right + outer / 2, bottom + outer / 2);

            int y = top + ShapeInset + inset;
            int space = right - left - 2 * (ShapeInset + inset);
            foreach (string text in lines)
            {
                if (text.Length > 0)
                {
                    int x = left + ShapeInset + inset + Align(shape.TextStyle.Alignment, space, size.TextWidth(text));
                    texts.Add(Text(-1, x, y + size.Ascent, text, shape.TextStyle, shape: s));
                }

                y += size.Height + 2;
            }
        }
    }

    /// <summary>The chart's view units (<c>0x0021</c>), which the reader divides a shape's edges by; 144 without one.</summary>
    private int ViewUnits()
    {
        foreach (var record in _chart.File.EnumerateRecords())
        {
            if (record is ViewUnitsRecord units && units.BaseUnits * units.Scale / 100 is > 0 and var value)
            {
                return value;
            }
        }

        return 144;
    }

    /// <summary>
    /// A stored edge as the reader converts a measurement (<c>0x495134</c>): times 144 and divided by the view units,
    /// both unsigned in 32 bits, so an edge stored below 0 becomes a large positive number.
    /// </summary>
    private static int Measure(uint value, int viewUnits) => (int)(unchecked(value * 144u) / (uint)viewUnits);

    /// <summary>
    /// Sizes a text box to its text as the open does (<c>0x44C91D</c>). Its text goes inside its stored rectangle less
    /// 4 each side, and less an inset for a rounded or octagonal border (<c>0x44D702</c>): the inside's smaller side
    /// times the shape's ratio times 0.3 for a rounded border or 0.5 for an octagon, truncated. Its lines are broken to
    /// that width if it wraps. It grows down by what its lines need beyond that height, and, if it doesn't wrap, right
    /// by what its widest line needs, never shrinking. Each growth is at most the room left to the page's far edge less
    /// the box's border, shadow and 6; when the box already reaches past that edge, at most 32700 less its far edge,
    /// which may shrink it. With a rounded or octagonal border, the inset is then worked out again from the grown inside,
    /// as the smaller side times k ÷ (1 − 2k), and the box grows by the change on every side. Returns the inset.
    /// </summary>
    private int SizeText(ChartShape shape, FontSize size, (int Left, int Top, int Right, int Bottom) room, List<string> lines,
        ref int left, ref int top, ref int right, ref int bottom)
    {
        var frame = Layout.GroupReader.ShapeFrame(shape.Type, shape.Border ?? _chart.DefaultBorder, shape.Shadow, 144);
        double k = frame.Shape switch { 1 => frame.ShapeRatio * 0.3, 2 => frame.ShapeRatio * 0.5, _ => 0 };
        int innerWidth = right - left - 2 * ShapeInset, innerHeight = bottom - top - 2 * ShapeInset;
        int inset = (int)(Math.Min(innerWidth, innerHeight) * k);
        innerWidth -= 2 * inset;
        innerHeight -= 2 * inset;

        int widest = 0;
        foreach (string raw in shape.Text.Split('\r'))
        {
            string line = raw.TrimEnd('\n');
            if (shape.TextStyle.Wrap)
            {
                Wrap(line, innerWidth, size, lines);
            }
            else
            {
                lines.Add(line);
                widest = Math.Max(widest, size.TextWidth(line));
            }
        }

        int pageRight = Pages.SpanWidth - Pages.MarginRight, pageBottom = Pages.SpanHeight - Pages.MarginBottom;
        int down = Math.Max(0, lines.Count * (size.Height + 2) - innerHeight);
        bottom += Math.Min(down, Room(pageBottom, bottom + room.Bottom + ShapeEdge));
        if (!shape.TextStyle.Wrap)
        {
            int across = Math.Max(0, widest - innerWidth);
            right += Math.Min(across, Room(pageRight, right + room.Right + ShapeEdge));
        }

        if (k != 0)
        {
            int smaller = Math.Min(right - left - 2 * ShapeInset - 2 * inset, bottom - top - 2 * ShapeInset - 2 * inset);
            int again = (int)(smaller * k / (1 - 2 * k));
            (left, top, right, bottom) = (left - (again - inset), top - (again - inset), right + (again - inset), bottom + (again - inset));
            inset = again;
        }

        return inset;

        static int Room(int edge, int reach) => edge - reach is >= 0 and var room ? room : 32700 - reach;
    }

    /// <summary>
    /// A drawing shape's border's outer width: a rectangle's or text box's own. With no border style (0), a rectangle
    /// still gets a hairline, and a text box none, unless it has a shadow (a shadow record, or the border record's
    /// summary of one), when it gets the default 2 (docs/rendering/shapes.md).
    /// </summary>
    internal static int ShapeOuter(ChartShape shape, BorderRecord border) => shape.Type switch
    {
        ShapeRecord.ShapeType.Rectangle => Math.Max(1, BorderWidths(border.Style).Outer),
        ShapeRecord.ShapeType.Text => Layout.GroupReader.ShapeFrame(shape.Type, border, shape.Shadow, 144).BorderOuter,
        _ => 0,
    };

    /// <summary>
    /// What the open grows a text box's or picture's rectangle by on each side (<c>0x4972CB</c>): its border's three
    /// widths and its shadow's room, from a shadow record or the border's summary of one, read as a box's
    /// (docs/rendering/shapes.md#kept-on-the-page).
    /// </summary>
    internal static (int Left, int Top, int Right, int Bottom) Frame(ChartShape shape, BorderRecord defaultBorder)
    {
        var frame = Layout.GroupReader.ShapeFrame(shape.Type, shape.Border ?? defaultBorder, shape.Shadow, 144);
        int w = frame.BorderOuter + frame.BorderGap + frame.BorderInner;
        return (w + frame.Shadow.Left, w + frame.Shadow.Top, w + frame.Shadow.Right, w + frame.Shadow.Bottom);
    }

    /// <summary>
    /// What a shape reaches beyond its stored rectangle when it is kept on the page: a rectangle's or text box's
    /// shadow its room (as a box's, docs/rendering/reach.md), and a line with an arrowhead ⌊2.5 × its pen⌋ + 1 across it,
    /// the length it stops short of a head.
    /// </summary>
    private (int Left, int Top, int Right, int Bottom) PageRoom(ChartShape shape)
    {
        switch (shape.Type)
        {
            case ShapeRecord.ShapeType.Rectangle:
                return ShadowRoom(shape.Shadow);
            case ShapeRecord.ShapeType.Text:
            case ShapeRecord.ShapeType.BitmapPicture:
            case ShapeRecord.ShapeType.DataPicture:
                // The open grows a text box's or picture's rectangle by its border and shadow, and keeps that on the
                // page (docs/rendering/shapes.md#kept-on-the-page).
                return Frame(shape, _chart.DefaultBorder);

            case ShapeRecord.ShapeType.HorizontalLine:
            case ShapeRecord.ShapeType.VerticalLine:
            case ShapeRecord.ShapeType.FreeLine:
            {
                if (shape.Arrows.Count == 0)
                {
                    return (0, 0, 0, 0);
                }

                // Across the line only: the heads' tips are on its ends.
                int m = (int)(2.5 * ChartDrawing.PenWidth(shape.Line ?? _chart.DefaultLine)) + 1;
                return shape.Type switch
                {
                    ShapeRecord.ShapeType.HorizontalLine => (0, m, 0, m),
                    ShapeRecord.ShapeType.VerticalLine => (m, 0, m, 0),
                    _ => (m, m, m, m),
                };
            }
            default:
                return (0, 0, 0, 0);
        }
    }

    /// <summary>
    /// Keeps a shape 6 inside the margins of the pages with what it reaches beyond its rectangle (<c>0x4D4060</c>): it
    /// is moved in from the left or else the right, and from the top or else the bottom; then any edge still outside,
    /// on a shape bigger than the page, is moved in alone (docs/rendering/shapes.md#kept-on-the-page).
    /// </summary>
    private void KeepOnPage((int Left, int Top, int Right, int Bottom) room, ref int left, ref int top, ref int right,
        ref int bottom)
    {
        int pageLeft = Pages.MarginLeft + ShapeEdge + room.Left, pageTop = Pages.MarginTop + ShapeEdge + room.Top;
        int pageRight = Pages.SpanWidth - Pages.MarginRight - ShapeEdge - room.Right;
        int pageBottom = Pages.SpanHeight - Pages.MarginBottom - ShapeEdge - room.Bottom;
        int dx = left < pageLeft ? pageLeft - left : right > pageRight ? pageRight - right : 0;
        int dy = top < pageTop ? pageTop - top : bottom > pageBottom ? pageBottom - bottom : 0;
        (left, right, top, bottom) = (left + dx, right + dx, top + dy, bottom + dy);
        left = Math.Max(left, pageLeft);
        top = Math.Max(top, pageTop);
        right = Math.Min(right, pageRight);
        bottom = Math.Min(bottom, pageBottom);
    }

    /// <summary>
    /// An anchored shape (docs/rendering/shapes.md): centred, with the room its shadow reserves (as a box's, docs/rendering/reach.md), on its box's
    /// rectangle's centre plus the anchor's offsets. Along
    /// each axis on which the shape, so placed, lies clear of the box as big as it was when anchored (the anchor's
    /// stored size, centred the same way), the offset grows by half what the box has grown since, truncated, so the
    /// shape keeps its distance from the box's edge. The box's size here is its outline's plus its border's outer
    /// width. Then it is kept on the page.
    /// </summary>
    private (int CentreX, int CentreY, int Width, int Height) Anchor(int box, AnchorRecord anchor, ShadowRecord? shadow, ref int left,
        ref int top, ref int right, ref int bottom)
    {
        var p = Boxes[box];
        var (rl, rt, rr, rb) = ShadowRoom(shadow);
        int width = p.OutlineRight - p.OutlineLeft + Outer(box);
        int centreX = (p.Left + p.Right) / 2;
        int x = rl + Along(centreX, anchor.OffsetX, right - left + rl + rr, anchor.BoxWidth, width);
        // Down, the box counts its lines outside its frame (docs/rendering/text.md#lines-outside-the-markers).
        int above = _aboveFrame[box], below = _belowFrame[box];
        int height = p.OutlineBottom - p.OutlineTop + Outer(box) + above + below;
        int centreY = (p.Top - above + p.Bottom + below) / 2;
        int y = rt + Along(centreY, anchor.OffsetY, bottom - top + rt + rb, anchor.BoxHeight, height);
        (right, bottom) = (x + right - left, y + bottom - top);
        (left, top) = (x, y);
        return (centreX, centreY, width, height);

        static int Along(int centre, int offset, int size, int then, int now)
        {
            int start = centre + offset - size / 2, boxStart = centre - then / 2;
            if (start + size < boxStart)
            {
                start -= (now - then) / 2; // wholly before the box
            }
            else if (start > boxStart + then)
            {
                start += (now - then) / 2; // wholly after it
            }

            return start;
        }
    }

    /// <summary>Breaks a line into pieces that fit a width: between words, or within a word too long on its own.</summary>
    private static void Wrap(string line, int width, FontSize size, List<string> into)
    {
        int start = 0;
        while (start < line.Length)
        {
            int end = start, lastBreak = -1, fits = 0;
            while (end < line.Length && (fits += size.CharWidth(line[end])) <= width)
            {
                if (line[end] == ' ')
                {
                    lastBreak = end;
                }

                end++;
            }

            if (end == line.Length)
            {
                into.Add(line.Substring(start));
                return;
            }

            int cut = lastBreak > start ? lastBreak : Math.Max(end, start + 1);
            into.Add(line.Substring(start, cut - start).TrimEnd(' '));
            start = cut;
            while (start < line.Length && line[start] == ' ')
            {
                start++;
            }
        }

        if (line.Length == 0)
        {
            into.Add("");
        }
    }

    private const int ShapeEdge = 6;
    internal const int ShapeInset = 4;
    private const int MinimumShapeSize = 10;
}
