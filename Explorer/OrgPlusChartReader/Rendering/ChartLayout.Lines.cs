namespace OrgPlusChartReader.Rendering;

public sealed partial class ChartLayout
{
    // ----- connecting lines --------------------------------------------------------------------------------------

    /// <summary>
    /// Each group's connecting lines (docs/rendering/connecting-lines.md). A group of one box hangs from a single line between the parent's
    /// outline and the child's. A larger group has a stem from the parent down to the joining line, a drop to each
    /// child, and the joining line in pieces: one for each gap between neighbouring children, with the gap the stem
    /// meets split in two at the stem. The top-level boxes, when there are several, hang from a joining line too,
    /// with no stem above it. Segments are numbered in that order (stem, drops, pieces), and a piece of no length
    /// keeps its number but isn't listed.
    /// </summary>
    private ConnectingLine[] ConnectLines()
    {
        var lines = _work.Lines;
        for (int g = 0; g < _chart.Groups.Length; g++)
        {
            var group = _chart.Groups[g];
            var boxes = group.Boxes;
            if (boxes.Count == 0)
            {
                continue;
            }

            int parent = group.ParentBox;
            bool top = g == _chart.RootGroup;
            if (!top && parent < 0)
            {
                continue;
            }

            if (top && Placed(g).Count == 1)
            {
                continue; // a single box at the top has no lines, whatever its arrangement
            }

            var pens = new GroupPens(_chart, group);
            switch (ArrangementOf(g))
            {
                case Arrangement.Pairs when HangsFromTrunk(g):
                    ConnectTrunk(lines, pens, g, parent, boxes, 2);
                    break;
                case Arrangement.SplitRows:
                    ConnectTrunk(lines, pens, g, parent, boxes, 4);
                    break;
                case Arrangement.Column:
                case Arrangement.Pairs:
                    ConnectColumn(lines, pens, g, parent, _lineX[g], Placed(g));
                    break;
                case Arrangement.Chain:
                    ConnectChain(lines, pens, g, parent);
                    break;
                case Arrangement.Fours:
                    ConnectFours(lines, pens, g, parent, boxes);
                    break;
                case Arrangement.Stack:
                    if (parent >= 0 && IsListStack(g))
                    {
                        // Styles 7 and 9: a column's line from the parent to the frame's middle, and a horizontal into
                        // the frame (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9).
                        int x = _lineX[g], y = ListJoin(g);
                        // To the frame's outside when its first box is hidden (docs/rendering/drawing.md#hidden-boxes).
                        int near = IsHidden(BoxesOf(g)[0]) ? GapOf(g) : ListNear(g);
                        int edge = BoxesLeftOfLine(g) ? x - near : x + near;
                        Add(lines, pens, g, 0, ConnectingLinePart.Stem, x, GroupStemTop(g), x, y);
                        Add(lines, pens, g, 1, ConnectingLinePart.Branch, x, y, edge, y, BoxesLeftOfLine(g));
                    }
                    else if (parent >= 0 && !IsEnclosed(g))
                    {
                        // A stack hangs from a single line from its parent to its frame; an enclosed one has none.
                        int x = _centre[parent];
                        // To its first box's border's outside when that is hidden (docs/rendering/drawing.md#hidden-boxes).
                        Add(lines, pens, g, 0, ConnectingLinePart.Single, x, GroupStemTop(g), x,
                            _frameTop[g] - HiddenRoom(_chart.Groups[g].Boxes[0]).Top);
                    }

                    break;
                default:
                    if (!(top && boxes.Count == 1))
                    {
                        ConnectRow(lines, pens, g, parent, top, boxes);
                    }

                    break;
            }
        }

        return lines.ToArray();
    }

