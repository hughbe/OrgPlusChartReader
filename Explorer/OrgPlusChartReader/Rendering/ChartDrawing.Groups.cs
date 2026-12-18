using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader.Rendering;

/// <summary>
/// The chart drawn from its laid-out groups, as the program's page painter draws it (<c>0x4AB1FA</c>,
/// docs/rendering/drawing.md#order): up to three walks of the groups (<see cref="GroupLayout.Walk"/>), each calling the
/// line painter (<c>CHFDrawPGLines</c>, <c>0x4347A6</c>) and the box painter (<c>DrawPosition</c>, <c>0x431EDC</c>) as
/// the program does when it prints.
/// </summary>
public sealed partial class ChartDrawing
{
    /// <summary>The walk the page painter is in: the flags <c>0x5310A4</c> and <c>0x5310A8</c>.</summary>
    private enum Walk : byte
    {
        Shadows,
        SecondShadows,
        Chart,
    }

    private readonly GroupLayout _groups;
    private Walk _walk;

    // 0x5310B0: a painter met a shadow that needs the second walk.
    private bool _secondShadows;

    // 0x5310AC: the second walk ran, so the last draws only borders and lines.
    private bool _afterSecond;

    /// <summary>The page painter's first walk: the groups' shadows.</summary>
    private void PaintShadows(Group top, int x, int y, in Bounds area)
    {
        var painter = new GroupPainter(this);
        _walk = Walk.Shadows;
        _groups.Walk(top, x, y, area, ref painter);
    }

    /// <summary>The page painter's other walks: the shadows in a second colour when there are any, then the lines and
    /// boxes.</summary>
    private void PaintRest(Group top, int x, int y, in Bounds area)
    {
        var painter = new GroupPainter(this);
        bool second = _secondShadows;
        if (second)
        {
            _walk = Walk.SecondShadows;
            _groups.Walk(top, x, y, area, ref painter);
        }

        _walk = Walk.Chart;
        _afterSecond = second;
        _groups.Walk(top, x, y, area, ref painter);
    }

    /// <summary>
    /// The chart frame (<c>0x4AB080</c>, docs/rendering/drawing.md#the-chart-frame), painted as a box by the shadow or
    /// the border painter: its rectangle (<c>0x4AAED6</c>) is the margins' enlarged by its border's widths, one more
    /// across, and by its shadow's room. A raised, sunken or framed shadow (types 5 to 8) takes no room round the frame.
    /// </summary>
    private void PaintFrame(Pages pages, Walk walk)
    {
        var e = _layout.Read.Frame;
        if (e.BorderOuter == 0)
            return;
        if (e.ShadowType is > 4 and < 9)
            e.Shadow = default;
        int widths = e.BorderOuter + e.BorderGap + e.BorderInner;
        var r = new Bounds(pages.MarginLeft - widths - 1 - e.Shadow.Left, pages.MarginTop - widths - e.Shadow.Top,
            pages.SpanWidth - pages.MarginRight + widths + 1 + e.Shadow.Right,
            pages.SpanHeight - pages.MarginBottom + widths + e.Shadow.Bottom);

        // The page painter clears the second walk's flag after the frame, so its shadow doesn't ask the groups for one.
        bool second = _secondShadows;
        _walk = walk;
        if (walk == Walk.Shadows)
            Shadow(e, r, 0, 0, 0, 0, 0);
        else
            Border(e, r, 0, 0, 0, 0, 0);
        _secondShadows = second;
    }

    private void Finish()
    {
        var gathered = _primitives;
        _drawn = gathered.ToArray();
        Texts = _groupTexts?.ToArray() ?? [];
        if (_layout.ChartBoxes is { } numbers)
        {
            // The groups number their boxes without the silent positions; the drawing numbers them as the chart does.
            foreach (ref var p in _drawn.AsSpan())
            {
                if (p.Box >= 0)
                    p = new Primitive(p.Kind, numbers[p.Box], p.X1, p.Y1, p.X2, p.Y2, p.Width, p.Colour, p.Style, p.Text,
                        p.Clip, p.Shape, p.Points, p.Connector);
            }

            foreach (ref var t in Texts.AsSpan())
            {
                if (t.Box >= 0)
                    t = new TextPlacement(numbers[t.Box], t.X, t.Y, t.Text, t.Face, t.Height, t.Bold, t.Italic, t.Underline,
                        t.Colour, t.Shape);
            }
        }

        _primitives = null!;
        if (gathered.Capacity <= MostKept)
        {
            gathered.Clear();
            t_gathered = gathered;
        }
    }

    private readonly struct GroupPainter(ChartDrawing drawing) : IGroupPainter
    {
        public void Lines(Group group, int x, int y, bool whole) => drawing.PaintLines(group, x, y);

        public void Box(Group group, int entry, int x, int y, bool whole) => drawing.PaintBox(group, entry, x, y);
    }

