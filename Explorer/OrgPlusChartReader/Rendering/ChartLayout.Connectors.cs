namespace OrgPlusChartReader.Rendering;

/// <summary>A connector's path (docs/rendering/connectors.md): its corners in order, from the end drawn first to the other.</summary>
public readonly struct ConnectorPath
{
    public ConnectorPath(int connector, int[] points, bool reversed, bool headsSwapped = false)
    {
        Connector = connector;
        Points = points;
        Reversed = reversed;
        HeadsSwapped = headsSwapped;
    }

    /// <summary>The index of the connector in <see cref="Chart.Connectors"/>.</summary>
    public int Connector { get; }

    /// <summary>The corners as x, y pairs: the first on the edge of the box the path starts at, the last on the other's.</summary>
    public int[] Points { get; }

    /// <summary>Whether the path starts at the connector's stored end box rather than its start box.</summary>
    public bool Reversed { get; }

    /// <summary>
    /// Whether the arrowheads stand at each other's ends: when both ends are on the same kind of side and the start is
    /// the outer (docs/rendering/connectors.md#before-routing).
    /// </summary>
    public bool HeadsSwapped { get; }
}

public sealed partial class ChartLayout
{
    /// <summary>Each connector's path, in the order of <see cref="Chart.Connectors"/>.</summary>
    public ConnectorPath[] Connectors { get; private set; } = Array.Empty<ConnectorPath>();

    private const int TakenOffset = 4;

    /// <summary>
    /// The connectors' paths (docs/rendering/connectors.md), measured between boxes in rows, pairs, fours and columns and at
    /// different levels. The end with the higher-priority side (top, bottom, left, right) is drawn from. The offsets
    /// go to the path's movable segments in order. Each end leaves the middle of its box's outline edge and runs out
    /// to a stub, the first offset for the start and the third for the end; of two ends on the same kind of side, the
    /// outer takes the first:
    /// <list type="bullet">
    /// <item>two tops or two bottoms meet the first offset beyond the outer; a bottom above a top meets the first
    /// offset below the bottom; a top and a bottom otherwise cross at the start + the middle offset;</item>
    /// <item>a top or bottom and a side meet at a corner when each is beyond the other's stub, and otherwise run
    /// between the stubs, the side's the second offset out;</item>
    /// <item>two sides at one height facing each other are joined straight, and at different heights turn the
    /// first offset out from the end; the outer side's stub beyond the other end's edge turns down or up to it;
    /// otherwise the path goes round below both boxes, the middle offset below the lower, or above both, the middle
    /// offset above the higher, when the end is higher than the start;</item>
    /// <item>on boxes one above another, a top or bottom and another that don't face each other go round the right
    /// of both, the middle offset beyond the further right edge; two sides cross between the boxes, the middle offset
    /// from the start towards the other end.</item>
    /// </list>
    /// </summary>
    private ConnectorPath[] PlaceConnectors()
    {
        if (_chart.Connectors.Length == 0)
        {
            return Array.Empty<ConnectorPath>();
        }

        var paths = new ConnectorPath[_chart.Connectors.Length];
        for (int c = 0; c < _chart.Connectors.Length; c++)
        {
            var connector = _chart.Connectors[c];
            var r = connector.Record;
            int a = connector.From, b = connector.To;
            var sa = r.FromAnchor;
            var sb = r.ToAnchor;
            bool reversed = Rank(sb) < Rank(sa);
            if (reversed)
            {
                (a, b) = (b, a);
                (sa, sb) = (sb, sa);
            }

            var points = RawPath(a, sa, b, sb, Offset(r.Distance1), Offset(r.Distance2), Offset(r.Distance3));
            paths[c] = new ConnectorPath(c, Simplify(points), reversed, sa == sb && Outward(a, sa) > Outward(b, sb));
        }

        return paths;
    }

    /// <summary>
    /// A connector's offsets once the program has routed it (<c>0x44FFA1</c>;
    /// docs/rendering/connectors.md#routing-sets-the-offsets): an unset offset takes the stub of the start box's group,
    /// and the offset the route sizes from the boxes is set to half their gap when any was unset, or else brought
    /// within the gap. The boxes are indexes in <see cref="Chart.Boxes"/>; a connector just drawn has all three unset.
    /// </summary>
    internal (int D1, int D2, int D3) Route(int a, ConnectorRecord.Anchor sa, int b, ConnectorRecord.Anchor sb, int d1, int d2, int d3)
        => Route(this, a, sa, this, b, sb, d1, d2, d3);