    private void ConnectRow(List<ConnectingLine> lines, in GroupPens pens, int g, int parent, bool top, List<int> boxes,
        int stemTop = int.MinValue)
    {
        if (stemTop == int.MinValue && !top)
        {
            stemTop = GroupStemTop(g);
        }

        if (!top && boxes.Count == 1)
        {
            int x = TopX(boxes[0]);
            Add(lines, pens, g, 0, ConnectingLinePart.Single, x, stemTop, x, DrawnOutlineTop(boxes[0]));
            return;
        }

        int y = _joining[g];
        int stem = top ? _rootStem : _centre[parent];
        if (!top)
        {
            Add(lines, pens, g, 0, ConnectingLinePart.Stem, stem, stemTop, stem, y);
        }

        for (int i = 0; i < boxes.Count; i++)
        {
            int x = TopX(boxes[i]);
            Add(lines, pens, g, 1 + i, ConnectingLinePart.Drop, x, y, x, DrawnOutlineTop(boxes[i]));
        }

        int index = 1 + boxes.Count;
        JoiningPieces(lines, pens, g, stem, y, boxes, ref index);
        if (_chart.Groups[g].IsCoManager)
        {
            ConnectCoManagers(lines, pens, g, stem, boxes, ref index);
        }
    }

    /// <summary>
    /// Where a line from above meets a box: its centre, but for a box with no border, whose shadow takes no room, half
    /// the difference between the room its shadow would take on the left and on the right, rounded down, from it
    /// (docs/rendering/reach.md#the-room-a-shadow-reserves).
    /// </summary>
    private int TopX(int box) => _centre[box] + TopOffset(box);

    /// <summary>How far right of its centre a line from above meets a box (<see cref="TopX"/>).</summary>
    private int TopOffset(int box)
    {
        var record = _chart.Boxes[box];
        if (record.Border.Style != BorderRecord.BorderStyle.None || record.Shadow == null)
        {
            return 0;
        }

        var (sl, _, sr, _) = ShadowRoom(record.Shadow);
        return FloorDiv(sl - sr, 2);
    }

    /// <summary>
    /// A joining line at <paramref name="y"/> across the boxes' centres, in pieces between neighbours, the piece the
    /// stem meets split in two at it.
    /// </summary>
    private void JoiningPieces(List<ConnectingLine> lines, in GroupPens pens, int g, int stem, int y, List<int> boxes,
        ref int index)
    {
        bool split = false;
        for (int i = 0; i + 1 < boxes.Count; i++)
        {
            int left = TopX(boxes[i]), right = TopX(boxes[i + 1]);
            if (!split && left <= stem && stem <= right)
            {
                split = true;
                Add(lines, pens, g, index++, ConnectingLinePart.Joining, left, y, stem, y);
                Add(lines, pens, g, index++, ConnectingLinePart.Joining, stem, y, right, y);
            }
            else
            {
                Add(lines, pens, g, index++, ConnectingLinePart.Joining, left, y, right, y);
            }
        }
    }

    /// <summary>
    /// Co-managers' second joining line (docs/rendering/assistants-and-co-managers.md): offset 12 + o/2 below their lowest outline, a rise to it
    /// from each one's outline bottom, and the line in pieces between their centres, split at the parent's stem.
    /// The segments are numbered after the row's: the rises, then the pieces.
    /// </summary>
    private void ConnectCoManagers(List<ConnectingLine> lines, in GroupPens pens, int g, int stem, List<int> boxes,
        ref int index)
    {
        int low = int.MinValue;
        foreach (int b in boxes)
        {
            low = Math.Max(low, Boxes[b].OutlineBottom);
        }

        // The line is the larger half of the outer width below the gap, and each rise starts at the box's
        // outline, ⌊o/2⌋ − 1 below its border's reach (docs/rendering/assistants-and-co-managers.md#the-second-joining-line).
        int o = Outer(boxes[0]);
        int y = low + SpacingOf(g).LineToBoxGap + LargerHalf(o);
        foreach (int b in boxes)
        {
            Add(lines, pens, g, index++, ConnectingLinePart.Rise, _centre[b], StemTop(b) + Math.Max(0, OutlineBeyondReach(Outer(b))), _centre[b], y);
        }

        JoiningPieces(lines, pens, g, stem, y, boxes, ref index);
    }