    /// <summary>
    /// A shadow's step k of n towards <paramref name="offset"/> (<c>0x4E5808</c> drawing into a metafile): (k + 1) ×
    /// offset ÷ n. On a screen or printer DC the program makes the first step of an offset of 1 a device pixel
    /// instead; it doesn't in a metafile (docs/rendering/drawing.md#shadows).
    /// </summary>
    private static int Step(int offset, int n, int k) => (k + 1) * offset / n;

    /// <summary>
    /// A group's lines (<c>CHFDrawPGLines</c>): its segments in its line pen, or their shadow in the walk that draws
    /// it, then a stack's frame.
    /// </summary>
    private void PaintLines(Group g, int ox, int oy)
    {
        if (g.LineCount != 0 && !LineShadowWalk(g, ox, oy))
            return;
        PaintFrame(g, ox, oy);
    }

    /// <summary>The segments, or their shadow, as the walk draws them; false when the painter stops before the frame.</summary>
    private bool LineShadowWalk(Group g, int ox, int oy)
    {
        int width = g.LineThickness, shadow = g.LineShadow;
        if (g.Style is 19 or 28)
            (shadow, width) = (0, 1);
        switch (shadow)
        {
            case 1 or 2 when _walk == Walk.SecondShadows:
                return false;
            case 3 or 4 when _walk == Walk.Shadows:
                _secondShadows = true;
                return true;
            case not (1 or 2 or 3 or 4) when _walk != Walk.Chart:
                return true;
        }

        int n = Math.Max(Math.Abs(g.LineShadowY), Math.Abs(g.LineShadowX));
        switch (shadow)
        {
            case 1 when _walk == Walk.Shadows:
                if (g.LineShadowX != 0 || g.LineShadowY != 0)
                    Segments(g, width, ox, oy, g.LineShadowX, g.LineShadowY, false, g.LineShadowColour);
                break;
            case 2 when _walk == Walk.Shadows:
                for (int k = 0; k < n; k++)
                    Segments(g, width, ox, oy, Step(g.LineShadowX, n, k), Step(g.LineShadowY, n, k), false, g.LineShadowColour);
                break;
            case 3 or 4 when _walk == Walk.SecondShadows:
                // Raised steps towards the offsets in the shadow colour and away in the second; sunken the other way.
                var (towards, away) = shadow == 3 ? (g.LineShadowColour, g.LineShadowHighlight) : (g.LineShadowHighlight, g.LineShadowColour);
                for (int k = 0; k < n; k++)
                    Segments(g, width, ox, oy, Step(g.LineShadowX, n, k), Step(g.LineShadowY, n, k), true, towards);
                for (int k = 0; k < n; k++)
                    Segments(g, width, ox, oy, -Step(g.LineShadowX, n, k), -Step(g.LineShadowY, n, k), true, away);
                break;
            default:
                Segments(g, width, ox, oy, 0, 0, false, g.LineColour);
                break;
        }

        return true;
    }

