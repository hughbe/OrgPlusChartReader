namespace OrgPlusChartReader.Rendering;

public sealed partial class ChartLayout
{
    // ----- vertical placement ------------------------------------------------------------------------------------

    private int[] _subtreeBottom = Array.Empty<int>(); // per box: the lowest reach of its subtree

    /// <summary>The anchor y the program saves for a chart centred down the page (docs/rendering/page.md).</summary>
    internal int CentredAnchorY { get; private set; }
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
        _subtreeBottom = _work.Ints(_chart.Boxes.Length);
        var spacing = SpacingOf(_chart.RootGroup);
        var root = _chart.Groups[_chart.RootGroup];
        int drop = (int)(root.Layout?.ExtraDrop ?? 0);
        // The anchor is a position on the page, but the chart never lineFrom above the title's block.
        int anchor = Math.Max(_anchorY, TitleBottom());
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
        foreach (int b in BoxesOf(_chart.RootGroup))
        {
            top = Math.Min(top, _top[b] - BoxExtent(b).Top);
        }

        int area = TitleBottom() + _pageHeight - (int)_chart.PageSetup.BottomMargin;
        int wanted = area + above - (bottom - top);
        int shift = (wanted + 1 >> 1) - top; // halves round down the page
        CentredAnchorY = SavedCentredAnchor(above + 5);
        for (int b = 0; b < _chart.Boxes.Length; b++)
        {
            _top[b] += shift;
            _subtreeBottom[b] += shift;
        }

