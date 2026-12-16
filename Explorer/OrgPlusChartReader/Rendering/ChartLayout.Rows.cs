namespace OrgPlusChartReader.Rendering;

public sealed partial class ChartLayout
{
    // A row (style 0): each subtree packed band by band against its left neighbours, the parent centred over them.
    private Contour PlaceRow(int group, int parent, Contour[] shapes)
    {
        var boxes = BoxesOf(group);
        var centres = _work.CentreArrays.Rent(boxes.Count);
        var combined = shapes[0]; // the first subtree is the start of the row, at centre 0
        int gap = GapOf(group);
        if (IsStaggered(group))
        {
            // A lower box's drop counts where it runs beside the upper boxes, so that they stand its near gap from
            // it: as x ± (⌊o/2⌋ − the even outer width), against which they are packed by the usual spacing
            // (docs/rendering/rows.md#staggered-rows).
            for (int i = 1; i < boxes.Count; i += 2)
            {
                int b = boxes[i], o = Outer(b), x = TopOffset(b); // where the drop meets the box (TopX)
                var (_, et, _, _) = Reach(b);
                shapes[i].Pack(new Band(_joining[group], _top[b] - et, x + EvenOuter(b) - o / 2, x + o / 2 - EvenOuter(b)));
            }

            // So does an upper box's stem, down past the lower boxes to its groups' joining line. A column's own line
            // is already in its shape.
            for (int i = 0; i < boxes.Count; i += 2)
            {
                int b = boxes[i], o = Outer(b);
                var groups = _chart.Boxes[b].ChildGroups;
                if (groups.Count == 0 || (ArrangementOf(groups[0]) == Arrangement.Column && !HangsFromStem(groups[0])))
                {
                    continue;
                }

                var (_, _, _, eb) = Reach(b);
                shapes[i].Pack(new Band(_top[b] + _height[b] + eb, _joining[groups[0]], EvenOuter(b) - o / 2, o / 2 - EvenOuter(b)));
            }
        }

        for (int i = 0; i < boxes.Count; i++)
        {
            int centre = 0;
            if (i > 0)
            {
                int spacing = gap + EvenOuter(boxes[i]);
                centre = combined.ClearInRow(shapes[i], spacing, SmallerHalf(Outer(boxes[i])));
                if (centre == int.MinValue)
                {
                    centre = combined.Right - shapes[i].Left + spacing; // nothing at the same heights
                }

                centre += (int)_chart.Boxes[boxes[i]].Record.SpaceBefore; // 0x0051 offset 20: not before the first
            }

            centres[i] = centre;
            if (i > 0)
            {
                combined.AddAll(shapes[i], centre);
            }
        }

        // A group below co-managers is centred on the stem by its own row, even under a top-level box.
        var parentGroup = _chart.Groups[group].ParentGroup;
        bool belowCoManagers = parentGroup >= 0 && _chart.Groups[parentGroup].IsCoManager;
        // Under a silent position, the box its assistants hang from counts (docs/rendering/assistants-and-co-managers.md).
        int over = parent;
        while (over >= 0 && IsSilent(over) && ParentOf(GroupOf(over)) >= 0)
        {
            over = ParentOf(GroupOf(over));
        }

        bool wholeSpan = !belowCoManagers && over >= 0 && GroupOf(over) == _chart.RootGroup;
        int middle = RowParentCentre(group, centres, combined, wholeSpan);
        if (parent < 0)
        {
            _rootStem = 0; // where a parent would be: the boxes are placed around it
        }

        for (int i = 0; i < boxes.Count; i++)
        {
            _centre[boxes[i]] = centres[i] - middle;
        }

        if (IsStaggered(group) && HasGroups(boxes[0]))
        {
            // When a staggered row's first box has groups below it, the program's outline reaches a box's width left of
            // the stem's mirror image about its centre: the width of its reach, less 2 and plus twice the larger half of
            // its border's outer width; the near gap further when the boxes below stand right of their line (styles 2,
            // 5 and 12). That moves the chart on the page but packs nothing (docs/rendering/rows.md#staggered-rows).
            int first = boxes[0], o = Outer(first), below = _chart.Boxes[first].ChildGroups[0];
            var own = OwnBand(first);
            int stem = ArrangementOf(below) == Arrangement.Column && !HangsFromStem(below) || StyleOf(below) is 7 or 9 ? _lineX[below] : 0;
            if (ArrangementOf(below) == Arrangement.Chain && AnythingBelowChain(below))
            {
                // A chain counts from its farthest assistant left of the box: twice that assistant's distance, less
                // that of the farthest with groups below it, each measured between the rectangles' left edges; a
                // column hung from its silent position moves it as a column below the box would
                // (docs/rendering/rows.md#the-outline).
                int far = 0, farWithGroups = 0;
                foreach (int a in BoxesOf(below))
                {
                    if (IsSilent(a))
                    {
                        var hung = _chart.Boxes[a].ChildGroups;
                        if (hung.Count > 0 && (ArrangementOf(hung[0]) == Arrangement.Column && !HangsFromStem(hung[0]) || StyleOf(hung[0]) is 7 or 9))
                        {
                            stem += _lineX[hung[0]];
                        }
                    }
                    else if (_centre[a] < 0)
                    {
                        int d = -(_width[first] / 2) - (_centre[a] - _width[a] / 2);
                        far = Math.Max(far, d);
                        farWithGroups = HasGroups(a) ? Math.Max(farWithGroups, d) : farWithGroups;
                    }
                }

                stem += 2 * far - farWithGroups;
            }

            combined.AddOutlinePoint(centres[0] - stem + 2 * own.Left + 1 - EvenOuter(first));
        }

        if (parent >= 0 && !IsStaggered(group))
        {
            MeasureRow(group);
        }

        combined.Shift(-middle);
        _work.CentreArrays.Return(centres);
        return combined;
    }