    /// <summary>
    /// The segment painter (<c>0x433DEB</c>): each segment the group uses, moved by (dx, dy), a frame shadow's
    /// <paramref name="frame"/> copies keeping their clipped ends; an arrowhead's end drawn back a pen width.
    /// </summary>
    private void Segments(Group g, int width, int ox, int oy, int dx, int dy, bool frame, int colour)
    {
        // The first segment's arrow at its start is left off when the parent is a silent position, but not in a chain.
        bool silentParent = false;
        if (g.Parent >= 0)
        {
            var parent = _groups[g.Parent];
            silentParent = parent.Entries[g.ParentEntry].Box < 0 && parent.Style is not (24 or 26 or 32);
        }

        bool chain = g.Style is 24 or 26 or 32;
        for (int i = 0; i < g.LineCount; i++, silentParent = false)
        {
            var s = g.Segments[i];
            uint f = s.Flags;
            if ((f & 0x800) != 0)
                continue;
            int pattern = (f & 0x400) != 0 ? 2 : (f & 0x1000) != 0 ? 3 : 1;
            bool heads = (f & 0x18) != 0;
            bool vertical = s.X1 == s.X2;
            if (vertical && s.Y2 == s.Y1)
                continue;
            int move = vertical ? dy : dx, across = vertical ? dx : dy;
            int e1 = frame && (f & 1) != 0 ? 0 : move, e2 = frame && (f & 2) != 0 ? 0 : move;
            int back1 = 0, back2 = 0;
            bool start = true;
            if (heads)
            {
                if ((f & 2) != 0)
                {
                    if ((f & 0x10) != 0)
                        back2 = width;
                    else if ((f & 8) != 0)
                        back1 = width;
                    start = g.LineCount == 1 || chain;
                }

                if ((f & 1) != 0 && start)
                {
                    if (vertical)
                    {
                        if ((f & 8) == 0)
                        {
                            if ((f & 0x10) != 0)
                                back2 = width;
                        }
                        else if (!silentParent)
                            back1 = width;
                        if ((f & 0x1A) == 0x1A && !silentParent)
                            back1 = back2 = width;
                    }
                    else
                    {
                        if ((f & 0x10) == 0)
                        {
                            if ((f & 8) != 0)
                                back1 = width;
                        }
                        else
                            back2 = width;
                        if ((f & 0x1A) == 0x1A)
                            back1 = back2 = width;
                    }
                }
            }

            int x1 = ox + s.X1, y1 = oy + s.Y1, x2 = ox + s.X2, y2 = oy + s.Y2;
            if (vertical)
                Stroke(x1 + across, y1 + e1 + back1, x2 + across, y2 + e2 - back2, pattern, width, f, colour);
            else
                Stroke(x1 + e1 + back1, y1 + across, x2 + e2 - back2, y2 + across, pattern, width, f, colour);
            if (!heads)
                continue;

            // The arrowheads (0x458126): an end flagged 0x10 gets one at the segment's end, 8 at its start, as the
            // clipped ends say.
            start = true;
            if ((f & 2) != 0)
            {
                int head = (f & 0x10) != 0 ? 8 : (f & 8) != 0 ? 0x10 : 0;
                if (vertical)
                    Arrow(width, head, x2 + across, y2 + e2, x2 + across, y1 + e1, colour);
                else
                    Arrow(width, head, x2 + e2, y1 + across, x1 + e1, y2 + across, colour);
                start = g.LineCount == 1 || chain;
            }

            if ((f & 1) != 0 && start)
            {
                int head = (f & 8) == 0 ? ((f & 0x10) != 0 ? 0x10 : 0) : vertical && silentParent ? 0 : 8;
                if (vertical)
                    Arrow(width, head, x2 + across, y1 + e1, x2 + across, y2 + e2, colour);
                else
                    Arrow(width, head, x1 + e1, y1 + across, x2 + e2, y2 + across, colour);
            }
        }
    }

    /// <summary>An arrowhead (<c>0x458126</c>): flag 8 puts its tip on the first point, 0x10 on the second.</summary>
    private void Arrow(int width, int head, int x1, int y1, int x2, int y2, int colour)
    {
        if ((head & 8) != 0)
            Head(x1, y1, x2, y2, false, width, colour);
        if ((head & 0x10) != 0)
            Head(x1, y1, x2, y2, true, width, colour);
    }

    /// <summary>
    /// A segment's stroke (<c>0x433B56</c>): a solid line clipped at the ends flagged 1 and 2 with the margin
    /// elsewhere, and drawn both ways when flagged 0x2000; a dotted (2) or dashed (3) line by the pattern painter.
    /// </summary>
    private void Stroke(int x1, int y1, int x2, int y2, int pattern, int width, uint flags, int colour,
        ClipRectangle? within = null)
    {
        if (pattern != 1)
        {
            Edge(-1, x1, y1, x2, y2, width, colour, pattern == 2 ? LineStyle.Dotted : LineStyle.Dashed,
                exact: (Exact)(flags & 3));
            return;
        }

        ClipRectangle? clip = null;
        if ((flags & 3) != 0 && (x1 == x2 || y1 == y2))
        {
            int l = x1 - Margin, t = y1 - Margin, r = x2 + Margin, b = y2 + Margin;
            if (x1 == x2)
            {
                if ((flags & 1) != 0) t = y1;
                if ((flags & 2) != 0) b = y2;
            }
            else
            {
                if ((flags & 1) != 0) l = x1;
                if ((flags & 2) != 0) r = x2;
            }

            clip = new ClipRectangle(l, t, r, b);
        }

        if (within is { } w)
            clip = clip is { } c ? Intersect(c, w) : w;

        if ((flags & 0x2000) != 0)
            _primitives.Add(new Primitive(PrimitiveKind.Line, -1, x2, y2, x1, y1, width, colour, clip: clip));
        _primitives.Add(new Primitive(PrimitiveKind.Line, -1, x1, y1, x2, y2, width, colour, clip: clip));
    }

    /// <summary>The colour of the pen a page's DC holds while the chart is drawn (<c>BLACK_PEN</c>).</summary>
    private const int StockBlack = 0;

