namespace OrgPlusChartReader.Rendering;

public sealed partial class ChartLayout
{

    /// <summary>
    /// Places the drawing shapes (docs/rendering/shapes.md) and the text boxes' lines. A shape is moved to stay 6 inside the
    /// page. A text box that doesn't wrap is sized to its text: as wide as its widest line + 4 each side. One that
    /// wraps keeps its stored width; either grows down to fit its lines + 4 above and below, and its lines are broken between words to fit inside the insets, or within a word
    /// that doesn't fit on its own. Its lines start 4 in and 4 down, each its font's cell + 2 high, aligned in the
    /// width between the insets.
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
        for (int s = 0; s < _chart.Shapes.Length; s++)
        {
            var shape = _chart.Shapes[s];
            var r = shape.Record;
            int left = (int)r.Left, top = (int)r.Top, right = (int)r.Right, bottom = (int)r.Bottom;
            if (shape.Type == ShapeRecord.ShapeType.FreeLine)
            {
                // The loader (0x44803B) gives a diagonal line at least 10 each way, from its top left.
                right = Math.Max(right, left + MinimumShapeSize);
                bottom = Math.Max(bottom, top + MinimumShapeSize);
            }

            int storedLeft = left, storedTop = top;
            var room = PageRoom(shape);
            if (shape.Anchor == null)
            {
                // A chart from another edition's shapes start where the open kept them before the conversion.
                if (opened is { } moves && s < moves.Length)
                {
                    (left, top, right, bottom) = (left + moves[s].X, top + moves[s].Y, right + moves[s].X, bottom + moves[s].Y);
                }

                KeepOnPage(room, ref left, ref top, ref right, ref bottom, stored: opened == null,
                    stretches: shape.Type != ShapeRecord.ShapeType.Text);
                ShapeMoves[s] = (left - storedLeft, top - storedTop);
            }

            var lines = new List<string>();
            var size = FontFor(shape.TextStyle);
            if (shape.Type == ShapeRecord.ShapeType.Text)
            {
                int widest = 0;
                foreach (string raw in shape.Text.Split('\r'))
                {
                    string line = raw.TrimEnd('\n');
                    if (shape.TextStyle.Wrap)
                    {
                        Wrap(line, right - left - 2 * ShapeInset, size, lines);
                    }
                    else
                    {
                        lines.Add(line);
                        widest = Math.Max(widest, size.TextWidth(line));
                    }
                }

                if (!shape.TextStyle.Wrap)
                {
                    right = left + widest + 2 * ShapeInset;
                }

                // It grows down to fit its lines.
                bottom = Math.Max(bottom, top + 2 * ShapeInset + lines.Count * (size.Height + 2));

                // A text box sized wholly above or left of the page, as stored, isn't drawn at all (docs/rendering/shapes.md).
                if (storedLeft + right - left <= 0 || storedTop + bottom - top <= 0)
                {
                    HiddenShapes[s] = true;
                    lines.Clear();
                }
            }

            if (shape.Anchor is { } anchor)
            {
                Anchor(shape.AnchorBox, anchor, shape.Type is ShapeRecord.ShapeType.Rectangle or ShapeRecord.ShapeType.Text
                    ? shape.Shadow : null, ref left, ref top, ref right, ref bottom);
                KeepOnPage(room, ref left, ref top, ref right, ref bottom);
            }

            var border = shape.Border ?? _chart.DefaultBorder;
            int outer = ShapeOuter(shape, border);
            int larger = outer - outer / 2;
            // A rectangle's border is drawn inside its edges; a text box's outside, as a box's is.
            Shapes[s] = shape.Type == ShapeRecord.ShapeType.Rectangle
                ? new BoxPlacement(left, top, right, bottom, left + outer / 2, top + outer / 2, right - larger, bottom - larger)
                : new BoxPlacement(left, top, right, bottom, left - larger, top - larger, right + outer / 2, bottom + outer / 2);

            int y = top + ShapeInset;
            int space = right - left - 2 * ShapeInset;
            foreach (string text in lines)
            {
                if (text.Length > 0)
                {
                    int x = left + ShapeInset + Align(shape.TextStyle.Alignment, space, size.TextWidth(text));
                    texts.Add(Text(-1, x, y + size.Ascent, text, shape.TextStyle, shape: s));
                }

                y += size.Height + 2;
            }
        }
    }

    /// <summary>
    /// A drawing shape's border's outer width: a rectangle's or text box's own. With no border style (0), a rectangle
    /// still gets a hairline, and a text box none, unless it has a shadow (a shadow record, or the border record's
    /// summary of one), when it gets the default 2 (docs/rendering/shapes.md).
    /// </summary>
    internal static int ShapeOuter(ChartShape shape, BorderRecord border) => shape.Type switch
    {
        ShapeRecord.ShapeType.Rectangle => Math.Max(1, BorderWidths(border.Style).Outer),
        ShapeRecord.ShapeType.Text => BorderWidths(border.Style).Outer is 0 && (shape.Shadow != null || border.ShadowEdges != 0)
            ? 2 : BorderWidths(border.Style).Outer,
        _ => 0,
    };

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
            {
                // A text box's border is drawn outside it, and is kept on the page whole: its outer width each side.
                var (l, t, r, b) = ShadowRoom(shape.Shadow);
                int o = ShapeOuter(shape, shape.Border ?? _chart.DefaultBorder);
                return (l + o, t + o, r + o, b + o);
            }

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
    /// A shape is moved, not resized, to stay 6 inside the margins of the pages (<c>0x4D4060</c>) with what it reaches
    /// beyond its rectangle. As stored (not anchored), one wholly above or left of the page (its bottom or right below
    /// 0) goes to the far side instead, its far edge 6 short of it; and a line or rectangle partly above or left of it
    /// (an edge below 0) is stretched from 6 in to 6 short of the far side, where a text box is moved
    /// (docs/rendering/shapes.md).
    /// </summary>
    private void KeepOnPage((int Left, int Top, int Right, int Bottom) room, ref int left, ref int top, ref int right,
        ref int bottom, bool stored = false, bool stretches = false)
    {
        int pageLeft = Pages.MarginLeft + ShapeEdge, pageTop = Pages.MarginTop + ShapeEdge;
        int pageRight = Pages.SpanWidth - Pages.MarginRight - ShapeEdge, pageBottom = Pages.SpanHeight - Pages.MarginBottom - ShapeEdge;
        if (stored && stretches && left < 0 && right >= 0)
        {
            (left, right) = (pageLeft + room.Left, pageRight - room.Right);
        }

        if (stored && stretches && top < 0 && bottom >= 0)
        {
            (top, bottom) = (pageTop + room.Top, pageBottom - room.Bottom);
        }

        if (stored && right < 0)
        {
            (left, right) = (pageRight - room.Right - (right - left), pageRight - room.Right);
        }

        if (stored && bottom < 0)
        {
            (top, bottom) = (pageBottom - room.Bottom - (bottom - top), pageBottom - room.Bottom);
        }

        int dx = Math.Max(0, pageLeft + room.Left - left);
        int dy = Math.Max(0, pageTop + room.Top - top);
        if (right + room.Right + dx > pageRight)
        {
            dx = pageRight - room.Right - right;
        }

        if (bottom + room.Bottom + dy > pageBottom)
        {
            dy = pageBottom - room.Bottom - bottom;
        }

        left += dx;
        right += dx;
        top += dy;
        bottom += dy;
    }

    /// <summary>
    /// An anchored shape (docs/rendering/shapes.md): centred, with the room its shadow reserves (as a box's, docs/rendering/reach.md), on its box's
    /// rectangle's centre plus the anchor's offsets. Along
    /// each axis on which the shape, so placed, lies clear of the box as big as it was when anchored (the anchor's
    /// stored size, centred the same way), the offset grows by half what the box has grown since, truncated, so the
    /// shape keeps its distance from the box's edge. The box's size here is its outline's plus its border's outer
    /// width. Then it is kept on the page.
    /// </summary>
    private void Anchor(int box, AnchorRecord anchor, ShadowRecord? shadow, ref int left, ref int top, ref int right,
        ref int bottom)
    {
        var p = Boxes[box];
        var (rl, rt, rr, rb) = ShadowRoom(shadow);
        int x = rl + Along((p.Left + p.Right) / 2, anchor.OffsetX, right - left + rl + rr, anchor.BoxWidth,
            p.OutlineRight - p.OutlineLeft + Outer(box));
        // Down, the box counts its lines outside its frame (docs/rendering/text.md#lines-outside-the-markers).
        int above = _aboveFrame[box], below = _belowFrame[box];
        int y = rt + Along((p.Top - above + p.Bottom + below) / 2, anchor.OffsetY, bottom - top + rt + rb, anchor.BoxHeight,
            p.OutlineBottom - p.OutlineTop + Outer(box) + above + below);
        (right, bottom) = (x + right - left, y + bottom - top);
        (left, top) = (x, y);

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