    /// <summary>
    /// As <see cref="Route(int, ConnectorRecord.Anchor, int, ConnectorRecord.Anchor, int, int, int)"/>, with each end's
    /// box as a layout of its own placed it: the program keeps each end's rectangle in the connector, and after an edit
    /// routes it once with only the start's updated (<c>0x453D28</c>).
    /// </summary>
    internal static (int D1, int D2, int D3) Route(ChartLayout la, int a, ConnectorRecord.Anchor sa, ChartLayout lb, int b, ConnectorRecord.Anchor sb,
        int d1, int d2, int d3)
    {
        bool unset = d1 == 0 || d2 == 0 || d3 == 0;
        if (unset)
        {
            // The line-to-box gap of the start box's group, 4 more when under 9 and else 4 less (0x44F1E4).
            int gap = la.Read.Groups[la._chart.Groups[la.GroupOf(a)].Id]?.LineToBox ?? 22;
            int stub = gap < 9 ? gap + 4 : gap - 4;
            if (d1 == 0) d1 = stub;
            if (d2 == 0) d2 = stub;
            if (d3 == 0) d3 = stub;
        }

        if (Rank(sb) < Rank(sa))
        {
            (a, b) = (b, a);
            (sa, sb) = (sb, sa);
            (la, lb) = (lb, la);
        }

        var (s, e) = (la.RouterEdges(a), lb.RouterEdges(b));
        int takenS = la.Taken(a, sa) ? TakenOffset : 0, takenE = lb.Taken(b, sb) ? TakenOffset : 0;
        bool across = sa == ConnectorRecord.Anchor.Left && sb == ConnectorRecord.Anchor.Right;
        if (!across && !(sa == ConnectorRecord.Anchor.Top && sb == ConnectorRecord.Anchor.Bottom))
            return (d1, d2, d3);

        // Along the sides' direction (x for left and right, y for top and bottom), and the other way.
        int sNear = across ? s.Left : s.Top, eFar = across ? e.Right : e.Bottom;
        int sMid = across ? s.Top + (s.Bottom - s.Top) / 2 : s.Left + (s.Right - s.Left) / 2;
        int eMid = across ? e.Top + (e.Bottom - e.Top) / 2 : e.Left + (e.Right - e.Left) / 2;
        if (eFar < sNear)
        {
            // Facing each other: a straight line when the ends are within 8 of level, else the turn half way across
            // the gap (the start's middle moved 4 when either side is taken, for top and bottom alone).
            int moved = !across && (takenS != 0 || takenE != 0) ? TakenOffset : 0;
            if (Math.Abs(sMid + moved - eMid) < 8)
                return (d1, d2, d3);
            int half = (sNear - eFar) / 2;
            if (unset)
                d1 = half;
            else if (d1 >= 2 * half)
                d1 = 2 * half - 1;
            else if (d1 <= 0)
                d1 = half;
            return (d1, d2, d3);
        }

        bool apart = across ? s.Bottom < e.Top || e.Bottom < s.Top : s.Right < e.Left || e.Right < s.Left;
        if (apart)
        {
            // Beside each other: across half way between the ends, as moved off taken sides.
            int sign = sMid < eMid ? 1 : -1;
            int hs = (eMid - sign * takenE - (sMid + sign * takenS)) / 2;
            int h = Math.Abs(hs);
            if (unset)
                d2 = h;
            else if (d2 >= 2 * h)
                d2 = 2 * h - 1;
            else if (d2 <= 0 && hs < 1)
                d2 = h;
        }

        return (d1, d2, d3);
    }