    /// <summary>
    /// A stacked group's frame (styles 4, 9, 14 and 33), drawn with its first box's border and shadow around the
    /// group: in pieces in styles 14 and 33, broken at each run of hidden boxes with a hairline down its middle.
    /// </summary>
    private void PaintFrame(Group g, int ox, int oy)
    {
        if (g.Style is not (4 or 9 or 14 or 33))
            return;
        ref readonly var first = ref g.Entries[0];
        int shape = Shape(g, first);
        var r = new Bounds(g.Rect.Left, 0, g.Rect.Right, g.Rect.Bottom);
        if ((first.Kind & EntryKind.Encloses) != 0 && (first.Flags & EntryFlags.GroupsHidden) == 0)
            r.Bottom -= first.Field100;
        switch (g.Style)
        {
            case 4:
                r.Left += g.HorizontalGap;
                if (g.LineShadow != 0 && g.LineShadowX < 0)
                    r.Left -= g.LineShadowX;
                r.Left += g.LineThickness / 2;
                break;
            case 9:
                r.Right -= g.HorizontalGap;
                if (g.LineShadow != 0 && g.LineShadowX > 0)
                    r.Right -= g.LineShadowX;
                r.Right -= g.LineThickness / 2;
                break;
            case 33:
            {
                int shown = g.Count - g.Extra;
                r.Bottom = g.Entries[g.Count - 1].Rect.Bottom;
                r.Left = Math.Min(first.Frame.Left, -first.ReachLeft);
                r.Right = Math.Max(first.Frame.Right, first.ReachRight);
                for (int i = 1; i < shown; i++)
                {
                    ref readonly var e = ref g.Entries[i];
                    r.Left = Math.Min(Math.Min(r.Left, e.Frame.Left), -e.ReachLeft);
                    r.Right = Math.Max(Math.Max(r.Right, e.Frame.Right), e.ReachRight);
                }

                var outer = Room(first);
                r.Left -= outer.Left;
                r.Right += outer.Right;
                break;
            }
        }

        var room = Room(first);
        var piece = r;
        bool cut = false, inRun = false;
        if (g.Style is 14 or 33)
        {
            int shown = g.Count - g.Extra;
            for (int i = 1; i < shown; i++)
            {
                ref readonly var e = ref g.Entries[i];
                if ((e.Flags & EntryFlags.Hidden) == 0 || i == shown - 1)
                {
                    if (inRun)
                    {
                        if (_walk == Walk.Chart)
                        {
                            // 0x433B56 takes the pen the DC holds, and the line painter has restored the page's own:
                            // the stock black pen, whatever the border's colour.
                            int x = ox + (r.Right + r.Left) / 2;
                            Stroke(x, oy + piece.Bottom, x, oy + e.Rect.Top, 1, 0, 0, StockBlack);
                        }

                        inRun = cut = false;
                        piece.Top = r.Top = e.Rect.Top;
                    }
                }
                else if (!inRun)
                {
                    piece.Bottom = e.Rect.Top + room.Bottom;
                    if (_walk == Walk.Chart)
                        Border(first, piece, 0, 0, shape, ox, oy);
                    inRun = cut = true;
                }
            }
        }

        if (g.Style == 33)
            r.Bottom -= first.Field100;
        if (cut)
            return;
        if (_walk != Walk.Shadows)
            Border(first, r, 0, 0, shape, ox, oy);
        else
            Shadow(first, r, 0, 0, shape, ox, oy);
    }

    /// <summary>The shape a box is drawn in (<c>0x42B99F</c>): none in the stacked and text-list styles, or for a box
    /// that encloses its group.</summary>
    private static int Shape(Group g, in BoxEntry e) =>
        g.Style is 4 or 9 or 13 or 14 or 18 or 19 or 28 or 33 || (e.Kind & EntryKind.Encloses) != 0 ? 0 : e.Shape;

    /// <summary>The room inside a box's rectangle around its outline (<c>0x43833A</c>): its border and shadow, or
    /// none for a box without a border or a silent position.</summary>
    private static Bounds Room(in BoxEntry e)
    {
        if ((e.Kind & EntryKind.Borderless) != 0 || e.Box < 0)
            return default;
        int border = e.BorderOuter + e.BorderGap + e.BorderInner;
        return new Bounds(border + e.Shadow.Left, border + e.Shadow.Top, border + e.Shadow.Right, border + e.Shadow.Bottom);
    }

    /// <summary>A box's or frame's rectangle as its border and shadow are drawn around it: down to its frame, less its
    /// shadow's room, and down over its enclosed group.</summary>
    private static Bounds Outlined(in BoxEntry e, Bounds rect, int frameTop, int frameBottom)
    {
        var r = new Bounds(rect.Left, rect.Top + frameTop, rect.Right, frameBottom != 0 ? rect.Top + frameBottom : rect.Bottom);
        r.Left += e.Shadow.Left;
        r.Top += e.Shadow.Top;
        r.Right -= e.Shadow.Right;
        r.Bottom -= e.Shadow.Bottom;
        if ((e.Kind & EntryKind.Encloses) != 0 && (e.Flags & EntryFlags.GroupsHidden) == 0)
            r.Bottom += e.Field100;
        return r;
    }