    /// <summary>
    /// A chain of assistants' links (styles 24, 26 and 32): a horizontal at the assistants' middle between each two
    /// neighbours, from one's outline to the next's, starting or ending a unit off the parent's
    /// (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
    /// </summary>
    private void ConnectChain(List<ConnectingLine> lines, in GroupPens pens, int g, int parent)
    {
        // From left to right: the assistants left of the parent, the parent, the rest.
        var boxes = Placed(g);
        int leftCount = ChainLeftCount(g), count = boxes.Count + (parent >= 0 ? 1 : 0);
        int At(int i) => i < leftCount || parent < 0 ? boxes[i] : i == leftCount ? parent : boxes[i - 1];

        // At the parent, the link stands off its outline by the half of its outer width on that side.
        // A hidden assistant's links meet its border's outside; from the parent out, the link reaching one that isn't
        // the outermost runs on through it to its far side (docs/rendering/drawing.md#hidden-boxes).
        int o = parent >= 0 ? Outer(parent) : 0, index = 0;
        // Every link lies at the highest middle of the manager and its assistants, each counting the lines outside its
        // frame (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
        int y = int.MaxValue;
        for (int i = 0; i < count; i++)
        {
            // A text list's manager counts a unit below its top and half its first line, or its whole box when it
            // shows no text, rounded down.
            y = Math.Min(y, At(i) == parent && IsTextList(parent)
                ? _top[parent] + 1 + (_firstLine[parent] > 0 ? _firstLine[parent] : _height[parent]) / 2
                : Middle(At(i), frame: false));
        }

        for (int i = 0; i + 1 < count; i++)
        {
            int a = At(i), b = At(i + 1);
            // A stacked manager is met at its rectangle.
            int x1 = a == parent ? (IsStacked(a) ? Boxes[a].Right : Boxes[a].OutlineRight + o - o / 2)
                : IsHidden(a) && i > 0 && i < leftCount ? Boxes[a].OutlineLeft - HiddenRoom(a).Left
                : Boxes[a].OutlineRight + HiddenRoom(a).Right;
            int x2 = b == parent ? (IsStacked(b) ? Boxes[b].Left : Boxes[b].OutlineLeft - o / 2)
                : IsHidden(b) && i + 1 > leftCount && i + 2 < count ? Boxes[b].OutlineRight + HiddenRoom(b).Right
                : Boxes[b].OutlineLeft - HiddenRoom(b).Left;
            Add(lines, pens, g, index++, ConnectingLinePart.Link, x1, y, x2, y);
        }
    }

    /// <summary>
    /// A column or pairs arrangement's lines (docs/rendering/connecting-lines.md): the line from the parent down to the first box's middle
    /// (none for the root group, whose line starts at its first box), a branch from the line to each box's side, and
    /// the line's pieces from one box middle to the next. The segment numbers follow the program's drawing order.
    /// </summary>
    private void ConnectColumn(List<ConnectingLine> lines, in GroupPens pens, int g, int parent, int x, List<int> boxes)
    {
        int index = 0;
        int first = LineY(boxes[0]);
        if (parent >= 0 && HangsFromStem(g))
        {
            // The Org Plus styles 12 and 22: a stem from the parent's centre to the height of a row's joining line, a
            // horizontal from there to the line, and the line down from it (docs/rendering/columns.md#the-org-plus-columns).
            int y = _joining[g], stem = _centre[parent];
            // From a silent position it runs on unclipped (docs/rendering/rows.md#silent-positions), but not below a chain.
            Add(lines, pens, g, index++, RunsOnFrom(parent) ? ConnectingLinePart.Column : ConnectingLinePart.Stem, stem, GroupStemTop(g), stem, y);
            Branches(lines, pens, g, x, boxes, 0, boxes.Count, 1, ref index);
            LinePieces(lines, pens, g, x, y, boxes, 0, 1, ref index);
            Add(lines, pens, g, index, ConnectingLinePart.Joining, stem, y, x, y);
            return;
        }

        if (parent >= 0)
        {
            // From a silent position, or any box of a group that allows silent positions anywhere, the line runs on
            // as the column's own, unclipped (docs/rendering/rows.md#silent-positions).
            // Below a chain of assistants it leaves the manager, so it is clipped there as a stem
            // (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
            var part = RunsOnFrom(parent) || _chart.Groups[GroupOf(parent)].AllowsSilentPositionAnywhere
                ? ConnectingLinePart.Column : ConnectingLinePart.Stem;
            Add(lines, pens, g, index, part, x, GroupStemTop(g), x, first);
        }

        index++;
        Branches(lines, pens, g, x, boxes, 0, boxes.Count, 1, ref index);
        LinePieces(lines, pens, g, x, first, boxes, 0, 1, ref index);
    }