    // A connector's corners from end a's side sa to end b's sb, as the program's route (0x44FFA1) gives its segments:
    // before corners that repeat or stand in a straight run are dropped.
    private List<int> RawPath(int a, ConnectorRecord.Anchor sa, int b, ConnectorRecord.Anchor sb, int d1, int d2, int d3)
    {
        var (x1, y1) = Anchor(a, sa);
        var (x2, y2) = Anchor(b, sb);

        var (ux1, uy1) = Out(sa);
        var (ux2, uy2) = Out(sb);
        bool v1 = uy1 != 0, v2 = uy2 != 0;
        // Of two ends on the same kind of side, the outer one's stub is the first offset and the other's the third.
        bool laterOuter = sa == sb && Outward(b, sb) > Outward(a, sa);
        var pa = ConnectorEdges(a);
        var pb = ConnectorEdges(b);
        // Two tops or bottoms that don't face each other go round the boxes: two of a kind when the outer end is
        // over the other box, round its right; a top and a bottom when the boxes overlap across, round the end's
        // box's right, or its left when that would run through the start's box.
        int roundSide = sa != sb && Within(pb.OutlineRight + d2, pa) ? -1 : 1;
        bool roundAbout = v1 && v2 && !((y2 - y1) * uy1 > 0 && (y1 - y2) * uy2 > 0)
            && (sa != sb ? pa.OutlineLeft < pb.OutlineRight && pb.OutlineLeft < pa.OutlineRight : laterOuter ? Over(x2, pa) : Over(x1, pb));

        // A top or bottom end is moved 4 towards the other end when its side is taken by the box's own lines,
        // and the end drawn from also when its box's top is (docs/rendering/connectors.md); to the right, the way the route goes,
        // when it goes round the right.
        int e1 = laterOuter ? d3 : d1, e2 = laterOuter ? d1 : d3;
        int sy1 = y1 + e1 * uy1;
        bool corner = v1 && !v2 && (y2 - sy1) * uy1 >= 0 && (x1 - (x2 + e2 * ux2)) * ux2 >= 0;
        int sideStub = SideStub(x2, ux2, d2, sy1, y2, pa);
        bool startMoved = v1 && Taken(a, ConnectorRecord.Anchor.Top);
        if (startMoved)
        {
            // The way the route first goes.
            x1 += (roundAbout ? roundSide : Toward(x1, v2 || corner ? x2 : sideStub)) * TakenOffset;
        }

        if (v2 && Taken(b, sb))
        {
            x2 += (roundAbout ? roundSide : Toward(x2, x1)) * TakenOffset;
        }

        int sx1 = x1 + e1 * ux1;
        int sx2 = x2 + e2 * ux2, sy2 = y2 + e2 * uy2;
        bool facing = (x2 - x1) * ux1 + (y2 - y1) * uy1 > 0 && (x1 - x2) * ux2 + (y1 - y2) * uy2 > 0;
        var points = new List<int>();
        bool round = false;
        bool above = pa.OutlineBottom < pb.OutlineTop || pb.OutlineBottom < pa.OutlineTop;
        if (roundAbout)
        {
            int far = Side(sa != sb || laterOuter ? pb : pa, roundSide);
            int xm = far + roundSide * (d2 + (startMoved ? TakenOffset : 0));
            points.AddRange(new[] { x1, y1, x1, sy1, xm, sy1, xm, sy2, x2, sy2, x2, y2 });
        }
        else if (v1 && v2)
        {
            if (uy1 == uy2)
            {
                // Joined across the first offset beyond the outer of the two.
                int y = (uy1 > 0 ? Math.Max(y1, y2) : Math.Min(y1, y2)) + d1 * uy1;
                points.AddRange(new[] { x1, y1, x1, y, x2, y, x2, y2 });
            }
            else if (facing)
            {
                // A bottom above a top: across the first offset below the bottom, but at most 1 above the top.
                int y = Math.Min(y2 + d1, y1 - 1);
                points.AddRange(new[] { x1, y1, x1, y, x2, y, x2, y2 });
            }
            else
            {
                int xm = x1 + Math.Sign(x2 - x1) * d2;
                points.AddRange(new[] { x1, y1, sx1, sy1, xm, sy1, xm, sy2, sx2, sy2, x2, y2 });
            }
        }
        else if (v1)
        {
            if ((y2 - sy1) * uy1 >= 0 && (x1 - sx2) * ux2 >= 0)
            {
                points.AddRange(new[] { x1, y1, x1, y2, x2, y2 });
            }
            else
            {
                points.AddRange(new[] { x1, y1, sx1, sy1, sideStub, sy1, sideStub, y2, x2, y2 });
            }
        }
        else if (y1 == y2 && (x2 - x1) * ux1 > 0 && (x1 - x2) * ux2 > 0)
        {
            // Straight across; 4 lower when either side is taken.
            int y = Taken(a, sa) || Taken(b, sb) ? y1 + TakenOffset : y1;
            points.AddRange(new[] { x1, y, x2, y });
        }
        else if (facing)
        {
            // Sides facing each other at different heights: the turn is the first offset out from the end.
            int x = x2 + d1 * ux2;
            points.AddRange(new[] { x1, y1, x, y1, x, y2, x2, y2 });
        }
        else if (laterOuter
            ? (sx2 - x1) * ux1 >= 0 && (y1 < pb.OutlineTop || y1 > pb.OutlineBottom)
            : (sx1 - x2) * ux2 >= 0 && (y2 < pa.OutlineTop || y2 > pa.OutlineBottom))
        {
            // One turn, at the outer end's stub, when the other end's height is clear of the outer box.
            int x = laterOuter ? sx2 : sx1;
            points.AddRange(new[] { x1, y1, x, y1, x, y2, x2, y2 });
        }
        else if (above)
        {
            // Sides of boxes one above another: across between them, the middle offset from the start (as moved
            // aside, below) towards the other end.
            int sign = Math.Sign(y2 - y1);
            int y = y1 + sign * (d2 + (Taken(a, sa) ? TakenOffset : 0));
            points.AddRange(new[] { x1, y1, sx1, sy1, sx1, y, sx2, y, sx2, sy2, x2, y2 });
        }
        else
        {
            // Round the boxes: below both, or above both when the end is higher than the start.
            round = true;
            int y = y2 < y1
                ? Math.Min(ConnectorEdges(a).OutlineTop, ConnectorEdges(b).OutlineTop) - d2
                : Math.Max(ConnectorEdges(a).OutlineBottom, ConnectorEdges(b).OutlineBottom) + d2;
            points.AddRange(new[] { x1, y1, sx1, sy1, sx1, y, sx2, y, sx2, sy2, x2, y2 });
        }

        // A side end on a side taken by the box's lines is left 4 nearer the route's next turn, and a route round
        // from such a start to the other kind of side is 4 further out.
        bool straight = points.Count == 4;
        bool outerA = !v1 && !straight && Taken(a, sa), outerB = !v2 && !straight && Taken(b, sb);
        if (round && outerA && sa != sb)
        {
            int dy = Math.Sign(points[5] - points[1]) * TakenOffset;
            points[5] += dy;
            points[7] += dy;
        }

        if (outerA && points.Count >= 6)
        {
            int dy = Math.Sign(points[5] - points[1]) * TakenOffset;
            points[1] += dy;
            points[3] += dy;
        }

        int n = points.Count;
        if (outerB && n >= 6)
        {
            int dy = Math.Sign(points[n - 5] - points[n - 1]) * TakenOffset;
            points[n - 1] += dy;
            points[n - 3] += dy;
        }
        return points;
    }