    /// <summary>A rectangle less a pen's width (<c>0x42E965</c>): half on the left and top, the rest on the right and
    /// bottom.</summary>
    private static Bounds Inset(Bounds r, int width) =>
        new(r.Left + width / 2, r.Top + width / 2, r.Right - (width - width / 2), r.Bottom - (width - width / 2));

    private static Bounds Moved(Bounds r, int dx, int dy) => new(r.Left + dx, r.Top + dy, r.Right + dx, r.Bottom + dy);

    /// <summary>
    /// The border painter (<c>0x43006B</c>): a box's border, or in the second walk the outlines of a raised, sunken
    /// or framed shadow (types 5 to 8), stepped out towards its offsets in one colour and away in the other.
    /// </summary>
    private void Border(in BoxEntry e, Bounds rect, int frameTop, int frameBottom, int shape, int ox, int oy)
    {
        if ((e.Kind & EntryKind.Borderless) != 0)
            return;
        var r = Outlined(e, rect, frameTop, frameBottom);
        if (e.ShadowType is not (5 or 6 or 7 or 8))
        {
            if (_walk != Walk.SecondShadows)
                Outline(e, r, e.BorderColour, e.BorderColour, shape, e.BorderPattern, ox, oy);
            return;
        }

        if (_walk != Walk.SecondShadows)
        {
            Outline(e, r, e.BorderColour, e.BorderColour, shape, e.BorderPattern, ox, oy);
            return;
        }

        int n = Math.Max(Math.Abs(e.ShadowY), Math.Abs(e.ShadowX));
       var (towards, away) = e.ShadowType is 5 or 7 ? (e.ShadowColour, e.ShadowHighlight) : (e.ShadowHighlight, e.ShadowColour);
        for (int pass = 0; pass < 2; pass++)
        {
            int sign = pass == 0 ? 1 : -1, colour = pass == 0 ? towards : away;
            for (int k = 0; k < n; k++)
            {
                int dx = sign * Step(e.ShadowX, n, k), dy = sign * Step(e.ShadowY, n, k);
                var step = r;
                if (e.ShadowType is 5 or 6)
                    step = Moved(r, dx, dy);
                else
                {
                    // A frame grows on the side each offset points to.
                    if (dx < 0) step.Left += dx; else step.Right += dx;
                    if (dy < 0) step.Top += dy; else step.Bottom += dy;
                }

                Outline(e, step, colour, colour, shape, e.BorderPattern, ox, oy);
            }
        }
    }

    /// <summary>
    /// The shadow painter (<c>0x42F614</c>), in the first walk: a drop shadow filled, a block, tapered or flared one
    /// as stepped outlines, an outline shadow as the border moved; the box's own rectangle left out of all of them
    /// unless the box is shaped. Raised, sunken and framed shadows wait for the second walk.
    /// </summary>
    private void Shadow(in BoxEntry e, Bounds rect, int frameTop, int frameBottom, int shape, int ox, int oy)
    {
        if ((e.Kind & EntryKind.Borderless) != 0)
            return;
        var r = Outlined(e, rect, frameTop, frameBottom);
        int w = e.BorderOuter, from = _primitives.Count;
        ClipRectangle? exclude = null;
        if (shape == 0)
        {
            var x = r;
            if (e.ShadowType is < 1 or > 4)
                x = new Bounds(x.Left + w / 2, x.Top + w / 2, x.Right - w / 2, x.Bottom - w / 2);
            else if (w == 1)
            {
                if (e.ShadowType == 4 ? e.ShadowX != 0 : e.ShadowX > 0)
                    x.Right--;
                if (e.ShadowY > 0)
                    x.Bottom--;
            }

            exclude = new ClipRectangle(ox + x.Left, oy + x.Top, ox + x.Right, oy + x.Bottom);
        }

        int n = Math.Max(Math.Abs(e.ShadowY), Math.Abs(e.ShadowX));
        switch (e.ShadowType)
        {
            case 1:
            {
                // A drop shadow is moved by its offsets and by the outer line's half towards them.
                int sx = e.ShadowX > 0 ? w - w / 2 : e.ShadowX < 0 ? -(w / 2) : 0;
                int sy = e.ShadowY > 0 ? w - w / 2 : e.ShadowY < 0 ? -(w / 2) : 0;
                Fill(e.Box, shape, e.ShapeRatio, Moved(r, e.ShadowX + sx, e.ShadowY + sy), e.ShadowColour, w, ox, oy);
                break;
            }

            case 2:
                for (int k = 0; k < n; k++)
                    Outline(e, Moved(r, Step(e.ShadowX, n, k), Step(e.ShadowY, n, k)), e.ShadowColour, null, shape, 1, ox, oy);
                break;
            case 3 or 4:
                for (int k = 0; k < n; k++)
                {
                    var step = Moved(r, 0, Step(e.ShadowY, n, k));
                    int across = Math.Abs(Step(e.ShadowX, n, k));
                    if (e.ShadowType == 3)
                        (step.Left, step.Right) = (step.Left + across, step.Right - across);
                    else if (e.ShadowX != 0)
                        (step.Left, step.Right) = (step.Left - across, step.Right + across);
                    Outline(e, step, e.ShadowColour, null, shape, 1, ox, oy);
                }

                break;
            case 5 or 6 or 7 or 8:
                _secondShadows = true;
                break;
            case 9:
                Outline(e, Moved(r, e.ShadowX, e.ShadowY), e.ShadowColour, e.ShadowHighlight, shape, 1, ox, oy);
                break;
        }

        if (exclude is { } ex)
        {
            for (int i = from; i < _primitives.Count; i++)
                _primitives[i] = _primitives[i] with { Exclude = ex };
        }
    }