    /// <summary>
    /// The program's measure of how far a row reaches, relative to its parent's centre: from the furthest left any of
    /// its boxes reaches, by its outline or its groups' measure, to the furthest right; unknown where a box's groups'
    /// measure is (docs/rendering/columns.md#how-far-a-column-reaches).
    /// </summary>
    private void MeasureRow(int group)
    {
        int left = int.MaxValue, right = int.MinValue;
        foreach (int b in BoxesOf(group))
        {
            int? at = !HasGroupsOutside(b) ? Base(b) : ColumnsReach(b, rows: true);
            if (at is not int l)
            {
                left = int.MinValue;
                break;
            }

            left = Math.Min(left, _centre[b] + l);
        }

        foreach (int b in BoxesOf(group))
        {
            int own = BaseRight(b);
            foreach (int g in _chart.Boxes[b].ChildGroups)
            {
                if (!IsEnclosed(g))
                {
                    own = _reachRight[g] == int.MinValue || own == int.MaxValue ? int.MaxValue : Math.Max(own, _reachRight[g]);
                }
            }

            right = own == int.MaxValue || right == int.MaxValue ? int.MaxValue : Math.Max(right, _centre[b] + own);
        }

        _reachLeft[group] = left;
        _reachRight[group] = right == int.MaxValue ? int.MinValue : right;
    }

    /// <summary>
    /// The least centre at which <paramref name="bands"/> stand <paramref name="spacing"/> right of those of
    /// <paramref name="placed"/> at their heights; <see cref="int.MinValue"/> when none are at the same heights.
    /// </summary>
    private static int RowClear(in BandList placed, in BandList bands, int spacing, int half)
    {
        // The spacing counts the smaller half of the outer width of the box being placed twice; two boxes are spaced
        // by each one's instead (docs/rendering/reach.md#what-it-counts-as-reaching). Half −1 keeps the spacing.
        int centre = int.MinValue;
        foreach (var b in bands)
        {
            int right = b.HalfLeft == Band.ReachLine ? 1 : OwnHalf(b.HalfLeft, half);
            foreach (var a in placed)
            {
                if (a.Overlaps(b))
                {
                    // A column's line facing another line counts from the line itself (Band.ColumnLine).
                    int facing = Band.ColumnLineNearer(b.HalfLeft) is int nearer && (a.HalfRight <= Band.LineHalf || a.HalfRight == Band.MirroredLine)
                        ? nearer + Band.LineBeyond(Band.Line(0), half) : right;
                    centre = Math.Max(centre, a.Right - b.Left + spacing + OwnHalf(a.HalfRight, half) + facing);
                }
            }
        }

        return centre;
    }

