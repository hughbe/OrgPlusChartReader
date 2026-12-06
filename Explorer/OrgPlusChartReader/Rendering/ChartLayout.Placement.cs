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

    private Arrangement ArrangementOf(int group)
    {
        int count = _chart.Groups[group].Boxes.Count;
        return _chart.Groups[group].Style switch
        {
            2 or 5 or 12 or 16 or 18 or 22 => Arrangement.Column, // a text list (5, 18) is a column of boxes drawn without outlines
            3 or 15 or 25 or 23 or 29 => Arrangement.Pairs, // assistants (25) are pairs, with the silent position on the line; 15 hangs pairs from a trunk; 23 and 29 are one side of pairs
            4 => count == 1 ? Arrangement.Pairs : Arrangement.Fours, // a group of one is laid out as style 3
            6 or 7 or 9 or 19 or 28 or 33 => Arrangement.Stack, // 7 and 9 hang beside a column's line; 19 is enclosed by its parent's box; 28 and 33 are assistants stacked as 6 and 19
            8 => Arrangement.SplitRows,
            24 or 26 or 32 => Arrangement.Chain,
            _ => Arrangement.Row,
        };
    }

    /// <summary>Whether a column's boxes hang left of its line: the Org Plus styles 16, 18 and 22.</summary>
    private bool BoxesLeftOfLine(int group) => _chart.Groups[group].Style is 7 or 16 or 18 or 22;

    /// <summary>How far a style 7 or 9 stack's frame stands from its line: the gap and the half of the border's outer width on the frame's side of its line.</summary>
    private int ListNear(int group)
    {
        int o = Outer(_chart.Groups[group].Boxes[0]);
        return _chart.DefaultLayout.HorizontalGap + (BoxesLeftOfLine(group) ? o - o / 2 : o / 2);
    }

    /// <summary>
    /// The y of a style 7 or 9 stack's joining line: halfway down its boxes, from the first's top to the last's bottom,
    /// less half the border's whole width, rounded down (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9).
    /// </summary>
    private int ListJoin(int group)
    {
        var boxes = _chart.Groups[group].Boxes;
        int last = boxes[boxes.Count - 1];
        return FloorDiv(_top[boxes[0]] + _top[last] + _height[last] - WholeWidth(boxes[0]), 2);
    }

    /// <summary>Whether a stack hangs beside a column's line, joined at its frame's middle: the Org Plus styles 7 (left of it) and 9.</summary>
    private bool IsListStack(int group) => _chart.Groups[group].Style is 7 or 9;

    /// <summary>Whether a column's line hangs from a horizontal under the parent's centre: the Org Plus styles 12 and 22.</summary>
    private bool HangsFromStem(int group) => _chart.Groups[group].Style is 12 or 22;

    /// <summary>
    /// Whether a group hangs its rows from joining lines across a trunk down from the parent's centre: the Org Plus
    /// styles 8 (four a row) and 15 (two), placed as pairs (docs/rendering/columns.md#trunks).
    /// </summary>
    private bool HangsFromTrunk(int group) => _chart.Groups[group].Style is 8 or 15;

    /// <summary>
    /// Whether a row is staggered, its second, fourth… boxes a level lower: the Org Plus style 1
    /// (docs/rendering/rows.md#staggered-rows).
    /// </summary>
    private bool IsStaggered(int group) => _chart.Groups[group].Style == 1 && _chart.Groups[group].Boxes.Count > 1;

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
        int parent = _chart.Groups[group].ParentBox;
        return parent >= 0 && IsStaggered(_chart.Boxes[parent].Group) && Placed(_chart.Boxes[parent].Group).IndexOf(parent) % 2 == 0;
    }

    /// <summary>Whether a group is a column or text list of Microsoft's edition (style 2 or 5).</summary>
    private bool IsPlainColumn(int group) => _chart.Groups[group].Style is 2 or 5;

    /// <summary>
    /// Whether a pairs group has every box on one side of its line: the assistant styles 23 (left) and 29 (right)
    /// (docs/rendering/assistants-and-co-managers.md#other-assistant-styles).
    /// </summary>
    private bool IsOneSided(int group) => _chart.Groups[group].Style is 23 or 29;

    /// <summary>Whether a pairs group's box goes right of its line: the second, fourth… or, one-sided, all in style 29.</summary>
    private bool OnRight(int group, int i) => IsOneSided(group) ? _chart.Groups[group].Style == 29 : i % 2 == 1;

    /// <summary>How many boxes a row of the group's arrangement holds.</summary>
    private int PerRow(int group, Arrangement arrangement, int count) => arrangement switch
    {
        Arrangement.Row or Arrangement.Chain => Math.Max(1, count),
        Arrangement.Column or Arrangement.Stack => 1,
        Arrangement.Pairs => IsOneSided(group) ? 1 : 2,
        _ => 4, // fours and split rows
    };

    // ----- vertical placement ------------------------------------------------------------------------------------

    private int[] _subtreeBottom = Array.Empty<int>(); // per box: the lowest reach of its subtree
    private int[] _secondLine = Array.Empty<int>(); // per co-manager group: the y of its second joining line
    private int[] _frameTop = Array.Empty<int>(); // per stacked group: the y of its frame's top and bottom lines
    private int[] _frameBottom = Array.Empty<int>();

    /// <summary>
    /// Places every box vertically, top down (docs/rendering/page.md, docs/rendering/rows.md and docs/rendering/columns.md). A row hangs its boxes from the group's
    /// joining line; the column arrangements put their first row where a row would go, and each further row the
    /// vertical gap (<c>0x0054</c> offset 16) + the box's outline width below the lowest reach of the row above's
    /// subtrees.
    /// </summary>
    private void PlaceVertically()
    {
        _subtreeBottom = new int[_chart.Boxes.Length];
        var spacing = _chart.DefaultLayout;
        var root = _chart.Groups[_chart.RootGroup];
        int drop = (int)(root.Layout?.ExtraDrop ?? 0);
        // The anchor is a position on the page, but the chart never starts above the title's block.
        int anchor = Math.Max((int)_chart.PageSetup.AnchorY, TitleBottom());
        int line = anchor + spacing.ParentToLineGap + drop;
        _joining[_chart.RootGroup] = line;
        int bottom = PlaceGroupVertically(_chart.RootGroup, line);
        if (_chart.PageSetup.CenterVertically)
        {
            CentreVertically(bottom, spacing.ParentToLineGap + drop + spacing.LineToBoxGap - 5);
        }
    }

    /// <summary>
    /// Centres the chart down the page (<c>0x0022</c> offset 8): midway between the bottom of the title's block and
    /// the bottom margin, as if it started <paramref name="above"/> above its top boxes' outlines (offset 10 + the
    /// root group's drop + offset 12 − 5), rounding down the page (docs/rendering/page.md).
    /// </summary>
    private void CentreVertically(int bottom, int above)
    {
        int top = int.MaxValue;
        foreach (int b in _chart.Groups[_chart.RootGroup].Boxes)
        {
            top = Math.Min(top, _top[b] - BoxExtent(b).Top);
        }

        int area = TitleBottom() + _pageHeight - (int)_chart.PageSetup.BottomMargin;
        int wanted = area + above - (bottom - top);
        int shift = (wanted + 1 >> 1) - top; // halves round down the page
        for (int b = 0; b < _top.Length; b++)
        {
            _top[b] += shift;
            _subtreeBottom[b] += shift;
        }

        for (int g = 0; g < _joining.Length; g++)
        {
            _joining[g] += shift;
            _frameTop[g] += shift;
            _frameBottom[g] += shift;
        }
    }

    /// <summary>
    /// How much further down a text list's row goes below a box whose subtree has bordered boxes: half its own border's
    /// outer width less one, for the default border nothing (docs/rendering/lists-and-stacks.md#place).
    /// </summary>
    private int BorderedBelowShift(int above, int box)
    {
        bool Bordered(int b) => _chart.Boxes[b].ChildGroups.Exists(g => _chart.Groups[g].Boxes.Exists(c => !IsTextList(c) || Bordered(c)));
        return Bordered(above) ? BorderWidths(_chart.Boxes[box].Border.Style).Outer / 2 - 1 : 0;
    }

    private int PlaceGroupVertically(int group, int line)
    {
        var spacing = _chart.DefaultLayout;
        var boxes = Placed(group);
        var arrangement = ArrangementOf(group);
        if (arrangement == Arrangement.Stack)
        {
            return PlaceStackVertically(group, line);
        }

        if (arrangement == Arrangement.Chain)
        {
            return PlaceChainVertically(group);
        }

        if (IsStaggered(group))
        {
            return PlaceStaggeredVertically(group, line);
        }

        int perRow = PerRow(group, arrangement, boxes.Count);
        int bottom = int.MinValue, rowBottom = 0;
        bool trunk = HangsFromTrunk(group);
        var rowLines = new List<int>();
        for (int start = 0; start < boxes.Count; start += perRow)
        {
            int lowest = int.MinValue;
            if (trunk)
            {
                // Each row hangs from a joining line of its own, the vertical gap + half the outer width of the row
                // above's boxes below their subtrees (docs/rendering/columns.md#trunks).
                line = start == 0 ? line : rowBottom + spacing.VerticalGap + Outer(boxes[start - perRow]) / 2;
                rowLines.Add(line);
            }

            int end = Math.Min(boxes.Count, start + perRow);
            for (int i = start; i < end; i++)
            {
                int b = boxes[i];
                var (_, et, _, _) = Reach(b);
                // A text list's rows are the vertical gap apart, and its first row one above a row's outlines;
                // other rows also leave room for their outlines.
                _top[b] = trunk ? line + spacing.LineToBoxGap + Outer(b) / 2 + et
                    : IsTextList(b)
                    ? (start == 0 ? line + spacing.LineToBoxGap + Outer(b) / 2 - 2 : rowBottom + spacing.VerticalGap + BorderedBelowShift(boxes[start - perRow], b))
                    : (start == 0 ? line + spacing.LineToBoxGap + Outer(b) / 2 + et : rowBottom + spacing.VerticalGap + EvenOuter(b) + et);
            }

            // A box enclosing a group draws its hairline below the outlines of the row's other boxes: all of a
            // row's, but only those left of it in a pair (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
            int edge = int.MinValue;
            for (int i = start; i < end; i++)
            {
                if (arrangement != Arrangement.Pairs)
                {
                    edge = Math.Max(edge, PlainEdge(boxes[i]));
                }
            }

            for (int i = start; i < end; i++)
            {
                int b = boxes[i];
                if (arrangement == Arrangement.Pairs)
                {
                    edge = Math.Max(edge, PlainEdge(b));
                }

                lowest = Math.Max(lowest, PlaceBoxSubtree(b, edge: edge));
            }

            rowBottom = lowest;
            bottom = Math.Max(bottom, lowest);
        }

        if (trunk)
        {
            _rowLines[group] = rowLines.ToArray();
        }

        // Below co-managers, a second joining line; the groups below them hang from it (docs/rendering/assistants-and-co-managers.md).
        if (_chart.Groups[group].IsCoManager && boxes.Count > 0)
        {
            int low = int.MinValue;
            foreach (int b in boxes)
            {
                low = Math.Max(low, _top[b] + _height[b] + BoxExtent(b).Bottom);
            }

            _secondLine[group] = low + spacing.LineToBoxGap + Outer(boxes[0]) / 2;
            foreach (int below in _chart.Groups[group].CoManagerChildren)
            {
                int drop = (int)(_chart.Groups[below].Layout?.ExtraDrop ?? 0);
                int joining = _secondLine[group] + GapAbove(below) + drop;
                _joining[below] = joining;
                bottom = Math.Max(bottom, PlaceGroupVertically(below, joining));
            }
        }

        // A silent position stands on the line from the last box's middle down to the lowest reach of the boxes'
        // subtrees; the parent's other groups hang from it (docs/rendering/assistants-and-co-managers.md).
        foreach (int b in _chart.Groups[group].Boxes)
        {
            if (IsSilent(b))
            {
                _top[b] = boxes.Count > 0 ? Middle(boxes[boxes.Count - 1]) : line;
                _height[b] = Math.Max(0, bottom - _top[b]);
                bottom = Math.Max(bottom, PlaceBoxSubtree(b));
            }
        }

        return bottom;
    }

    /// <summary>
    /// A stack (style 6): its frame's top line is where a row's outlines would start, but with the larger half of the
    /// border's outer width; each box's rectangle starts that much below the frame or, after the first, the vertical
    /// gap + that much below the lowest reach of the subtree above; the frame's bottom line is the outer width below
    /// the last subtree's. Returns the frame's bottom (docs/rendering/lists-and-stacks.md).
    /// </summary>
    private int PlaceStackVertically(int group, int line)
    {
        var boxes = Placed(group);
        int o = Outer(boxes[0]), larger = o - o / 2, whole = WholeWidth(boxes[0]);
        // The frame stands its shadow's room lower, as a box would.
        int frame = line + _chart.DefaultLayout.LineToBoxGap + o / 2 + ShadowRoom(_chart.Boxes[boxes[0]].Shadow).Top;
        int bottom = 0, after = larger;
        for (int i = 0; i < boxes.Count; i++)
        {
            int b = boxes[i];
            // Below a subtree, the smaller half; below a childless stacked box, the larger (they differ for a hairline).
            // A box that is drawn with its border, enclosing a group, stands that border's reach lower.
            _top[b] = (i == 0 ? frame + whole - o / 2 : bottom + _chart.DefaultLayout.VerticalGap + after) + o / 2 + Reach(b).Top;
            // A text list below counts its boxes' own border at its bottom, unless something hangs below its last box
            // (docs/rendering/lists-and-stacks.md#a-text-list-below).
            bottom = PlaceBoxSubtree(b) - (OverTextLists(b) && _chart.Boxes[LastTextListBox(b)].ChildGroups.Count == 0 ? TextListInset(LastTextListBox(b)) : 0);

            after = EndsLowInBox(b) ? o / 2 : larger;
        }

        // A last subtree ending in a box is measured at its outline: one short of its reach for a hairline.
        _frameTop[group] = frame;
        _frameBottom[group] = bottom + whole - (EndsLowInBox(boxes[boxes.Count - 1]) ? o % 2 : 0);
        // The frame's shadow below it counts in the stack's lowest reach.
        int shadowBelow = ShadowRoom(_chart.Boxes[boxes[0]].Shadow).Bottom;
        // Below a box in a column, text list or pairs, the stack counts to its frame's reach, as a box would: a unit
        // lower for a hairline (docs/rendering/lists-and-stacks.md#down-the-page).
        int parentBox = _chart.Groups[group].ParentBox;
        int asBox = parentBox >= 0 && StackMeasuredAsBox(parentBox) ? o % 2 : 0;
        return Math.Max(_frameBottom[group] + shadowBelow + asBox, PlaceSilent(group, _frameBottom[group] + o - o / 2)); // the frame's outline, as a box's lines start
    }

    /// <summary>
    /// The style 6 frame round a stacked box over a text list reaching past it, relative to the box's centre, and its
    /// width: the frame a column would have, (W − o)/2 outside the box and the list, widened, the larger half on the
    /// left, to the list's width from its line, as if it stood no further than a single box, and W − ⌊o/2⌋ + 1 each
    /// side. A hairline frame stands a unit left (docs/rendering/lists-and-stacks.md#a-text-list-below).
    /// </summary>
    private (int Left, int Right, int Width, int Extra) ListFrame(int box, int o)
    {
        int whole = WholeWidth(box), rectLeft = -(_width[box] / 2), d = o == 1 ? 0 : (whole - o) / 2, r = whole - o / 2;
        // The list's boxes count at their reach, what is below them at its outline (docs/rendering/lists-and-stacks.md#a-text-list-below).
        int right = Math.Max(TextListItemsRight(box), _belowOutlineRight[box]) + 1, left = Math.Min(rectLeft, _belowLeft[box]);
        int line = rectLeft + _width[box] / 8, further = TextListFurther(_chart.Boxes[box].ChildGroups[0]);
        int column = right + d - (left - d), needed = right - further - line + 2 * r + 2, width = Math.Max(column, needed), extra = width - column;
        int h = o == 1 ? 1 : 0;
        return (left - d - (extra - extra / 2) - h, right + d + extra / 2 - h, width, needed - column);
    }

    /// <summary>
    /// For a stacked box over a column (style 2), relative to the box's centre, where a frame round it keeps clear of
    /// the column's line: 2 left of the line for a column of one childless box, 1 left of it otherwise
    /// (docs/rendering/lists-and-stacks.md#exceptions).
    /// </summary>
    private int? ColumnLineInside(int box) =>
        _chart.Boxes[box].ChildGroups.Exists(g => _chart.Groups[g].Style == 2)
            ? -(_width[box] / 2) + _width[box] / 8 - (HasSingleColumn(box) ? 2 : 1)
            : null;

    /// <summary>Whether every group below a box is a text list (style 5).</summary>
    private bool OverTextLists(int box) =>
        _chart.Boxes[box].ChildGroups.Count > 0 && _chart.Boxes[box].ChildGroups.TrueForAll(g => _chart.Groups[g].Style == 5);

    /// <summary>How far right of a box's centre its text lists' own boxes reach, not what is below them.</summary>
    private int TextListItemsRight(int box)
    {
        int right = int.MinValue;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            foreach (int item in _chart.Groups[g].Boxes)
            {
                right = Math.Max(right, _centre[item] + OwnBand(item).Right);
            }
        }

        return right;
    }

    /// <summary>A box's last group's last box: the lowest of a text list.</summary>
    private int LastTextListBox(int box)
    {
        var below = _chart.Boxes[box].ChildGroups;
        var items = _chart.Groups[below[below.Count - 1]].Boxes;
        return items[items.Count - 1];
    }

    /// <summary>
    /// How much nearer than the default border a text list's box counts at its right and bottom in a stack: the
    /// smaller half of its own border's outer width, less one (docs/rendering/lists-and-stacks.md#a-text-list-below).
    /// </summary>
    private int TextListInset(int item) => BorderWidths(_chart.Boxes[item].Border.Style).Outer / 2 - 1;

    /// <summary>
    /// How much further from its line a text list's boxes stand than a single box would: half the line's pen, unless
    /// every box but the last has a column or text list below (docs/rendering/columns.md).
    /// </summary>
    private int TextListFurther(int group)
    {
        return _nearer[group] ? 0 : Math.Max(1, new GroupPens(_chart, _chart.Groups[group]).Thickness) / 2;
    }

    /// <summary>
    /// Whether a stacked box's subtree ends in a box, whose reach is measured, rather than in a stack's frame or the
    /// box itself, which are measured at their lines: the next box then stands the smaller, not the larger, half of the
    /// outer width further down (docs/rendering/lists-and-stacks.md).
    /// </summary>
    private bool EndsInBox(int box)
    {
        var below = _chart.Boxes[box].ChildGroups;
        return below.Count > 0 && !below.TrueForAll(g => ArrangementOf(g) == Arrangement.Stack && !IsEnclosed(g));
    }

    /// <summary>
    /// Whether a stacked box's subtree ends, at its lowest, in a box, whose reach is measured, rather than in a stack's
    /// frame at any depth or the box itself (docs/rendering/lists-and-stacks.md#down-the-page).
    /// </summary>
    private bool EndsLowInBox(int box) => _chart.Boxes[box].ChildGroups.Count > 0 && !EndsInFrame(box);

    /// <summary>
    /// Whether a stack below a box is measured down the page as a box would be, at its frame's reach: below a box in
    /// a column, text list or pairs (docs/rendering/lists-and-stacks.md#down-the-page).
    /// </summary>
    private bool StackMeasuredAsBox(int box) =>
        ArrangementOf(_chart.Boxes[box].Group) is Arrangement.Column or Arrangement.Pairs or Arrangement.Fours;

    /// <summary>Whether what reaches lowest in a box's subtree is a stack's frame, at any depth.</summary>
    private bool EndsInFrame(int box)
    {
        if (StackMeasuredAsBox(box))
        {
            return false; // a stack below it counts as a box
        }

        var below = _chart.Boxes[box].ChildGroups;
        if (below.Count > 0 && below.TrueForAll(g => ArrangementOf(g) == Arrangement.Stack && !IsEnclosed(g)))
        {
            return true;
        }

        int lowest = _subtreeBottom[box];
        foreach (int g in below)
        {
            if (IsEnclosed(g) || ArrangementOf(g) == Arrangement.Stack)
            {
                continue;
            }

            foreach (int b in Placed(g))
            {
                if (_subtreeBottom[b] >= lowest && _chart.Boxes[b].ChildGroups.Count > 0 && EndsInFrame(b))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Whether a box is over a column (style 2 or 5), directly or through rows of one box
    /// (docs/rendering/lists-and-stacks.md#exceptions).
    /// </summary>
    private bool OverColumn(int box)
    {
        var below = _chart.Boxes[box].ChildGroups;
        if (below.Exists(IsPlainColumn))
        {
            return true;
        }

        return below.Count == 1 && _chart.Groups[below[0]].Style == 0 && _chart.Groups[below[0]].Boxes.Count == 1
            && OverColumn(_chart.Groups[below[0]].Boxes[0]);
    }

    /// <summary>Whether a box's only group is a plain column of one childless box.</summary>
    private bool HasSingleColumn(int box)
    {
        var below = _chart.Boxes[box].ChildGroups;
        return below.Count == 1 && IsPlainColumn(below[0]) && _chart.Groups[below[0]].Boxes.Count == 1
            && _chart.Boxes[_chart.Groups[below[0]].Boxes[0]].ChildGroups.Count == 0;
    }

    /// <summary>
    /// A chain of assistants (styles 24, 26 and 32): the assistants stand at their parent's height, and the parent's
    /// other groups hang from its silent position, the larger half of the parent's outer width below its outline
    /// (docs/rendering/assistants-and-co-managers.md#chains).
    /// </summary>
    private int PlaceChainVertically(int group)
    {
        int parent = _chart.Groups[group].ParentBox, bottom = int.MinValue;
        foreach (int b in Placed(group))
        {
            _top[b] = parent >= 0 ? _top[parent] : 0;
            bottom = Math.Max(bottom, PlaceBoxSubtree(b));
        }

        if (parent < 0)
        {
            return Math.Max(bottom, PlaceSilent(group, 0));
        }

        int o = Outer(parent);
        return Math.Max(bottom, PlaceSilent(group, _top[parent] + _height[parent] + BoxExtent(parent).Bottom + o - o / 2));
    }

    /// <summary>Whether a box is one of a chain of assistants (styles 24, 26 and 32).</summary>
    private bool IsChained(int box) => ArrangementOf(_chart.Boxes[box].Group) == Arrangement.Chain && !IsSilent(box);

    /// <summary>
    /// Places a stacked group's silent position, with no height, at <paramref name="top"/>: the parent's other groups hang
    /// from it. Returns the lowest reach of what hangs from it (docs/rendering/assistants-and-co-managers.md#other-assistant-styles).
    /// </summary>
    private int PlaceSilent(int group, int top)
    {
        int bottom = int.MinValue;
        foreach (int b in _chart.Groups[group].Boxes)
        {
            if (IsSilent(b))
            {
                _top[b] = top;
                _height[b] = 0;
                bottom = Math.Max(bottom, PlaceBoxSubtree(b));
            }
        }

        return bottom;
    }

    /// <summary>
    /// How low a box beside one enclosing a group pushes that box's hairline, less one: ⌈o/2⌉ − 1 below its outline;
    /// a box enclosing a group itself pushes it to its own rectangle's bottom, so such boxes share the lowest
    /// (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
    /// </summary>
    private int PlainEdge(int box) =>
        _chart.Boxes[box].ChildGroups.Exists(IsEnclosed) ? _top[box] + _height[box] - 1
            : _top[box] + _height[box] + BoxExtent(box).Bottom + (Outer(box) + 1) / 2 - 1;

    /// <summary>
    /// A group its parent's box encloses (the Org Plus style 19): a stack whose first box starts 2 below the parent's
    /// own rectangle, with no frame of its own. Returns where the parent's rectangle then ends: the stack's lowest reach
    /// grown back by the larger half of the boxes' border's outer width (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
    /// </summary>
    private int PlaceEnclosedVertically(int group, int divider)
    {
        var boxes = Placed(group);
        int o = Outer(boxes[0]);
        int bottom = 0, after = 0;
        for (int i = 0; i < boxes.Count; i++)
        {
            int b = boxes[i];
            _top[b] = (i == 0 ? divider + 2 : bottom + _chart.DefaultLayout.VerticalGap + after) + o / 2 + Reach(b).Top;
            bottom = PlaceBoxSubtree(b);
            after = EndsLowInBox(b) ? o / 2 : o - o / 2;
        }

        // A last subtree ending in a box is measured at its outline, as a stack's frame measures it.
        return bottom + (o - o / 2) - (EndsLowInBox(boxes[boxes.Count - 1]) ? o % 2 : 0);
    }

    /// <summary>
    /// A staggered row (style 1): the first, third… boxes hang from the joining line as a row's do; the others a
    /// second row lower, the vertical gap + their outline width below the first row's boxes. Every box's groups hang
    /// from below the lower row (docs/rendering/rows.md#staggered-rows).
    /// </summary>
    private int PlaceStaggeredVertically(int group, int line)
    {
        var spacing = _chart.DefaultLayout;
        var boxes = Placed(group);
        int upper = int.MinValue, lower = int.MinValue;
        for (int i = 0; i < boxes.Count; i += 2)
        {
            int b = boxes[i];
            var (_, et, _, eb) = Reach(b);
            _top[b] = line + spacing.LineToBoxGap + Outer(b) / 2 + et;
            // A box enclosing a group counts its own part short of its border's whole width
            // (docs/rendering/rows.md#staggered-rows).
            upper = Math.Max(upper, _top[b] + _height[b] + eb - (_chart.Boxes[b].ChildGroups.Exists(IsEnclosed) ? WholeWidth(b) : 0));
        }

        for (int i = 1; i < boxes.Count; i += 2)
        {
            int b = boxes[i];
            var (_, et, _, eb) = Reach(b);
            _top[b] = upper + spacing.VerticalGap + EvenOuter(b) + et;
            lower = Math.Max(lower, _top[b] + _height[b] + eb);
        }

        // A box enclosing a group draws its hairline below the outlines of the upper and lower boxes alike
        // (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
        int edge = int.MinValue, bottom = int.MinValue;
        foreach (int b in boxes)
        {
            edge = Math.Max(edge, PlainEdge(b));
        }

        foreach (int b in boxes)
        {
            bottom = Math.Max(bottom, PlaceBoxSubtree(b, lower, edge));
        }

        return bottom;
    }

    /// <summary>
    /// Places a box's groups below it, or below <paramref name="from"/> when that is lower, and returns the lowest
    /// reach of its subtree.
    /// </summary>
    private int PlaceBoxSubtree(int box, int from = int.MinValue, int edge = int.MinValue)
    {
        var spacing = _chart.DefaultLayout;
        var (_, _, _, eb) = Reach(box);
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (IsEnclosed(g))
            {
                // A box enclosing a style 19 group grows down to hold it, below its own rectangle or one below the
                // outlines of the other boxes in its row (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
                _ownBottom[box] = _top[box] + _height[box];
                _divider[box] = edge == int.MinValue ? _ownBottom[box] : Math.Max(_ownBottom[box], edge + 1);
                _height[box] = PlaceEnclosedVertically(g, _divider[box]) - _top[box];
            }
        }

        int bottom = Math.Max(from, _top[box] + _height[box] + eb);
        int lowest = bottom;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (IsEnclosed(g))
            {
                // Assistants it encloses (style 33): the other groups hang from the larger half of its outer width
                // below its outline, as from a frame's line.
                int ob = Outer(box);
                lowest = Math.Max(lowest, PlaceSilent(g, _top[box] + _height[box] + BoxExtent(box).Bottom + ob - ob / 2));
                continue;
            }

            int drop = (int)(_chart.Groups[g].Layout?.ExtraDrop ?? 0);
            int gap = GapAbove(g);
            // A stacked box's groups hang from its rectangle's bottom.
            // So do a chain's silent position's, placed where its lines start.
            int line = IsStacked(box) || IsSilent(box) && ArrangementOf(_chart.Boxes[box].Group) == Arrangement.Chain
                ? _top[box] + _height[box] + gap + drop
                : bottom + gap + drop + Outer(box) / 2;
            _joining[g] = line;
            lowest = Math.Max(lowest, PlaceGroupVertically(g, line));
        }

        _subtreeBottom[box] = lowest;
        return lowest;
    }

    /// <summary>
    /// The bottom of the chart title's block: the top margin, 4, a line per line of title part 1 (its font's cell
    /// height + 2; an empty title still takes one), and 4.
    /// </summary>
    private int TitleBottom()
    {
        int height = 0;
        int at = Array.FindIndex(_chart.TitleParts, p => p.Index == 1);
        if (at >= 0)
        {
            height = TitleLineCount() * (FontFor(_chart.TitleParts[at].Style).Height + 2);
        }

        return (int)_chart.PageSetup.TopMargin + 4 + height + 4;
    }

    /// <summary>
    /// How many lines title part 1 takes: as wrapped, once known, else one per carriage return-separated line.
    /// </summary>
    private int TitleLineCount()
    {
        if (_titleLineCount >= 0)
        {
            return _titleLineCount;
        }

        int at = Array.FindIndex(_chart.TitleParts, p => p.Index == 1);
        return at < 0 ? 0 : _chart.TitleParts[at].Text.Split('\r').Length;
    }

    // ----- horizontal placement ----------------------------------------------------------------------------------

    /// <summary>A horizontal band a subtree occupies: from Top to Bottom on the page, Left to Right of its root.</summary>
    private readonly struct Band
    {
        public Band(int top, int bottom, int left, int right)
        {
            Top = top;
            Bottom = bottom;
            Left = left;
            Right = right;
        }

        public int Top { get; }
        public int Bottom { get; }
        public int Left { get; }
        public int Right { get; }

        public bool Overlaps(in Band other) => Top < other.Bottom && other.Top < Bottom;
    }

    /// <summary>
    /// The space a subtree occupies, as bands at the heights its boxes and lines are. Subtrees are packed against
    /// each other band by band, so a column's boxes count at the heights they are, and a row's subtrees, whose levels
    /// line up, are packed level by level (docs/rendering/rows.md).
    /// </summary>
    private sealed class Shape
    {
        public readonly List<Band> Bands = new();

        /// <summary>Lines that a line above keeps clear of but packing beside doesn't count: a fours group of three's
        /// second line, when its boxes have groups below (docs/rendering/columns.md#fours-beside-a-neighbour).</summary>
        public readonly List<Band> LineMarks = new();

        /// <summary>Bands that only a row packs against, not a frame round the shape.</summary>
        public readonly List<Band> RowMarks = new();

        /// <summary>How far a style 16 line to one box with groups below reaches for the <see cref="ParentBands"/>
        /// packed against it: twice as far as for others (docs/rendering/columns.md#how-far-a-line-reaches).</summary>
        public readonly List<Band> FarMarks = new();

        /// <summary>The bands of the boxes of pairs, fours and trunks one of whose boxes has a group below, which a
        /// style 16 line's <see cref="FarMarks"/> keep clear.</summary>
        public readonly List<Band> ParentBands = new();

        /// <summary>Where a nearer column starts, for a pairs or fours side that stands off as far as what is below its
        /// box starts: its boxes' left less the usual near gap (docs/rendering/columns.md#the-right-side-can-stand-off-further).</summary>
        public readonly List<Band> StartMarks = new();

        /// <summary>A style 16 column's overhang at its line's heights, which what is packed beside its parent box
        /// doesn't keep clear of, but everything further up does (docs/rendering/columns.md#overhang).</summary>
        public readonly List<Band> OverhangMarks = new();

        /// <summary>The column's own overhang at its line's heights, which joins <see cref="OverhangMarks"/> once the
        /// column's own group is placed.</summary>
        public readonly List<Band> OwnOverhang = new();
        private Dictionary<long, int>? _byHeight; // a band's index by its top and bottom, once there are many
        private int _reachLeft = int.MaxValue, _reachRight = int.MinValue; // drawn, but not packed against

        // How far the program's own outline of the shape reaches, which the chart is centred on: boxes count to their
        // rectangle ± their whole border, the rest as their bands, one less each side (docs/rendering/page.md).
        private int _outlineLeft = int.MaxValue, _outlineRight = int.MinValue;

        // How far left a staggered row's outline point reaches (docs/rendering/rows.md#staggered-rows).
        private int _pointLeft = int.MaxValue;

        public int PointLeft => _pointLeft;

        // How far left the line of an even-width hairline stack frame reaches, whose outline starts a unit right of it
        // (docs/rendering/lists-and-stacks.md#exceptions).
        private int _frameLineLeft = int.MaxValue;

        public int FrameLineLeft => _frameLineLeft;

        /// <summary>A hairline stack frame's left line, which a frame round it measures it at.</summary>
        public void AddFrameLine(int left) => _frameLineLeft = Math.Min(_frameLineLeft, left);

        // How far right a stack's frame reaches: a frame round it measures it at its line, not as a box's outline.
        private int _frameRightmost = int.MinValue;

        public int FrameRight => _frameRightmost;

        /// <summary>A stack frame's right side.</summary>
        public void AddFrameRight(int right) => _frameRightmost = Math.Max(_frameRightmost, right);

        /// <summary>A staggered row's outline point, which only the program's outline reaches.</summary>
        public void AddPoint(int left)
        {
            _pointLeft = Math.Min(_pointLeft, left);
            AddOutline(left, int.MinValue, 0);
        }

        /// <summary>Something drawn from <paramref name="left"/> to <paramref name="right"/> that counts towards the
        /// shape's reach (its <see cref="Left"/> and <see cref="Right"/>) but not when packing against it.</summary>
        public void AddReach(int left, int right, int dx)
        {
            if (left <= right)
            {
                _reachLeft = Math.Min(_reachLeft, left + dx);
                _reachRight = Math.Max(_reachRight, right + dx);
                AddOutline(left, right, dx);
            }
        }

        /// <summary>A band, which counts towards the outline as it is.</summary>
        public void Add(Band band, int dx)
        {
            Merge(band, dx);
            AddOutline(band.Left, band.Right, dx);
        }

        /// <summary>A box's own band: its outline reaches <paramref name="further"/> beyond the band each side.</summary>
        public void AddBox(Band band, int further)
        {
            Merge(band, 0);
            AddOutline(band.Left - further, band.Right + further, 0);
        }

        /// <summary>A band packed against that doesn't reach beyond what the shape already holds.</summary>
        public void AddBlock(Band band) => Merge(band, 0);

        /// <summary>Something that only the program's outline of the shape reaches.</summary>
        public void AddOutlineOnly(int left, int right) => AddOutline(left, right, 0);

        private void AddOutline(int left, int right, int dx)
        {
            if (left != int.MaxValue)
            {
                _outlineLeft = Math.Min(_outlineLeft, left + dx);
            }

            if (right != int.MinValue)
            {
                _outlineRight = Math.Max(_outlineRight, right + dx);
            }
        }

        private void Merge(Band band, int dx)
        {
            var moved = new Band(band.Top, band.Bottom, band.Left + dx, band.Right + dx);
            long key = ((long)band.Top << 32) | (uint)band.Bottom;
            int i = -1;
            if (_byHeight != null)
            {
                _byHeight.TryGetValue(key, out i);
                if (!_byHeight.ContainsKey(key))
                {
                    i = -1;
                }
            }
            else
            {
                for (int k = 0; k < Bands.Count; k++)
                {
                    if (Bands[k].Top == band.Top && Bands[k].Bottom == band.Bottom)
                    {
                        i = k;
                        break;
                    }
                }
            }

            if (i >= 0)
            {
                var b = Bands[i];
                Bands[i] = new Band(b.Top, b.Bottom, Math.Min(b.Left, moved.Left), Math.Max(b.Right, moved.Right));
                return;
            }

            Bands.Add(moved);
            if (_byHeight != null)
            {
                _byHeight[key] = Bands.Count - 1;
            }
            else if (Bands.Count > 8)
            {
                _byHeight = new Dictionary<long, int>();
                for (int k = 0; k < Bands.Count; k++)
                {
                    _byHeight[((long)Bands[k].Top << 32) | (uint)Bands[k].Bottom] = k;
                }
            }
        }

        private static void ShiftAll(List<Band> bands, int dx)
        {
            for (int i = 0; i < bands.Count; i++)
            {
                var b = bands[i];
                bands[i] = new Band(b.Top, b.Bottom, b.Left + dx, b.Right + dx);
            }
        }

        /// <summary>Moves the whole shape across by dx, in place.</summary>
        public void Shift(int dx)
        {
            if (dx == 0)
            {
                return;
            }

            for (int i = 0; i < Bands.Count; i++)
            {
                var b = Bands[i];
                Bands[i] = new Band(b.Top, b.Bottom, b.Left + dx, b.Right + dx);
            }

            ShiftAll(LineMarks, dx);
            ShiftAll(RowMarks, dx);
            ShiftAll(FarMarks, dx);
            ShiftAll(ParentBands, dx);
            ShiftAll(StartMarks, dx);
            ShiftAll(OverhangMarks, dx);

            if (_reachLeft <= _reachRight)
            {
                _reachLeft += dx;
                _reachRight += dx;
            }

            if (_outlineLeft <= _outlineRight)
            {
                _outlineLeft += dx;
                _outlineRight += dx;
            }

            if (_pointLeft != int.MaxValue)
            {
                _pointLeft += dx;
            }

            if (_frameLineLeft != int.MaxValue)
            {
                _frameLineLeft += dx;
            }

            if (_frameRightmost != int.MinValue)
            {
                _frameRightmost += dx;
            }
        }

        public void AddAll(Shape other, int dx)
        {
            foreach (var band in other.Bands)
            {
                Merge(band, dx);
            }

            foreach (var b in other.LineMarks)
            {
                LineMarks.Add(new Band(b.Top, b.Bottom, b.Left + dx, b.Right + dx));
            }

            foreach (var b in other.RowMarks)
            {
                RowMarks.Add(new Band(b.Top, b.Bottom, b.Left + dx, b.Right + dx));
            }

            foreach (var b in other.FarMarks)
            {
                FarMarks.Add(new Band(b.Top, b.Bottom, b.Left + dx, b.Right + dx));
            }

            foreach (var b in other.ParentBands)
            {
                ParentBands.Add(new Band(b.Top, b.Bottom, b.Left + dx, b.Right + dx));
            }

            foreach (var b in other.StartMarks)
            {
                StartMarks.Add(new Band(b.Top, b.Bottom, b.Left + dx, b.Right + dx));
            }

            foreach (var b in other.OverhangMarks)
            {
                OverhangMarks.Add(new Band(b.Top, b.Bottom, b.Left + dx, b.Right + dx));
            }

            if (other._reachLeft <= other._reachRight)
            {
                _reachLeft = Math.Min(_reachLeft, other._reachLeft + dx);
                _reachRight = Math.Max(_reachRight, other._reachRight + dx);
            }

            AddOutline(other._outlineLeft, other._outlineRight, dx);
            if (other._pointLeft != int.MaxValue)
            {
                _pointLeft = Math.Min(_pointLeft, other._pointLeft + dx);
            }

            if (other._frameLineLeft != int.MaxValue)
            {
                _frameLineLeft = Math.Min(_frameLineLeft, other._frameLineLeft + dx);
            }

            if (other._frameRightmost != int.MinValue)
            {
                _frameRightmost = Math.Max(_frameRightmost, other._frameRightmost + dx);
            }
        }

        public int Left
        {
            get
            {
                int left = _reachLeft;
                foreach (var b in Bands)
                {
                    left = Math.Min(left, b.Left);
                }

                return left;
            }
        }

        public int Right
        {
            get
            {
                int right = _reachRight;
                foreach (var b in Bands)
                {
                    right = Math.Max(right, b.Right);
                }

                return right;
            }
        }

        /// <summary>How far the program's outline of the shape reaches, one less each side, which the chart is centred
        /// on.</summary>
        public int OutlineLeft => _outlineLeft;

        public int OutlineRight => _outlineRight;
    }

    private int[] _lineX = Array.Empty<int>(); // per group: its first vertical line, relative to the parent's centre
    private int[] _lineX2 = Array.Empty<int>(); // per group: a style 4 group's second line (or int.MinValue)
    private int[] _frameLeft = Array.Empty<int>(); // per group: a stack's frame's left and right lines (or int.MinValue)
    private int[] _frameRight = Array.Empty<int>();
    private int[] _ownPush = Array.Empty<int>(); // per box: how far past its side a pairs group's last box stands
    private int[] _belowLeft = Array.Empty<int>(); // per box: how far its groups reach left of its centre
    private int[] _belowRight = Array.Empty<int>(); // and right
    private int[] _belowOutlineLeft = Array.Empty<int>(); // where the program's outline of them reaches left
    private int[] _belowOutlineRight = Array.Empty<int>(); // and right
    private bool[] _nearer = Array.Empty<bool>(); // per column: whether its boxes stand half the line's pen nearer it

    /// <summary>A box's own band: its reach, relative to its centre.</summary>
    private Band OwnBand(int box)
    {
        var (el, et, er, eb) = Reach(box);
        int half = _width[box] / 2;
        int right = _width[box] - half + er;
        return new Band(_top[box] - et, _top[box] + _height[box] + eb, -half - el, right);
    }

    /// <summary>Lays out a box's subtree around it: its groups' boxes get centres relative to its own.</summary>
    private Shape Subtree(int box)
    {
        // The first group's shape is taken over as it is, so a deep chain doesn't copy its bands at every level.
        Shape? shape = null;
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
            }
        }

        shape ??= new Shape();
        _belowLeft[box] = shape.Left;
        _belowRight[box] = shape.Right;
        _belowOutlineLeft[box] = shape.OutlineLeft;
        _belowOutlineRight[box] = shape.OutlineRight;
        if (IsSilent(box))
        {
            return shape; // it isn't drawn, and only the line through it counts (docs/rendering/assistants-and-co-managers.md)
        }

        // The program's outline of a box is its rectangle ± its whole border (docs/rendering/page.md): ⌊o/2⌋ beyond its
        // own band, which reaches o − ⌊o/2⌋ + gap + inner.
        shape.AddBox(StackedBand(box), Outer(box) / 2 - 1);
        return shape;
    }

    /// <summary>
    /// A box's own band, but a stacked box with groups below counts half its border's whole width narrower each side,
    /// rounded up, and half its shadow's room on the left narrower again, the larger half on the right, which narrows
    /// its frame (docs/rendering/lists-and-stacks.md#across).
    /// </summary>
    private Band StackedBand(int box, bool overColumns = false, int narrowing = -1)
    {
        var band = OwnBand(box);
        if (!IsStacked(box) || !IsPlainStack(_chart.Boxes[box].Group) || !_chart.Boxes[box].ChildGroups.Exists(g => !IsEnclosed(g)))
        {
            return band;
        }

        if (!overColumns && (_belowLeft[box] < band.Left || _belowRight[box] > band.Right))
        {
            return band; // its groups below reach past it
        }

        int shadow = ShadowRoom(_chart.Boxes[box].Shadow).Left;
        if (narrowing >= 0)
        {
            return new Band(band.Top, band.Bottom, band.Left + narrowing + shadow / 2, band.Right - narrowing - (shadow - shadow / 2));
        }

        // Narrower in all by the border's whole width, or by the room its groups leave it if that is less: the smaller
        // half on the left (docs/rendering/lists-and-stacks.md#exceptions).
        int narrower = Math.Min(WholeWidth(box), Math.Min(_belowLeft[box] - band.Left, band.Right - _belowRight[box]));
        return new Band(band.Top, band.Bottom, band.Left + narrower / 2 + shadow / 2, band.Right - (narrower - narrower / 2) - (shadow - shadow / 2));
    }

    /// <summary>
    /// Places a group's boxes relative to its parent's centre (or, for the root group, to where a parent would be),
    /// and returns the group's shape relative to the same point.
    /// </summary>
    private Shape PlaceGroup(int group, int parent)
    {
        var boxes = _chart.Groups[group].Boxes;
        var shapes = new Shape[boxes.Count];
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
                row.AddAll(PlaceGroup(below, parent), 0);
            }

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

        if (arrangement is Arrangement.Pairs or Arrangement.Fours or Arrangement.SplitRows
            || arrangement == Arrangement.Column)
        {
            // A style 16 column's overhang at its line's heights isn't kept by what is packed beside its parent box,
            // nor through rows, but it is by everything packed beside the column-routine group that holds that box
            // (docs/rendering/columns.md#overhang).
            foreach (var b in placed.OverhangMarks)
            {
                placed.AddBlock(b);
            }

            placed.OverhangMarks.Clear();
        }

        placed.OverhangMarks.AddRange(placed.OwnOverhang);
        placed.OwnOverhang.Clear();

        if (arrangement is Arrangement.Pairs or Arrangement.Fours or Arrangement.SplitRows
            && boxes.Exists(b => _chart.Boxes[b].ChildGroups.Count > 0))
        {
            // Pairs, fours and trunks with groups below are packed by the column routine's needs, as one: a style 16
            // line reaches twice as far for all their boxes (docs/rendering/columns.md#how-far-a-line-reaches).
            foreach (int b in boxes)
            {
                if (!IsSilent(b))
                {
                    var own = OwnBand(b);
                    placed.ParentBands.Add(new Band(own.Top, own.Bottom, own.Left + _centre[b], own.Right + _centre[b]));
                }
            }
        }

        return placed;
    }

    /// <summary>
    /// A chain of assistants beside its parent (styles 24, 26 and 32): left of it in 24, right in 32, and in 26 the first
    /// half (the larger) left and the rest right, in order from left to right. Each subtree is packed against what is
    /// placed so far, nearest the parent first, starting from the parent's own box and the groups hung from the silent
    /// position under it (docs/rendering/assistants-and-co-managers.md#chains).
    /// </summary>
    private Shape PlaceChain(int group, int parent, Shape[] shapes)
    {
        var all = _chart.Groups[group].Boxes;
        var boxes = Placed(group);
        var shape = new Shape();
        if (parent >= 0)
        {
            shape.AddBox(OwnBand(parent), Outer(parent) / 2 - 1);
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
        var placed = new List<(Shape, int)> { (shape, 0) };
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

    /// <summary>How many of a chain's assistants stand left of their parent: all in 24, none in 32, the larger half in 26.</summary>
    private int ChainLeftCount(int group)
    {
        int count = Placed(group).Count;
        return _chart.Groups[group].Style switch { 24 => count, 32 => 0, _ => (count + 1) / 2 };
    }

    // A row (style 0): each subtree packed band by band against its left neighbours, the parent centred over them.
    private Shape PlaceRow(int group, int parent, Shape[] shapes)
    {
        var boxes = _chart.Groups[group].Boxes;
        var centres = new int[boxes.Count];
        var combined = shapes[0]; // the first subtree is the start of the row, at centre 0
        int gap = _chart.DefaultLayout.HorizontalGap;
        if (IsStaggered(group))
        {
            // A lower box's drop counts where it runs beside the upper boxes, so that they stand its near gap from
            // it: as x ± (⌊o/2⌋ − the even outer width), against which they are packed by the usual spacing
            // (docs/rendering/rows.md#staggered-rows).
            for (int i = 1; i < boxes.Count; i += 2)
            {
                int b = boxes[i], o = Outer(b);
                var (_, et, _, _) = Reach(b);
                shapes[i].AddBlock(new Band(_joining[group], _top[b] - et, EvenOuter(b) - o / 2, o / 2 - EvenOuter(b)));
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
                shapes[i].AddBlock(new Band(_top[b] + _height[b] + eb, _joining[groups[0]], EvenOuter(b) - o / 2, o / 2 - EvenOuter(b)));
            }
        }

        for (int i = 0; i < boxes.Count; i++)
        {
            int centre = 0;
            if (i > 0)
            {
                int spacing = gap + EvenOuter(boxes[i]);
                centre = int.MinValue;
                foreach (var b in shapes[i].Bands.Concat(shapes[i].RowMarks))
                {
                    foreach (var a in combined.Bands.Concat(combined.RowMarks))
                    {
                        if (a.Overlaps(b))
                        {
                            centre = Math.Max(centre, a.Right - b.Left + spacing);
                        }
                    }
                }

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
        while (over >= 0 && IsSilent(over) && _chart.Groups[_chart.Boxes[over].Group].ParentBox >= 0)
        {
            over = _chart.Groups[_chart.Boxes[over].Group].ParentBox;
        }

        bool wholeSpan = !belowCoManagers && over >= 0 && _chart.Boxes[over].Group == _chart.RootGroup;
        int middle = RowParentCentre(group, centres, combined, wholeSpan);
        if (parent < 0)
        {
            _rootStem = 0; // where a parent would be: the boxes are placed around it
        }

        for (int i = 0; i < boxes.Count; i++)
        {
            _centre[boxes[i]] = centres[i] - middle;
        }

        if (IsStaggered(group) && _chart.Boxes[boxes[0]].ChildGroups.Count > 0)
        {
            // When a staggered row's first box has groups below it, the program's outline reaches a box's width left of
            // the stem's mirror image about its centre: the width of its reach, less 2 and plus twice the larger half of
            // its border's outer width; the near gap further when the boxes below stand right of their line (styles 2,
            // 5 and 12). That moves the chart on the page but packs nothing (docs/rendering/rows.md#staggered-rows).
            int first = boxes[0], o = Outer(first), below = _chart.Boxes[first].ChildGroups[0];
            var own = OwnBand(first);
            int stem = ArrangementOf(below) == Arrangement.Column && !HangsFromStem(below) ? _lineX[below] : 0;
            combined.AddPoint(centres[0] - stem + 2 * own.Left + 1 - EvenOuter(first));
        }

        combined.Shift(-middle);
        return combined;
    }

    /// <summary>
    /// Where the parent goes over a row, relative to its first box's centre: midway across the children's own boxes,
    /// or, for a top-level box, across all of their subtrees; kept 10 inside the end boxes' centres (docs/rendering/rows.md).
    /// </summary>
    private int RowParentCentre(int group, int[] centres, Shape combined, bool wholeSpan)
    {
        if (centres.Length == 1)
        {
            return centres[0];
        }

        int first = centres[0], last = centres[centres.Length - 1];
        int stem = _chart.Groups[group].Layout?.StemPosition ?? 0;
        if (stem == 1)
        {
            return first + EndInset;
        }

        if (stem == 2)
        {
            return last - EndInset;
        }

        int min, max;
        if (wholeSpan)
        {
            min = combined.Left;
            max = combined.Right;
        }
        else
        {
            min = int.MaxValue;
            max = int.MinValue;
            var boxes = _chart.Groups[group].Boxes;
            for (int i = 0; i < boxes.Count; i++)
            {
                var own = OwnBand(boxes[i]);
                min = Math.Min(min, centres[i] + own.Left);
                max = Math.Max(max, centres[i] + own.Right);
            }
        }

        int centre = FloorHalf(min + max);
        return Math.Max(first + EndInset, Math.Min(last - EndInset, centre));
    }

    /// <summary>
    /// How far a box's nearest edge is from its line in a column arrangement: the horizontal gap + half its outline
    /// width (a column's boxes can be one nearer, see <see cref="PlaceColumn"/>).
    /// </summary>
    private int Near(int box, int count, Arrangement arrangement)
    {
        // A text list under an ordinary box stands off its line by its boxes' own border, though they are otherwise
        // placed as if it were the default; under a stacked box, by the default (docs/rendering/lists-and-stacks.md#place).
        int parent = _chart.Groups[_chart.Boxes[box].Group].ParentBox;
        int outer = IsTextList(box) && count > 1 && parent >= 0 && !IsTextList(parent) && !IsStacked(parent) ? BorderWidths(_chart.Boxes[box].Border.Style).Outer : Outer(box);
        return _chart.DefaultLayout.HorizontalGap + outer / 2;
    }

    /// <summary>
    /// How far a text list's box stands from its line when something hangs below one of them: as far as puts what is
    /// below its own border's near gap from the line, but no nearer than a box with the default border would, less
    /// <paramref name="nearer"/> (docs/rendering/lists-and-stacks.md#place). Null when that doesn't apply.
    /// </summary>
    private int? TextListNearBelow(int box, int count, int rawNeed, int nearer)
    {
        int parent = _chart.Groups[_chart.Boxes[box].Group].ParentBox;
        if (!IsTextList(box) || count <= 1 || parent < 0 || IsTextList(parent) || rawNeed == int.MinValue)
        {
            return null;
        }

        int gap = _chart.DefaultLayout.HorizontalGap;
        return Math.Max(gap + Outer(box) / 2 - nearer, gap + BorderWidths(_chart.Boxes[box].Border.Style).Outer / 2 + rawNeed);
    }

    /// <summary>As <see cref="Clearance"/>, but how far past the box's edge toward the line, negative if short of it; int.MinValue if nothing is beside the line.</summary>
    private static int RawClearance(Shape shape, Band own, bool rightOfLine, int lineTop, int lineBottom)
    {
        var line = new Band(lineTop, lineBottom, 0, 0);
        int extra = int.MinValue;
        foreach (var b in shape.Bands.Concat(shape.LineMarks))
        {
            if (b.Overlaps(line) && b.Top >= own.Bottom)
            {
                extra = Math.Max(extra, rightOfLine ? own.Left - b.Left : b.Right - own.Right);
            }
        }

        return extra;
    }

    private static int Clearance(Shape shape, Band own, bool rightOfLine, int lineTop, int lineBottom)
    {
        var line = new Band(lineTop, lineBottom, 0, 0);
        int extra = 0;
        foreach (var b in shape.Bands.Concat(shape.LineMarks))
        {
            if (b.Overlaps(line))
            {
                extra = Math.Max(extra, rightOfLine ? own.Left - b.Left : b.Right - own.Right);
            }
        }

        return extra;
    }

    /// <summary>Where a column's line starts: the parent's outline bottom, or for the root group its first box's middle.</summary>
    private int LineTop(int group, int parent) =>
        parent >= 0 ? StemTop(parent) : Middle(Placed(group)[0]);

    /// <summary>The gap above a group's joining line, <c>0x0054</c> offset 10: the group's first box's own value.</summary>
    private int GapAbove(int group)
    {
        var boxes = _chart.Groups[group].Boxes;
        var layout = boxes.Count > 0 ? _chart.Boxes[boxes[0]].Layout : null;
        return (int)(layout ?? _chart.DefaultLayout).ParentToLineGap;
    }

    /// <summary>A group's boxes without its silent positions, which aren't drawn or arranged with the others.</summary>
    private List<int> Placed(int group)
    {
        var boxes = _chart.Groups[group].Boxes;
        bool any = false;
        foreach (int b in boxes)
        {
            any |= IsSilent(b);
        }

        return any ? boxes.FindAll(b => !IsSilent(b)) : boxes;
    }

    /// <summary>
    /// Where the lines down from a box start: its outline's bottom; for a stacked box, its rectangle's bottom less the
    /// larger half of its border's outer width.
    /// </summary>
    private int StemTop(int box)
    {
        if (IsSilent(box))
        {
            return _top[box]; // it continues the line from the last box's middle
        }

        if (IsChained(box))
        {
            // As from the silent position beside it, a chained assistant's lines start the larger half of its outer
            // width below its outline (docs/rendering/assistants-and-co-managers.md#chains).
            int o = Outer(box);
            return _top[box] + _height[box] + BoxExtent(box).Bottom + o - o / 2;
        }

        if (IsStacked(box))
        {
            // Less the room its shadow, which isn't drawn, would have below (docs/rendering/lists-and-stacks.md).
            int o = Outer(box);
            return _top[box] + _height[box] - (o - o / 2) - ShadowRoom(_chart.Boxes[box].Shadow).Bottom;
        }

        if (IsTextList(box))
        {
            // As its branch does, a text list's stem starts ⌈o/2⌉ − 1 above its box's bottom (docs/rendering/lists-and-stacks.md).
            int o = BorderWidths(_chart.Boxes[box].Border.Style).Outer;
            return _top[box] + _height[box] - (o - o / 2) + 1;
        }

        return _top[box] + _height[box] + BoxExtent(box).Bottom;
    }

    /// <summary>
    /// A column (style 2): the line comes down from the parent's rectangle left + ⌊(width − 6<i>t</i>) / 8⌋, with
    /// <i>t</i> its border's whole width (outer + gap + inner), and the boxes
    /// stack to its right with their left edges lined up, far enough right that no subtree crosses the line.
    /// </summary>
    /// <summary>
    /// Where a column's line leaves a rounded or octagonal parent (the program at <c>0x423619</c>), in the parent's
    /// own terms: from the left of its outline grown by half its outer width, rounded up, each side, that rectangle's
    /// width / 8, or, when the shape's corner for that rectangle is larger, the corner + 3.
    /// </summary>
    private int ShapedColumnLine(int parent, int left, BorderRecord.BoxShape shape)
    {
        var (el, et, er, eb) = BoxExtent(parent);
        int grow = Outer(parent) - Outer(parent) / 2;
        int width = _width[parent] + el + er + 2 * grow, height = _height[parent] + et + eb + 2 * grow;
        int offset = width / 8;
        int corner = ChartDrawing.Corner(width, height, shape == BorderRecord.BoxShape.Rounded ? 0.25 : 0.2);
        return left - el - grow + (corner > offset ? corner + 3 : offset);
    }

    /// <summary>
    /// Where a line with its boxes on its left (style 16) leaves a rounded or octagonal parent, in the parent's own
    /// terms: in from the right of the same grown rectangle by its width / 8 when the corner is at least that, and
    /// otherwise by the corner + 3, the other way round from <see cref="ShapedColumnLine"/>
    /// (docs/rendering/columns.md#style-16).
    /// </summary>
    private int MirroredShapedColumnLine(int parent, int left, BorderRecord.BoxShape shape)
    {
        var (el, et, er, eb) = BoxExtent(parent);
        int grow = Outer(parent) - Outer(parent) / 2;
        int width = _width[parent] + el + er + 2 * grow, height = _height[parent] + et + eb + 2 * grow;
        int corner = ChartDrawing.Corner(width, height, shape == BorderRecord.BoxShape.Rounded ? 0.25 : 0.2);
        int offset = width / 8;
        return left - el - grow + width - (corner >= offset ? offset : corner + 3);
    }

    /// <summary>Where a column's line leaves its parent, relative to the parent's centre (docs/rendering/columns.md#where-the-line-is).</summary>
    private int ColumnLine(int parent, bool leftOfLine)
    {
        int width = _width[parent], left = -(width / 2);
        var (outer, gap, inner) = BorderWidths(_chart.Boxes[parent].Border.Style);
        var parentShape = ShapeOf(parent);
        // A shadow's room either side counts in the width (docs/rendering/columns.md#where-the-line-is).
        var (shadowLeft, _, shadowRight, _) = ShadowRoom(_chart.Boxes[parent].Shadow);
        int offset = IsTextList(parent) ? (width - 6) / 8 // a text list's box: its text's width / 8, rounded down, + 1
            : IsStacked(parent) ? width / 8 // a stacked box: whatever its border
            : parentShape != BorderRecord.BoxShape.Rectangle ? ShapedColumnLine(parent, left, parentShape) - left
            : FloorDiv(width - 6 * (outer + gap + inner) + shadowLeft + shadowRight, 8);
        // Boxes left of the line mirror it under a bordered parent; under one without a border it stays where
        // style 2 has it (docs/rendering/columns.md#the-org-plus-columns).
        return !leftOfLine || outer + gap + inner == 0 || IsTextList(parent) || IsStacked(parent) ? left + offset
            : parentShape != BorderRecord.BoxShape.Rectangle ? MirroredShapedColumnLine(parent, left, parentShape)
            : left + width - offset;
    }

    private Shape PlaceColumn(int group, int parent, Shape[] shapes)
    {
        var boxes = _chart.Groups[group].Boxes;
        // The Org Plus styles 16 and 22 hang the boxes left of the line, as mirror images of 2 and 12; 12 and 22 hang
        // the line from a short horizontal under the parent's centre, with the boxes lined up under the parent
        // (docs/rendering/columns.md#the-org-plus-columns).
        bool leftOfLine = BoxesLeftOfLine(group), hung = parent >= 0 && HangsFromStem(group);
        int side = leftOfLine ? -1 : 1;
        int line = parent >= 0 && !hung ? ColumnLine(parent, leftOfLine) : 0;

        int top = hung ? _joining[group] : LineTop(group, parent), bottom = Middle(boxes[boxes.Count - 1]);
        int need = 0, overhang = 0, rawNeed = int.MinValue;
        int below = int.MinValue; // how far what is below the boxes reaches behind them
        for (int i = 0; i < boxes.Count; i++)
        {
            var own = OwnBand(boxes[i]);
            need = Math.Max(need, Clearance(shapes[i], own, !leftOfLine, top, bottom));
            rawNeed = Math.Max(rawNeed, RawClearance(shapes[i], own, !leftOfLine, top, bottom));
            overhang = Math.Max(overhang, leftOfLine ? shapes[i].Right - own.Right : own.Left - shapes[i].Left);
            foreach (var b in shapes[i].Bands)
            {
                if (b.Top >= own.Bottom)
                {
                    below = Math.Max(below, leftOfLine ? b.Right - own.Right : own.Left - b.Left);
                }
            }
        }

        // The boxes are half the line's pen width nearer the line when every box but the last has something below it
        // that stays right of its left edge, as a column or text list always does; so always for a column of one box.
        // Boxes left of their line are nearer only then (docs/rendering/columns.md#when-the-boxes-are-nearer).
        int pen = Math.Max(1, new GroupPens(_chart, _chart.Groups[group]).Thickness);
        bool nearer = true;
        for (int i = 0; i < boxes.Count - 1; i++)
        {
            var own = OwnBand(boxes[i]);
            int belowLeft = int.MaxValue;
            foreach (var b in shapes[i].Bands)
            {
                if (b.Top >= own.Bottom)
                {
                    belowLeft = Math.Min(belowLeft, b.Left);
                }
            }

            if (belowLeft != int.MaxValue)
            {
                // What is below counts at its outline: a box's rectangle less its whole border, plus one
                // (docs/rendering/columns.md#when-the-boxes-are-nearer).
                belowLeft = Math.Min(belowLeft, _belowOutlineLeft[boxes[i]]);
            }

            nearer &= !leftOfLine && belowLeft != int.MaxValue && belowLeft > own.Left;
        }

        // A hung line (styles 12 and 22) clears what is below its boxes by the gap + 1, whatever their borders, rather
        // than by their near gap; under a stacked box, by the gap + 1 beyond their outlines, ⌊o/2⌋ − 1 further
        // (docs/rendering/columns.md#the-org-plus-columns).
        _nearer[group] = nearer;
        int horizontalGap = _chart.DefaultLayout.HorizontalGap;
        int Distance(int box) => hung
            ? Math.Max(Near(box, boxes.Count, Arrangement.Column) - (nearer ? pen / 2 : 0), need > 0 ? horizontalGap + 1 + need + (parent >= 0 && IsStacked(parent) ? Outer(box) / 2 - 1 : 0) : 0)
            : TextListNearBelow(box, boxes.Count, rawNeed, nearer ? pen / 2 : 0) is int listNear ? listNear
            : Near(box, boxes.Count, Arrangement.Column) + need - (nearer ? pen / 2 : 0);
        if (hung)
        {
            // The boxes' near edges line up with the parent's, and the line stands off from them. Under a stacked
            // hairline box, whose band is a unit short on its right, the right edges still line up (docs/rendering/lists-and-stacks.md#exceptions).
            var own = OwnBand(parent);
            if (IsTextList(parent))
            {
                // A text-list box is placed as if its border were the default, but its column's boxes line up with
                // where its real border would put its edge (docs/rendering/lists-and-stacks.md#below-a-text-list-box).
                int real = BorderWidths(_chart.Boxes[parent].Border.Style).Outer / 2 - 1;
                own = new Band(own.Top, own.Bottom, own.Left + real, own.Right - real);
            }

            if (leftOfLine)
            {
                // Mirrored, the parent's right counts the room its shadow keeps on its left, not on its right
                // (docs/rendering/columns.md#styles-12-and-22).
                var (shadowLeft, _, shadowRight, _) = ShadowRoom(_chart.Boxes[parent].Shadow);
                own = new Band(own.Top, own.Bottom, own.Left, own.Right - shadowRight + shadowLeft);
            }

            line = leftOfLine ? own.Right - _width[parent] % 2 + (IsStacked(parent) ? Outer(parent) % 2 : 0) + Distance(boxes[0]) : own.Left - Distance(boxes[0]);
        }

        var shape = new Shape();
        int reach = leftOfLine ? int.MinValue : int.MaxValue;
        for (int i = 0; i < boxes.Count; i++)
        {
            int edge = line + side * Distance(boxes[i]);
            int centre = edge - (leftOfLine ? OwnBand(boxes[i]).Right : OwnBand(boxes[i]).Left);
            if (parent < 0 && _divider[boxes[i]] != int.MinValue && _width[boxes[i]] % 2 != 0)
            {
                // A top-level box enclosing a group, an odd width across, stands a unit further from its line
                // (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
                centre += side;
            }

            _centre[boxes[i]] = centre;
            shape.AddAll(shapes[i], centre);
            reach = leftOfLine ? Math.Max(reach, centre + shapes[i].OutlineRight) : Math.Min(reach, centre + shapes[i].OutlineLeft);
        }

        _lineX[group] = line;
        if (parent < 0 && HangsFromStem(group))
        {
            // The stem of top-level boxes hung from one (styles 12 and 22) is the middle of the first box's reach, its
            // shadow's room included, where its parent would be; for the other columns it is the line
            // (docs/rendering/page.md#the-saved-anchor).
            var first = OwnBand(boxes[0]);
            _rootStem = _centre[boxes[0]] + FloorHalf(first.Left + first.Right);
        }

        // A column's or text list's line reaches half its pen width left, less one, beside packed boxes; twice that for
        // the line to a single box with nothing below, and for a style 22 line whose boxes are nearer (measured with
        // pens 1 to 8, docs/rendering/columns.md#how-far-a-line-reaches).
        bool single = boxes.Count == 1
            && (_chart.Boxes[boxes[0]].ChildGroups.Count == 0 || group == _chart.RootGroup && leftOfLine && !hung);
        // Above the box whose subtree reaches furthest behind it, of all but the last, the line counts only to x ∓ 1
        // whatever its pen, as a pairs line does; from that box's top down it reaches as usual
        // (docs/rendering/columns.md#how-far-a-line-reaches).
        int split = int.MinValue, furthest = 0;
        for (int i = 0; i < boxes.Count - 1; i++)
        {
            var own = OwnBand(boxes[i]);
            int behind = leftOfLine ? shapes[i].Right - own.Right : own.Left - shapes[i].Left;
            if (behind > furthest)
            {
                furthest = behind;
                split = own.Top;
            }
        }

        int halves = single || (hung && nearer && (leftOfLine || boxes.Count > 1)) ? 2 : 1;
        if (split > top)
        {
            AddLine(shape, group, top, split, line, 0, leftOfLine);
        }

        AddLine(shape, group, Math.Max(top, split), bottom, line, halves, leftOfLine);
        int lastBottom = OwnBand(boxes[boxes.Count - 1]).Bottom;
        if (boxes.Count > 1 && lastBottom > bottom)
        {
            // Below the last box's middle, where the line ends, it counts once as far down as that box's bottom
            // (docs/rendering/columns.md#how-far-a-line-reaches).
            int width = Math.Max(1, new GroupPens(_chart, _chart.Groups[group]).Thickness);
            int at = leftOfLine ? line - 1 + width / 2 : line + 1 - width / 2;
            shape.AddBlock(new Band(bottom + 1, lastBottom, at, at));
        }
        if (boxes.Count == 1 && !single && leftOfLine && !hung && group != _chart.RootGroup)
        {
            // A style 16 line to one box with groups below reaches twice as far only beside pairs, fours and trunks
            // one of whose boxes has a group below.
            int width = Math.Max(1, new GroupPens(_chart, _chart.Groups[group]).Thickness);
            int twice = line - 1 + 2 * (width / 2);
            shape.FarMarks.Add(new Band(top, Math.Max(top, bottom), twice, twice));

            // Below the box, down to the bottom of its subtree, the line counts twice as far for anything beside it.
            int boxBottom = OwnBand(boxes[0]).Bottom, subtreeBottom = int.MinValue;
            foreach (var b in shapes[0].Bands)
            {
                subtreeBottom = Math.Max(subtreeBottom, b.Bottom);
            }

            if (subtreeBottom > boxBottom)
            {
                shape.AddBlock(new Band(boxBottom + 1, subtreeBottom, twice, twice));
            }
        }

        if (nearer && !leftOfLine && !hung)
        {
            // What is below a pairs or fours box starts where the column's boxes are less the usual near gap, so a
            // nearer column starts half the pen further left than its line (docs/rendering/columns.md#the-right-side-can-stand-off-further).
            shape.StartMarks.Add(new Band(top, Math.Max(top, bottom), line + need - pen / 2, line + need - pen / 2));
        }
        if (hung)
        {
            // The horizontal from under the parent's centre to the line.
            shape.Add(new Band(top, top, line < 0 ? line + 1 : 0, line > 0 ? line - 1 : 0), 0);
        }

        // To what is beside it, the column counts as a block as far out as its subtrees reach at the heights its line
        // runs (the column routine's needs, docs/rendering/columns.md).
        AddBlock(shape, boxes, shapes, leftOfLine ? 0 : 1, top, bottom, 1);

        // When what is below a box reaches behind it at least as far as the box itself, and as far as moving the column
        // out has cleared, the program keeps that clear on the other side of the line instead, the gap and half the
        // line's pen further (docs/rendering/columns.md#overhang).
        if (overhang > need || (below >= 0 && below >= need))
        {
            // It counts for centring, and is kept below the boxes, down to the bottom of their subtrees; at the line's
            // heights it waits for the group above (see PlaceGroup, docs/rendering/columns.md#overhang).
            var kept = leftOfLine ? new Band(top, Math.Max(top, bottom), line, reach + horizontalGap + pen / 2)
                : new Band(top, Math.Max(top, bottom), reach - horizontalGap - pen / 2, line);
            shape.AddReach(kept.Left, kept.Right, 0);
            int boxBottom = int.MinValue, subtreeBottom = int.MinValue;
            for (int i = 0; i < boxes.Count; i++)
            {
                boxBottom = Math.Max(boxBottom, OwnBand(boxes[i]).Bottom);
                foreach (var b in shapes[i].Bands)
                {
                    subtreeBottom = Math.Max(subtreeBottom, b.Bottom);
                }
            }

            if (subtreeBottom > boxBottom)
            {
                shape.AddBlock(new Band(boxBottom + 1, subtreeBottom, kept.Left, kept.Right));
            }

            shape.OwnOverhang.Add(kept);
        }

        return shape;
    }

    /// <summary>Where what is below a box starts, for a side that stands off that far
    /// (docs/rendering/columns.md#the-right-side-can-stand-off-further); <see cref="int.MaxValue"/> when nothing is.</summary>
    private static int StartBelow(Shape shape, Band own)
    {
        int below = int.MaxValue;
        foreach (var band in shape.Bands.Concat(shape.StartMarks))
        {
            if (band.Top >= own.Bottom)
            {
                below = Math.Min(below, band.Left);
            }
        }

        return below;
    }

    /// <summary>
    /// The least centre at which a subtree clears others already placed, band by band, the horizontal gap + its
    /// outline width apart, as subtrees in a row are packed. Subtrees on the two sides of a column's line are packed
    /// against each other this way where they are at the same heights; a box right of a line also clears the whole
    /// subtree left of it in its row.
    /// </summary>
    private int Spacing(int box) => _chart.DefaultLayout.HorizontalGap + EvenOuter(box);

    private int Clear(List<(Shape Shape, int Centre)> placed, Shape shape, int box, int centre, int spacing = -1, bool far = true)
    {
        spacing = spacing < 0 ? Spacing(box) : spacing;
        foreach (var (other, at) in placed)
        {
            foreach (var b in shape.Bands)
            {
                foreach (var a in other.Bands)
                {
                    if (a.Overlaps(b))
                    {
                        centre = Math.Max(centre, at + a.Right - b.Left + spacing);
                    }
                }
            }

            foreach (var b in far ? shape.ParentBands : new List<Band>())
            {
                foreach (var a in other.FarMarks)
                {
                    if (a.Overlaps(b))
                    {
                        centre = Math.Max(centre, at + a.Right - b.Left + spacing);
                    }
                }
            }
        }

        return centre;
    }

    /// <summary>
    /// Pairs (style 3): the line comes down from the parent's centre, with the first, third… boxes to its left and
    /// the second, fourth… to its right, each side's edges lined up against the line. The right side moves out as
    /// far as its subtrees need to clear the left side's.
    /// </summary>
    /// <summary>Pairs, with any silent position on the line and its subtree below the others.</summary>
    private Shape PlacePairsAndSilent(int group, int parent, Shape[] shapes)
    {
        var all = _chart.Groups[group].Boxes;
        var boxes = Placed(group);
        if (ReferenceEquals(boxes, all))
        {
            return PlacePairs(group, parent, boxes, shapes, int.MinValue);
        }

        var placedShapes = new Shape[boxes.Count];
        for (int i = 0, k = 0; i < all.Count; i++)
        {
            if (!IsSilent(all[i]))
            {
                placedShapes[k++] = shapes[i];
            }
        }

        // The line runs on through the silent position to the groups below it, so the boxes' subtrees clear it down
        // to there.
        int lineBottom = int.MinValue;
        foreach (int b in all)
        {
            if (IsSilent(b) && _chart.Boxes[b].ChildGroups.Count > 0)
            {
                lineBottom = Math.Max(lineBottom, _top[b] + _height[b]);
            }
        }

        var shape = PlacePairs(group, parent, boxes, placedShapes, lineBottom);
        for (int i = 0; i < all.Count; i++)
        {
            if (IsSilent(all[i]))
            {
                _centre[all[i]] = _lineX[group];
                shape.AddAll(shapes[i], _lineX[group]);
            }
        }

        return shape;
    }

    private Shape PlacePairs(int group, int parent, List<int> boxes, Shape[] shapes, int lineBottom)
    {
        int top = LineTop(group, parent), bottom = Math.Max(Middle(boxes[boxes.Count - 1]), lineBottom);
        int needLeft = 0, needRight = 0;
        bool oneSided = IsOneSided(group);
        for (int i = 0; i < boxes.Count; i++)
        {
            bool right = OnRight(group, i);
            int need = Clearance(shapes[i], OwnBand(boxes[i]), right, top, bottom);
            if (right)
            {
                needRight = Math.Max(needRight, need);
            }
            else
            {
                needLeft = Math.Max(needLeft, need);
            }
        }

        var shape = new Shape();
        var left = new List<(Shape, int)>();
        for (int i = 0; i < boxes.Count; i++)
        {
            if (OnRight(group, i))
            {
                continue;
            }

            int centre = -Near(boxes[i], boxes.Count, Arrangement.Pairs) - needLeft - OwnBand(boxes[i]).Right;
            _centre[boxes[i]] = centre;
            left.Add((shapes[i], centre));
            shape.AddAll(shapes[i], centre);
        }

        // The right side stands as far from the line as the group's last box's subtree below starts right of the
        // box's own left, + 1, when that box is on the right and that is more than the near gap (docs/rendering/columns.md).
        for (int i = boxes.Count - 1; i == boxes.Count - 1 && OnRight(group, i); i++)
        {
            var own = OwnBand(boxes[i]);
            int below = StartBelow(shapes[i], own);

            if (below != int.MaxValue)
            {
                needRight = Math.Max(needRight, below - own.Left + 1 - Near(boxes[i], boxes.Count, Arrangement.Pairs));
            }
        }

        // The program's column routine (0x41D011) also keeps the right side as far beyond the near gap as any right
        // subtree but the last row's reaches left of its box, and, when the last box is on the right, as the gap its
        // subtree leaves when packed against the left side (the horizontal gap apart) less twice that gap: measured
        // from the left box, but added beyond the left side's push (docs/rendering/columns.md).
        int gap = _chart.DefaultLayout.HorizontalGap;
        int lastRow = oneSided ? boxes.Count - 1 : boxes.Count - 2 + boxes.Count % 2;
        for (int i = 0; i < lastRow; i++)
        {
            if (OnRight(group, i))
            {
                needRight = Math.Max(needRight, OwnBand(boxes[i]).Left - shapes[i].Left);
            }
        }

        if (!oneSided && boxes.Count % 2 == 0)
        {
            int last = boxes.Count - 1;
            var own = OwnBand(boxes[last]);
            int packed = Clear(left, shapes[last], boxes[last], int.MinValue, gap, far: false);
            if (packed != int.MinValue)
            {
                int leftEdge = left[last / 2].Item2 + OwnBand(boxes[last - 1]).Right;
                int reach = own.Left - shapes[last].Left;
                needRight = Math.Max(needRight, packed + own.Left - reach - leftEdge - 2 * gap);
            }
        }

        // Each right box pushes the side out as far as it needs to clear what is left of the line. But the group's
        // last box, on the right, keeps the push its subtree's packing gives it: the side stays where the rest put it,
        // and that box alone stands further out (docs/rendering/columns.md).
        int lastPush = 0;
        for (int i = oneSided ? boxes.Count : 1; i < boxes.Count; i += 2)
        {
            var own = OwnBand(boxes[i]);
            int centre = Near(boxes[i], boxes.Count, Arrangement.Pairs) + needRight - own.Left;
            int packed = Clear(left, shapes[i], boxes[i], centre);
            int cleared = centre;
            if (_chart.Boxes[boxes[i]].ChildGroups.Count > 0)
            {
                // A box with groups below clears the whole subtree beside it in its row, as a bounding box
                // (docs/rendering/columns.md); a childless one only what is at its own height.
                var (beside, at) = left[i / 2];
                cleared = Math.Max(cleared, at + RightBeside(beside, shapes[i], own) + Spacing(boxes[i]) - own.Left);
            }

            if (i == boxes.Count - 1 && boxes.Count > 2)
            {
                needRight += cleared - centre;
                lastPush = Math.Max(0, packed - cleared);
            }
            else
            {
                needRight += Math.Max(packed, cleared) - centre;
            }
        }

        for (int i = 0; i < boxes.Count; i++)
        {
            if (!OnRight(group, i))
            {
                continue;
            }

            int centre = Near(boxes[i], boxes.Count, Arrangement.Pairs) + needRight - OwnBand(boxes[i]).Left
                + (i == boxes.Count - 1 ? lastPush : 0);
            _centre[boxes[i]] = centre;
            _ownPush[boxes[i]] = i == boxes.Count - 1 ? lastPush : 0;
            shape.AddAll(shapes[i], centre);
        }

        // To what is beside the group, each side counts as a block as far out as its subtrees reach at the heights
        // the line runs, from its first box's top down (the column routine's needs, docs/rendering/columns.md).
        if (oneSided)
        {
            AddBlock(shape, boxes, shapes, OnRight(group, 0) ? 1 : 0, top, bottom, 1);
            if (!OnRight(group, 0))
            {
                // To what is beside it, style 23's empty side counts as far out as a box there would stand, the near
                // gap from the line (docs/rendering/assistants-and-co-managers.md#other-assistant-styles).
                int edge = Near(boxes[0], boxes.Count, Arrangement.Pairs);
                shape.AddBlock(new Band(top, bottom, edge, edge));
            }
        }
        else
        {
            AddBlock(shape, boxes, shapes, 0, top, bottom);
            AddBlock(shape, boxes, shapes, 1, top, bottom);
        }

        _lineX[group] = 0;
        AddLine(shape, group, top, bottom, 0);
        return shape;
    }

    /// <summary>
    /// Split rows (style 8): rows of four hung from a trunk down from the parent's centre, two boxes either side. The
    /// columns nearest the trunk stand as a pairs group's sides do; the outer two are packed against them as a row's
    /// boxes are. A half with only one column has it nearest the trunk (docs/rendering/columns.md#trunks).
    /// </summary>
    private Shape PlaceSplitRows(int group, int parent, Shape[] shapes)
    {
        var boxes = _chart.Groups[group].Boxes;
        int top = LineTop(group, parent), bottom = Middle(boxes[boxes.Count - 1]);
        int columns = Math.Min(4, boxes.Count), leftColumns = Math.Min(2, columns);
        // Each half's columns, nearest the trunk first.
        var halves = new[] { new List<int>(), new List<int>() };
        for (int c = leftColumns - 1; c >= 0; c--)
        {
            halves[0].Add(c);
        }

        for (int c = 2; c < columns; c++)
        {
            halves[1].Add(c);
        }

        var shape = new Shape();
        var placed = new List<(Shape, int)>();
        for (int side = 0; side < 2; side++)
        {
            bool right = side == 1;
            foreach (int column in halves[side])
            {
                bool nearest = column == halves[side][0];
                int edge = right ? int.MinValue : int.MaxValue; // the column's edge nearest the trunk
                for (int i = column; i < boxes.Count; i += 4)
                {
                    var own = OwnBand(boxes[i]);
                    int at;
                    if (nearest)
                    {
                        int near = Near(boxes[i], boxes.Count, Arrangement.Pairs) + Clearance(shapes[i], own, right, top, bottom);
                        if (right && i == boxes.Count - 1)
                        {
                            // As in pairs, the group's last box stands further out when what is below it starts well
                            // right of its own left (docs/rendering/columns.md#the-right-side-can-stand-off-further).
                            int below = StartBelow(shapes[i], own);

                            if (below != int.MaxValue)
                            {
                                near = Math.Max(near, below - own.Left + 1);
                            }
                        }

                        // The right half's also clears the left half's subtrees, as a pairs group's right side does.
                        int packed = right ? Clear(placed, shapes[i], boxes[i], int.MinValue) : int.MinValue;
                        at = right ? (packed == int.MinValue ? near : Math.Max(near, packed + own.Left)) : -near;
                        int beside = i - column + leftColumns - 1; // the box left of the trunk in its row
                        if (right && _chart.Boxes[boxes[i]].ChildGroups.Count > 0 && beside >= 0)
                        {
                            // A box with groups below clears the whole subtree beside it in its row, as in pairs.
                            at = Math.Max(at, _centre[boxes[beside]] + RightBeside(shapes[beside], shapes[i], own) + Spacing(boxes[i]));
                        }
                    }
                    else
                    {
                        // Packed against the columns placed so far, as a row's boxes are.
                        int centre = right ? Clear(placed, shapes[i], boxes[i], int.MinValue) : ClearMirrored(placed, shapes[i], boxes[i]);
                        if (centre == (right ? int.MinValue : int.MaxValue))
                        {
                            continue; // nothing placed at its heights
                        }

                        at = right ? centre + own.Left : centre + own.Right;
                    }

                    edge = right ? Math.Max(edge, at) : Math.Min(edge, at);
                }

                if (edge == (right ? int.MinValue : int.MaxValue))
                {
                    // Nothing placed beside any of the column's boxes: past everything placed.
                    edge = right ? shape.Right + Spacing(boxes[column]) : shape.Left - Spacing(boxes[column]);
                }

                for (int i = column; i < boxes.Count; i += 4)
                {
                    var own = OwnBand(boxes[i]);
                    int centre = right ? edge - own.Left : edge - own.Right;
                    _centre[boxes[i]] = centre;
                    placed.Add((shapes[i], centre));
                    shape.AddAll(shapes[i], centre);
                }
            }

            // The outer column's subtrees may not cross the trunk where it runs either: when one reaches nearer it
            // than its box's near gap, the whole half moves out (docs/rendering/columns.md#trunks-styles-8-and-15).
            var line = new Band(top, bottom, 0, 0);
            int shift = 0;
            foreach (int column in halves[side])
            {
                for (int i = column; i < boxes.Count; i += 4)
                {
                    int near = Near(boxes[i], boxes.Count, Arrangement.Pairs), centre = _centre[boxes[i]];
                    foreach (var band in shapes[i].Bands)
                    {
                        if (band.Overlaps(line))
                        {
                            shift = Math.Max(shift, right ? near - (centre + band.Left) : centre + band.Right + near);
                        }
                    }
                }
            }

            if (shift > 0)
            {
                int by = right ? shift : -shift;
                shape = new Shape();
                for (int p = 0; p < placed.Count; p++)
                {
                    var (s, c) = placed[p];
                    bool moved = false;
                    foreach (int column in halves[side])
                    {
                        for (int i = column; i < boxes.Count; i += 4)
                        {
                            moved |= ReferenceEquals(shapes[i], s);
                        }
                    }

                    placed[p] = (s, moved ? c + by : c);
                    shape.AddAll(s, placed[p].Item2);
                }

                foreach (int column in halves[side])
                {
                    for (int i = column; i < boxes.Count; i += 4)
                    {
                        _centre[boxes[i]] += by;
                    }
                }
            }
        }

        _lineX[group] = 0;
        if (boxes.Count == 1 && _chart.Boxes[boxes[0]].ChildGroups.Count > 0)
        {
            // A trunk to one box with groups below counts down to its joining line, and again from below the box down
            // to the bottom of what hangs below it, but not beside the box (docs/rendering/columns.md#trunks-styles-8-and-15).
            int below = int.MinValue;
            foreach (var band in shape.Bands)
            {
                below = Math.Max(below, band.Bottom);
            }

            AddLine(shape, group, top, _rowLines[group][0], 0);
            AddLine(shape, group, OwnBand(boxes[0]).Bottom, below, 0);
        }
        else
        {
            AddLine(shape, group, top, bottom, 0);
        }

        return shape;
    }

    /// <summary>
    /// The greatest centre at which a subtree clears others already placed, as <see cref="Clear"/> does rightwards;
    /// int.MaxValue when nothing placed is at its heights.
    /// </summary>
    private int ClearMirrored(List<(Shape Shape, int Centre)> placed, Shape shape, int box)
    {
        int spacing = Spacing(box), centre = int.MaxValue;
        foreach (var (other, at) in placed)
        {
            foreach (var b in shape.Bands)
            {
                foreach (var a in other.Bands)
                {
                    if (a.Overlaps(b))
                    {
                        centre = Math.Min(centre, at + a.Left - b.Right - spacing);
                    }
                }
            }
        }

        return centre;
    }

    /// <summary>
    /// How far right the subtree beside a box right of a line reaches, for the box to clear it as a bounding box: over
    /// the heights from the box's top down to the bottom of its own subtree. What hangs lower, beneath where the box's
    /// subtree ends, doesn't count (docs/rendering/columns.md#packing-against-other-columns).
    /// </summary>
    private static int RightBeside(Shape beside, Shape shape, Band own)
    {
        int bottom = int.MinValue;
        foreach (var band in shape.Bands)
        {
            bottom = Math.Max(bottom, band.Bottom);
        }

        var span = new Band(own.Top, bottom, 0, 0);
        int right = int.MinValue;
        bool all = true;
        foreach (var band in beside.Bands)
        {
            if (band.Overlaps(span))
            {
                right = Math.Max(right, band.Right);
            }
            else
            {
                all = false;
            }
        }

        return all || right == int.MinValue ? beside.Right : right;
    }

    /// <summary>A pairs side's block: the boxes from <paramref name="first"/> on, every other one.</summary>
    private void AddBlock(Shape shape, List<int> boxes, Shape[] shapes, int first, int top, int bottom, int step = 2)
    {
        var line = new Band(top, bottom, 0, 0);
        int blockTop = int.MaxValue, blockBottom = int.MinValue, left = int.MaxValue, right = int.MinValue;
        for (int i = step == 1 ? 0 : first; i < boxes.Count; i += step)
        {
            blockTop = Math.Min(blockTop, OwnBand(boxes[i]).Top);
            foreach (var band in shapes[i].Bands)
            {
                if (step == 1)
                {
                    // A column's block runs down to the bottom of its subtrees (docs/rendering/columns.md#packing-against-other-columns).
                    blockBottom = Math.Max(blockBottom, band.Bottom);
                }

                if (band.Overlaps(line))
                {
                    blockBottom = Math.Max(blockBottom, band.Bottom);
                    left = Math.Min(left, _centre[boxes[i]] + band.Left);
                    right = Math.Max(right, _centre[boxes[i]] + band.Right);
                }
            }
        }

        if (blockBottom != int.MinValue)
        {
            shape.AddBlock(first == 0 ? new Band(blockTop, blockBottom, left, left + 1) : new Band(blockTop, blockBottom, right - 1, right));
        }
    }

    /// <summary>
    /// Fours (style 4): two lines hung from a joining line under the parent, each with a column either side, the
    /// boxes going left of the first line, right of it, left of the second, right of it, then the next row. The two
    /// middle columns' boxes are the horizontal gap + an outline width apart, each column moves out as far as its
    /// subtrees need to clear the column before it, and the parent is midway between the lines; with only two boxes,
    /// it is where the second line would be, a near gap right of the second box.
    /// </summary>
    private Shape PlaceFours(int group, int parent, Shape[] shapes)
    {
        var boxes = _chart.Groups[group].Boxes;
        int top = _joining[group];
        var lineBottom = new[] { top, top };
        for (int i = 0; i < boxes.Count; i++)
        {
            int line = i % 4 < 2 ? 0 : 1;
            lineBottom[line] = Math.Max(lineBottom[line], Middle(boxes[i]));
        }

        var need = new int[4];
        var width = new int[4];
        for (int i = 0; i < boxes.Count; i++)
        {
            int slot = i % 4;
            var own = OwnBand(boxes[i]);
            need[slot] = Math.Max(need[slot], Clearance(shapes[i], own, slot % 2 == 1, top, slot == 2 ? Math.Max(lineBottom[0], lineBottom[1]) : lineBottom[slot / 2]));
            width[slot] = Math.Max(width[slot], own.Right - own.Left);
        }

        int near = Near(boxes[0], boxes.Count, Arrangement.Fours);
        int half = (_chart.DefaultLayout.HorizontalGap + Outer(boxes[0])) / 2;

        // As in pairs, a column right of its line stands as far from it as the subtree below its box in the last row
        // starts right of the box's own left, + 1 (docs/rendering/columns.md#the-right-columns-can-stand-off-further).
        for (int slot = 1; slot < 4; slot += 2)
        {
            int index = 4 * ((boxes.Count - 1) / 4) + slot; // its box in the last row
            if (index >= boxes.Count)
            {
                continue;
            }

            var own = OwnBand(boxes[index]);
            int below = StartBelow(shapes[index], own);

            if (below != int.MaxValue && below - own.Left + 1 - near > need[slot])
            {
                need[slot] = below - own.Left + 1 - near;
            }
        }

        var centres = new int[boxes.Count];
        var placed = new List<(Shape, int)>();
        var firstColumn = new List<(Shape, int)>();

        // Working from the first line at 0, each column in turn: its boxes lined up against their line, moved out
        // as far as their subtrees need to clear the columns placed before.
        int line1 = 0, line2 = 0;
        int unseen = 0; // how much of the first line's right column's push the drawn second line leaves out
        int lastRow = 4 * ((boxes.Count - 1) / 4);
        int lastPush = 0; // how far past its column the group's last box stands
        for (int slot = 0; slot < 4; slot++)
        {
            int line = slot < 2 ? line1 : line2;
            if (slot == 2)
            {
                // The middle: slot 2's widest box the gap + an outline width right of slot 1's widest.
                line2 = line1 + near + need[1] + width[1] + 2 * half + width[2] + need[2] + near;
                line = line2;
            }

            int extra = 0, clippedExtra = 0;
            for (int i = slot; i < boxes.Count; i += 4)
            {
                var own = OwnBand(boxes[i]);
                int centre = slot % 2 == 0 ? line - near - need[slot] - own.Right : line + near + need[slot] - own.Left;
                int cleared = Clear(placed, shapes[i], boxes[i], centre);
                if (slot == 2)
                {
                    // The program packs the middle columns against the first with the boxes the horizontal gap apart,
                    // then sets them the near gaps apart: the first column counts 22 further right (docs/rendering/columns.md).
                    cleared = Math.Max(cleared, Clear(firstColumn, shapes[i], boxes[i], centre));
                }

                if (slot % 2 == 1 && i == boxes.Count - 1)
                {
                    // A box with groups below right of its line clears the whole subtree left of the line in its row,
                    // as a bounding box, when it is the group's last box. Below other boxes of its column, that is all
                    // it moves the column; any further push from packing its subtree stays with that box alone, as in
                    // pairs (docs/rendering/columns.md#the-last-box-keeps-its-own-push).
                    int bounded = centre;
                    if (_chart.Boxes[boxes[i]].ChildGroups.Count > 0)
                    {
                        // The box beside counts where it would be without its own column's push.
                        int beside = i - 1;
                        bounded = Math.Max(bounded, centres[beside] + need[slot - 1] + RightBeside(shapes[beside], shapes[i], own) + Spacing(boxes[i]) - own.Left);
                    }
                    if (i >= 4)
                    {
                        lastPush = Math.Max(0, cleared - bounded);
                        cleared = bounded;
                    }
                    else
                    {
                        cleared = Math.Max(cleared, bounded);
                    }
                }

                extra = Math.Max(extra, cleared - centre);
                if (slot == 1)
                {
                    // The drawn second line leaves out as much of the push as the subtree of a box in the last row
                    // reaches left of the box (docs/rendering/columns.md#fours-style-4).
                    int behind = i >= lastRow && i != boxes.Count - 1 ? Math.Max(0, own.Left - shapes[i].Left) : 0;
                    clippedExtra = Math.Max(clippedExtra, cleared - behind - centre);
                }
            }

            if (slot == 2)
            {
                line2 += extra; // the second line moves out with its left column
                line = line2;
                extra = 0;
            }

            need[slot] += slot % 2 == 1 ? extra : 0;
            if (slot == 1)
            {
                unseen = extra - clippedExtra;
            }

            for (int i = slot; i < boxes.Count; i += 4)
            {
                var own = OwnBand(boxes[i]);
                centres[i] = slot % 2 == 0 ? line - near - need[slot] - own.Right : line + near + need[slot] - own.Left;
                if (i == boxes.Count - 1)
                {
                    centres[i] += lastPush;
                    _ownPush[boxes[i]] = lastPush;
                }

                placed.Add((shapes[i], centres[i]));
                if (slot == 0)
                {
                    firstColumn.Add((shapes[i], centres[i] + _chart.DefaultLayout.HorizontalGap));
                }
            }
        }

        // The parent goes midway between the lines; with two boxes, a near gap right of the second.
        int middle = boxes.Count == 2
            ? line1 + near + need[1] + width[1] + near
            : FloorHalf(line1 + need[1] + line2 - need[2]);
        var shape = new Shape();
        for (int i = 0; i < boxes.Count; i++)
        {
            _centre[boxes[i]] = centres[i] - middle;
            shape.AddAll(shapes[i], centres[i] - middle);
        }

        _lineX[group] = line1 - middle;
        AddLine(shape, group, top, lineBottom[0], line1 - middle);
        int drawn2 = line2 - unseen;
        // A group with groups below is packed against what is beside it by the column routine's needs, which stop at
        // the boxes and their subtrees: a second line with nothing right of it then only counts towards the chart's
        // reach. Without groups below, its lines count, even the second line a group of two doesn't draw, where the
        // parent is (docs/rendering/columns.md).
        bool byNeeds = boxes.Exists(b => _chart.Boxes[b].ChildGroups.Count > 0);
        if (boxes.Count > 3 || boxes.Count == 3 && !byNeeds)
        {
            _lineX2[group] = drawn2 - middle;
            AddLine(shape, group, top, lineBottom[1], line2 - middle); // packed where the boxes are placed from
        }
        else if (boxes.Count == 3)
        {
            _lineX2[group] = drawn2 - middle;
            shape.AddReach(line2 - middle - 1, line2 - middle - 1, 0);
            // A line above keeps clear of it all the same, as of a line (docs/rendering/columns.md#fours-beside-a-neighbour).
            shape.LineMarks.Add(new Band(top, lineBottom[1], line2 - middle - 1, line2 - middle - 1));
        }
        else if (boxes.Count == 2 && !byNeeds)
        {
            AddLine(shape, group, top, lineBottom[0], 0);
        }

        return shape;
    }

    /// <summary>
    /// A stack (style 6): each box's subtree is centred within the widest of them (halves to the left), the parent is
    /// over the middle of that width (halves to the left), and the frame is drawn the boxes' border's outer width
    /// outside it. Boxes beside the stack are packed against its frame's lines (docs/rendering/lists-and-stacks.md).
    /// </summary>
    /// <summary>
    /// A stack, with any silent position under the parent's centre: the assistant styles 28 and 33 hang the parent's
    /// other groups from below the frame or the parent's box (docs/rendering/assistants-and-co-managers.md#other-assistant-styles).
    /// </summary>
    private Shape PlaceStackAndSilent(int group, int parent, Shape[] shapes)
    {
        var shape = PlaceStack(group, parent, shapes);
        var all = _chart.Groups[group].Boxes;
        for (int i = 0; i < all.Count; i++)
        {
            if (IsSilent(all[i]))
            {
                _centre[all[i]] = 0;
                shape.AddAll(shapes[i], 0);
            }
        }

        return shape;
    }

    private Shape PlaceStack(int group, int parent, Shape[] shapes)
    {
        var boxes = Placed(group); // a silent position comes last, so the shapes line up

        // The boxes share a width, which a box enclosing a group may have widened (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
        int shared = 0;
        foreach (int b in boxes)
        {
            shared = Math.Max(shared, _width[b]);
        }

        for (int i = 0; i < boxes.Count; i++)
        {
            if (_width[boxes[i]] < shared)
            {
                _width[boxes[i]] = shared;
                shapes[i].AddBox(StackedBand(boxes[i]), Outer(boxes[i]) / 2 - 1);
            }
        }

        // The program sizes the frame with the boxes' rectangles lined up on the left: the furthest any subtree
        // reaches left of its box's rectangle plus the furthest any reaches right of it. Each subtree is centred in
        // that width, so the frame is wider than the widest subtree when one reaches furthest left and another
        // furthest right (docs/rendering/lists-and-stacks.md).
        int reachLeft = int.MinValue, reachRight = int.MinValue, placedRight = int.MinValue;
        bool rightFromSubtree = false, rightPastBox = false, rightFromTextList = false, rightFrameBelow = false;
        bool allColumns = boxes.TrueForAll(OverColumn);
        bool allTextLists = boxes.TrueForAll(OverTextLists);
        bool listsPast = IsListStack(group) && boxes.TrueForAll(b => OverTextLists(b) && _belowRight[b] > _width[b] - _width[b] / 2);
        var listInside = new int[boxes.Count]; // style 9: how far inside each box's rectangle the frame's left line may go
        int o = Outer(boxes[0]);
        var extents = new (int Left, int Right)[boxes.Count];
        var placing = new (int Left, int Right)[boxes.Count]; // what each box is centred by
        for (int i = 0; i < boxes.Count; i++)
        {
            int rectLeft = -(_width[boxes[i]] / 2);
            // A staggered row's outline point, which reaches past anything packed, counts in the frame, half the outer
            // width less one inside it (docs/rendering/lists-and-stacks.md#exceptions).
            int point = shapes[i].PointLeft == int.MaxValue ? int.MaxValue : shapes[i].PointLeft + o / 2 - 1;
            // A hairline frame below whose outline starts past its line counts at its line.
            int subtreeLeft = point < shapes[i].Left - 1 ? point : shapes[i].FrameLineLeft == shapes[i].Left - 1 ? shapes[i].FrameLineLeft : shapes[i].Left;
            int subtreeRight = shapes[i].Right;
            if ((IsPlainStack(group) || IsListStack(group)) && OverTextLists(boxes[i]) && subtreeRight == _belowRight[boxes[i]])
            {
                // A text list reaching furthest right counts its boxes' own border there
                // (docs/rendering/lists-and-stacks.md#a-text-list-below).
                subtreeRight -= TextListInset(_chart.Groups[_chart.Boxes[boxes[i]].ChildGroups[0]].Boxes[0]);
            }

            placing[i] = (subtreeLeft, subtreeRight);
            if (allColumns && !IsListStack(group))
            {
                // When every box has a column or text list below, the frame is sized as if the groups below and a
                // style 6 box were narrowed each side by half the boxes' border's whole width, rounded up; each box is
                // centred in it as if they were narrowed by half its outer width (docs/rendering/lists-and-stacks.md#exceptions).
                // Outside style 6 the boxes count half the outer width narrower and the groups below half the outer
                // width throughout.
                bool six = IsPlainStack(group);
                int narrower = six ? 0 : o / 2, framed = six ? (WholeWidth(boxes[i]) + 1) / 2 : o / 2;
                var own = StackedBand(boxes[i], true, WholeWidth(boxes[i]) / 2);
                subtreeLeft = Math.Min(own.Left + narrower, _belowLeft[boxes[i]] + framed);
                subtreeRight = Math.Max(own.Right - narrower, _belowRight[boxes[i]] - framed);
                if (six && ColumnLineInside(boxes[i]) is int inside)
                {
                    // The frame stays clear of a column's line: (W − o)/2 further than that inside its whole width
                    // (docs/rendering/lists-and-stacks.md#exceptions).
                    subtreeLeft = Math.Min(subtreeLeft, inside - (WholeWidth(boxes[i]) - o) / 2);
                }

                var outer = StackedBand(boxes[i], true, o / 2);
                placing[i] = (Math.Min(outer.Left + narrower, _belowLeft[boxes[i]] + o / 2), Math.Max(outer.Right - narrower, _belowRight[boxes[i]] - o / 2));
                if (six && !HasSingleColumn(boxes[i]) && ColumnLineInside(boxes[i]) is int line)
                {
                    // And a box over a longer column is centred as if its subtree reached there.
                    placing[i] = (Math.Min(placing[i].Left, line), placing[i].Right);
                }

                if (six && allTextLists && _belowRight[boxes[i]] > _width[boxes[i]] - _width[boxes[i]] / 2)
                {
                    // When every box has a text list below, one reaching past its box has its own frame, and each box
                    // is centred by it (docs/rendering/lists-and-stacks.md#a-text-list-below). A hairline's right is
                    // measured at its outline below.
                    var (frameLeft, frameRight, _, _) = ListFrame(boxes[i], o);
                    subtreeLeft = frameLeft + WholeWidth(boxes[i]);
                    subtreeRight = frameRight - WholeWidth(boxes[i]) + o % 2;
                    placing[i] = (subtreeLeft, subtreeRight);
                }
            }

            else if (listsPast)
            {
                // Styles 7 and 9 over text lists reaching past their boxes: the frame's right line is W outside the
                // lists. In style 7 its left is as far from that as in style 6; in style 9 it stays the near gap from
                // the line, less one more than the style 6 frame's widening (docs/rendering/lists-and-stacks.md#a-text-list-below).
                var (_, _, width, extra) = ListFrame(boxes[i], o);
                int right = _belowRight[boxes[i]] + 1 + WholeWidth(boxes[i]) - o / 2 - o % 2;
                int inside = right - width - rectLeft;
                listInside[i] = o / 2 + Math.Max(1, new GroupPens(_chart, _chart.Groups[group]).Thickness) / 2 - Math.Max(0, extra + 1);
                subtreeLeft = rectLeft + (BoxesLeftOfLine(group) ? inside : listInside[i] + WholeWidth(boxes[i]) - o / 2);
                placing[i] = (subtreeLeft, subtreeRight);
            }

            else if (_chart.Boxes[boxes[i]].ChildGroups.Count == 1 && HangsFromStem(_chart.Boxes[boxes[i]].ChildGroups[0]))
            {
                // A hung column's line (styles 12 and 22), where it reaches furthest, counts half the boxes' outer
                // width, less one, nearer the box (docs/rendering/lists-and-stacks.md#exceptions).
                int toward = o / 2 - 1;
                bool leftOfLine = BoxesLeftOfLine(_chart.Boxes[boxes[i]].ChildGroups[0]);
                if (leftOfLine)
                {
                    subtreeRight -= subtreeRight == _belowRight[boxes[i]] ? toward : 0;
                }
                else
                {
                    subtreeLeft += subtreeLeft == _belowLeft[boxes[i]] ? toward : 0;
                }

                placing[i] = (subtreeLeft, subtreeRight);
                if (leftOfLine && (IsPlainStack(group) || _chart.Groups[group].Style == 7) && subtreeLeft < _belowLeft[boxes[i]])
                {
                    // In style 22, a stacked box reaching past its column's boxes sizes its frame half its border's whole
                    // width narrower each side, though it is placed as before; a hairline's a unit narrower on its right.
                    // So does style 7.
                    int half = WholeWidth(boxes[i]) / 2;
                    subtreeLeft += half;
                    subtreeRight -= half + o % 2;
                }
            }

            extents[i] = (subtreeLeft, subtreeRight);
            placedRight = Math.Max(placedRight, placing[i].Right - rectLeft);
            reachLeft = Math.Max(reachLeft, rectLeft - subtreeLeft);
            if (subtreeRight - rectLeft > reachRight)
            {
                reachRight = subtreeRight - rectLeft;
                rightPastBox = subtreeRight > _width[boxes[i]] - _width[boxes[i]] / 2;
                rightFrameBelow = shapes[i].FrameRight != int.MinValue && shapes[i].FrameRight >= shapes[i].Right;
                rightFromTextList = rightPastBox && OverTextLists(boxes[i]);
                // A frame below is measured at its line already, as is a frame setting the right below a box that
                // reaches past it, unless the frame is over text lists. In styles 7 and 9 a box reaching furthest
                // itself is measured at its reach (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9).
                rightFromSubtree = EndsInBox(boxes[i]) && (rightPastBox || !IsListStack(group))
                    && !(rightPastBox && rightFrameBelow && !OverTextLists(boxes[i]))
                    // Not where the box itself sets it: narrowed over groups within it, or reaching furthest right while
                    // its groups reach past it on the left (docs/rendering/lists-and-stacks.md#exceptions).
                    && !(IsPlainStack(group) && !allColumns && (subtreeRight < OwnBand(boxes[i]).Right
                        || subtreeRight == OwnBand(boxes[i]).Right && _belowLeft[boxes[i]] < OwnBand(boxes[i]).Left))
                    // A box reaching past its hung column (styles 12 and 22), or past a column whose boxes are left of
                    // its line (16), is measured at its reach, not its outline (docs/rendering/lists-and-stacks.md#exceptions).
                    && (rightPastBox || !(_chart.Boxes[boxes[i]].ChildGroups.Count == 1
                        && (HangsFromStem(_chart.Boxes[boxes[i]].ChildGroups[0]) || BoxesLeftOfLine(_chart.Boxes[boxes[i]].ChildGroups[0]))));
            }
        }

        // The program measures the subtrees' right side at their outlines, which for a hairline is one short of the
        // reach the packing uses (docs/rendering/reach.md).
        int span = reachLeft + reachRight - (rightFromSubtree ? o % 2 : 0);
        // The parent goes over the middle of the reaches, as if a hairline's stacked boxes were shrunk by a half on
        // each side.
        // The frame's own shadow counts in that middle (docs/rendering/lists-and-stacks.md#across).
        var (shadowLeft, _, shadowRight, _) = IsListStack(group) || IsEnclosed(group) ? (0, 0, 0, 0) : ShadowRoom(_chart.Boxes[boxes[0]].Shadow);
        // When every box has a column below, the boxes were narrowed already, and a hairline adds nothing.
        bool overColumns = (allColumns || boxes.TrueForAll(b => _chart.Boxes[b].ChildGroups.Count == 1 && HangsFromStem(_chart.Boxes[b].ChildGroups[0])))
            && !IsListStack(group);
        // So does a style 6 hairline frame whose right is set by a text list, and one whose right is measured at a
        // subtree's outline, one short of its reach (docs/rendering/lists-and-stacks.md#exceptions).
        int left = -((reachLeft + reachRight + (overColumns || (rightFromTextList && IsPlainStack(group)) || rightFromSubtree ? 0 : o % 2) + shadowRight - shadowLeft) / 2);
        // The frame is the border's whole width outside that; half the outer width less when every box has a column
        // or text list below.
        int whole = WholeWidth(boxes[0]);
        // Styles 7 and 9 line their boxes up instead: on its near side a style 9 frame is half the outer width nearer,
        // and a style 7 frame's left line is at the boxes' reach (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9).
        int margin = allColumns && IsListStack(group) ? (BoxesLeftOfLine(group) ? 0 : whole - o / 2) : whole;
        // Stacked assistants (style 28) stand a further whole width inside their frame (docs/rendering/assistants-and-co-managers.md#other-assistant-styles).
        margin += _chart.Groups[group].Style == 28 ? whole : 0;
        // Only the frame's left side is narrower.
        int marginRight = IsListStack(group) ? whole : margin;
        int shift = 0;
        int boxShift = 0; // how much further a single style 9 box moves than its frame
        bool beyondLeft = false; // whether a style 9 subtree reaches further left than its box
        if (IsListStack(group))
        {
            // Styles 7 and 9: the frame stands the near gap from a column's line, left of it in 7 and right in 9. At the
            // top the line is where a parent's stem would be, drawn nowhere (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9).
            bool leftOfLine = BoxesLeftOfLine(group);
            int line = parent >= 0 ? ColumnLine(parent, leftOfLine) : 0, near = ListNear(group);
            if (leftOfLine)
            {
                // Style 7: the frame, round the whole subtrees, stands off the line.
                shift = line - near - (left + span + marginRight);
            }
            else
            {
                // Style 9: the boxes, lined up, go where a frame round them alone would stand off the line, and further
                // by as far as a subtree reaches towards the line from the parent down to the last box's bottom. A frame
                // round subtrees reaching further left, below that, may cross the line.
                int ownLeft = int.MinValue, lineTop = parent >= 0 ? StemTop(parent) : int.MinValue, need = 0, last = boxes[boxes.Count - 1];
                for (int i = 0; i < boxes.Count; i++)
                {
                    var own = new Shape();
                    own.AddBox(OwnBand(boxes[i]), Outer(boxes[i]) / 2 - 1);
                    ownLeft = Math.Max(ownLeft, -(_width[boxes[i]] / 2) - own.Left);
                    need = Math.Max(need, Clearance(shapes[i], OwnBand(boxes[i]), true, lineTop, _top[last] + _height[last]));
                }

                shift = line + near + need - (left - margin) - (reachLeft - ownLeft);
                beyondLeft = reachLeft > ownLeft;
            }
            bool nearer = !leftOfLine;
            for (int i = 0; i < boxes.Count - 1; i++)
            {
                nearer &= _chart.Boxes[boxes[i]].ChildGroups.Exists(g => IsPlainColumn(g) || _chart.Groups[g].Style == 9);
            }

            if (nearer)
            {
                // Style 9's boxes are nearer, as a column's are, when every box but the last has a column, text list or
                // style 9 group below, so always when there is one: placed as a column's box, its rectangle the gap from
                // the line less half the pen, as a stacked box has no border. The frame goes with them, but when the
                // last box has groups below, its near side stays where it was.
                int pen = Math.Max(1, new GroupPens(_chart, _chart.Groups[group]).Thickness);
                // A box over a text list running beside the line keeps that list's frame clear of it as it would in a
                // stack of such boxes (docs/rendering/lists-and-stacks.md#a-text-list-below).
                int clear = 0;
                for (int i = 0; i < boxes.Count - 1; i++)
                {
                    if (OverTextLists(boxes[i]) && _belowRight[boxes[i]] > _width[boxes[i]] - _width[boxes[i]] / 2)
                    {
                        clear = Math.Max(clear, ListFrame(boxes[i], o).Extra + 1);
                    }
                }

                int moved = line + _chart.DefaultLayout.HorizontalGap - pen / 2 + clear - (left + reachLeft);
                // A box over a column running beside the line (any but the last) keeps that column's line the near gap
                // and its border's whole width from the line: a narrow box moves the boxes out
                // (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9).
                int columnPush = 0;
                for (int i = 0; i < boxes.Count - 1; i++)
                {
                    int b = boxes[i];
                    if (_chart.Boxes[b].ChildGroups.Exists(g => _chart.Groups[g].Style == 2))
                    {
                        int rect = left + reachLeft + moved; // the boxes' rectangles' left, lined up
                        columnPush = Math.Max(columnPush, line + _chart.DefaultLayout.HorizontalGap + 1 + WholeWidth(b) - (rect + _width[b] / 8));
                    }
                }

                moved += columnPush;
                if (listsPast)
                {
                    // Over text lists, a box whose list runs beside the line keeps the frame round it the near gap
                    // from the line; the frame's left line goes no nearer the line than that
                    // (docs/rendering/lists-and-stacks.md#a-text-list-below).
                    int boxLeft = line + _chart.DefaultLayout.HorizontalGap - pen / 2, inside = int.MaxValue;
                    for (int i = 0; i < boxes.Count; i++)
                    {
                        boxLeft = i < boxes.Count - 1 ? Math.Max(boxLeft, line + near - listInside[i]) : boxLeft;
                        inside = Math.Min(inside, listInside[i]);
                    }

                    shift = Math.Min(boxLeft + inside, line + near) - (left - margin);
                    boxShift = boxLeft - (left + reachLeft) - shift;
                    beyondLeft = false;
                }
                else if (_chart.Boxes[boxes[boxes.Count - 1]].ChildGroups.Count == 0)
                {
                    shift = moved;
                }
                else
                {
                    boxShift = moved - shift;
                    if (boxes.TrueForAll(OverTextLists))
                    {
                        // Over text lists within their boxes, the frame's left line still goes as far in as the lists'
                        // own frames would let it, when that is further left; the boxes stay
                        // (docs/rendering/lists-and-stacks.md#a-text-list-below).
                        int inside = int.MaxValue;
                        foreach (int b in boxes)
                        {
                            int extra = ListFrame(b, o).Extra;
                            inside = Math.Min(inside, o / 2 + pen / 2 - Math.Max(0, extra + 1));
                        }

                        int boxLeft = line + _chart.DefaultLayout.HorizontalGap - pen / 2;
                        int listShift = Math.Min(boxLeft + inside, line + near) - (left - margin);
                        if (listShift < shift)
                        {
                            boxShift += shift - listShift;
                            shift = listShift;
                        }
                    }
                }
            }

            _lineX[group] = parent >= 0 ? line : int.MinValue;
        }
        else if (IsEnclosed(group))
        {
            // The parent's outline is where the frame would be, if that is wider than its own; the stack is centred in
            // it (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
            var (el, _, er, _) = BoxExtent(parent);
            int l = left - margin + el, r = left + span + margin - er;
            int width = Math.Max(_width[parent], r - l);
            // Where its own width wins and every box has a column below, the hairline stops half the outer width short.
            _dividerInset[parent] = width > r - l && allColumns ? o / 2 : 0;
            shift = -(width / 2) + (width - (r - l)) / 2 - l;
            _width[parent] = width;
        }

        var shape = new Shape();
        for (int i = 0; i < boxes.Count; i++)
        {
            // A hairline's subtree ending in boxes is measured at its outline, and, when every box has a column
            // below, a column of one box (not a text list) a unit narrower than its reach under a border without a
            // gap and inner line: either's odd half goes right, where others' go left (docs/rendering/lists-and-stacks.md).
            var (fromLeft, fromRight) = placing[i];
            int width = fromRight - fromLeft - (EndsInBox(boxes[i]) ? o % 2 : 0)
                - (allColumns && HasSingleColumn(boxes[i]) && !OverTextLists(boxes[i]) && WholeWidth(boxes[i]) == o ? 1 : 0);
            // In styles 7 and 9 the boxes' rectangles stay lined up, as the frame was sized.
            int centre = (IsListStack(group) ? left + reachLeft + _width[boxes[i]] / 2 + boxShift : left + (span - width) / 2 - fromLeft) + shift;
            if (_chart.Groups[group].Style == 7)
            {
                // Style 7 stands its boxes off its line as if the frame weren't narrowed beside a style 22 column
                // (docs/rendering/lists-and-stacks.md#exceptions).
                centre += reachRight - placedRight;
            }
            _centre[boxes[i]] = centre;
            shape.AddAll(shapes[i], centre);
        }

        if (IsEnclosed(group))
        {
            return shape; // the parent's own band, added next, covers it
        }

        if (parent < 0 && !IsListStack(group))
        {
            // A top-level stack's stem, which the program saves as the anchor, is where a parent would stand: over the
            // middle of its frame and the frame's shadow (docs/rendering/page.md#the-saved-anchor).
            _rootStem = 0;
        }

        _frameLeft[group] = left - margin + shift + (beyondLeft ? boxShift : 0); // the box's own side stays
        if (IsListStack(group))
        {
            // A style 7 or 9 frame's left line stays clear of a column's line, W − ⌊o/2⌋ further left
            // (docs/rendering/lists-and-stacks.md#exceptions).
            foreach (int b in boxes)
            {
                if (ColumnLineInside(b) is int inside)
                {
                    _frameLeft[group] = Math.Min(_frameLeft[group], _centre[b] + inside - (whole - o / 2));
                }
            }
        }

        _frameRight[group] = left + span + marginRight + shift + boxShift; // a single style 9 box takes the far side along
        // The frame has its first box's shadow, whose room it reserves as a box's does.
        var (sl, st, sr, sb) = ShadowRoom(_chart.Boxes[boxes[0]].Shadow);
        var frameBand = new Band(_frameTop[group] - st, _frameBottom[group] + sb, _frameLeft[group] - sl, _frameRight[group] + sr);
        if (IsListStack(group))
        {
            // Beside a line, the frame's outline is measured as a box's is: ⌊o/2⌋ − 1 beyond it. At the top, the stem
            // the line would come down counts too.
            shape.AddBox(frameBand, o / 2 - 1);
            if (o % 2 == 1)
            {
                // A hairline frame's outline reaches its right line, a unit further than a box's outline would
                // (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9).
                shape.AddOutlineOnly(int.MaxValue, frameBand.Right);
            }

            if (parent < 0)
            {
                shape.AddOutlineOnly(0, 0);
            }

            if (!BoxesLeftOfLine(group))
            {
                // A style 9 frame keeps the near gap clear on its line's side, which counts once it reaches across the line.
                // That gap is counted from where the frame would be with the default pen: a wider pen brings the boxes
                // nearer the line, but not the chart's outline.
                int penBack = Math.Max(1, new GroupPens(_chart, _chart.Groups[group]).Thickness) / 2 - 1;
                shape.AddOutlineOnly(_frameLeft[group] - ListNear(group) - penBack, int.MinValue);
            }
        }
        else
        {
            // Stacked assistants' frame counts in packing where a stack's would be, a whole width inside its lines.
            // A hairline frame's outline reaches a unit further right when a subtree, not a box, reaches furthest
            // there, and starts a unit further right, past its line, when the stack's width is even
            // (docs/rendering/lists-and-stacks.md#exceptions).
            int inset = _chart.Groups[group].Style == 28 ? whole : 0;
            shape.Add(new Band(frameBand.Top, frameBand.Bottom, frameBand.Left + inset + (span % 2 == 0 ? o % 2 : 0), frameBand.Right - inset + (rightPastBox ? o % 2 : 0)), 0);
            if (parent >= 0)
            {
                // Below a box, the frame packs from its left line whatever its width; and in a row, a frame whose
                // right is set by a frame inside it reaches a unit past its right line for a hairline, as a box's
                // reach does (docs/rendering/lists-and-stacks.md#exceptions).
                shape.AddBlock(new Band(frameBand.Top, frameBand.Bottom, frameBand.Left + inset, frameBand.Left + inset));
                if (rightFrameBelow && !rightPastBox)
                {
                    shape.RowMarks.Add(new Band(frameBand.Top, frameBand.Bottom, frameBand.Right - inset + o % 2, frameBand.Right - inset + o % 2));
                }
            }

            shape.AddFrameRight(frameBand.Right - inset + (rightPastBox ? o % 2 : 0));
            if (span % 2 == 0 && o % 2 == 1 && inset == 0)
            {
                shape.AddFrameLine(frameBand.Left);
            }

            if (parent >= 0 && inset == 0)
            {
                // Below a box, the program's outline of the frame reaches ⌊o/2⌋ − 1 beyond it, as a box's does
                // (docs/rendering/page.md#centred).
                shape.AddOutlineOnly(frameBand.Left - (o / 2 - 1), frameBand.Right + (o / 2 - 1));
            }
        }

        return shape;
    }

    /// <summary>The frames round the stacked groups.</summary>
    private GroupFrame[] PlaceFrames()
    {
        List<GroupFrame>? frames = null;
        for (int g = 0; g < _chart.Groups.Length; g++)
        {
            if (_frameLeft[g] != int.MinValue && Outer(_chart.Groups[g].Boxes[0]) > 0)
            {
                (frames ??= new List<GroupFrame>()).Add(new GroupFrame(g, _frameLeft[g], _frameTop[g], _frameRight[g], _frameBottom[g]));
            }
        }

        return frames?.ToArray() ?? Array.Empty<GroupFrame>();
    }

    /// <summary>
    /// A group's line, as a band down from where it starts. A pairs or fours line reaches to x − 1 whatever its pen;
    /// a column's or text list's reaches x + 1 less <paramref name="halves"/> half pen widths; a top-level group's line
    /// reaches x + 1 less half its pen on its left. A line with its boxes on its left is the mirror image, and a
    /// top-level one reaches x − 1 + two half pen widths on its right (docs/rendering/columns.md#how-far-a-line-reaches).
    /// </summary>
    private void AddLine(Shape shape, int group, int top, int bottom, int x, int halves = -1, bool mirrored = false)
    {
        int width = Math.Max(1, new GroupPens(_chart, _chart.Groups[group]).Thickness);
        int left, right;
        if (mirrored)
        {
            left = x - 1 + halves * (width / 2);
            right = group == _chart.RootGroup ? x - 1 + 2 * (width / 2) : left;
        }
        else
        {
            // A trunk below a parent (styles 8 and 15) counts as x − ⌊o/2⌋, so that a box packed against it stands its
            // near gap from it (docs/rendering/columns.md#trunks).
            right = halves >= 0 ? x + 1 - halves * (width / 2)
                : HangsFromTrunk(group) && group != _chart.RootGroup ? x - Outer(_chart.Groups[group].Boxes[0]) / 2 : x - 1;
            // A top-level group's line counts on its left as a column's does, x + 1 − ⌊w/2⌋ (docs/rendering/columns.md);
            // so does style 29's, whose boxes are all right of it (docs/rendering/assistants-and-co-managers.md#other-assistant-styles).
            left = group == _chart.RootGroup || _chart.Groups[group].Style == 29 ? x + 1 - width / 2 : right;
            if (halves >= 0 && group != _chart.RootGroup && _chart.Groups[group].Style != 29 && !HangsFromStem(group))
            {
                // Toward a box packed against it on its left, a column's or text list's line counts ⌊o/2⌋ − 1 nearer
                // its boxes, so that the box stands the gap + ⌊o/2⌋ + 1 from it, not its near gap (docs/rendering/columns.md#how-far-a-line-reaches).
                left = right + Outer(_chart.Groups[group].ParentBox) / 2 - 1;
            }
        }

        bottom = Math.Max(top, bottom);
        if (UnderUpperBox(group))
        {
            // Beside a staggered row's lower boxes, a line under an upper box keeps them only their near gap away, as
            // its stem does, whatever is below it; further down it counts as usual, and it still reaches as far as
            // usual for centring its parent and the chart (docs/rendering/rows.md#staggered-rows).
            int parent = _chart.Groups[group].ParentBox, o = Outer(parent);
            int split = Math.Min(bottom, Math.Max(top, LowerRowBottom(_chart.Boxes[parent].Group)));
            shape.AddBlock(new Band(top, split, x + EvenOuter(parent) - o / 2, x + o / 2 - EvenOuter(parent)));
            if (split < bottom)
            {
                shape.AddBlock(new Band(split, bottom, left, right));
            }

            shape.AddReach(left, right, 0);
            return;
        }

        shape.Add(new Band(top, bottom, left, right), 0);
    }

    /// <summary>
    /// The height of a box's middle, where a column's line joins it: the middle of its outline; for a text list's box,
    /// the middle of its first line (halves down the page), or where its text would start when it has none.
    /// </summary>
    private int Middle(int box)
    {
        if (IsTextList(box))
        {
            return _top[box] + 1 + (_firstLine[box] + 1) / 2; // its text starts one below its top
        }

        // The middle of what the box reaches: the larger half of its border above and below (docs/rendering/reach.md).
        // A box enclosing a group: the middle of its own part, down to its fill's bottom
        // (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
        var (_, et, _, _) = BoxExtent(box);
        int o = Outer(box);
        int bottom = _divider[box] != int.MinValue ? _ownBottom[box] - (o - o / 2) : _top[box] + _height[box] + et;
        return FloorHalf(_top[box] - et + bottom);
    }

    private static int FloorHalf(int value) => value >= 0 ? value / 2 : -((-value + 1) / 2);

    private static int FloorDiv(int value, int divisor) => value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);

    /// <summary>
    /// Turns the centres below a box, each held relative to its parent's while the subtrees are packed, into
    /// positions: one pass down the tree, so placing a deep chart stays linear.
    /// </summary>
    private void ResolveCentres(int box)
    {
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            ResolveGroup(g, _centre[box]);
            foreach (int below in _chart.Groups[g].CoManagerChildren)
            {
                ResolveGroup(below, _centre[box]); // held relative to the co-managers' parent too
            }
        }
    }

    private void ResolveGroup(int g, int dx)
    {
        if (_lineX[g] != int.MinValue)
        {
            _lineX[g] += dx;
        }

        if (_lineX2[g] != int.MinValue)
        {
            _lineX2[g] += dx;
        }

        if (_frameLeft[g] != int.MinValue)
        {
            _frameLeft[g] += dx;
            _frameRight[g] += dx;
        }

        foreach (int child in _chart.Groups[g].Boxes)
        {
            _centre[child] += dx;
            ResolveCentres(child);
        }
    }

    // ----- the page ------------------------------------------------------------------------------------------------

    /// <summary>Moves the chart across the page (docs/rendering/page.md), and returns how far.</summary>
    private int CentreOnPage(Shape chart)
    {
        var page = _chart.PageSetup;
        int offset;
        if (page.CenterHorizontally)
        {
            int min = chart.OutlineLeft, max = chart.OutlineRight;
            // When nothing, not even the line's own left half, reaches left of a top-level text list's line, the outline
            // starts at the line, whatever its pen, and counts a unit wider on the right (docs/rendering/page.md#centred).
            if (_chart.Groups[_chart.RootGroup].Style == 5 && min >= 0)
            {
                min = 0;
                max++;
            }

            // A chart wider than the space between the margins is centred across as many pages as it needs: between
            // the left margin and that many pages less the right margin. The outline is one wider each side than min
            // and max, which centres the same but counts towards the pages.
            int usable = Math.Max(1, _pageWidth - (int)page.LeftMargin - (int)page.RightMargin);
            int extent = max - min;
            int pages = Math.Max(1, (extent + 2 + usable - 1) / usable);
            _pagesAcross = pages;
            offset = FloorHalf((int)page.LeftMargin + pages * _pageWidth - (int)page.RightMargin - extent) - min;
        }
        else
        {
            // Not centred: the top-level boxes' stem goes at the anchor x, which is a position on the page (the
            // margins aren't added), but the chart's reach is kept one inside the right margin of the first page and
            // then one inside the left margin, which wins; it is printed on as many pages as its reach then needs
            // (docs/rendering/page.md).
            offset = (int)page.AnchorX - _rootStem;
            int maxRight = _pageWidth - (int)page.RightMargin - 1;
            if (chart.OutlineRight + offset > maxRight)
            {
                offset = maxRight - chart.OutlineRight;
            }

            offset = Math.Max(offset, (int)page.LeftMargin + 1 - chart.OutlineLeft);
            _pagesAcross = Math.Max(1, (chart.OutlineRight + offset + (int)page.RightMargin + 1 + _pageWidth - 1) / _pageWidth);
        }

        for (int b = 0; b < _centre.Length; b++)
        {
            _centre[b] += offset;
        }

        for (int g = 0; g < _lineX.Length; g++)
        {
            if (_lineX[g] != int.MinValue)
            {
                _lineX[g] += offset;
            }

            if (_lineX2[g] != int.MinValue)
            {
                _lineX2[g] += offset;
            }

            if (_frameLeft[g] != int.MinValue)
            {
                _frameLeft[g] += offset;
                _frameRight[g] += offset;
            }
        }

        return offset;
    }
}