    /// <summary>
    /// A box's outline (<c>0x42ECD2</c>): its outer line inside <paramref name="rect"/>, and a double border's inner
    /// line when it has a colour for it, in the box's shape. Both lines' patterns run in the wider line's unit.
    /// </summary>
    private void Outline(in BoxEntry e, Bounds rect, int colour, int? innerColour, int shape, int pattern, int ox, int oy)
    {
        var style = pattern switch { 1 => LineStyle.Solid, 2 => LineStyle.Dotted, 3 => LineStyle.Dashed, _ => LineStyle.None };
        if (style == LineStyle.None)
            return;
        int w = e.BorderOuter, inner = e.BorderInner, unit = w;
        var inside = rect;
        if (inner != 0)
        {
            int by = e.BorderOuter + e.BorderGap;
            inside = new Bounds(rect.Left + by, rect.Top + by, rect.Right - by, rect.Bottom - by);
            unit = Math.Max(e.BorderOuter, inner);
        }

        bool drawInner = inner != 0 && innerColour is not null;
        var line = Inset(rect, w);
        var innerLine = Inset(inside, inner);
        switch (shape)
        {
            case 1:
            {
                int d;
                if (inner == 0)
                    d = 2 * Corner(line.Width, line.Height, e.ShapeRatio);
                else
                {
                    d = 2 * Corner(innerLine.Width, innerLine.Height, e.ShapeRatio);
                    if (drawInner)
                        Rounded(e.Box, ox + innerLine.Left, oy + innerLine.Top, ox + innerLine.Right, oy + innerLine.Bottom, inner,
                            innerColour!.Value, style, d, unit);
                    d += (e.BorderOuter + e.BorderGap - e.BorderOuter / 2 + inner / 2) * 2;
                }

                Rounded(e.Box, ox + line.Left, oy + line.Top, ox + line.Right, oy + line.Bottom, w, colour, style, d, unit);
                break;
            }

            case 2:
            {
                // A double border's outer edges start their pattern level with the inner line's. The program keeps
                // where the inner line's edge starts in the offset itself and takes the outer line's start from it
                // only when it isn't 0, so an inner edge starting at the group's own x of 0 leaves no offset.
                int offset = drawInner ? innerLine.Left + Corner(innerLine.Width, innerLine.Height, e.ShapeRatio) : 0;
                if (offset != 0)
                    offset -= line.Left + Corner(line.Width, line.Height, e.ShapeRatio);
                OctagonLoop(e.Box, ox + line.Left, oy + line.Top, ox + line.Right, oy + line.Bottom, w, colour, style, unit,
                    ratio: e.ShapeRatio, offset: offset);
                if (drawInner)
                    OctagonLoop(e.Box, ox + innerLine.Left, oy + innerLine.Top, ox + innerLine.Right, oy + innerLine.Bottom, inner,
                        innerColour!.Value, style, unit, ratio: e.ShapeRatio, offset: 0);
                break;
            }

            default:
            {
                // A double border's patterned outer line starts its pattern level with the inner line (0x42D75D).
                int inset = drawInner ? w / 2 + 2 + inner / 2 : 0;
                Loop(e.Box, ox + line.Left, oy + line.Top, ox + line.Right, oy + line.Bottom, w, colour, style, unit: unit, inset: inset);
                if (drawInner)
                    Loop(e.Box, ox + innerLine.Left, oy + innerLine.Top, ox + innerLine.Right, oy + innerLine.Bottom, inner,
                        innerColour!.Value, style, unit: unit);
                break;
            }
        }
    }

