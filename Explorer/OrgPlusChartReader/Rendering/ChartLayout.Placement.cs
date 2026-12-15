namespace OrgPlusChartReader.Rendering;

public sealed partial class ChartLayout
{
    // How a group is arranged, by its file style code (docs/format/layout-styles.md, docs/rendering/rows.md and docs/rendering/columns.md).
    private enum Arrangement
    {
        Row,        // 0: side by side under a joining line
        Column,     // 2: one column to the right of a line from the parent
        Pairs,      // 3: two columns either side of a line down from the parent's centre
        Fours,      // 4: two lines, each with a column either side, hung from a joining line
        Stack,      // 6: one column of borderless boxes in a frame, hung from a single line
        SplitRows,  // 8: rows of four, two either side of a trunk down from the parent's centre
        Chain,      // 24, 26, 32: assistants in a row beside the parent, at its height, each joined to the next
    }

    private Arrangement ArrangementOf(int group) => (Arrangement)_arrangement[group];

    private static Arrangement ArrangementOfStyle(int style, int count) => style switch
    {
        2 or 5 or 12 or 16 or 18 or 22 => Arrangement.Column, // a text list (5, 18) is a column of boxes drawn without outlines
        3 or 15 or 25 or 23 or 29 => Arrangement.Pairs, // assistants (25) are pairs, with the silent position on the line; 15 hangs pairs from a trunk; 23 and 29 are one side of pairs
        4 => count == 1 ? Arrangement.Pairs : Arrangement.Fours, // a group of one is laid out as style 3
        6 or 7 or 9 or 19 or 28 or 33 => Arrangement.Stack, // 7 and 9 hang beside a column's line; 19 is enclosed by its parent's box; 28 and 33 are assistants stacked as 6 and 19
        8 => Arrangement.SplitRows,
        24 or 26 or 32 => Arrangement.Chain,
        _ => Arrangement.Row,
    };

    /// <summary>Whether a column's boxes hang left of its line: the Org Plus styles 16, 18 and 22.</summary>
    private bool BoxesLeftOfLine(int group) => StyleOf(group) is 7 or 16 or 18 or 22;

    /// <summary>Whether a column's line hangs from a horizontal under the parent's centre: the Org Plus styles 12 and 22.</summary>
    private bool HangsFromStem(int group) => StyleOf(group) is 12 or 22;

    /// <summary>
    /// Whether a group hangs its rows from joining lines across a trunk down from the parent's centre: the Org Plus
    /// styles 8 (four a row) and 15 (two), placed as pairs (docs/rendering/columns.md#trunks).
    /// </summary>
    private bool HangsFromTrunk(int group) => StyleOf(group) is 8 or 15;

    /// <summary>
    /// Whether a row is staggered, its second, fourth… boxes a level lower: the Org Plus style 1
    /// (docs/rendering/rows.md#staggered-rows).
    /// </summary>
    private bool IsStaggered(int group) => StyleOf(group) == 1 && BoxesOf(group).Count > 1;

    /// <summary>The lowest reach of a staggered row's lower boxes themselves.</summary>
    private int LowerRowBottom(int group)
    {
        var boxes = Placed(group);
        int bottom = int.MinValue;
        for (int i = 1; i < boxes.Count; i += 2)
        {
            var (_, _, _, eb) = Reach(boxes[i]);
            bottom = Math.Max(bottom, _top[boxes[i]] + _height[boxes[i]] + eb);
        }

        return bottom;
    }

    /// <summary>Whether a group hangs from one of a staggered row's upper boxes (its first, third…).</summary>
    private bool UnderUpperBox(int group)
    {
        int parent = ParentOf(group);
        return parent >= 0 && IsStaggered(GroupOf(parent)) && Placed(GroupOf(parent)).IndexOf(parent) % 2 == 0;
    }

    /// <summary>Whether a group is a column or text list of Microsoft's edition (style 2 or 5).</summary>
    private bool IsPlainColumn(int group) => StyleOf(group) is 2 or 5;