    /// <summary>
    /// A routed connector's offsets once the program has kept it on the pages (<c>0x453D28</c>, <c>0x4534E0</c>;
    /// docs/rendering/connectors.md#kept-on-the-pages): of a route of three, four or five segments, the first segment,
    /// the fourth of four, and the third and fifth of five are checked against the area within the margins, and each
    /// that runs past an edge has its offset (the first, second, second and third) cut by how far past it runs and 2
    /// more, to at least 1. The program then routes it again.
    /// </summary>
    internal (int D1, int D2, int D3) KeepOnPages(int a, ConnectorRecord.Anchor sa, int b, ConnectorRecord.Anchor sb, int d1, int d2, int d3,
        int left, int top, int right, int bottom)
    {
        var (ra, rsa, rb, rsb) = Rank(sb) < Rank(sa) ? (b, sb, a, sa) : (a, sa, b, sb);
        var points = RawPath(ra, rsa, rb, rsb, d1, d2, d3);
        int segments = points.Count / 2 - 1;
        Span<int> offsets = stackalloc int[] { d1, d2, d3 };
        bool changed = false;
        foreach (int segment in segments switch { 3 => [0], 4 => [0, 3], 5 => [0, 2, 4], _ => Array.Empty<int>() })
        {
            int x1 = points[2 * segment], y1 = points[2 * segment + 1], x2 = points[2 * segment + 2], y2 = points[2 * segment + 3];
            int past = 0;
            if (y1 == y2)
            {
                if (Math.Min(x1, x2) < left)
                    past = left - Math.Min(x1, x2) + 2;
                else if (right < Math.Max(x1, x2))
                    past = Math.Max(x1, x2) - right + 2;
            }
            else if (Math.Min(y1, y2) < top)
            {
                past = top - Math.Min(y1, y2) + 2;
            }
            else if (bottom < Math.Max(y1, y2))
            {
                past = Math.Max(y1, y2) - bottom + 2;
            }

            if (past == 0)
                continue;
            int which = segment switch { 0 => 0, 4 => 2, _ => 1 };
            offsets[which] = Math.Max(1, offsets[which] - past);
            changed = true;
        }

        return changed ? Route(a, sa, b, sb, offsets[0], offsets[1], offsets[2]) : (d1, d2, d3);
    }