    /// <summary>
    /// A trunk's lines (styles 8 and 15, docs/rendering/columns.md#trunks): the trunk from the parent's centre down to each
    /// row's joining line in turn, a drop from the row's line to each of its boxes, and the row's line in pieces between
    /// its drops and the trunk.
    /// </summary>
    private void ConnectTrunk(List<ConnectingLine> lines, in GroupPens pens, int g, int parent, List<int> boxes, int perRow)
    {
        var rows = _rowLines[g];
        int stem = parent >= 0 ? _centre[parent] : _rootStem;
        int index = 0, y = parent >= 0 ? GroupStemTop(g) : rows[0];
        foreach (int row in rows)
        {
            if (row > y)
            {
                // From the parent, the trunk is a stem; below the first row it is drawn unclipped, as a column's line is.
                var part = row == rows[0] ? ConnectingLinePart.Stem : ConnectingLinePart.Column;
                Add(lines, pens, g, index++, part, stem, y, stem, row);
            }

            y = row;
        }

        // Each row's line runs between its drops and the trunk, from left to right.
        Span<int> xs = stackalloc int[perRow + 1];
        for (int r = 0; r < rows.Length; r++)
        {
            xs[0] = stem;
            int count = 1;
            for (int i = r * perRow; i < Math.Min(boxes.Count, (r + 1) * perRow); i++)
            {
                int x = TopX(boxes[i]);
                count = InsertSorted(xs, count, x);
                // One right of the trunk that runs on through a hidden box to its stem is unclipped
                // (docs/rendering/drawing.md#hidden-boxes).
                var part = x > stem && IsHidden(boxes[i]) && _chart.Boxes[boxes[i]].ChildGroups.Count > 0
                    ? ConnectingLinePart.Column : ConnectingLinePart.Drop;
                Add(lines, pens, g, index++, part, x, rows[r], x, DrawnOutlineTop(boxes[i]));
            }

            for (int k = 1; k < count; k++)
            {
                Add(lines, pens, g, index++, ConnectingLinePart.Joining, xs[k - 1], rows[r], xs[k], rows[r]);
            }
        }
    }

    /// <summary>Puts x into the first <paramref name="count"/> values, kept in order without repeats; returns how many there are.</summary>
    private static int InsertSorted(Span<int> values, int count, int x)
    {
        int at = 0;
        while (at < count && values[at] < x)
        {
            at++;
        }

        if (at < count && values[at] == x)
        {
            return count;
        }

        for (int k = count; k > at; k--)
        {
            values[k] = values[k - 1];
        }

        values[at] = x;
        return count + 1;
    }

    /// <summary>
    /// A fours arrangement's lines: the stem down to the joining line (none for the root group), a branch to each box,
    /// each line's pieces from the joining line down through its boxes' middles, and the joining line from the first
    /// line to the stem and on to the second.
    /// </summary>
    private void ConnectFours(List<ConnectingLine> lines, in GroupPens pens, int g, int parent, List<int> boxes)
    {
        int y = _joining[g];
        int stem = parent >= 0 ? _centre[parent] : _rootStem;
        int index = 0;
        if (parent >= 0)
        {
            // From a silent position it runs on unclipped, as a column's line does (docs/rendering/rows.md#silent-positions).
            Add(lines, pens, g, index, RunsOnFrom(parent) ? ConnectingLinePart.Column : ConnectingLinePart.Stem, stem, GroupStemTop(g), stem, y);
        }

        index++;
        for (int i = 0; i < boxes.Count; i++)
        {
            int line = i % 4 < 2 ? _lineX[g] : _lineX2[g];
            Branches(lines, pens, g, line, boxes, i, i + 1, 1, ref index);
        }

        LinePieces(lines, pens, g, _lineX[g], y, boxes, 0, 2, ref index);
        if (_lineX2[g] != int.MinValue)
        {
            LinePieces(lines, pens, g, _lineX2[g], y, boxes, 2, 2, ref index);
        }

        Add(lines, pens, g, index++, ConnectingLinePart.Joining, _lineX[g], y, stem, y);
        if (_lineX2[g] != int.MinValue)
        {
            Add(lines, pens, g, index++, ConnectingLinePart.Joining, stem, y, _lineX2[g], y);
        }
    }