    /// <summary>
    /// A fill (<c>0x43170A</c>) inside <paramref name="rect"/> less a pen <paramref name="inset"/> wide: a rounded
    /// rectangle one larger to the right and down, an octagon, or a rectangle.
    /// </summary>
    private void Fill(int box, int shape, double ratio, Bounds rect, int colour, int inset, int ox, int oy)
    {
        var r = Moved(Inset(rect, inset), ox, oy);
        switch (shape)
        {
            case 1:
            {
               // The corners are sized from the rectangle before the inset.
                int d = 2 * Corner(rect.Width, rect.Height, ratio);
                _primitives.Add(new Primitive(PrimitiveKind.RoundRectangle, box, r.Left, r.Top, r.Right + 1, r.Bottom + 1, 0,
                    colour, points: [d, d]));
                break;
            }

            case 2:
                _primitives.Add(new Primitive(PrimitiveKind.Polygon, box, r.Left, r.Top, r.Right, r.Bottom, 0, colour,
                    points: Octagon(r.Left, r.Top, r.Right, r.Bottom, ratio)));
                break;
            default:
                // A polygon through the corners, so a rectangle upside down fills the same.
                _primitives.Add(new Primitive(PrimitiveKind.FillRectangle, box, Math.Min(r.Left, r.Right), Math.Min(r.Top, r.Bottom),
                    Math.Max(r.Left, r.Right), Math.Max(r.Top, r.Bottom), 0, colour));
                break;
        }
    }

    // The window's background colour (0x5334A4), which a box with the default fill is filled with.
    private const int WindowColour = 0xFFFFFF;

    /// <summary>
    /// The box painter (<c>DrawPosition</c>): in the first walk the box's shadow; otherwise its fill, its fields'
    /// text and the lines between them, and its border; after a second walk, only the border.
    /// </summary>
    private void PaintBox(Group g, int index, int ox, int oy)
    {
        ref readonly var e = ref g.Entries[index];
        if ((e.Kind & EntryKind.Unpainted) != 0)
            return;
        bool hidden = (e.Flags & EntryFlags.Hidden) != 0;
        bool listed = (e.Kind & EntryKind.Listed) != 0 && (e.Kind & EntryKind.Encloses) == 0;
        int shape = Shape(g, e);
        if (_walk == Walk.Shadows)
        {
            if (!listed && !hidden && e.ShadowType != 0)
                Shadow(e, e.Rect, e.Frame.Top, e.Frame.Bottom, shape, ox, oy);
            if (e.ShadowType is > 4 and < 9)
                _secondShadows = true;
            return;
        }

        if (_afterSecond)
        {
            if (!listed && !hidden)
                Border(e, e.Rect, e.Frame.Top, e.Frame.Bottom, shape, ox, oy);
            return;
        }

        if (!hidden)
        {
            bool transparent = (uint)e.FillColour >> 24 == 0xFF || g.Style is 13 or 18;
            bool bordered = (e.Kind & (EntryKind.Listed | EntryKind.Borderless)) == 0 || (e.Kind & EntryKind.Encloses) != 0;
            var r = e.Rect;
            if (e.Frame.Bottom != 0)
                r.Bottom = e.Rect.Top + e.Frame.Bottom;
            r.Top += e.Frame.Top;
            if (bordered)
            {
                r.Left += e.Shadow.Left;
                r.Top += e.Shadow.Top;
                r.Right -= e.Shadow.Right;
                r.Bottom -= e.Shadow.Bottom;
            }

            // A white fill and the default are filled with the window's colour; a transparent one isn't filled.
            bool white = (e.FillColour & 0xFFFFFF) == 0xFFFFFF;
            if (!transparent)
                Fill(e.Box, shape, e.ShapeRatio, r, white ? WindowColour : e.FillColour, bordered ? e.BorderOuter : 0, ox, oy);
            PaintFields(g, e, ox, oy);
        }

        if (!listed && !hidden)
            Border(e, e.Rect, e.Frame.Top, e.Frame.Bottom, shape, ox, oy);
    }

    /// <summary>
    /// The inside of a box's shape (<c>0x42E9B3</c>): its rectangle within the inner line of a double border or the
    /// outer line of a single one, and the corner of that line, the size across a rounded corner or along an octagon's
    /// cut.
    /// </summary>
    private static (Bounds Inside, int Corner) Inside(in BoxEntry e, int shape, Bounds rect)
    {
        bool borderless = (e.Kind & EntryKind.Borderless) != 0;
        bool inner = e.BorderInner != 0 && !borderless;
        var outer = borderless ? rect : Inset(rect, e.BorderOuter);
        var inside = inner ? Inset(new Bounds(rect.Left + e.BorderOuter + e.BorderGap, rect.Top + e.BorderOuter + e.BorderGap,
            rect.Right - e.BorderOuter - e.BorderGap, rect.Bottom - e.BorderOuter - e.BorderGap), e.BorderInner) : outer;
        return shape switch
        {
            // A rounded box's corners are sized from its rectangle before the line's inset, both lines' alike.
            1 => (inside, 2 * Corner(rect.Width, rect.Height, e.ShapeRatio)),
            2 => (inside, Corner(inside.Width, inside.Height, e.ShapeRatio)),
            _ => (inside, 0),
        };
    }