    // The group entry a box stands at.
    internal (int Group, int Index)? EntryOfBox(int box)
    {
        foreach (var group in Read.Groups)
        {
            if (group is null)
                continue;
            for (int i = 0; i < group.Count; i++)
            {
                if ((uint)group.Entries[i].Box < (uint)Boxes.Length && BoxAt(group.Id, i) == box && (group.Entries[i].Flags & Layout.EntryFlags.Silent) == 0)
                    return (group.Id, i);
            }
        }

        return null;
    }

    // A box's rectangle as the connector router holds it: its outline, or a box enclosing a group its own part.
    private (int Left, int Top, int Right, int Bottom) RouterEdges(int box)
    {
        var p = ConnectorEdges(box);
        return (p.OutlineLeft, p.OutlineTop, p.OutlineRight, p.Encloses ? p.OwnBottom - 1 : p.OutlineBottom);
    }

    /// <summary>A segment offset as drawn: 0 is drawn as 22 (docs/rendering/connectors.md#offsets).</summary>
    private static int Offset(uint stored) => stored == 0 ? UnsetOffset : (int)stored;

    private const int UnsetOffset = 22;

    /// <summary>
    /// Where a route from a top or bottom runs down or up to a side end: the side's stub, the second offset out; but
    /// the second offset beyond the start's box when the side end is within it across and the route's heights meet it
    /// (docs/rendering/connectors.md#a-top-or-bottom-with-a-side).
    /// </summary>
    private static int SideStub(int x, int ux, int d2, int fromY, int toY, BoxPlacement start)
    {
        int sx = x + d2 * ux;
        if (start.OutlineLeft < x && x < start.OutlineRight && Math.Min(fromY, toY) < start.OutlineBottom && start.OutlineTop < Math.Max(fromY, toY))
        {
            sx = (ux > 0 ? start.OutlineRight : start.OutlineLeft) + d2 * ux;
        }

        return sx;
    }

    private static bool Within(int x, BoxPlacement box) => box.OutlineLeft < x && x < box.OutlineRight;

    private static int Side(BoxPlacement box, int side) => side > 0 ? box.OutlineRight : box.OutlineLeft;

    /// <summary>Whether an end's x is over a box, within its outline's left and right.</summary>
    private static bool Over(int x, BoxPlacement box) => box.OutlineLeft <= x && x <= box.OutlineRight;

    private static int Toward(int from, int to) => to >= from ? 1 : -1;

    /// <summary>Drops repeated corners and corners in the middle of a straight run.</summary>
    private static int[] Simplify(List<int> points)
    {
        var kept = new List<int>(points.Count);
        for (int i = 0; i < points.Count; i += 2)
        {
            int x = points[i], y = points[i + 1];
            int k = kept.Count;
            if (k >= 2 && kept[k - 2] == x && kept[k - 1] == y)
            {
                continue;
            }

            if (k >= 4 && (kept[k - 4] == kept[k - 2] && kept[k - 2] == x || kept[k - 3] == kept[k - 1] && kept[k - 1] == y))
            {
                kept[k - 2] = x;
                kept[k - 1] = y;
                continue;
            }

            kept.Add(x);
            kept.Add(y);
        }

        return kept.ToArray();
    }