        for (int g = 0; g < _chart.Groups.Length; g++)
        {
            _joining[g] += shift;
            _frameTop[g] += shift;
            _frameBottom[g] += shift;
        }
    }

    /// <summary>
    /// The lowest a box or any box below it occupies: its reach below its rectangle and the smaller half of its border's
    /// outer width further (docs/rendering/columns.md#spacing).
    /// </summary>
    private int OccupiedBottom(int box)
    {
        int low = StandsInRow(box) ? int.MinValue : _top[box] + _height[box] + Reach(box).Bottom + SmallerHalf(Outer(box));
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (ArrangementOf(g) == Arrangement.Stack && !IsEnclosed(g) && BoxesOf(g).Count > 0)
            {
                // A stack's frame takes room as a box's border does, measured as the stack's lowest reach is
                // (docs/rendering/lists-and-stacks.md#down-the-page).
                int first = BoxesOf(g)[0], o = Outer(first);
                int asBox = StackMeasuredAsBox(box) ? HairlineUnit(o) : 0;
                low = Math.Max(low, _frameBottom[g] + ShadowOf(first).Bottom + asBox + SmallerHalf(o));
            }

            foreach (int c in BoxesOf(g))
            {
                low = Math.Max(low, OccupiedBottom(c));
            }
        }

        return low;
    }

    /// <summary>
    /// The anchor y the program saves for a chart it centres down the page: half the space the chart leaves between
    /// the title's block and the bottom margin, less 4, rounded towards 0, below the title's block. It measures the
    /// chart from <paramref name="above"/> (offset 10 + the root group's drop + offset 12) over its top boxes to its
    /// lowest box, each with its whole border and its shadow's room; a box with no border has none
    /// (docs/rendering/page.md#the-saved-anchor-y).
    /// </summary>
    private int SavedCentredAnchor(int above)
    {
        int top = int.MaxValue, bottom = int.MinValue;
        foreach (int b in BoxesOf(_chart.RootGroup))
        {
            top = Math.Min(top, _top[b] - SavedRoom(b).Top);
        }

        for (int b = 0; b < _chart.Boxes.Length; b++)
        {
            bottom = Math.Max(bottom, _top[b] + _height[b] + SavedRoom(b).Bottom);
        }

        int title = TitleBottom();
        int height = bottom - top + above;
        return (_pageHeight - (int)_chart.PageSetup.BottomMargin - 4 - title - height) / 2 + title;
    }

    /// <summary>The room above and below a box that the saved anchor counts: its whole border and its shadow's room.</summary>
    private (int Top, int Bottom) SavedRoom(int b)
    {
        var (outer, gap, inner) = BorderWidths(_chart.Boxes[b].Border.Style);
        if (outer == 0)
        {
            return (0, 0);
        }

        var shadow = ShadowOf(b);
        return (outer + gap + inner + shadow.Top, outer + gap + inner + shadow.Bottom);
    }

    /// <summary>
    /// How much further down a text list's row goes below a box whose subtree has bordered boxes: half its own border's
    /// outer width less one, for the default border nothing (docs/rendering/lists-and-stacks.md#place).
    /// </summary>
    private int BorderedBelowShift(int above, int box)
    {
        return HasBorderedBelow(above) ? OwnOuter(box) / 2 - 1 : 0;
    }

    /// <summary>Whether a box has, anywhere below it, a box that isn't a text list's.</summary>
    private bool HasBorderedBelow(int box)
    {
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            foreach (int c in BoxesOf(g))
            {
                if (!IsTextList(c) || HasBorderedBelow(c))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private int PlaceGroupVertically(int group, int line)
    {
        var spacing = SpacingOf(group);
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
        int bottom = int.MinValue, rowBottom = 0, rowLow = 0;
        bool trunk = HangsFromTrunk(group);
        var rowLines = trunk ? new List<int>() : null;
        for (int start = 0; start < boxes.Count; start += perRow)
        {
            int lowest = int.MinValue;
            if (trunk)
            {
                // Each row hangs from a joining line of its own, the vertical gap + half the outer width of the row
                // above's boxes below their subtrees (docs/rendering/columns.md#trunks).
                line = start == 0 ? line : rowBottom + spacing.VerticalGap + Outer(boxes[start - perRow]) / 2;
                rowLines!.Add(line);
            }

            int end = Math.Min(boxes.Count, start + perRow);
            for (int i = start; i < end; i++)
            {
                int b = boxes[i];
                var (_, et, _, _) = Reach(b);
                // A text list's rows are the vertical gap apart, and its first row one above a row's outlines;
                // other rows also leave room for their outlines, half the default's below a text list's box, which
                // a text list's box enclosing a group can be (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
                // A silent position stands on the line, the gap below it; further down a column it takes a row of its
                // own with no height, the vertical gap below the row above's outline (docs/rendering/rows.md#silent-positions).
                _top[b] = StandsInRow(b)
                    ? (start == 0 || trunk ? line + spacing.LineToBoxGap
                        : AboveOutline(boxes[start - perRow], rowBottom, rowLow) + spacing.VerticalGap)
                    : trunk ? line + spacing.LineToBoxGap + Outer(b) / 2 + et
                    : IsTextList(b)
                    ? (start == 0 ? line + spacing.LineToBoxGap + Outer(b) / 2 - 2 : rowBottom + spacing.VerticalGap + BorderedBelowShift(boxes[start - perRow], b))
                    : start == 0 ? line + spacing.LineToBoxGap + Outer(b) / 2 + et
                    : StandsInRow(boxes[start - perRow]) ? AboveOutline(boxes[start - perRow], rowBottom, rowLow) + spacing.VerticalGap + SmallerHalf(Outer(b)) + et
                    : IsTextList(boxes[start - perRow]) ? rowBottom + spacing.VerticalGap + DefaultOuter / 2 + SmallerHalf(Outer(b)) + et
                    : (_mixedOuter ? rowLow : rowBottom + SmallerHalf(Outer(b))) + spacing.VerticalGap + SmallerHalf(Outer(b)) + et;
                if (Encloses(b) && IsTextListStyle(StyleOf(group)))
                {
                    // A text list's box enclosing a group is placed as an ordinary box, but its line meets it where
                    // it would be as a text list's (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
                    _listTop[b] = start == 0 ? line + spacing.LineToBoxGap + DefaultOuter / 2 - 2
                        : rowBottom + spacing.VerticalGap + BorderedBelowShift(boxes[start - perRow], b);
                }
            }

            // A box enclosing a group draws its hairline below the outlines of the row's other boxes; in pairs and
            // fours, only in the last row, or as one of fours' two inner boxes (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
            int edge = int.MinValue;
            for (int i = start; i < end; i++)
            {
                edge = Math.Max(edge, PlainEdge(boxes[i]));
            }

            bool paired = arrangement is Arrangement.Pairs or Arrangement.Fours && end < boxes.Count;

            // The boxes' groups hang from below the lowest box of those the program lays out together, a run of the
            // row, which is lower than the others only when a box keeps a size of its own
            // (docs/rendering/box-size.md#the-sharing-flags) or has lines below its frame
            // (docs/rendering/text.md#lines-outside-the-markers).
            // Their joining lines hang from the lowest of those boxes' outlines, each counting the smaller half of its
            // own border's outer width below its reach (docs/rendering/reach.md#what-it-counts-as-reaching), whatever
            // the border of the box they hang from (docs/rendering/rows.md#levels). A silent position's groups hang
            // from there too, or from the silent position itself when no box is lower
            // (docs/rendering/rows.md#silent-positions).
            int from = int.MinValue, lineFrom = int.MinValue;
            for (int i = start; i < end; i++)
            {
                if (i == start || StartsRun(group, i, boxes.Count))
                {
                    from = lineFrom = int.MinValue;
                    for (int j = i; j < end && (j == i || !StartsRun(group, j, boxes.Count)); j++)
                    {
                        int c = boxes[j], low = _top[c] + _height[c] + Reach(c).Bottom;
                        from = Math.Max(from, low);
                        lineFrom = Math.Max(lineFrom, StandsInRow(c) ? low : low + Outer(c) / 2);
                        // A chain's assistants stand in the row beside their manager, and count as its boxes do
                        // (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
                        from = Math.Max(from, ChainBottom(c, outline: false));
                        lineFrom = Math.Max(lineFrom, ChainBottom(c, outline: true));
                    }
                }

                _runBottom[boxes[i]] = from;
                bool pushed = !paired || arrangement == Arrangement.Fours && i - start is 1 or 2;
                lowest = Math.Max(lowest, PlaceBoxSubtree(boxes[i], StandsInRow(boxes[i]) ? lineFrom : from, pushed ? edge : int.MinValue, lineFrom));
            }

            rowBottom = lowest;
            bottom = Math.Max(bottom, lowest);
            if (_mixedOuter)
            {
                // The next row is spaced from the lowest box above by both boxes' borders (docs/rendering/columns.md#spacing).
                rowLow = int.MinValue;
                for (int i = start; i < end; i++)
                {
                    rowLow = Math.Max(rowLow, OccupiedBottom(boxes[i]));
                }
            }
        }

        if (trunk)
        {
            _rowLines[group] = rowLines!.ToArray();
        }

        // Below co-managers, a second joining line; the groups below them hang from it (docs/rendering/assistants-and-co-managers.md).
        if (_chart.Groups[group].IsCoManager && boxes.Count > 0)
        {
            int low = int.MinValue;
            foreach (int b in boxes)
            {
                low = Math.Max(low, _top[b] + _height[b] + BoxExtent(b).Bottom);
            }

            _secondLine[group] = low + spacing.LineToBoxGap + LargerHalf(Outer(boxes[0]));
            foreach (int below in _chart.Groups[group].CoManagerChildren)
            {
                int drop = (int)(_chart.Groups[below].Layout?.ExtraDrop ?? 0);
                int joining = _secondLine[group] + GapAbove(below) + drop;
                _joining[below] = joining;
                bottom = Math.Max(bottom, PlaceGroupVertically(below, joining));
            }
        }

        // A silent position stands on the line from the last box's middle down to the lowest reach of the boxes'
        // subtrees; the parent's other groups hang from it (docs/rendering/assistants-and-co-managers.md). An ordinary
        // group's are placed as its boxes are.
        foreach (int b in BoxesOf(group))
        {
            if (IsSilent(b) && _chart.Groups[group].IsAssistant)
            {
                _top[b] = boxes.Count > 0 ? Middle(boxes[boxes.Count - 1]) : line;
                _height[b] = Math.Max(0, bottom - _top[b]);
                bottom = Math.Max(bottom, PlaceBoxSubtree(b));
            }
        }

        return bottom;
    }

    /// <summary>
    /// The lowest outline of the row above a silent position or below one in a column: a silent position's own line, or
    /// what hangs below it; a box's outline, ⌊o/2⌋ below its subtree (docs/rendering/rows.md#silent-positions).
    /// </summary>
    private int AboveOutline(int above, int rowBottom, int rowLow) =>
        StandsInRow(above) ? Math.Max(_top[above], OccupiedBottom(above))
            : _mixedOuter ? rowLow : rowBottom + SmallerHalf(Outer(above));

    /// <summary>
    /// A chain of assistants (styles 24, 26 and 32): the assistants stand at their parent's height, and the parent's
    /// other groups hang from its silent position, the larger half of the outer width below the lowest outline of the
    /// parent and its assistants (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
    /// </summary>
    private int PlaceChainVertically(int group)
    {
        int parent = ParentOf(group), bottom = int.MinValue, rowLineFrom = _chainLineFrom;
        _chainLineFrom = int.MinValue;
        // Beside a stacked box they stand its border's whole width lower, beside a text list's box a unit more
        // (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
        int lower = parent < 0 ? 0 : ChainLower(parent);
        // The assistants stand in their manager's row: their own groups hang from below the lowest of the row, the
        // manager included, as a row's boxes' do (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
        int from = int.MinValue, lineFrom = int.MinValue;
        if (parent >= 0)
        {
            from = _top[parent] + _height[parent] + Reach(parent).Bottom;
            lineFrom = from + Outer(parent) / 2;
        }

        foreach (int b in Placed(group))
        {
            _top[b] = parent >= 0 ? _top[parent] + lower : 0;
            int low = _top[b] + _height[b] + Reach(b).Bottom;
            from = Math.Max(from, low);
            lineFrom = Math.Max(lineFrom, StandsInRow(b) ? low : low + Outer(b) / 2);
        }

        if (rowLineFrom != int.MinValue)
        {
            // Under a staggered row's upper box, the assistants' groups hang from below the lower boxes too, as do the
            // silent position's (docs/rendering/rows.md#staggered-rows).
            lineFrom = Math.Max(lineFrom, rowLineFrom);
        }

        foreach (int b in Placed(group))
        {
            bottom = Math.Max(bottom, PlaceBoxSubtree(b, StandsInRow(b) ? lineFrom : from, int.MinValue, lineFrom));
        }

        if (parent < 0)
        {
            return Math.Max(bottom, PlaceSilent(group, 0));
        }

        // Below the lowest of the chain's boxes, manager and assistants alike, though its line starts at the manager.
        int silent = ChainLineStart(group);
        foreach (int b in Placed(group))
        {
            silent = Math.Max(silent, _top[b] + _height[b] + BoxExtent(b).Bottom + LargerHalf(Outer(b)));
        }

        // The silent position counts below the chain only when groups hang from it.
        int below = PlaceSilent(group, silent, rowLineFrom);
        foreach (int b in BoxesOf(group))
        {
            if (IsSilent(b) && HasGroups(b))
            {
                bottom = Math.Max(bottom, below);
            }
        }

        return bottom;
    }

    /// <summary>
    /// The lowest reach of the assistants a box has in a chain beside it, before they are placed, with
    /// <paramref name="outline"/> to the smaller half of their outer width further; <see cref="int.MinValue"/> with none.
    /// </summary>
    private int ChainBottom(int box, bool outline)
    {
        int low = int.MinValue;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (ArrangementOf(g) != Arrangement.Chain)
            {
                continue;
            }

            foreach (int a in Placed(g))
            {
                low = Math.Max(low, _top[box] + ChainLower(box) + _height[a] + Reach(a).Bottom + (outline ? Outer(a) / 2 : 0));
            }
        }

        return low;
    }

    /// <summary>How much lower than its manager a chain's assistants stand: beside a stacked box its border's whole
    /// width, beside a text list's box a unit more (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).</summary>
    private int ChainLower(int parent) =>
        IsStacked(parent) ? WholeWidth(parent) : IsTextList(parent) ? OwnWholeWidth(parent) + 1 : 0;

    /// <summary>
    /// Where the line down from a chain's manager starts: the larger half of its outer width below its outline
    /// (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
    /// </summary>
    private int ChainLineStart(int group)
    {
        int parent = ParentOf(group);
        return IsStacked(parent) ? _top[parent] + _height[parent] // a stacked manager's, from its rectangle's bottom
            : _top[parent] + _height[parent] + BoxExtent(parent).Bottom + LargerHalf(Outer(parent));
    }

    /// <summary>Whether a box is one of a chain of assistants (styles 24, 26 and 32).</summary>
    private bool IsChained(int box) => ArrangementOf(GroupOf(box)) == Arrangement.Chain && !IsSilent(box);

    /// <summary>
    /// Places a stacked group's silent position, with no height, at <paramref name="top"/>: the parent's other groups hang
    /// from it. Returns the lowest reach of what hangs from it (docs/rendering/assistants-and-co-managers.md#other-assistant-styles).
    /// </summary>
    private int PlaceSilent(int group, int top, int lineFrom = int.MinValue)
    {
        int bottom = int.MinValue;
        foreach (int b in BoxesOf(group))
        {
            if (IsSilent(b))
            {
                _top[b] = top;
                _height[b] = 0;
                bottom = Math.Max(bottom, PlaceBoxSubtree(b, int.MinValue, int.MinValue, lineFrom));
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
        Encloses(box) ? _top[box] + _height[box] - 1
            : _top[box] + _height[box] + BoxExtent(box).Bottom + (Outer(box) + 1) / 2 - 1;

    /// <summary>
    /// A staggered row (style 1): the first, third… boxes hang from the joining line as a row's do; the others a
    /// second row lower, the vertical gap + their outline width below the first row's boxes. Every box's groups hang
    /// from below the lower row (docs/rendering/rows.md#staggered-rows).
    /// </summary>
    private int _chainLineFrom = int.MinValue; // where a chain's silent position's groups hang from at least: below a staggered row's lower boxes

    private int PlaceStaggeredVertically(int group, int line)
    {
        var spacing = SpacingOf(group);
        var boxes = Placed(group);
        int upper = int.MinValue, lower = int.MinValue, lineFrom = int.MinValue;
        for (int i = 0; i < boxes.Count; i += 2)
        {
            int b = boxes[i];
            var (_, et, _, eb) = Reach(b);
            _top[b] = line + spacing.LineToBoxGap + Outer(b) / 2 + et;
            // A box enclosing a group counts its own part short of its border's whole width
            // (docs/rendering/rows.md#staggered-rows).
            upper = Math.Max(upper, _top[b] + _height[b] + eb + Outer(b) / 2 - (Encloses(b) ? WholeWidth(b) : 0));
            upper = Math.Max(upper, ChainBottom(b, outline: true)); // its chain's assistants too
        }

        for (int i = 1; i < boxes.Count; i += 2)
        {
            int b = boxes[i];
            var (_, et, _, eb) = Reach(b);
            // Below the upper boxes' outlines, each counting its border's whole width (docs/rendering/rows.md#staggered-rows).
            _top[b] = upper + spacing.VerticalGap + Outer(b) / 2 + et;
            lower = Math.Max(lower, _top[b] + _height[b] + eb);
            lineFrom = Math.Max(lineFrom, _top[b] + _height[b] + eb + Outer(b) / 2);
            lower = Math.Max(lower, ChainBottom(b, outline: false));
            lineFrom = Math.Max(lineFrom, ChainBottom(b, outline: true));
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
            bottom = Math.Max(bottom, PlaceBoxSubtree(b, lower, edge, lineFrom));
        }

        return bottom;
    }

    /// <summary>
    /// Places a box's groups below it, or below <paramref name="from"/> when that is lower, and returns the lowest
    /// reach of its subtree.
    /// </summary>
    private int PlaceBoxSubtree(int box, int from = int.MinValue, int edge = int.MinValue, int lineFrom = int.MinValue)
    {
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
                lowest = Math.Max(lowest, PlaceSilent(g, _top[box] + _height[box] + BoxExtent(box).Bottom + LargerHalf(ob)));
                continue;
            }

            int drop = (int)(_chart.Groups[g].Layout?.ExtraDrop ?? 0);
            int gap = GapAbove(g);
            // A stacked box's groups hang from its rectangle's bottom.
            // So do a chain's silent position's, placed where its lines start.
            int line = IsStacked(box) || IsSilent(box) && ArrangementOf(GroupOf(box)) == Arrangement.Chain
                ? Math.Max(_top[box] + _height[box], lineFrom) + gap + drop
                : Math.Max(lineFrom, bottom + (StandsInRow(box) ? 0 : Outer(box) / 2)) + gap + drop;
            _joining[g] = line;
            _chainLineFrom = ArrangementOf(g) == Arrangement.Chain ? lineFrom : int.MinValue;
            lowest = Math.Max(lowest, PlaceGroupVertically(g, line));
        }

        _subtreeBottom[box] = lowest;
        return lowest;
    }

    /// <summary>
    /// The bottom of the chart title's block: the top margin, 4, a line per line of title part 1 (its font's cell
    /// height + 2, and the room its text shadow adds to a line; an empty title still takes one), and 4
    /// (docs/rendering/page.md).
    /// </summary>
    private int TitleBottom()
    {
        int height = 0;
        int at = TitlePartOne();
        if (at >= 0)
        {
            var style = _chart.TitleParts[at].Style;
            height = TitleLineCount() * (FontFor(style).Height + 2 + ShadowRoom(style).Height);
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

        int at = TitlePartOne();
        if (at < 0)
        {
            return 0;
        }

        int lines = 1;
        foreach (char c in _chart.TitleParts[at].Text)
        {
            lines += c == '\r' ? 1 : 0;
        }

        return lines;
    }
}