    /// <summary>
    /// How much further a band's end stands off than <paramref name="half"/>, the ⌊o/2⌋ a spacing counts for each
    /// side: a box's band its own ⌊o/2⌋ instead, so that boxes are packed outline to outline whatever their borders
    /// (docs/rendering/reach.md#what-it-counts-as-reaching).
    /// </summary>
    private static int OwnHalf(short own, int half) =>
        own >= 0 ? own - half : Band.LineBeyond(own == Band.MirroredLine ? Band.Line(0) : own, half);

    /// <summary>
    /// How far left of a box its chain's assistants reach as a row's parent is centred over it: each assistant's
    /// rectangle grown by its border's whole width; <see cref="int.MaxValue"/> without a chain.
    /// </summary>
    private int ChainSpanLeft(int box)
    {
        int left = int.MaxValue;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (ArrangementOf(g) != Arrangement.Chain)
            {
                continue;
            }

            foreach (int a in BoxesOf(g))
            {
                if (!IsSilent(a))
                {
                    var (al, _, _, _) = Reach(a);
                    var (ael, _, _, _) = _extent[a];
                    left = Math.Min(left, _centre[a] - _width[a] / 2 - WholeWidth(a) - (al - ael));
                }
            }
        }

        return left;
    }

    /// <summary>Whether anything hangs below a chain: from its silent position or its assistants.</summary>
    private bool AnythingBelowChain(int group)
    {
        foreach (int b in BoxesOf(group))
        {
            if (HasGroups(b))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Where the parent goes over a row, relative to its first box's centre: midway across the children's own boxes,
    /// or, for a top-level box, across all of their subtrees; kept 10 inside the end boxes' centres (docs/rendering/rows.md).
    /// </summary>
    private const int StoredStemInset = 21;

    private int RowParentCentre(int group, int[] centres, Contour combined, bool wholeSpan)
    {
        if (centres.Length == 1)
        {
            // A box alone hangs with where its line meets it under the stem (TopX).
            return centres[0] + (ParentOf(group) >= 0 ? TopOffset(BoxesOf(group)[0]) : 0);
        }

        // The end boxes count where lines from above meet them (TopX).
        var ends = BoxesOf(group);
        int first = centres[0] + TopOffset(ends[0]), last = centres[centres.Length - 1] + TopOffset(ends[ends.Count - 1]);
        int stem = _chart.Groups[group].Layout?.StemPosition ?? 0;
        if (stem == 1)
        {
            return first + EndInset;
        }

        if (stem == 2)
        {
            return last - EndInset;
        }

        if (stem == 0xFFFF)
        {
            // The stored position isn't used: the stem comes down 21 left of the last box's outline (docs/rendering/rows.md#stem-position).
            var boxes = BoxesOf(group);
            int lastBox = boxes[boxes.Count - 1];
            return centres[centres.Length - 1] - _width[lastBox] / 2 - BoxExtent(lastBox).Left - StoredStemInset;
        }

        int min, max;
        if (wholeSpan)
        {
            // Across the program's outline of the subtrees, which differs from the packing contour where a line is at
            // one end and a box at the other (docs/rendering/rows.md).
            min = combined.OutlineLeft;
            max = combined.OutlineRight;
        }
        else
        {
            min = int.MaxValue;
            max = int.MinValue;
            var boxes = BoxesOf(group);
            for (int i = 0; i < boxes.Count; i++)
            {
                // Each box counts as its rectangle grown by its border's whole width and its shadow's room; a silent
                // position at its line (docs/rendering/rows.md#silent-positions).
                int b = boxes[i], half = _width[b] / 2;
                var (rl, _, rr, _) = Reach(b);
                var (el, _, er, _) = _extent[b];
                var (left, right) = StandsInRow(b) ? (0, 0)
                    : (-half - WholeWidth(b) - (rl - el), _width[b] - half + WholeWidth(b) + (rr - el));
                min = Math.Min(min, centres[i] + left);
                max = Math.Max(max, centres[i] + right);
                // A box's chain counts too, on the left only: its assistants as boxes are
                // (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
                int chainLeft = ChainSpanLeft(b);
                min = chainLeft == int.MaxValue ? min : Math.Min(min, centres[i] + chainLeft);
            }
        }

        int centre = FloorHalf(min + max);
        return Math.Max(first + EndInset, Math.Min(last - EndInset, centre));
    }

    /// <summary>
    /// A chain of assistants beside its parent (styles 24, 26 and 32): left of it in 24, right in 32, and in 26 the first
    /// half (the larger) left and the rest right, in order from left to right. Each subtree is packed against what is
    /// placed so far, nearest the parent first, starting from the parent's own box and the groups hung from the silent
    /// position under it (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
    /// </summary>
    private Contour PlaceChain(int group, int parent, Contour[] shapes)
    {
        var all = BoxesOf(group);
        var boxes = Placed(group);
        var shape = _work.NewContour();
        if (parent >= 0)
        {
            var band = OwnBand(parent);
            if (IsStacked(parent) && ChainLeftCount(group) < Placed(group).Count)
            {
                // Assistants right of a stacked hairline box pack against its whole band, not the unit-short one
                // (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
                band = new Band(band.Top, band.Bottom, band.Left, band.Right + HairlineUnit(Outer(parent)));
            }

            shape.AddBox(band, Outer(parent));
        }

        for (int i = 0; i < all.Count; i++)
        {
            if (IsSilent(all[i]))
            {
                _centre[all[i]] = 0;
                shape.AddAll(shapes[i], 0);
            }
        }

        int leftCount = ChainLeftCount(group);
        var placed = _work.Placed;
        placed.Clear();
        placed.Add((shape, 0));
        for (int i = leftCount - 1; i >= 0; i--)
        {
            int centre = ClearMirrored(placed, shapes[i], boxes[i]);
            centre = centre == int.MaxValue ? shape.Left - shapes[i].Right - Spacing(boxes[i]) : centre;
            _centre[boxes[i]] = centre;
            shape.AddAll(shapes[i], centre);
        }

        for (int i = leftCount; i < boxes.Count; i++)
        {
            int centre = Clear(placed, shapes[i], boxes[i], int.MinValue);
            centre = centre == int.MinValue ? shape.Right - shapes[i].Left + Spacing(boxes[i]) : centre;
            _centre[boxes[i]] = centre;
            shape.AddAll(shapes[i], centre);
        }

        return shape;
    }

    /// <summary>
    /// How many of a chain's assistants stand left of their parent: all in 24, none in 32, the larger half in 26. Under
    /// an assistant of style 23, 25 or 29 they all stand away from that group's line, whatever the chain's style
    /// (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
    /// </summary>
    private int ChainLeftCount(int group)
    {
        int count = Placed(group).Count, parent = ParentOf(group);
        if (parent >= 0 && GroupOf(parent) is >= 0 and var assistants && StyleOf(assistants) is 23 or 25 or 29)
        {
            return RightOfAssistantsLine(assistants, parent) ? 0 : count;
        }

        return StyleOf(group) switch { 24 => count, 32 => 0, _ => (count + 1) / 2 };
    }

    /// <summary>Whether an assistant stands right of its group's line: its place among the group's assistants, the
    /// silent position not counted.</summary>
    private bool RightOfAssistantsLine(int group, int box)
    {
        int index = 0;
        foreach (int b in BoxesOf(group))
        {
            if (b == box)
            {
                return OnRight(group, index);
            }

            if (!IsSilent(b))
            {
                index++;
            }
        }

        return false;
    }
}