    /// <summary>
    /// Whether a pairs group has every box on one side of its line: the assistant styles 23 (left) and 29 (right)
    /// (docs/rendering/assistants-and-co-managers.md#other-assistant-styles).
    /// </summary>
    private bool IsOneSided(int group) => StyleOf(group) is 23 or 29;

    /// <summary>Whether a pairs group's box goes right of its line: the second, fourth… or, one-sided, all in style 29.</summary>
    private bool OnRight(int group, int i) => IsOneSided(group) ? StyleOf(group) == 29 : i % 2 == 1;

    /// <summary>How many boxes a row of the group's arrangement holds.</summary>
    private int PerRow(int group, Arrangement arrangement, int count) => arrangement switch
    {
        Arrangement.Row or Arrangement.Chain => Math.Max(1, count),
        Arrangement.Column or Arrangement.Stack => 1,
        Arrangement.Pairs => IsOneSided(group) ? 1 : 2,
        _ => 4, // fours and split rows
    };

    private int[] _lineX = Array.Empty<int>(); // per group: its first vertical line, relative to the parent's centre
    private int[] _lineX2 = Array.Empty<int>(); // per group: a style 4 group's second line (or int.MinValue)
    private int[] _frameLeft = Array.Empty<int>(); // per group: a stack's frame's left and right lines (or int.MinValue)
    private int[] _frameRight = Array.Empty<int>();
    private int[] _ownPush = Array.Empty<int>(); // per box: how far past its side a pairs group's last box stands
    private int[] _belowLeft = Array.Empty<int>(); // per box: how far its groups reach left of its centre
    private int[] _belowRight = Array.Empty<int>(); // and right
    private int[] _belowOutlineLeft = Array.Empty<int>(); // where the program's outline of them reaches left
    private int[] _belowOutlineRight = Array.Empty<int>(); // and right
    private int[] _belowPoint = Array.Empty<int>(); // a staggered row's outline point among them, or int.MaxValue
    private int[] _reachLeft = Array.Empty<int>(); // per column right of its line: how far left the program counts it reaching
    private int[] _hungReach = Array.Empty<int>(); // per hung column: that measure with each box over groups counted by them alone
    private int[] _reachRight = Array.Empty<int>(); // per column, text list or stack below a box: how far right the program counts it reaching

    /// <summary>A box's own band: its reach, relative to its centre.</summary>
    private Band OwnBand(int box)
    {
        var (el, et, er, eb) = Reach(box);
        int half = _width[box] / 2;
        int right = _width[box] - half + er;
        return new Band(_top[box] - et, _top[box] + _height[box] + eb, -half - el, right);
    }

    /// <summary>Lays out a box's subtree around it: its groups' boxes get centres relative to its own.</summary>
    private Contour Subtree(int box)
    {
        // The first group's shape is taken over as it is, so a deep chain doesn't copy its bands at every level.
        Contour? shape = null;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            var below = PlaceGroup(g, box);
            if (shape == null)
            {
                shape = below;
            }
            else
            {
                shape.AddAll(below, 0);
                _work.Release(below);
            }
        }

        shape ??= _work.NewContour();
        _belowLeft[box] = shape.Left;
        _belowRight[box] = shape.Right;
        _belowOutlineLeft[box] = shape.OutlineLeft;
        _belowOutlineRight[box] = shape.OutlineRight;
        _belowPoint[box] = shape.PointLeft;
        if (IsSilent(box))
        {
            // It isn't drawn, and only the line through it counts (docs/rendering/assistants-and-co-managers.md). In
            // an ordinary group that line, from the joining line down to where its groups hang, stands in the row as
            // a box does (docs/rendering/rows.md#silent-positions).
            // It is packed by its border's spacing as a box is, but its line as a staggered row's drop is, at
            // x ± (⌊o/2⌋ − the even outer width) (docs/rendering/rows.md#staggered-rows).
            int own = GroupOf(box);
            if (StandsInRow(box) && ParentOf(own) >= 0)
            {
                var groups = _chart.Boxes[box].ChildGroups;
                int o = Outer(box), bottom = groups.Count > 0 ? _joining[groups[0]] : _top[box] + 1;
                shape.Pack(new Band(_joining[own], bottom, EvenOuter(box) - o / 2, o / 2 - EvenOuter(box)));
                // The outline counts it from a unit right of its line, as a top-level text list of one box's
                // (docs/rendering/page.md#centred).
                shape.AddUnpacked(1, 1);
            }

            return shape;
        }