    /// <summary>
    /// Where a column's or pair's line meets a box: its middle, except that a row of pairs or fours is met all at the
    /// highest middle of the row's boxes, as when one of them encloses a group
    /// (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19) or frames fewer lines than the others
    /// (docs/rendering/text.md#lines-outside-the-markers).
    /// </summary>
    private int LineY(int box)
    {
        int g = GroupOf(box);
        var arrangement = ArrangementOf(g);
        if (arrangement == Arrangement.Pairs && !IsOneSided(g) || arrangement == Arrangement.Fours)
        {
            var placed = Placed(g);
            int at = placed.IndexOf(box), per = arrangement == Arrangement.Fours ? 4 : 2;
            int first = at - at % per, end = Math.Min(placed.Count, first + per), y = int.MaxValue;
            for (int i = first; at >= 0 && i < end; i++)
            {
                y = Math.Min(y, Middle(placed[i]));
            }

            if (at >= 0)
            {
                return y;
            }
        }

        return Middle(box);
    }

    /// <summary>Branches from a line at x to boxes [from, to): to a box's left side, or from its right side.</summary>
    private void Branches(List<ConnectingLine> lines, in GroupPens pens, int g, int x, List<int> boxes, int from, int to,
        int step, ref int index)
    {
        // Every branch ends where the last box's does: at its outline, as far from the boxes' common side as its border
        // puts it, whatever the border of the box it meets (docs/rendering/columns.md#branches).
        int last = boxes[from + (to - 1 - from) / step * step];
        // With its boxes all on one side, a hidden last box's room moves every branch's end; in pairs and fours each
        // box's own does (docs/rendering/drawing.md#hidden-boxes).
        bool oneSide = ArrangementOf(g) == Arrangement.Column || IsOneSided(g);
        // Fours' last row is laid out after its branches are set (docs/rendering/drawing.md#hidden-boxes).
        int lastRow = ArrangementOf(g) == Arrangement.Fours ? 4 * ((boxes.Count - 1) / 4) : int.MaxValue;
        for (int i = from; i < to; i += step)
        {
            var p = Boxes[boxes[i]];
            int y = LineY(boxes[i]);
            int shiftLeft = 0, shiftRight = 0;
            // Two-sided pairs' branches each end at their own box's outline (docs/rendering/columns.md#branches).
            if (_mixedOuter && !IsTextList(boxes[i]) && !IsTextList(last) && oneSide)
            {
                shiftLeft = BranchInset(last, left: true) - BranchInset(boxes[i], left: true);
                shiftRight = BranchInset(boxes[i], left: false) - BranchInset(last, left: false);
            }

            // A fours group's second line can run through a box left of it (docs/rendering/columns.md#fours-style-4).
            bool right = ArrangementOf(g) == Arrangement.Fours ? i % 2 == 1 : p.OutlineLeft >= x;
            // A pairs group's last box pushed past its side still has its branch end at the side (docs/rendering/columns.md).
            // In a column with a silent position every branch ends where the last box's does, whatever their borders;
            // a silent position right of its line stands a unit short of the boxes' edge (docs/rendering/rows.md#silent-positions).
            bool through = BranchRunsThrough(boxes[i]);
            if (through && i < lastRow)
            {
                // To a hidden box with a group below, the branch runs on, unclipped, to where its line below leaves it,
                // measured from where the box would stand unpushed (docs/rendering/drawing.md#hidden-boxes).
                Add(lines, pens, g, index++, ConnectingLinePart.Joining, x, y, LeavesAt(boxes[i], Boxes[boxes[i]]) - _ownPush[boxes[i]], y);
                continue;
            }

            // In the last row of fours, which the program lays out after it sets their branches, it ends where it
            // would, but unclipped.
            var part = through ? ConnectingLinePart.Joining : ConnectingLinePart.Branch;
            int end = ArrangementOf(g) == Arrangement.Column && (StandsInRow(boxes[i]) || StandsInRow(last)) && boxes[i] != last
                ? BranchEnd(last, right, 0, 0)
                : BranchEnd(boxes[i], right, shiftLeft, shiftRight, oneSide ? last : boxes[i]);
            Add(lines, pens, g, index++, part, x, y, end, y, !right);
        }
    }

