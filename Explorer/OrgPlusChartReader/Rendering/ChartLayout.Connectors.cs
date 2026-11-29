namespace OrgPlusChartReader.Rendering;

/// <summary>A connector's path (Display.md §9): its corners in order, from the end drawn first to the other.</summary>
public readonly struct ConnectorPath
{
    public ConnectorPath(int connector, int[] points, bool reversed)
    {
        Connector = connector;
        Points = points;
        Reversed = reversed;
    }

    /// <summary>The index of the connector in <see cref="Chart.Connectors"/>.</summary>
    public int Connector { get; }

    /// <summary>The corners as x, y pairs: the first on the edge of the box the path starts at, the last on the other's.</summary>
    public int[] Points { get; }

    /// <summary>Whether the path starts at the connector's stored end box rather than its start box.</summary>
    public bool Reversed { get; }
}

public sealed partial class ChartLayout
{
    /// <summary>Each connector's path, in the order of <see cref="Chart.Connectors"/>.</summary>
    public ConnectorPath[] Connectors { get; private set; } = Array.Empty<ConnectorPath>();

    private const int TakenOffset = 4;

    /// <summary>
    /// The connectors' paths (Display.md §9), measured between boxes in rows, pairs and fours. ❓ Boxes one above
    /// another take other routes, not modelled yet.
    /// The end with the higher-priority side (top, bottom, left, right) is drawn from. Each end leaves the middle of
    /// its box's outline edge and runs out its offset (the first for the start, the third for the end):
    /// <list type="bullet">
    /// <item>two tops or two bottoms meet at the outer of those; a top and a bottom cross at the start + the middle
    /// offset;</item>
    /// <item>a top or bottom and a side meet at a corner when each is beyond the other's stub, and otherwise run
    /// between the stubs;</item>
    /// <item>two sides at one height facing each other are joined straight; a side whose stub is beyond the other
    /// end's edge turns down or up to it; otherwise the path goes round below both boxes, the middle offset below
    /// the lower.</item>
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

            int d1 = (int)r.Distance1, d2 = (int)r.Distance2, d3 = (int)r.Distance3;
            var (x1, y1) = Anchor(a, sa);
            var (x2, y2) = Anchor(b, sb);

            // A top or bottom end is moved 4 towards the other end when its side is taken by the box's own lines,
            // and the end drawn from also when its box's top is (Display.md §9).
            if (sa is ConnectorRecord.Anchor.Top or ConnectorRecord.Anchor.Bottom
                && (Taken(a, sa) || Taken(a, ConnectorRecord.Anchor.Top)))
            {
                x1 += Math.Sign(x2 - x1) * TakenOffset;
            }

            if (sb is ConnectorRecord.Anchor.Top or ConnectorRecord.Anchor.Bottom && Taken(b, sb))
            {
                x2 += Math.Sign(x1 - x2) * TakenOffset;
            }

            var (ux1, uy1) = Out(sa);
            var (ux2, uy2) = Out(sb);
            int sx1 = x1 + d1 * ux1, sy1 = y1 + d1 * uy1;
            int sx2 = x2 + d3 * ux2, sy2 = y2 + d3 * uy2;
            bool v1 = uy1 != 0, v2 = uy2 != 0;
            var points = new List<int>();
            bool round = false;
            if (v1 && v2)
            {
                if (uy1 == uy2)
                {
                    int y = uy1 > 0 ? Math.Max(sy1, sy2) : Math.Min(sy1, sy2);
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
                    points.AddRange(new[] { x1, y1, sx1, sy1, sx2, sy1, sx2, y2, x2, y2 });
                }
            }
            else if (y1 == y2 && (x2 - x1) * ux1 > 0 && (x1 - x2) * ux2 > 0)
            {
                // Straight across; 4 lower when either side is taken.
                int y = Taken(a, sa) || Taken(b, sb) ? y1 + TakenOffset : y1;
                points.AddRange(new[] { x1, y, x2, y });
            }
            else if ((sx1 - x2) * ux2 >= 0 && (y2 < Boxes[a].OutlineTop || y2 > Boxes[a].OutlineBottom))
            {
                points.AddRange(new[] { x1, y1, sx1, sy1, sx1, y2, x2, y2 });
            }
            else
            {
                round = true;
                int y = Math.Max(Boxes[a].OutlineBottom, Boxes[b].OutlineBottom) + d2;
                points.AddRange(new[] { x1, y1, sx1, sy1, sx1, y, sx2, y, sx2, sy2, x2, y2 });
            }

            // A side end on a side taken by the box's lines is left 4 nearer the route's next turn, and a route round
            // below from such a start to the other kind of side is 4 lower.
            bool straight = points.Count == 4;
            bool outerA = !v1 && !straight && Taken(a, sa), outerB = !v2 && !straight && Taken(b, sb);
            if (round && outerA && sa != sb)
            {
                points[5] += TakenOffset;
                points[7] += TakenOffset;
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

            paths[c] = new ConnectorPath(c, Simplify(points), reversed);
        }

        return paths;
    }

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

    private static (int, int) Out(ConnectorRecord.Anchor side) => side switch
    {
        ConnectorRecord.Anchor.Top => (0, -1),
        ConnectorRecord.Anchor.Left => (-1, 0),
        ConnectorRecord.Anchor.Right => (1, 0),
        _ => (0, 1),
    };

    /// <summary>Where a connector leaves a box: the middle of that edge of its outline.</summary>
    private (int, int) Anchor(int box, ConnectorRecord.Anchor side)
    {
        var p = Boxes[box];
        int middle = (p.OutlineTop + p.OutlineBottom) / 2;
        return side switch
        {
            ConnectorRecord.Anchor.Top => (_centre[box], p.OutlineTop),
            ConnectorRecord.Anchor.Left => (p.OutlineLeft, middle),
            ConnectorRecord.Anchor.Right => (p.OutlineRight, middle),
            _ => (_centre[box], p.OutlineBottom),
        };
    }

    /// <summary>
    /// Whether a box's side is one the program marks as taken by the box's own connecting lines, so a connector
    /// there moves aside (<c>0x44EFF8</c>, by the group's internal style): the top of a box in a row; the left of
    /// the first, third… box of a pairs or fours group and the right of the others; the left of a box in a column or
    /// text list; the top and bottom of a co-manager; nothing for a stack. A box with groups below has its bottom
    /// taken too.
    /// </summary>
    private bool Taken(int box, ConnectorRecord.Anchor side)
    {
        if (side == ConnectorRecord.Anchor.Bottom && _chart.Boxes[box].ChildGroups.Count > 0)
        {
            return true;
        }

        var group = _chart.Groups[_chart.Boxes[box].Group];
        switch (group.Style)
        {
            case 0:
                return side == ConnectorRecord.Anchor.Top;
            case 2:
            case 5:
                return side == ConnectorRecord.Anchor.Left;
            case 3:
            case 4:
            case 25:
                return group.Boxes.IndexOf(box) % 2 == 0 ? side == ConnectorRecord.Anchor.Left : side == ConnectorRecord.Anchor.Right;
            case 34:
                return side is ConnectorRecord.Anchor.Top or ConnectorRecord.Anchor.Bottom;
            default:
                return false;
        }
    }
}