    private static int Rank(ConnectorRecord.Anchor side) => side switch
    {
        ConnectorRecord.Anchor.Top => 0,
        ConnectorRecord.Anchor.Bottom => 1,
        ConnectorRecord.Anchor.Left => 2,
        ConnectorRecord.Anchor.Right => 3,
        _ => 4,
    };

    /// <summary>How far an end's anchor is out in its own direction: of two ends on the same kind of side, the
    /// further out is drawn from.</summary>
    private int Outward(int box, ConnectorRecord.Anchor side)
    {
        var (x, y) = Anchor(box, side);
        var (ux, uy) = Out(side);
        return x * ux + y * uy;
    }

    private static (int, int) Out(ConnectorRecord.Anchor side) => side switch
    {
        ConnectorRecord.Anchor.Top => (0, -1),
        ConnectorRecord.Anchor.Left => (-1, 0),
        ConnectorRecord.Anchor.Right => (1, 0),
        _ => (0, 1),
    };

    /// <summary>
    /// The edges a connector is routed by: a box's outline as the program draws it, but 1 inside it for a stacked box
    /// and 2 below the top for a text list's (docs/rendering/connectors.md).
    /// </summary>
    private BoxPlacement ConnectorEdges(int box)
    {
        var p = Boxes[box];
        if (IsStacked(box))
        {
            return new BoxPlacement(p.Left, p.Top, p.Right, p.Bottom, p.OutlineLeft + 1, p.OutlineTop + 1, p.OutlineRight - 1, p.OutlineBottom - 1);
        }

        return IsTextList(box) ? new BoxPlacement(p.Left, p.Top, p.Right, p.Bottom, p.OutlineLeft, p.OutlineTop + 2, p.OutlineRight, p.OutlineBottom) : p;
    }

    /// <summary>
    /// Where a connector leaves a box: the middle of that edge of its outline, for a box enclosing a group of the
    /// outline of its own part.
    /// </summary>
    private (int, int) Anchor(int box, ConnectorRecord.Anchor side)
    {
        var p = ConnectorEdges(box);
        // A box enclosing a group leaves from its own part, above its divider (docs/rendering/connectors.md#where-an-end-leaves-its-box).
        int bottom = p.Encloses ? p.OwnBottom - 1 : p.OutlineBottom;
        int middle = (p.OutlineTop + bottom) / 2;
        return side switch
        {
            ConnectorRecord.Anchor.Top => (_centre[box], p.OutlineTop),
            ConnectorRecord.Anchor.Left => (p.OutlineLeft, middle),
            ConnectorRecord.Anchor.Right => (p.OutlineRight, middle),
            _ => (_centre[box], bottom),
        };
    }

    /// <summary>
    /// Whether a box's side is one the program marks as taken by the box's own connecting lines, so a connector
    /// there moves aside (<c>0x44EFF8</c>, by the group's internal style): the top of a box in a row; the left of
    /// the first, third… box of a pairs or fours group and the right of the others; the side of a column's or text
    /// list's line; both sides in a chain of assistants; the top and bottom of a co-manager; nothing for a stack. A box
    /// with groups below has its bottom taken too.
    /// </summary>
    private bool Taken(int box, ConnectorRecord.Anchor side)
    {
        if (side == ConnectorRecord.Anchor.Bottom && HasGroups(box))
        {
            return true;
        }

        var group = _chart.Groups[GroupOf(box)];
        // By the table at 0x44F119 (docs/rendering/connectors.md#which-sides-are-taken).
        switch (group.LaidOutStyle)
        {
            case 0 or 1 or 8 or 15:
                return side == ConnectorRecord.Anchor.Top;
            case 2 or 5 or 12 or 29:
                return side == ConnectorRecord.Anchor.Left;
            case 16 or 18 or 22 or 23:
                return side == ConnectorRecord.Anchor.Right;
            case 3 or 4 or 25:
                return group.Boxes.IndexOf(box) % 2 == 0 ? side == ConnectorRecord.Anchor.Left : side == ConnectorRecord.Anchor.Right;
            case 24 or 26 or 32:
                return side is ConnectorRecord.Anchor.Left or ConnectorRecord.Anchor.Right;
            case 34:
                return side is ConnectorRecord.Anchor.Top or ConnectorRecord.Anchor.Bottom;
            default:
                return false; // stacks: 6, 7, 9, 19, 28 and 33
        }
    }
}