    /// <summary>
    /// Where a column's branch meets a box: its outline on the side facing the line, shifted as given; a hidden box's
    /// border's outside (docs/rendering/drawing.md#hidden-boxes).
    /// </summary>
    private int BranchEnd(int box, bool right, int shiftLeft, int shiftRight, int roomOf = -1)
    {
        var p = Boxes[box];
        var hidden = HiddenRoom(roomOf >= 0 ? roomOf : box);
        // A text list's box is placed as if it had the default border, but its lines still end by the last box's
        // border's outer width: ⌊o/2⌋ − 1 in on its left, ⌈o/2⌉ − 1 in on its right (docs/rendering/lists-and-stacks.md).
        int o = IsTextList(box) ? OwnOuter(roomOf >= 0 && IsTextList(roomOf) ? roomOf : box) : 2;
        return right ? p.OutlineLeft + shiftLeft - _ownPush[box] + o / 2 - 1 - hidden.Left
            : p.OutlineRight + shiftRight - (o - o / 2) + 1 + hidden.Right;
    }

    /// <summary>
    /// Whether a box is hidden, has a group below and is met by a branch, which then runs on to its line below
    /// (docs/rendering/drawing.md#hidden-boxes).
    /// </summary>
    private bool BranchRunsThrough(int box) =>
        IsHidden(box) && _chart.Boxes[box].ChildGroups.Count > 0 && ArrangementOf(GroupOf(box)) switch
        {
            Arrangement.Column or Arrangement.Fours => true,
            Arrangement.Pairs => !HangsFromTrunk(GroupOf(box)),
            _ => false,
        };

    /// <summary>
    /// Whether the line down from <paramref name="parent"/> runs on unclipped: from a silent position, except one in a
    /// chain of assistants, which the line leaves as it leaves a manager
    /// (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
    /// </summary>
    private bool RunsOnFrom(int parent) => IsSilent(parent) && ArrangementOf(GroupOf(parent)) != Arrangement.Chain;

    /// <summary>How far in from where a box's border starts its outline is drawn, on its left or its right.</summary>
    private int BranchInset(int box, bool left) => WholeWidth(box) - (left ? _extent[box].Left : _extent[box].Right);

    /// <summary>
    /// A column line's pieces from <paramref name="start"/> down through the middles of its boxes: the boxes from
    /// <paramref name="offset"/> on, taking <paramref name="span"/> of every four (or all, for a column or pairs).
    /// </summary>
    private void LinePieces(List<ConnectingLine> lines, in GroupPens pens, int g, int x, int start, List<int> boxes,
        int offset, int span, ref int index)
    {
        bool fours = ArrangementOf(g) == Arrangement.Fours;
        int previous = start;
        if (fours)
        {
            // Each line has one piece a row, numbered even where the line has no box in that row.
            for (int row = 0; row * 4 < boxes.Count; row++)
            {
                int y = int.MinValue;
                for (int i = row * 4 + offset; i < Math.Min(boxes.Count, row * 4 + offset + span); i++)
                {
                    y = Math.Max(y, LineY(boxes[i]));
                }

                if (y != int.MinValue && y != previous)
                {
                    Add(lines, pens, g, index, ConnectingLinePart.Column, x, previous, x, y);
                    previous = y;
                }

                index++;
            }

            return;
        }

        for (int i = 0; i < boxes.Count; i++)
        {
            int y = LineY(boxes[i]);
            if (y != previous)
            {
                Add(lines, pens, g, index++, ConnectingLinePart.Column, x, previous, x, y);
                previous = y;
            }
        }
    }

    private static void Add(List<ConnectingLine> lines, in GroupPens pens, int group, int index, ConnectingLinePart part,
        int x1, int y1, int x2, int y2, bool boxLeft = false)
    {
        if (x1 == x2 && y1 == y2)
        {
            return; // a piece of no length: the stem met a child's centre
        }

        var style = pens.Style(index);
        if (pens.Shadow is { } shadow && style != LineStyle.None)
        {
            AddShadow(lines, pens, shadow, group, index, part, x1, y1, x2, y2, style, boxLeft);
        }

        lines.Add(new ConnectingLine(group, index, part, x1, y1, x2, y2, style, pens.Thickness, pens.Colour, boxLeft: boxLeft));
    }