        // The program's outline of a box is its rectangle ± its whole border (docs/rendering/page.md): ⌊o/2⌋ beyond its
        // own band, which reaches o − ⌊o/2⌋ + gap + inner.
        // A box hung from a row's joining line is packed from that line down, and every box down to the lowest of the
        // boxes laid out with it, which its groups hang below (docs/rendering/text.md#lines-outside-the-markers).
        var boxBand = StackedBand(box);
        int group = GroupOf(box), top = boxBand.Top;
        if (ArrangementOf(group) == Arrangement.Row && !IsStaggered(group) && ParentOf(group) >= 0)
        {
            // From the lowest outline of its parent's run, which a neighbour with a thicker border can reach below
            // (docs/rendering/rows.md#packing).
            int parent = ParentOf(group);
            top = Math.Min(top, StandsInRow(parent) || ArrangementOf(GroupOf(parent)) != Arrangement.Row || IsStaggered(GroupOf(parent))
                ? _joining[group] : Math.Min(_joining[group], _runBottom[parent]));
        }

        shape.AddBox(new Band(top, Math.Max(boxBand.Bottom, _runBottom[box]), boxBand.Left, boxBand.Right), Outer(box));
        if (_enclosureWidth[box] > 0)
        {
            // A style 33 enclosure counts below its parent's own part, as wide as it is
            // (docs/rendering/lists-and-stacks.md#style-33).
            var own = OwnBand(box);
            var (el, _, er, _) = Reach(box);
            int w = _enclosureWidth[box];
            shape.AddBox(new Band(_divider[box], own.Bottom, -(w / 2) - el, w - w / 2 + er), Outer(box));
        }