    /// <summary>
    /// Where a line across the inside of a box's shape at height <paramref name="y"/> starts and ends
    /// (<c>0x431B4F</c>): the inside's edges, or nearer in on a rounded corner's circle or an octagon's cut.
    /// </summary>
    private static (int Left, int Right) Across(in BoxEntry e, int shape, Bounds rect, int y)
    {
        var (r, corner) = Inside(e, shape, rect);
        int left = r.Left, right = r.Right;
        if (shape == 1)
        {
            int radius = corner / 2;
            if (y - r.Top < radius)
            {
                double a = radius - (y - r.Top);
                int s = (int)Math.Sqrt((double)radius * radius - a * a) + 1;
                (left, right) = (r.Left + radius - s, r.Right - radius + s);
            }
            else if (r.Bottom - radius < y)
            {
                double a = y - (r.Bottom - radius);
                int s = (int)Math.Sqrt((double)radius * radius - a * a);
                (left, right) = (r.Left + radius - s, r.Right - radius + s);
            }
        }
        else if (shape == 2)
        {
            int down = y - r.Top;
            if (down < corner)
                (left, right) = (r.Left + corner - down, r.Right - corner + down);
            else if (r.Bottom - corner < y)
                (left, right) = (r.Left + corner - (r.Bottom - y) + 1, r.Right - corner + (r.Bottom - y));
        }

        return (left, right);
    }

    /// <summary>
    /// A box's fields (<c>DrawPosition</c>), each in turn: its text and label, then the lines its template draws with
    /// it in a hairline of the border's colour, under it across the box (1) or across its shape (2), and after it down
    /// the box. All are clipped to the box's rectangle.
    /// </summary>
    private void PaintFields(Group g, in BoxEntry e, int ox, int oy)
    {
        if (_groups.Templates is not { } templates || !templates.TryGetValue((e.TemplateKind, e.Template), out var template))
            return;
        var room = Room(e);
        // The box's text and lines are clipped to its rectangle.
        var within = new ClipRectangle(ox + e.Rect.Left, oy + e.Rect.Top, ox + e.Rect.Right, oy + e.Rect.Bottom);
        int first = 0, end = e.FieldCount, top = template.Top, bottom = template.Bottom;
        if ((e.Kind & EntryKind.Listed) != 0)
        {
            (first, end) = (e.FrameFirstField, e.FrameEndField);
            if ((e.Kind & EntryKind.Encloses) == 0)
                top = bottom = 0;
        }

        for (int f = first; f < end && f < template.Fields.Length; f++)
        {
            ref readonly var place = ref e.Places[f];
            ref readonly var field = ref template.Fields[f];
            // Without the shown flag the walk passes the painter no texts (0x42BA58), and only the lines are drawn.
            if ((e.Kind & EntryKind.Shown) != 0)
                PaintFieldText(e, place, field.Text, ox, oy, within);
            int under = oy + place.Y + e.Rect.Top + place.Height;
            if (field.LineUnder == 1)
            {
                Stroke(ox + template.Left + e.Rect.Left + room.Left, under, ox + e.Rect.Right - room.Right - template.Right,
                    under, 1, 1, 0, e.BorderColour, within);
            }
            else if (field.LineUnder == 2)
            {
                // Two below the field, across the inside of the box's shape at that height.
                var r = e.Rect;
                if (e.Frame.Bottom != 0)
                    r.Bottom = r.Top + e.Frame.Bottom;
                r.Top += e.Frame.Top;
                r = new Bounds(r.Left + e.Shadow.Left, r.Top + e.Shadow.Top, r.Right - e.Shadow.Right, r.Bottom - e.Shadow.Bottom);
                var (left, right) = Across(e, Shape(g, e), r, under - oy + 2);
                Stroke(ox + left, under + 2, ox + right, under + 2, 1, 1, 0, e.BorderColour, within);
            }

            if (field.LineAfter is 1 or 2)
            {
                int x = place.Room + place.X;
                x = x < e.LineX && e.LineX < x + 4 ? e.LineX + e.Rect.Left - 1 : x + e.Rect.Left + 2;
                int above = top, below = bottom;
                if (field.LineAfter == 2)
                {
                    int inset = e.BorderInner != 0 ? e.BorderInner : e.BorderOuter;
                    (above, below) = (room.Top - inset, room.Bottom - inset);
                }
                else
                {
                    above += room.Top;
                    below += room.Bottom;
                }

                Stroke(ox + x, oy + e.Rect.Top + e.Frame.Top + above, ox + x, oy + e.Frame.Bottom + e.Rect.Top - below, 1, 1, 0,
                    e.BorderColour, within);
            }
        }
    }
}