    /// <summary>
    /// A line shadow's copies of a segment, drawn before it (docs/rendering/connecting-lines.md): one at the offsets for a drop, tapered,
    /// flared, raised, sunken or outline shadow; for a block, one a step at a time up to the offsets (k/n of them,
    /// truncated, n the larger); for a raised frame, those steps in the shadow colour, then the steps the other way in
    /// the second colour, the colours swapped for a sunken frame. A frame's copies keep the ends that meet boxes.
    /// </summary>
    private static void AddShadow(List<ConnectingLine> lines, in GroupPens pens, ShadowRecord shadow, int group,
        int index, ConnectingLinePart part, int x1, int y1, int x2, int y2, LineStyle style, bool boxLeft)
    {
        int thickness = pens.Thickness;
        var steps = new List<(int Dx, int Dy, int Colour, bool Frame)>(ChartDrawing.ShadowSteps(shadow));
        for (int k = 0; k < steps.Count; k++)
        {
            var (dx, dy, colour, frame) = steps[k];
            Copy(dx, dy, colour, frame && k >= steps.Count / 2 ? 1 : 0, frame); // a frame's second half: its other colour
        }

        void Copy(int dx, int dy, int colour, int layer, bool keepBoxEnds)
        {
            // The ends that meet boxes: a stem's or rise's start, a drop's end, both of a single line, a branch's end.
            bool startOnBox = keepBoxEnds && part is ConnectingLinePart.Stem or ConnectingLinePart.Rise or ConnectingLinePart.Single;
            bool endOnBox = keepBoxEnds && part is ConnectingLinePart.Drop or ConnectingLinePart.Single or ConnectingLinePart.Branch;
            bool vertical = x1 == x2;
            int sx = x1 + (startOnBox && !vertical ? 0 : dx), sy = y1 + (startOnBox && vertical ? 0 : dy);
            int ex = x2 + (endOnBox && !vertical ? 0 : dx), ey = y2 + (endOnBox && vertical ? 0 : dy);
            lines.Add(new ConnectingLine(group, index, part, sx, sy, ex, ey, style, thickness, colour, layer, boxLeft));
        }
    }

    /// <summary>
    /// How a group's lines are drawn. They start from the canvas default line. In the group's lines section, an entry
    /// for segment 0 sets the thickness and colour of every segment, and an entry for any segment sets that segment's
    /// style; the last entry for a segment wins, and one numbered beyond the group's segment count is ignored.
    /// </summary>
    internal readonly struct GroupPens
    {
        private readonly LineStyle _defaultStyle;
        private readonly List<LineRecord> _entries;
        private readonly int _count;

        public GroupPens(Chart chart, ChartGroup group)
        {
            var line = chart.DefaultLine;
            _defaultStyle = Normalise(line?.Style ?? LineStyle.Solid);
            Thickness = line?.Thickness ?? 2;
            int colour = line != null ? ChartDrawing.ToColorRef(line.Color) : 0;
            _entries = group.LineEntries;
            Shadow = group.LineShadow;
            _count = group.Layout?.LineSegmentCount ?? int.MaxValue;
            foreach (var entry in _entries)
            {
                if (entry.ItemIndex == 0 && entry.ItemIndex < _count)
                {
                    Thickness = entry.Thickness;
                    colour = ChartDrawing.ToColorRef(entry.Color);
                }
            }

            Colour = colour;
        }

        public int Thickness { get; }

        public int Colour { get; }

        public ShadowRecord? Shadow { get; }

        public LineStyle Style(int index)
        {
            var style = _defaultStyle;
            if (index < _count)
            {
                foreach (var entry in _entries)
                {
                    if (entry.ItemIndex == index)
                    {
                        style = Normalise(entry.Style);
                    }
                }
            }

            return style;
        }

        /// <summary>As the reader takes a line style: 0 no line, 3 dotted, 4 dashed, anything else solid.</summary>
        private static LineStyle Normalise(LineStyle style) => style switch
        {
            LineStyle.None or LineStyle.Dotted or LineStyle.Dashed => style,
            _ => LineStyle.Solid,
        };

    }
}