        return shape;
    }

    /// <summary>
    /// Places a group's boxes relative to its parent's centre (or, for the root group, to where a parent would be),
    /// and returns the group's shape relative to the same point.
    /// </summary>
    private Contour PlaceGroup(int group, int parent)
    {
        var boxes = BoxesOf(group);
        var shapes = _work.ShapeArrays.Rent(boxes.Count);
        for (int i = 0; i < boxes.Count; i++)
        {
            shapes[i] = Subtree(boxes[i]);
        }

        _lineX[group] = _lineX2[group] = _frameLeft[group] = _frameRight[group] = int.MinValue;
        if (_chart.Groups[group].IsCoManager)
        {
            // The groups below co-managers hang under the parent's stem, below the co-managers (docs/rendering/assistants-and-co-managers.md).
            var row = PlaceRow(group, parent, shapes);
            foreach (int below in _chart.Groups[group].CoManagerChildren)
            {
                var hung = PlaceGroup(below, parent);
                row.AddAll(hung, 0);
                _work.Release(hung);
            }

            ReleaseOthers(shapes, row);
            _work.ShapeArrays.Return(shapes);
            return row;
        }

        var arrangement = ArrangementOf(group);
        var placed = arrangement switch
        {
            Arrangement.Stack => PlaceStackAndSilent(group, parent, shapes),
            Arrangement.Column => PlaceColumn(group, parent, shapes),
            Arrangement.Pairs => PlacePairsAndSilent(group, parent, shapes),
            Arrangement.Fours => PlaceFours(group, parent, shapes),
            Arrangement.SplitRows => PlaceSplitRows(group, parent, shapes),
            Arrangement.Chain => PlaceChain(group, parent, shapes),
            _ => PlaceRow(group, parent, shapes),
        };

        // A style 16 column's overhang at its line's heights isn't kept by what is packed beside its parent box,
        // nor through rows, but it is by everything packed beside the column-routine group that holds that box
        // (docs/rendering/columns.md#overhang).
        placed.SettleOverhang(arrangement is Arrangement.Pairs or Arrangement.Fours or Arrangement.SplitRows or Arrangement.Column);
        if (parent >= 0 && arrangement is Arrangement.Pairs or Arrangement.Fours)
        {
            MeasureRow(group);
        }

        if (arrangement is Arrangement.Pairs or Arrangement.Fours or Arrangement.SplitRows
            && AnyHasGroups(boxes))
        {
            // Pairs, fours and trunks with groups below are packed by the column routine's needs, as one: a style 16
            // line reaches twice as far for all their boxes (docs/rendering/columns.md#how-far-a-line-reaches).
            foreach (int b in boxes)
            {
                if (!IsSilent(b))
                {
                    var own = OwnBand(b);
                    placed.AddMark(Mark.Parent, new Band(own.Top, own.Bottom, own.Left + _centre[b], own.Right + _centre[b]));
                }
            }
        }

        if (StyleOf(group) is 3 or 4)
        {
            // In pairs and fours, what hangs from the silent positions of a box's chain counts the gap further toward
            // the group's line in the outline the chart is centred by; not in pairs hung from a trunk (style 15)
            // (docs/rendering/columns.md#overhang).
            var placedBoxes = Placed(group);
            for (int i = 0; i < placedBoxes.Count; i++)
            {
                var rows = ChainRows(placedBoxes[i], GapOf(group));
                if (rows.Left != int.MaxValue)
                {
                    int centre = _centre[placedBoxes[i]];
                    bool right = arrangement == Arrangement.Pairs ? OnRight(group, i) : i % 2 == 1;
                    placed.AddOutline(right ? centre + rows.Left : int.MaxValue, right ? int.MinValue : centre + rows.Right);
                }
            }
        }

        ReleaseOthers(shapes, placed);
        _work.ShapeArrays.Return(shapes);
        return placed;
    }

    /// <summary>Whether any of the boxes has a group below it.</summary>
    private bool AnyHasGroups(List<int> boxes)
    {
        foreach (int b in boxes)
        {
            if (HasGroups(b))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Gives back the subtrees' contours that a group's own contour has taken in.</summary>
    private void ReleaseOthers(Contour[] shapes, Contour kept)
    {
        foreach (var shape in shapes)
        {
            if (!ReferenceEquals(shape, kept))
            {
                _work.Release(shape);
            }
        }
    }

    /// <summary>Where a column's line starts: the parent's outline bottom, or for the root group its first box's middle.</summary>
    private int LineTop(int group, int parent) =>
        parent >= 0 ? GroupStemTop(group) : Middle(Placed(group)[0]);

    /// <summary>The gap above a group's joining line, <c>0x0054</c> offset 10, from the group's spacing.</summary>
    private int GapAbove(int group) => SpacingOf(group).ParentToLineGap;

    /// <summary>A group's boxes without its silent positions, which aren't drawn or arranged with the others.</summary>
    private List<int> Placed(int group) => _placed[group];

    /// <summary>A group's lines' pen width, at least 1.</summary>
    private int Pen(int group) => _pen[group];

    /// <summary>
    /// Where a group's line from its parent starts: the parent's <see cref="StemTop"/>, or for a group below
    /// co-managers their second joining line (docs/rendering/assistants-and-co-managers.md#the-groups-below).
    /// </summary>
    private int GroupStemTop(int group)
    {
        if (BelowCoManagers(group))
        {
            return _secondLine[_chart.Groups[group].ParentGroup];
        }

        // A line starts below the parent's lines under its frame if, of the template lines from the second marker's
        // on, one an even number on shows text (side 1) or one an odd number on (side 2), the side of the last line
        // beside its parent's side among this group and those before it below the parent's group
        // (docs/rendering/text.md#lines-outside-the-markers).
        int parent = ParentOf(group), side = _stemSide[group];
        if (BranchRunsThrough(parent))
        {
            // From the branch that runs on to it, at the box's middle rounded up (docs/rendering/drawing.md#hidden-boxes).
            return IsTextList(parent) ? LineY(parent) : Middle(parent, up: true);
        }

        // Below a lone co-manager, from its border's outside (docs/rendering/assistants-and-co-managers.md#a-lone-co-manager).
        // (A hidden one's stem top is already its border's outside.)
        int coManager = _chart.Boxes[parent].Type == BoxRecord.BoxType.CoManager && !IsHidden(parent) ? LargerHalf(Outer(parent)) : 0;
        return StemTop(parent) + coManager + (side != 0 && (_textBelow[parent] & side) != 0 ? _belowFrame[parent] : 0);
    }

    /// <summary>
    /// For each group, the side whose lines below its parent's frame its line passes when they show text: 1 for a
    /// line down the parent's left, 2 for its right, 0 for none. Set by a line beside its parent's side and kept for
    /// the groups below the boxes after it in the same run of the parent's group, as the program's row routine
    /// (0x421E72), handed the run, never clears it (docs/rendering/text.md#lines-outside-the-markers).
    /// </summary>
    private void FindStemSides()
    {
        _stemSide = _work.Ints(_chart.Groups.Length);
        for (int g = 0; g < _chart.Groups.Length; g++)
        {
            var boxes = BoxesOf(g);
            int side = 0;
            for (int i = 0; i < boxes.Count; i++)
            {
                if (StartsRun(g, i, boxes.Count))
                {
                    side = 0;
                }

                var below = _chart.Boxes[boxes[i]].ChildGroups;
                for (int k = 0; k < below.Count; k++)
                {
                    int h = below[k];
                    if (ArrangementOf(h) == Arrangement.Column && !HangsFromStem(h) || StyleOf(h) is 7 or 9)
                    {
                        side = BoxesLeftOfLine(h) ? 2 : 1;
                    }

                    _stemSide[h] = side;
                }
            }
        }
    }

    /// <summary>
    /// Whether the program's column routine (0x41D011) hands the row routine a new run of a group's boxes at box
    /// <paramref name="i"/>: a row is one run; a column or stack one per box; pairs and fours one per box before
    /// their last row, which is one run; style 8 one per two boxes, its last row one run.
    /// </summary>
    private bool StartsRun(int group, int i, int count)
    {
        switch (ArrangementOf(group))
        {
            case Arrangement.Column:
            case Arrangement.Stack:
                return true;
            case Arrangement.Pairs:
                return IsOneSided(group) || i <= count - 2 + count % 2;
            case Arrangement.Fours:
                return i <= 4 * ((count - 1) / 4);
            case Arrangement.SplitRows:
                int units = (count + 1) / 2;
                return i % 2 == 0 && i / 2 <= units - 2 + units % 2;
            default:
                return i == 0;
        }
    }

    /// <summary>Whether a group hangs below co-managers, from their second joining line.</summary>
    private bool BelowCoManagers(int group) =>
        _chart.Groups[group].ParentGroup is >= 0 and var above && _chart.Groups[above].IsCoManager;

    /// <summary>
    /// Where the lines down from a box start: its outline's bottom; for a stacked box, its rectangle's bottom less the
    /// larger half of its border's outer width.
    /// </summary>
    private int StemTop(int box)
    {
        if (IsSilent(box))
        {
            // It continues the line from the last box's middle; a chain's, the line from its parent's frame
            // (docs/rendering/text.md#lines-outside-the-markers).
            int group = GroupOf(box), parent = ParentOf(group);
            return ArrangementOf(group) == Arrangement.Chain && parent >= 0 ? ChainLineStart(group) - _belowFrame[parent] : _top[box];
        }

        if (IsChained(box))
        {
            // As from the silent position beside it, a chained assistant's lines start the larger half of its outer
            // width below its outline (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
            int o = Outer(box);
            return _top[box] + _height[box] - _belowFrame[box] + BoxExtent(box).Bottom + LargerHalf(o);
        }

        if (IsStacked(box))
        {
            // Less the room its shadow, which isn't drawn, would have below (docs/rendering/lists-and-stacks.md); a hidden
            // one's from its border's outside (docs/rendering/drawing.md#hidden-boxes).
            int o = Outer(box);
            return _top[box] + _height[box] - LargerHalf(o) - ShadowOf(box).Bottom + HiddenRoom(box).Bottom;
        }

        if (IsTextList(box))
        {
            // As its branch does, a text list's stem starts ⌈o/2⌉ − 1 above its box's bottom (docs/rendering/lists-and-stacks.md).
            int o = OwnOuter(box);
            return _top[box] + _height[box] - LargerHalf(o) + 1;
        }

        // From the frame's bottom, as the program draws it (docs/rendering/drawing.md#lines-inside-boxes); a hidden box's
        // from its border's outside (docs/rendering/drawing.md#hidden-boxes).
        return _top[box] + _height[box] - _belowFrame[box] + _drawnBottom[box] + BoxExtent(box).Bottom + HiddenRoom(box).Bottom;
    }

    /// <summary>
    /// The height of a box's middle, where a column's line joins it: the middle of its outline (its frame's, or with
    /// <paramref name="frame"/> false all its lines'); for a text list's box,
    /// the middle of its first line (halves down the page), or where its text would start when it has none; so too for
    /// one that encloses a group, though it is otherwise an ordinary box (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
    /// With <paramref name="up"/>, an outline's middle is rounded up, as a hidden box's line below takes it
    /// (docs/rendering/drawing.md#hidden-boxes).
    /// </summary>
    private int Middle(int box, bool frame = true, bool up = false)
    {
        if (IsTextList(box))
        {
            return _top[box] + 1 + (_firstLine[box] + 1) / 2; // its text starts one below its top
        }

        if (Encloses(box) && IsTextListStyle(StyleOf(GroupOf(box))))
        {
            return _listTop[box] + 1 + (_firstLine[box] + 1) / 2;
        }

        // The middle of what the box reaches: the larger half of its border above and below (docs/rendering/reach.md).
        // A box enclosing a group: the middle of its own part, down to ⌊o/2⌋ above its own rectangle's bottom, its
        // fill's bottom but under a hairline, a unit below it (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
        // A box with lines outside its frame: the middle of its frame (docs/rendering/text.md#lines-outside-the-markers).
        var (_, et, _, _) = BoxExtent(box);
        int o = Outer(box);
        int top = _top[box] + (frame ? _aboveFrame[box] : 0);
        int bottom = _divider[box] != int.MinValue ? _ownBottom[box] - o / 2 : _top[box] + _height[box] - (frame ? _belowFrame[box] : 0) + et;
        return FloorHalf(top - et + bottom + (up ? 1 : 0));
    }

    /// <summary>
    /// Where a box's drawn outline starts, which lines down to it end at (docs/rendering/drawing.md#lines-inside-boxes);
    /// a hidden box's lines end at its border's outside, or run on through it to its lines below when it has groups below,
    /// or to its border's whole width above the hairline under its own part when it encloses its group
    /// (docs/rendering/drawing.md#hidden-boxes).
    /// </summary>
    private int DrawnOutlineTop(int box) =>
        !IsHidden(box) ? Boxes[box].OutlineTop + _drawnTop[box]
        : HasGroupsOutside(box) ? StemTop(box)
        : _divider[box] != int.MinValue ? _divider[box] - WholeWidth(box) // W above the hairline under an encloser's own part
        : Boxes[box].OutlineTop + _drawnTop[box] - HiddenRoom(box).Top;

    private static int FloorHalf(int value) => value >= 0 ? value / 2 : -((-value + 1) / 2);

    private static int FloorDiv(int value, int divisor) => value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);
}
