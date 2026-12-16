namespace OrgPlusChartReader.Rendering;

public sealed partial class ChartLayout
{
    // ----- stacks: styles 6, 7, 9, 19 and 28 (docs/rendering/lists-and-stacks.md) ------------------------------------

    /// <summary>How far a style 7 or 9 stack's frame stands from its line: the gap and the half of the border's outer width on the frame's side of its line.</summary>
    private int ListNear(int group)
    {
        int o = Outer(BoxesOf(group)[0]);
        return GapOf(group) + (BoxesLeftOfLine(group) ? LargerHalf(o) : SmallerHalf(o));
    }

    /// <summary>
    /// The y of a style 7 or 9 stack's joining line: halfway down its boxes, from the first's top to the last's bottom,
    /// less half the border's whole width, rounded down. A first box enclosing a group counts from where a stacked box
    /// would stand, a last one to its own rectangle's bottom (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9).
    /// </summary>
    private int ListJoin(int group)
    {
        var boxes = BoxesOf(group);
        int first = boxes[0], last = boxes[boxes.Count - 1];
        int top = Encloses(first) ? _top[first] - Reach(first).Top - SmallerHalf(Outer(first)) : _top[first];
        int bottom = Encloses(last) ? _ownBottom[last] : _top[last] + _height[last];
        return FloorDiv(top + bottom - WholeWidth(first), 2);
    }

    /// <summary>Whether a stack hangs beside a column's line, joined at its frame's middle: the Org Plus styles 7 (left of it) and 9.</summary>
    private bool IsListStack(int group) => StyleOf(group) is 7 or 9;

    /// <summary>
    /// The style 6 frame round a stacked box over a text list reaching past it, relative to the box's centre, and its
    /// width: the frame a column would have, (W − o)/2 outside the box and the list, widened, the larger half on the
    /// left, to the program's measure of the lists + 2W − o, less a unit under a hairline. A hairline frame stands a
    /// unit left (docs/rendering/lists-and-stacks.md#a-text-list-below).
    /// </summary>
    private (int Left, int Right, int Width, int Extra) ListFrame(int box, int o)
    {
        int whole = WholeWidth(box), rectLeft = -(_width[box] / 2), d = o == 1 ? 0 : (whole - o) / 2;
        // The list's boxes count at their reach, what is below them at its outline (docs/rendering/lists-and-stacks.md#a-text-list-below).
        int right = Math.Max(TextListItemsRight(box), _belowOutlineRight[box]) + 1, left = Math.Min(rectLeft, _belowLeft[box]);
        int column = right + d - (left - d);
        int needed = TextListsSpan(box) is int span ? span - o + 2 * whole - HairlineUnit(o) : column;

        int width = Math.Max(column, needed), extra = width - column;
        int h = o == 1 ? 1 : 0;
        return (left - d - (extra - extra / 2) - h, right + d + extra / 2 - h, width, needed - column);
    }

    /// <summary>
    /// For a stacked box over a column (style 2), relative to the box's centre, where a frame round it keeps clear of
    /// the column: as far as the program counts the column reaching (docs/rendering/lists-and-stacks.md#exceptions).
    /// </summary>
    private int? ColumnLineInside(int box)
    {
        if ((_traits[box] & BoxTraits.OverColumnLine) == 0)
        {
            return null;
        }

        int inside = int.MaxValue;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            inside = StyleOf(g) == 2 && _reachLeft[g] != int.MinValue ? Math.Min(inside, _reachLeft[g]) : inside;
        }

        return inside == int.MaxValue ? ColumnLineEdge(box) : inside;
    }

    /// <summary>
    /// For a stacked box over a column (style 2), relative to the box's centre, the drawn left edge of the column's
    /// line, or twice the pen's half further for a column of one childless box (docs/rendering/lists-and-stacks.md#exceptions).
    /// </summary>
    private int ColumnLineEdge(int box)
    {
        int column = -1;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            column = StyleOf(g) == 2 ? g : column;
        }

        return -(_width[box] / 2) + _width[box] / 8 - (HasSingleColumn(box) ? 2 : 1) * (Pen(column) / 2);
    }

    /// <summary>
    /// How wide the program counts the text lists below a box, from the furthest left to the furthest right it measures
    /// them reaching, or null where that isn't known (docs/rendering/lists-and-stacks.md#a-text-list-below).
    /// </summary>
    private int? TextListsSpan(int box)
    {
        int left = int.MaxValue, right = int.MinValue;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (_reachLeft[g] == int.MinValue || _reachRight[g] == int.MinValue)
            {
                return null;
            }

            left = Math.Min(left, _reachLeft[g]);
            right = Math.Max(right, _reachRight[g]);
        }

        return left == int.MaxValue ? null : right - left;
    }

    /// <summary>Whether every group below a box is a text list (style 5).</summary>
    private bool OverTextLists(int box) => (_traits[box] & BoxTraits.OverTextLists) != 0;

    /// <summary>Whether every group below a box is a mirrored text list (style 18).</summary>
    private bool OverMirroredLists(int box) => (_traits[box] & BoxTraits.OverMirroredLists) != 0;

    /// <summary>
    /// Whether what reaches furthest right below a box, at <paramref name="right"/> relative to it, is a column's box
    /// below a text list's rather than a text list's box, at any depth (docs/rendering/lists-and-stacks.md#a-text-list-below).
    /// </summary>
    private bool ColumnBoxReaches(int box, int right, int offset = 0)
    {
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            foreach (int item in BoxesOf(g))
            {
                int at = offset + _centre[item];
                if (!HasGroups(item) || at + _belowRight[item] < right)
                {
                    continue;
                }

                foreach (int below in _chart.Boxes[item].ChildGroups)
                {
                    if (StyleOf(below) != 5)
                    {
                        return true;
                    }
                }

                if (ColumnBoxReaches(item, right, at))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Where a style 9 stack's box over a text list, any but the last, must have its rectangle's left so that the
    /// program's measure of the list keeps the gap and the box's border's whole width from the stack's line, as a
    /// column's line does (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9); int.MinValue for none.
    /// </summary>
    private int TextListPush(int box, int line)
    {
        int push = int.MinValue;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (StyleOf(g) == 5 && _reachLeft[g] != int.MinValue)
            {
                push = Math.Max(push, line + GapOf(GroupOf(box)) + WholeWidth(box) - (_width[box] / 2 + _reachLeft[g]));
            }
        }

        return push;
    }

    /// <summary>
    /// The unit a style 9 stack keeps between a text list's frame and its line: none under a pen of one unit
    /// (docs/rendering/lists-and-stacks.md#a-text-list-below).
    /// </summary>
    private int ListUnit(int group) => Pen(group) < 2 ? 0 : 1;

    /// <summary>How far right of a box's centre its text lists' own boxes reach, not what is below them.</summary>
    private int TextListItemsRight(int box)
    {
        int right = int.MinValue;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            foreach (int item in BoxesOf(g))
            {
                right = Math.Max(right, _centre[item] + OwnBand(item).Right);
            }
        }

        return right;
    }

    /// <summary>
    /// How much nearer than <paramref name="left"/>, relative to a box's centre, its subtree counts on the left in a
    /// stack: a mirrored text list (style 18) reaching furthest left counts its boxes' own border there, as style 5
    /// does on the right, and so does one deeper in its subtree (docs/rendering/lists-and-stacks.md#style-18); 0 otherwise. <paramref name="atOutline"/>: the
    /// reach was measured ⌊o/2⌋ outside the list's boxes, as a style 9 stack's is.
    /// </summary>
    private int MirroredInset(int box, int left, bool atOutline = false)
    {
        if (!OverMirroredLists(box))
        {
            return atOutline ? DeepMirroredInsetAtOutline(box, left) : 0;
        }

        int item = BoxesOf(_chart.Boxes[box].ChildGroups[0])[0];
        if (left == TextListItemsLeft(box) - (atOutline ? SmallerHalf(OwnOuter(item)) : 0))
        {
            return TextListInset(item);
        }

        // A style 18 list further down reaching furthest left counts its boxes' border as well.
        return atOutline ? DeepMirroredInsetAtOutline(box, left) : DeepTextListInset(box, 18, left);
    }

    /// <summary>
    /// Where a text list deeper in a box's subtree than its own groups reaches furthest out, as one directly below
    /// does: the item of a list of <paramref name="style"/> (5 for the right, 18 for the left) whose own band reaches
    /// furthest that way, relative to the box's centre, and whether any other box or the list's line reaches as far;
    /// item −1 when there is none (docs/rendering/lists-and-stacks.md#a-text-list-below).
    /// </summary>
    private (int Item, int Reach, bool Others) DeepTextList(int box, int style)
    {
        bool right = style == 5;
        int item = -1, reach = right ? int.MinValue : int.MaxValue, others = right ? int.MinValue : int.MaxValue;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            foreach (int b in BoxesOf(g))
            {
                Walk(b, _centre[b], depth: 1);
            }
        }

        return (item, reach, right ? others >= reach : others <= reach);

        void Walk(int b, int dx, int depth)
        {
            var own = OwnBand(b);
            int end = dx + (right ? own.Right : own.Left);
            if (depth > 1 && StyleOf(GroupOf(b)) == style)
            {
                if (right ? end > reach : end < reach)
                {
                    item = b;
                    reach = end;
                }
            }
            else
            {
                others = right ? Math.Max(others, end) : Math.Min(others, end);
            }

            foreach (int g in _chart.Boxes[b].ChildGroups)
            {
                foreach (int c in BoxesOf(g))
                {
                    Walk(c, dx + _centre[c], depth + 1);
                }
            }
        }
    }

    /// <summary>
    /// How much nearer than <paramref name="reach"/> a box's subtree counts where a text list of <paramref name="style"/>
    /// deeper in it reaches furthest out alone (see <see cref="DeepTextList"/>); 0 otherwise.
    /// </summary>
    private int DeepTextListInset(int box, int style, int reach) =>
        DeepTextList(box, style) is (int item, int end, false) && item >= 0 && end == reach ? TextListInset(item) : 0;

    /// <summary>How far left of a box's centre its text lists' own boxes reach, not what is below them.</summary>
    private int TextListItemsLeft(int box)
    {
        int left = int.MaxValue;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            foreach (int item in BoxesOf(g))
            {
                left = Math.Min(left, _centre[item] + OwnBand(item).Left);
            }
        }

        return left;
    }

    /// <summary>A box's last group's last box: the lowest of a text list.</summary>
    private int LastTextListBox(int box)
    {
        var below = _chart.Boxes[box].ChildGroups;
        var items = BoxesOf(below[below.Count - 1]);
        return items[items.Count - 1];
    }

    /// <summary>The box in a box's subtree whose rectangle reaches lowest; the first of those that reach as low.</summary>
    private int LowestBox(int box)
    {
        int lowest = box;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            foreach (int b in BoxesOf(g))
            {
                int candidate = LowestBox(b);
                if (_top[candidate] + _height[candidate] > _top[lowest] + _height[lowest])
                {
                    lowest = candidate;
                }
            }
        }

        return lowest;
    }

    /// <summary>
    /// How much nearer than the default border a text list's box counts at its right and bottom in a stack: the
    /// smaller half of its own border's outer width, less one (docs/rendering/lists-and-stacks.md#a-text-list-below).
    /// </summary>
    private int TextListInset(int item) => OwnOuter(item) / 2 - 1;

    /// <summary>
    /// Whether a stacked box's subtree ends in a box, whose reach is measured, rather than in a stack's frame or the
    /// box itself, which are measured at their lines: the next box then stands the smaller, not the larger, half of the
    /// outer width further down (docs/rendering/lists-and-stacks.md).
    /// </summary>
    private bool EndsInBox(int box) =>
        HasGroups(box) && (_traits[box] & BoxTraits.OverOnlyStacks) == 0;

    /// <summary>
    /// Whether a stacked box's subtree ends, at its lowest, in a box, whose reach is measured, rather than in a stack's
    /// frame at any depth or the box itself (docs/rendering/lists-and-stacks.md#down-the-page).
    /// </summary>
    private bool EndsLowInBox(int box) => HasGroups(box) && !EndsInFrame(box);

    /// <summary>
    /// Whether a stack below a box is measured down the page as a box would be, at its frame's reach: below a box in
    /// a column, text list, pairs or a chain of assistants, whose silent position it hangs from
    /// (docs/rendering/lists-and-stacks.md#down-the-page).
    /// </summary>
    private bool StackMeasuredAsBox(int box) =>
        ArrangementOf(GroupOf(box)) is Arrangement.Column or Arrangement.Pairs or Arrangement.Fours or Arrangement.Chain;

    /// <summary>Whether what reaches lowest in a box's subtree is a stack's frame, at any depth.</summary>
    private bool EndsInFrame(int box)
    {
        if (StackMeasuredAsBox(box))
        {
            return false; // a stack below it counts as a box
        }

        var below = _chart.Boxes[box].ChildGroups;
        if ((_traits[box] & BoxTraits.OverOnlyStacks) != 0)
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
                if (_subtreeBottom[b] >= lowest && HasGroups(b) && EndsInFrame(b))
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
        if ((_traits[box] & BoxTraits.OverColumnKnown) == 0)
        {
            var below = _chart.Boxes[box].ChildGroups;
            bool over = false;
            foreach (int g in below)
            {
                over |= IsPlainColumn(g);
            }

            over = over || below.Count == 1 && StyleOf(below[0]) == 0 && BoxesOf(below[0]).Count == 1
                && OverColumn(BoxesOf(below[0])[0]);
            _traits[box] |= BoxTraits.OverColumnKnown | (over ? BoxTraits.OverColumn : 0);
        }

        return (_traits[box] & BoxTraits.OverColumn) != 0;
    }

    /// <summary>Whether a plain column is right below a box, not below a row of one box under it.</summary>
    private bool OverPlainColumn(int box)
    {
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (IsPlainColumn(g))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a box's only group is a plain column of one childless box.</summary>
    private bool HasSingleColumn(int box) => (_traits[box] & BoxTraits.OverLoneLeaf) != 0;

    /// <summary>Whether what hangs below a box reaches right of the box's rectangle.</summary>
    private bool BelowReachesPast(int box) => _belowRight[box] > _width[box] - _width[box] / 2;

    /// <summary>A box's only group, or −1 when it has none or several.</summary>
    private int OnlyGroup(int box)
    {
        var below = _chart.Boxes[box].ChildGroups;
        return below.Count == 1 ? below[0] : -1;
    }

    /// <summary>Whether every box of a group has groups below it.</summary>
    private bool AllHaveGroups(int group)
    {
        foreach (int b in BoxesOf(group))
        {
            if (!HasGroups(b))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Whether a box's only group is a column hung under its centre (styles 12 and 22).</summary>
    private bool OverHungColumn(int box) => OnlyGroup(box) is >= 0 and var g && HangsFromStem(g);

    /// <summary>
    /// <see cref="MirroredInset"/> for a reach measured at the outline, from a style 18 list deeper down reaching
    /// furthest left: its boxes' own border counts wherever the reach is at or beyond its outline there, as where a
    /// hung column's kept space runs past it (docs/rendering/lists-and-stacks.md#style-18).
    /// </summary>
    private int DeepMirroredInsetAtOutline(int box, int left) =>
        DeepTextList(box, 18) is (int deep, int end, false) && deep >= 0 && left <= end - SmallerHalf(OwnOuter(deep)) ? TextListInset(deep) : 0;

    /// <summary>
    /// How far left a stacked box's groups below count as reaching when it is narrowed as wider than them: a staggered
    /// row's outline point among them counts as an outline, ⌊o/2⌋ − 1 beyond the reach it stands for, as it does for the
    /// frame (docs/rendering/lists-and-stacks.md#exceptions).
    /// </summary>
    private int StackedBelowLeft(int box) =>
        _belowPoint[box] == int.MaxValue ? _belowLeft[box] : Math.Min(_belowLeft[box], _belowPoint[box] + OutlineBeyondReach(Outer(box)));

    /// <summary>Whether a box has groups below that lie within its own band (docs/rendering/lists-and-stacks.md#exceptions).</summary>
    private bool GroupsWithin(int box)
    {
        var band = OwnBand(box);
        return HasGroups(box) && StackedBelowLeft(box) >= band.Left && _belowRight[box] <= band.Right;
    }

    /// <summary>
    /// How much narrower a stack's frame is when every box has groups below that lie within its width: the least of
    /// their border's whole width and the room their groups leave them on either side; 0 when any box has none, or
    /// has a column or text list below. With <paramref name="skipColumns"/> a box over a column doesn't count, and
    /// with <paramref name="skipNines"/> nor does one over a style 9 stack (docs/rendering/lists-and-stacks.md#exceptions).
    /// </summary>
    private int WithinBoxes(List<int> boxes, bool skipColumns = false, bool skipNines = false)
    {
        int narrower = int.MaxValue;
        foreach (int b in boxes)
        {
            if (skipColumns && OverColumn(b) || skipNines && OverNine(b))
            {
                continue;
            }

            var band = OwnBand(b);
            int belowLeft = StackedBelowLeft(b);
            if (!HasGroupsOutside(b) || OverPlainColumn(b) || belowLeft < band.Left || _belowRight[b] > band.Right)
            {
                return 0;
            }

            narrower = Math.Min(narrower, Math.Min(WholeWidth(b), Math.Min(belowLeft - band.Left, band.Right - _belowRight[b])));
        }

        return narrower;
    }

    /// <summary>Whether a style 9 stack hangs below a box.</summary>
    private bool OverNine(int box)
    {
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (StyleOf(g) == 9)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// A box's own band, but a stacked box with groups below that lie within its width counts its border's whole
    /// width narrower in all, or as much narrower as the room its groups leave it if that is less, the smaller half
    /// on the left; and half its shadow's room on the left narrower again, the larger half on the right. That narrows
    /// its frame (docs/rendering/lists-and-stacks.md#exceptions). With <paramref name="narrowing"/>, it counts that
    /// much narrower each side instead, whether or not its groups reach past it: as when every box is over a column.
    /// </summary>
    private Band StackedBand(int box, int narrowing = -1)
    {
        var band = OwnBand(box);
        int group = GroupOf(box);
        if (!IsStacked(box) || !(IsPlainStack(group) || narrowing < 0 && IsEnclosed(group)) || !HasGroups(box))
        {
            return band;
        }

        int left = narrowing, right = narrowing;
        if (narrowing < 0)
        {
            if (StackedBelowLeft(box) < band.Left || _belowRight[box] > band.Right)
            {
                return band; // its groups below reach past it
            }

            int narrower = Math.Min(WholeWidth(box), Math.Min(StackedBelowLeft(box) - band.Left, band.Right - _belowRight[box]));
            left = narrower / 2;
            right = narrower - narrower / 2;
        }

        int shadow = ShadowOf(box).Left;
        return new Band(band.Top, band.Bottom, band.Left + left + shadow / 2, band.Right - right - (shadow - shadow / 2));
    }

    // ----- down the page -------------------------------------------------------------------------------------------

    /// <summary>
    /// A stack (style 6): its frame's top line is where a row's outlines would start; the first box's rectangle
    /// starts the border's whole width less ⌊o/2⌋ below it; the frame's bottom line is the whole width below the last
    /// subtree. Returns the stack's lowest reach (docs/rendering/lists-and-stacks.md#down-the-page).
    /// </summary>
    private int PlaceStackVertically(int group, int line)
    {
        var boxes = Placed(group);
        int o = Outer(boxes[0]), whole = WholeWidth(boxes[0]);
        var shadow = ShadowOf(boxes[0]);
        // The frame stands its shadow's room lower, as a box would.
        int frame = line + SpacingOf(group).LineToBoxGap + o / 2 + shadow.Top;
        int bottom = PlaceStackedBoxes(boxes, o, frame + whole - o / 2);
        _frameTop[group] = frame;
        _frameBottom[group] = bottom + whole;
        // The frame's shadow below it counts in the stack's lowest reach. Below a box in a column, text list or pairs,
        // the stack counts to its frame's reach, as a box would: a unit lower for a hairline
        // (docs/rendering/lists-and-stacks.md#down-the-page).
        int parentBox = ParentOf(group);
        int asBox = parentBox >= 0 && StackMeasuredAsBox(parentBox) ? HairlineUnit(o) : 0;
        return Math.Max(_frameBottom[group] + shadow.Bottom + asBox, PlaceSilent(group, _frameBottom[group] + LargerHalf(o))); // the frame's outline, as a box's lines start
    }

    /// <summary>
    /// A group its parent's box encloses (the Org Plus style 19): a stack whose first box starts 2 below the parent's
    /// own rectangle, with no frame of its own. Returns where the parent's rectangle then ends: the stack's lowest reach
    /// grown back by the larger half of the boxes' border's outer width (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
    /// </summary>
    private int PlaceEnclosedVertically(int group, int divider)
    {
        var boxes = Placed(group);
        int o = Outer(boxes[0]);
        return PlaceStackedBoxes(boxes, o, divider + 2) + LargerHalf(o);
    }

    /// <summary>
    /// Places a stack's boxes down the page, the first from <paramref name="firstTop"/>, and returns where the last
    /// subtree ends, as the frame measures it (docs/rendering/lists-and-stacks.md#down-the-page):
    /// <list type="bullet">
    /// <item>each box's rectangle starts ⌊o/2⌋ below where it is placed from, as it counts shrunk; a box drawn with its
    /// border, enclosing a group, that border's reach lower;</item>
    /// <item>each further box is placed the vertical gap below the subtree above, and the larger half of o further;
    /// the smaller half when that subtree ends in a box, which is measured at its outline, one short of its reach
    /// for a hairline;</item>
    /// <item>the last subtree is measured at its outline too when it ends in a box.</item>
    /// </list>
    /// </summary>
    private int PlaceStackedBoxes(List<int> boxes, int o, int firstTop)
    {
        int from = firstTop, bottom = 0, below = o;
        bool endsInBox = false;
        foreach (int b in boxes)
        {
            _top[b] = from + o / 2 + Reach(b).Top;
            bottom = PlaceBoxSubtree(b);
            bool lists = OverTextLists(b) || OverMirroredLists(b);
            if (lists && _chart.Boxes[LastTextListBox(b)].ChildGroups.Count == 0)
            {
                // A text list below, of either style, counts its boxes' own border at its bottom, unless something
                // hangs below its last box (docs/rendering/lists-and-stacks.md#a-text-list-below); so does one further
                // down that reaches lowest.
                bottom -= TextListInset(LastTextListBox(b));
            }
            else if (!lists && HasGroups(b) && LowestBox(b) is int lowest && lowest != b && IsTextListStyle(StyleOf(GroupOf(lowest)))
                && _chart.Boxes[lowest].ChildGroups.Count == 0)
            {
                bottom -= TextListInset(lowest);
            }

            endsInBox = EndsLowInBox(b);
            // Below a text list with something hanging from its last box, the larger half of the lowest box's border
            // instead.
            below = lists && _chart.Boxes[LastTextListBox(b)].ChildGroups.Count > 0 ? Outer(LowestBox(b)) : o;
            from = bottom + SpacingOf(GroupOf(b)).VerticalGap + LargerHalf(below) - (endsInBox ? HairlineUnit(below) : 0);
        }

        return bottom + LargerHalf(below) - LargerHalf(o) - (endsInBox ? HairlineUnit(below) : 0);
    }

    // ----- across --------------------------------------------------------------------------------------------------

    /// <summary>
    /// A stack, with any silent position under the parent's centre: the assistant styles 28 and 33 hang the parent's
    /// other groups from below the frame or the parent's box (docs/rendering/assistants-and-co-managers.md#other-assistant-styles).
    /// </summary>
    private Contour PlaceStackAndSilent(int group, int parent, Contour[] shapes)
    {
        var shape = PlaceStack(group, parent, shapes);
        var all = BoxesOf(group);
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

    /// <summary>What a stack's layout across turns on: its style, and what its boxes are over.</summary>
    private readonly struct StackRules
    {
        public StackRules(int group, int outer, bool plain, bool listed, bool leftOfLine, bool overColumns, bool overTextLists, bool listsPast, int narrowing, bool mixed)
        {
            Narrowing = narrowing;
            Mixed = mixed;
            Group = group;
            Outer = outer;
            Plain = plain;
            Listed = listed;
            LeftOfLine = leftOfLine;
            OverColumns = overColumns;
            OverTextLists = overTextLists;
            ListsPast = listsPast;
        }

        public int Group { get; }

        /// <summary>The first box's border's outer width o, which the frame is drawn with.</summary>
        public int Outer { get; }

        /// <summary>A stack under its parent's centre in a frame of its own: style 6, or a top-level 19.</summary>
        public bool Plain { get; }

        /// <summary>A stack beside a column's line: styles 7 and 9.</summary>
        public bool Listed { get; }

        /// <summary>A listed stack left of its line: style 7.</summary>
        public bool LeftOfLine { get; }

        /// <summary>Every box is over a column or text list (docs/rendering/lists-and-stacks.md#exceptions).</summary>
        public bool OverColumns { get; }

        /// <summary>
        /// When <see cref="OverColumns"/>, how much narrower in all each box and its groups count: the border's whole
        /// width, or, when some boxes are instead wider than their groups, the least room those groups leave them.
        /// </summary>
        public int Narrowing { get; }

        /// <summary>Some boxes are over columns or text lists and the rest wider than their groups below.</summary>
        public bool Mixed { get; }

        /// <summary>Every box's groups are all text lists.</summary>
        public bool OverTextLists { get; }

        /// <summary>A listed stack whose every box is over text lists reaching past it.</summary>
        public bool ListsPast { get; }
    }

    /// <summary>How far a stacked box's subtree counts as reaching, relative to the box's centre.</summary>
    private struct StackedSubtree
    {
        /// <summary>What the frame is sized round.</summary>
        public int Left, Right;

        /// <summary>What the box is centred in the frame by.</summary>
        public int PlaceLeft, PlaceRight;

        /// <summary>Style 9 over text lists: how far inside the box's rectangle the frame's left line may go.</summary>
        public int ListInside;

        /// <summary>How much nearer <see cref="Left"/> is than the subtree's reach: a mirrored text list's own border.</summary>
        public int Inset;
    }

    /// <summary>A stack's width as its frame is sized, and where it stands relative to the parent's centre.</summary>
    private struct StackSpan
    {
        /// <summary>Where the width starts.</summary>
        public int Left;

        /// <summary>The width: the furthest any subtree reaches left of its box's rectangle's left, plus the furthest right.</summary>
        public int Width;

        public int ReachLeft, ReachRight;

        /// <summary>How far outside the width the frame's left and right lines are.</summary>
        public int MarginLeft, MarginRight;

        /// <summary>How far the frame moves from there, and how much further its boxes move than it.</summary>
        public int Shift, BoxShift;

        /// <summary>Whether the frame's left line goes with the boxes: a style 9 subtree reaches further left than its box.</summary>
        public bool LeftWithBoxes;

        /// <summary>How far the frame's left line follows the boxes where a subtree reaches left of their own band but not of their rectangles.</summary>
        public int FrameFollow;
    }

    /// <summary>
    /// A stack (styles 6, 7, 9, 19 and 28): the frame is sized with the boxes' rectangles lined up on the left, as
    /// wide as the furthest any subtree reaches left of its box's rectangle plus the furthest any reaches right of it.
    /// Each subtree is centred in that width, so the frame is wider than the widest subtree when one reaches furthest
    /// left and another furthest right; the parent is over its middle; the frame's lines are the border's whole width
    /// outside it. Boxes beside the stack are packed against its frame's lines (docs/rendering/lists-and-stacks.md#across).
    /// </summary>
    private Contour PlaceStack(int group, int parent, Contour[] shapes)
    {
        var boxes = Placed(group); // a silent position comes last, so the shapes line up
        if (_levelFloor == null && parent >= 0 && IsEnclosed(group))
        {
            // The program first measures an enclosure before its boxes share their width, and gives that width to the
            // levels above (docs/rendering/box-size.md#stacked-boxes).
            var (shadowLeft, _, _, _) = ShadowOf(parent);
            var (l, r) = MeasuredStack(boxes, shapes, -(_width[boxes[0]] / 2) + WholeWidth(parent) + shadowLeft);
            _firstWidth[parent] = StyleOf(group) != 33 || _chart.Groups[group].IsAssistant ? Math.Max(_width[parent], r - l)
                : StyleOf(GroupOf(parent)) is 6 or 7 or 9 ? Math.Max(_width[parent], r - l - 2 * WholeWidth(parent))
                : _width[parent];
        }

        ShareStackWidth(boxes, shapes);

        bool listed = IsListStack(group), allColumns = true, allTextLists = true, allListsPast = true, allHung = true;
        bool columnsOrWithin = true, anyColumn = false;
        foreach (int b in boxes)
        {
            // A box wider than its groups below counts with boxes over columns as one over a column, when another is.
            bool column = OverColumn(b) || parent >= 0 && Encloses(b);
            anyColumn |= column;
            columnsOrWithin &= column || HasGroupsOutside(b) && !OverPlainColumn(b) && GroupsWithin(b);
            // Under a box, a box enclosing a group counts as one over a column: the program measures the stack
            // (docs/rendering/lists-and-stacks.md#across).
            allColumns &= OverColumn(b) || parent >= 0 && Encloses(b);
            allTextLists &= OverTextLists(b);
            allListsPast &= OverTextLists(b) && BelowReachesPast(b);
            allHung &= OverHungColumn(b);
        }

        int o = Outer(boxes[0]), hairline = HairlineUnit(o), style = StyleOf(group);
        bool mixed = !allColumns && anyColumn && columnsOrWithin && IsPlainStack(group);
        var stack = new StackRules(group, o, IsPlainStack(group), listed, BoxesLeftOfLine(group), allColumns || mixed, allTextLists, listed && allListsPast, mixed ? WithinBoxes(boxes, skipColumns: true) : WholeWidth(boxes[0]), mixed);

        // The width, and what sets its right side.
        var subtrees = _work.StackedSubtrees(boxes.Count);
        var span = new StackSpan { ReachLeft = int.MinValue, ReachRight = int.MinValue };
        bool rightAtOutline = false, rightIsBox = false;
        int placedRight = int.MinValue;
        for (int i = 0; i < boxes.Count; i++)
        {
            int rectLeft = StackRectLeft(stack, boxes[i]);
            var subtree = subtrees[i] = MeasureStacked(stack, boxes[i], shapes[i]);
            placedRight = Math.Max(placedRight, subtree.PlaceRight - rectLeft);
            span.ReachLeft = Math.Max(span.ReachLeft, rectLeft - subtree.Left);
            if (subtree.Right - rectLeft > span.ReachRight)
            {
                span.ReachRight = subtree.Right - rectLeft;
                rightAtOutline = RightMeasuredAtOutline(stack, boxes[i], shapes[i], subtree.Right);
                rightIsBox = subtree.Right <= OwnBand(boxes[i]).Right;
            }
        }

        // The program measures the subtrees' right side at their outlines, which for a hairline is one short of the
        // reach the packing uses (docs/rendering/reach.md).
        span.Width = span.ReachLeft + span.ReachRight - (rightAtOutline ? hairline : 0);

        if (!listed)
        {
            // The parent goes over the middle of the reaches, rounded as if a hairline's were one wider; the frame's
            // own shadow counts in that middle (docs/rendering/lists-and-stacks.md#across). A hairline adds nothing
            // when every box has a column below, as the boxes were narrowed already, nor when the right is measured at
            // a subtree's outline, as a text list's is (docs/rendering/lists-and-stacks.md#exceptions). A listed stack
            // stands by its line instead.
            var (shadowLeft, _, shadowRight, _) = IsEnclosed(group) ? (0, 0, 0, 0) : ShadowOf(boxes[0]);
            bool noHairlineHalf = allColumns || allHung && !rightIsBox || rightAtOutline;
            span.Left = -((span.ReachLeft + span.ReachRight + (noHairlineHalf ? 0 : hairline) + shadowRight - shadowLeft) / 2);
        }

        // The frame is the border's whole width outside that. Styles 7 and 9 line their boxes up instead: when every
        // box has a column below, a style 9 frame's left line is ⌊o/2⌋ nearer, and a style 7 frame's is at the boxes'
        // reach (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9). Stacked assistants (style 28) stand a
        // further whole width inside their frame (docs/rendering/assistants-and-co-managers.md#other-assistant-styles).
        int whole = WholeWidth(boxes[0]);
        // Only a column or text list right below each box counts so, not one below a row of one box under it; in style
        // 7, so does a style 9 stack.
        bool directly = true;
        foreach (int b in boxes)
        {
            bool over = false;
            foreach (int g in _chart.Boxes[b].ChildGroups)
            {
                over |= IsPlainColumn(g) || stack.LeftOfLine && StyleOf(g) == 9;
            }

            directly &= over;
        }

        span.MarginLeft = (directly && listed ? (stack.LeftOfLine ? 0 : whole - o / 2) : whole) + (style == 28 ? whole : 0);
        span.MarginRight = listed ? whole : span.MarginLeft;
        if (listed && stack.LeftOfLine && parent >= 0 && !directly)
        {
            // A style 7 stack whose every box is wider than its groups below has its frame's left line as much nearer
            // as a style 6 frame's would be in all; its boxes and right line keep their place. A box over a style 9
            // stack doesn't count, and nothing narrows it when every box has a column or style 9 stack right below,
            // whose frame is at the boxes' reach already (docs/rendering/lists-and-stacks.md#exceptions).
            span.MarginLeft -= WithinBoxes(boxes, skipNines: true);
        }

        if (listed)
        {
            StandBesideLine(stack, parent, boxes, shapes, subtrees, ref span);
        }

        int measuredLeft = 0, measuredRight = 0;
        if (!listed && IsEnclosed(group))
        {
            // The program measures the enclosure from each box's subtree: from the furthest any reaches left, or the
            // boxes' rectangles W inside the parent's border and its shadow's room, to the furthest any reaches right.
            // The parent's outline is where the frame would be, if that is wider than its own; the stack is centred in
            // it (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
            var (shadowLeft, _, _, _) = ShadowOf(parent);
            int floor = -(_width[boxes[0]] / 2) + WholeWidth(parent) + shadowLeft;
            var (l, r) = MeasuredStack(boxes, shapes, floor);
            int width = Math.Max(_width[parent], r - l);
            // The divider's frame: the enclosure, W each side, less how far the boxes' subtrees reach past the floor,
            // a box without groups by its rectangle (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
            int reach = int.MaxValue;
            for (int i = 0; i < boxes.Count; i++)
            {
                // A box enclosing a group of its own counts by its rectangle.
                int move = _width[boxes[i]] / 2 - _width[boxes[0]] / 2;
                reach = Math.Min(reach, move + (Encloses(boxes[i]) ? -(Math.Max(_width[boxes[i]], _enclosureWidth[boxes[i]]) / 2) : EnclosedSubtree(boxes[i], shapes[i]).Reach));
            }

            int k = Math.Max(0, floor - shadowLeft - reach);
            _dividerReach[parent] = k;
            _dividerFrame[parent] = Math.Max(_width[parent] + WholeWidth(parent), r - l + 2 * WholeWidth(parent) - k);
            // The parent's rectangle runs across the hairline: its own width widened by how far the boxes' subtrees
            // reach left past their rectangles, k − W (docs/rendering/lists-and-stacks.md#across-1).
            width = Math.Max(width, _width[parent] + k - WholeWidth(parent));
            span.Shift = -(width / 2) + (width - (r - l)) / 2 - l;
            if (style == 33 && !_chart.Groups[group].IsAssistant)
            {
                // A style 33 enclosure of boxes other than assistants hangs round its parent's own rectangle, which alone
                // is placed and spaced; a box of a style 6, 7 or 9 stack is widened to the boxes it encloses, not their margins
                // (docs/rendering/lists-and-stacks.md#style-33).
                _enclosureWidth[parent] = width;
                if (StyleOf(GroupOf(parent)) is 6 or 7 or 9)
                {
                    _width[parent] = Math.Max(_width[parent], r - l - 2 * WholeWidth(parent));
                }
            }
            else
            {
                _width[parent] = width;
            }

            _enclosedWidth[parent] = r - l;
            measuredLeft = l;
            measuredRight = r;
        }

        // A box enclosing a group reaches beyond its rectangle where a stacked box falls short of it: in styles 7 and
        // 9 the boxes line up by their reach on the side away from the line, the furthest reaching where the
        // rectangles would be, an encloser's less its border's whole width, as it stands that much further out. Style 7
        // measures it as on the left, mirrored, so a hairline's right side, a unit short, counts in full
        // (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
        int furthest = int.MinValue;
        for (int i = 0; listed && i < boxes.Count; i++)
        {
            furthest = Math.Max(furthest, Reach(boxes[i]).Left - OuterEdgeLead(stack, boxes[i]));
        }

        // A plain stack whose boxes all have a column or a text list below, or any of whose boxes has a style 9 stack
        // below, is sized and centred by the program's measure of each box's subtree, as an enclosed stack is, where that
        // measure is known (docs/rendering/lists-and-stacks.md#exceptions).
        bool overNine = false;
        foreach (int b in boxes)
        {
            var below = _chart.Boxes[b].ChildGroups;
            overNine |= below.Count == 1 && StyleOf(below[0]) == 9;
        }

        bool measured = stack.Plain && (allColumns || overNine) && !IsEnclosed(group);
        for (int i = 0; measured && i < boxes.Count; i++)
        {
            measured = !OverTextLists(boxes[i]) || TextListsSpan(boxes[i]) is int;
        }

        if (measured)
        {
            // The group is the measure and W each side, its middle under the parent, the odd unit right; the frame's
            // lines are ⌊o/2⌋ inside it.
            (measuredLeft, measuredRight) = MeasuredStack(boxes, shapes, -(_width[boxes[0]] / 2) + whole);
            int groupWidth = measuredRight - measuredLeft + 2 * whole;
            span.Left = -(groupWidth / 2) + o / 2 + span.MarginLeft - span.Shift;
            span.Width = groupWidth - o - span.MarginLeft - span.MarginRight - span.BoxShift;
        }

        var shape = _work.NewContour();
        for (int i = 0; i < boxes.Count; i++)
        {
            int b = boxes[i], centre;
            if (listed)
            {
                // In styles 7 and 9 the boxes' rectangles stay lined up, as the frame was sized. Style 7 stands its
                // boxes off its line as if the frame weren't narrowed beside a style 22 column; nothing else narrows
                // a listed frame without its boxes (docs/rendering/lists-and-stacks.md#exceptions).
                centre = span.Left + span.ReachLeft + _width[b] / 2 + span.BoxShift + span.ReachRight - placedRight
                    + (stack.LeftOfLine ? furthest - Reach(b).Left : Reach(b).Left - furthest + ChainLead(b));
            }
            else if (IsEnclosed(group))
            {
                // The program places each box's rectangle in the group from k left of the divider's frame to the
                // frame's right, F: −k + x + (F + k − R − x)/2 from the frame's left, halves toward zero, with R how far
                // the box's subtree reaches right of its rectangle's left and x the larger of how far it reaches left
                // of it and the frame's margin, each + the box's W and its shadow's room; the group counts the parent's
                // shadow's room on each side (docs/rendering/lists-and-stacks.md#across-1).
                var extent = EnclosedSubtree(b, shapes[i]);
                int k = _dividerReach[parent], frame = _dividerFrame[parent], half = _width[b] / 2, own = WholeWidth(b);
                var (shadowLeft, _, shadowRight, _) = ShadowOf(parent);
                var (boxShadowLeft, _, boxShadowRight, _) = ShadowOf(b);
                int right = extent.Right + half + own + boxShadowRight;
                int left = Math.Max(-half - extent.Reach + own + boxShadowLeft, WholeWidth(parent) + shadowLeft);
                int groupLeft = k + shadowLeft, groupRight = frame + shadowRight;
                if (HasChain(b))
                {
                    // A box with a chain stands with its row's first rectangle where the rectangles line up, as in a
                    // stack of its own (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
                    int lineUp = WholeWidth(parent) + shadowLeft;
                    for (int j = 0; j < boxes.Count; j++)
                    {
                        int bj = boxes[j];
                        var e = EnclosedSubtree(bj, shapes[j]);
                        lineUp = Math.Max(lineUp, StackRectLeft(stack, bj) - e.Reach + WholeWidth(bj) + ShadowOf(bj).Left);
                    }

                    centre = -FloorHalf(frame - k) - groupLeft + lineUp - StackRectLeft(stack, b) - span.Shift;
                }
                else
                {
                    centre = -FloorHalf(frame - k) - groupLeft + left + (groupRight + groupLeft - right - left) / 2 + half - span.Shift;
                }
            }
            else if (measured)
            {
                // The measure's middle is under the parent, the odd unit right, and each box is centred in it by its
                // subtree, halves rounded toward zero.
                var extent = EnclosedSubtree(b, shapes[i]);
                centre = -((measuredRight - measuredLeft) / 2) - span.Shift
                    + (measuredRight - measuredLeft - (extent.Right - extent.Left)) / 2 - extent.Left;
            }
            else
            {
                // A hairline's subtree ending in boxes, an enclosure's too, is measured at its outline, and, when every box has a column
                // below, a column of one box (not a text list) a unit narrower than its reach under a border without a
                // gap and inner line: either's odd half goes right, where others' go left
                // (docs/rendering/lists-and-stacks.md#exceptions).
                int width = subtrees[i].PlaceRight - subtrees[i].PlaceLeft - (EndsInBox(b) && (!GroupsWithin(b) || Encloses(b)) ? hairline : 0)
                    - (allColumns && HasSingleColumn(b) && !OverTextLists(b) && WholeWidth(b) == o ? 1 : 0);
                // A box with a chain stands with its row's first rectangle where the rectangles line up, not centred
                // (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
                centre = !listed && HasChain(b) ? span.Left + span.ReachLeft - StackRectLeft(stack, b)
                    : span.Left + (span.Width - width) / 2 - subtrees[i].PlaceLeft;
            }

            _centre[b] = centre + span.Shift;
            shape.AddAll(shapes[i], _centre[b]);
        }

        if (IsEnclosed(group))
        {
            return shape; // the parent's own band, added next, covers it
        }

        if (parent < 0 && !listed)
        {
            // A top-level stack's stem, which the program saves as the anchor, is where a parent would stand: over the
            // middle of its frame and the frame's shadow (docs/rendering/page.md#the-saved-anchor).
            _rootStem = 0;
        }

        _frameLeft[group] = span.Left - span.MarginLeft + span.Shift + (span.LeftWithBoxes ? span.BoxShift : 0) + span.FrameFollow;
        _frameRight[group] = span.Left + span.Width + span.MarginRight + span.Shift + span.BoxShift; // a single style 9 box takes the far side along
        if (listed)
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

        if (parent >= 0 && listed && stack.LeftOfLine)
        {
            // A style 7 frame's left line is also W − ⌊o/2⌋ left of how far a style 9 stack below any of its boxes
            // reaches, as a style 9 frame's is (docs/rendering/lists-and-stacks.md#a-style-9-stack-below).
            foreach (int b in boxes)
            {
                foreach (int g in _chart.Boxes[b].ChildGroups)
                {
                    if (StyleOf(g) == 9 && _reachLeft[g] != int.MinValue)
                    {
                        _frameLeft[group] = Math.Min(_frameLeft[group], _centre[b] + _reachLeft[g] - whole + o / 2);
                    }
                }
            }
        }

        if (parent < 0 && listed)
        {
            // At the top, a style 7 or 9 frame's left line is as far left as W − ⌊o/2⌋ left of the program's count of how
            // far the groups below its boxes reach, as with more boxes below a box (docs/rendering/lists-and-stacks.md#a-style-9-stack-below).
            foreach (int b in boxes)
            {
                foreach (int g in _chart.Boxes[b].ChildGroups)
                {
                    if (!IsEnclosed(g) && TopGroupReach(g) is int at)
                    {
                        _frameLeft[group] = Math.Min(_frameLeft[group], _centre[b] + at - whole + o / 2);
                    }
                }
            }
        }

        bool besideLine = parent >= 0 && stack.Listed && !stack.LeftOfLine;
        if (parent >= 0 && (stack.Plain || besideLine))
        {
            // The program counts a stack below a box as reaching W beyond the furthest its boxes' subtrees reach right
            // (docs/rendering/lists-and-stacks.md#exceptions).
            int stackRight = int.MinValue;
            for (int i = 0; i < boxes.Count; i++)
            {
                stackRight = Math.Max(stackRight, _centre[boxes[i]] + EnclosedSubtree(boxes[i], shapes[i]).Right);
            }

            _reachRight[group] = stackRight + whole;
            if (stack.Plain)
            {
                // And reaching left W beyond the furthest its boxes reach, each by its rectangle or the measure of what
                // is below it (docs/rendering/columns.md#how-far-a-column-reaches).
                int stackLeft = int.MaxValue;
                foreach (int b in boxes)
                {
                    int left = _centre[b] - _width[b] / 2;
                    foreach (int g in _chart.Boxes[b].ChildGroups)
                    {
                        left = !IsEnclosed(g) && _reachLeft[g] != int.MinValue ? Math.Min(left, _centre[b] + _reachLeft[g]) : left;
                    }

                    stackLeft = Math.Min(stackLeft, left);
                }

                _reachLeft[group] = stackLeft - whole;
            }
            if (measured)
            {
                // A stack sized by the program's measure reaches to its frame's outer edge.
                _reachRight[group] = _frameRight[group] + o / 2;
            }
        }

        if (besideLine)
        {
            MeasureBesideLine(group, boxes, shapes, o, whole);
        }

        AddFrame(shape, stack, parent, boxes[0]);
        return shape;
    }

    /// <summary>
    /// How far a style 9 stack's boxes, their rectangles' left at <paramref name="rect"/>, must move right for every box
    /// but the last to keep a style 9 stack below it the gap and the box's W from the line
    /// (docs/rendering/lists-and-stacks.md#a-style-9-stack-below).
    /// </summary>
    private int NinePush(List<int> boxes, int line, int gap, int rect)
    {
        int push = int.MinValue;
        for (int i = 0; i < boxes.Count - 1; i++)
        {
            int b = boxes[i];
            foreach (int g in _chart.Boxes[b].ChildGroups)
            {
                if (StyleOf(g) == 9 && _reachLeft[g] != int.MinValue)
                {
                    push = Math.Max(push, line + gap + WholeWidth(b) - (rect + _width[b] / 2 + _reachLeft[g]));
                }
            }
        }

        return push;
    }

    /// <summary>
    /// How far a style 9 stack below a box reaches left, as the program counts it, and where its frame's left line is
    /// when its boxes have groups below (docs/rendering/lists-and-stacks.md#a-style-9-stack-below). The reach is the
    /// boxes' rectangles' left less the gap and, when more, ⌊p/2⌋ + W + how far any box's subtree reaches left of its
    /// rectangle (nothing for a box without groups below).
    /// </summary>
    private void MeasureBesideLine(int group, List<int> boxes, Contour[] shapes, int o, int whole)
    {
        int gap = GapOf(group), halfPen = Pen(group) / 2, reach = int.MaxValue;
        for (int i = 0; i < boxes.Count; i++)
        {
            int b = boxes[i], rect = _centre[b] - _width[b] / 2;
            int below = HasGroups(b) ? EnclosedSubtree(b, shapes[i]).Reach : 0;
            int beyond = HasGroups(b) ? rect - (_centre[b] + below + MirroredInset(b, below, atOutline: true)) : 0;
            reach = Math.Min(reach, rect - gap - Math.Max(0, halfPen + whole + beyond));
        }

        _reachLeft[group] = reach;
        if (boxes.Count == 1)
        {
            // A single box with groups below has its frame's left line the gap, ⌊p/2⌋ and ⌊o/2⌋ right of that reach.
            if (HasGroups(boxes[0]))
            {
                _frameLeft[group] = reach + gap + halfPen + o / 2;
            }

            return;
        }

        // With more boxes, the frame's left line is W − ⌊o/2⌋ left of the furthest the groups below any box reach left,
        // where the program's count of that reach is known.
        foreach (int b in boxes)
        {
            foreach (int g in _chart.Boxes[b].ChildGroups)
            {
                if (_reachLeft[g] != int.MinValue)
                {
                    _frameLeft[group] = Math.Min(_frameLeft[group], _centre[b] + _reachLeft[g] - whole + o / 2);
                }
            }
        }
    }

    /// <summary>
    /// The program's measure of a stack across, relative to its boxes' centres: from the furthest any box's subtree
    /// reaches left, or `floor` if that is further left, to the furthest any reaches right
    /// (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
    /// </summary>
    private (int Left, int Right) MeasuredStack(List<int> boxes, Contour[] shapes, int floor)
    {
        int left = floor, right = int.MinValue;
        for (int i = 0; i < boxes.Count; i++)
        {
            // The boxes' rectangles line up on the left, a chain's row by its first (docs/rendering/lists-and-stacks.md#across-1,
            // docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
            var extent = EnclosedSubtree(boxes[i], shapes[i]);
            int shift = _width[boxes[i]] / 2 - _width[boxes[0]] / 2 + (HasChain(boxes[i]) ? ChainLead(boxes[i]) : 0);
            if (Encloses(boxes[i]))
            {
                // A box enclosing a group of its own counts from its rectangle's left, its enclosure's margins both
                // past its right (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
                var (shadowLeft, _, _, _) = ShadowOf(boxes[i]);
                shift += WholeWidth(boxes[i]) + shadowLeft;
                left = Math.Min(left, extent.Reach + shift + EncloserFallsShort(boxes[i]));
                right = Math.Max(right, extent.Right + shift);
                continue;
            }

            left = Math.Min(left, extent.Reach + shift);
            right = Math.Max(right, extent.Right + shift);
        }

        return (left, right);
    }

    /// <summary>
    /// How much less than W a box enclosing a group counts as reaching left of its rectangle: the program counts its
    /// subtree as its frame, from k left of it to F, with the box's middle ⌊(F − k)/2⌋ along, so the rectangle, W
    /// outside the box each side, stands ⌊(w + 2W)/2⌋ − k − ⌊(F − k)/2⌋ outside it on the left
    /// (docs/rendering/lists-and-stacks.md#across-1). A style 33 encloser counts by its enclosure already.
    /// </summary>
    private int EncloserFallsShort(int box)
    {
        int frame = _dividerFrame[box], k = _dividerReach[box];
        return frame > 0 && _enclosureWidth[box] == 0 ? _width[box] / 2 + WholeWidth(box) - k - FloorHalf(frame - k) : 0;
    }

    /// <summary>
    /// How far an enclosed stack's box counts as reaching, relative to its centre, as the program measures it
    /// (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19): its rectangle, widened by its border's whole
    /// width and its shadow's room where it encloses a group of its own; the groups below it, a text list or a column
    /// by the reach the program counts for it and others ⌊o/2⌋ beyond their own; and a staggered row's outline point
    /// a unit beyond it. Reach is how far its subtree reaches left, not counting a rectangle the groups below don't
    /// reach past.
    /// </summary>
    private (int Left, int Right, int Reach) EnclosedSubtree(int box, Contour shape)
    {
        int left = -(_width[box] / 2), right = left + _width[box], reach = int.MaxValue;
        if (_enclosureWidth[box] > 0)
        {
            // A style 33 encloser counts by its enclosure, centred on it (docs/rendering/lists-and-stacks.md#style-33).
            left = -(_enclosureWidth[box] / 2);
            right = left + _enclosureWidth[box];
        }

        if (Encloses(box))
        {
            var (shadowLeft, _, shadowRight, _) = ShadowOf(box);
            left -= WholeWidth(box) + shadowLeft;
            right += WholeWidth(box) + shadowRight;
            reach = left;
        }

        var below = _chart.Boxes[box].ChildGroups;
        if (below.Count == 0)
        {
            return (left, right, Math.Min(reach, left));
        }

        int half = Outer(box) / 2, groupsLeft = int.MaxValue, groupsRight = int.MinValue;
        foreach (int g in below)
        {
            if (IsEnclosed(g))
            {
                continue;
            }

            bool measured = ArrangementOf(g) is not (Arrangement.Row or Arrangement.Pairs or Arrangement.Fours) && !IsPlainStack(g);
            groupsLeft = Math.Min(groupsLeft, measured && _reachLeft[g] != int.MinValue ? _reachLeft[g] : _belowLeft[box] - half
                + (OverMirroredLists(box) ? MirroredInset(box, _belowLeft[box]) : DeepTextListInset(box, 18, _belowLeft[box])));
            groupsRight = Math.Max(groupsRight, measured && _reachRight[g] != int.MinValue ? _reachRight[g] : _belowRight[box] + (IsPlainStack(g) && IsEnclosed(GroupOf(box)) ? (Outer(box) + 1) / 2 : half) - DeepTextListInset(box, 5, _belowRight[box]));
        }

        if (shape.PointLeft != int.MaxValue)
        {
            groupsLeft = Math.Min(groupsLeft, shape.PointLeft - 1);
        }

        reach = Math.Min(reach, groupsLeft);
        return (Math.Min(left, reach), Math.Max(right, groupsRight), reach);
    }

    /// <summary>
    /// The boxes of a stack share a width, which a box enclosing a group may have widened
    /// (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
    /// </summary>
    private void ShareStackWidth(List<int> boxes, Contour[] shapes)
    {
        int shared = 0;
        foreach (int b in boxes)
        {
            shared = Math.Max(shared, _width[b]);
        }

        for (int i = 0; i < boxes.Count; i++)
        {
            if (_width[boxes[i]] < shared)
            {
                // A group it encloses stays centred from its left, rounded down (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
                foreach (int g in _chart.Boxes[boxes[i]].ChildGroups)
                {
                    if (IsEnclosed(g))
                    {
                        int inner = _enclosedWidth[boxes[i]], old = _width[boxes[i]];
                        int delta = (shared - inner) / 2 - shared / 2 - ((old - inner) / 2 - old / 2);
                        foreach (int c in BoxesOf(g))
                        {
                            _centre[c] += delta;
                        }
                    }
                }

                _width[boxes[i]] = shared;
                if (_levelFloor == null)
                {
                    _firstShared[boxes[i]] = shared;
                }

                if (_divider[boxes[i]] != int.MinValue || Encloses(boxes[i]))
                {
                    // The program lays its group out again at the new width, and its divider's frame with it
                    // (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
                    _dividerFrame[boxes[i]] = Math.Max(_dividerFrame[boxes[i]], shared + WholeWidth(boxes[i]));
                }

                if (!Encloses(boxes[i]) && HasGroups(boxes[i]))
                {
                    // The program lays the groups below a widened box out again at its new width, a column's line
                    // ⌊w/8⌋ inside it (docs/rendering/lists-and-stacks.md#the-boxes).
                    _work.Release(shapes[i]);
                    shapes[i] = Subtree(boxes[i]);
                }

                shapes[i].AddBox(StackedBand(boxes[i]), Outer(boxes[i]));
            }
        }
    }

    /// <summary>
    /// How far a stacked box's subtree counts as reaching, for sizing the frame and for centring the box in it
    /// (docs/rendering/lists-and-stacks.md#across).
    /// </summary>
    private StackedSubtree MeasureStacked(in StackRules stack, int box, Contour shape)
    {
        int o = stack.Outer, whole = WholeWidth(box), rectLeft = -(_width[box] / 2);
        var below = _chart.Boxes[box].ChildGroups;

        // On the left, the subtree's reach; but a staggered row's outline point, which reaches past anything packed,
        // counts, as an outline: ⌊o/2⌋ − 1 beyond the reach it stands for (docs/rendering/lists-and-stacks.md#exceptions).
        int point = shape.PointLeft == int.MaxValue ? int.MaxValue : shape.PointLeft + OutlineBeyondReach(o);
        int left = point < shape.Left - 1 ? point : shape.Left;
        foreach (int g in below)
        {
            // Beside a text list of several boxes, the list's line counts toward the box where it packs it,
            // x + 1 − ⌊w/2⌋ + ⌊o/2⌋ − 1, and no further out than the box's own band, whatever its pen
            // (docs/rendering/lists-and-stacks.md#a-text-list-below).
            if (StyleOf(g) == 5 && BoxesOf(g).Count > 1 && _lineX[g] != int.MinValue && left < _lineX[g]
                && left >= _lineX[g] - 2 * (Pen(g) / 2 - 1))
            {
                left = Math.Min(OwnBand(box).Left, _lineX[g] + 1 - Pen(g) / 2 + o / 2 - 1);
            }
        }

        int inset = OverMirroredLists(box) ? MirroredInset(box, left) : DeepTextListInset(box, 18, left);
        left += inset;

        int right = shape.Right;
        if (OverTextLists(box) && right == _belowRight[box] && !ColumnBoxReaches(box, right))
        {
            // A text list reaching furthest right counts its boxes' own border there; a column's box below one counts
            // as any box does (docs/rendering/lists-and-stacks.md#a-text-list-below). So does one further down.
            right -= TextListInset(BoxesOf(below[0])[0]);
        }
        int deepInset = OverTextLists(box) ? 0 : DeepTextListInset(box, 5, right);
        right -= deepInset;

        if (stack.Listed && below.Count > 0)
        {
            // Over style 9 stacks, a style 7 or 9 stack's box counts the frames below at their lines, not the unit a hairline
            // frame reaches past its right one (docs/rendering/lists-and-stacks.md#a-style-9-stack-below).
            int framed = OwnBand(box).Right;
            foreach (int g in below)
            {
                framed = StyleOf(g) == 9 && framed != int.MaxValue ? Math.Max(framed, _frameRight[g]) : int.MaxValue;
            }

            if (framed != int.MaxValue)
            {
                right = framed;
            }
        }

        var subtree = new StackedSubtree { Left = left, Right = right, PlaceLeft = left, PlaceRight = right, Inset = inset };
        if (HairlineUnit(o) != 0 && OverTextLists(box) && GroupsWithin(box))
        {
            // Under a hairline, a box whose text lists lie within its width is centred by its own reach on the right,
            // a unit past where its subtree's right falls (docs/rendering/lists-and-stacks.md#exceptions).
            subtree.PlaceRight = Math.Max(subtree.PlaceRight, OwnBand(box).Right);
        }
        if (stack.OverColumns && !stack.Listed)
        {
            // When every box has a column or text list below, the frame is sized as if the groups below and a
            // style 6 box were narrowed each side by half the boxes' border's whole width, rounded up; each box is
            // centred in it as if they were narrowed by half its outer width (docs/rendering/lists-and-stacks.md#exceptions).
            // Outside style 6 the boxes count half the outer width narrower and the groups below half the outer
            // width throughout.
            int narrower = stack.Plain ? 0 : o / 2, framed = stack.Plain ? (stack.Narrowing + 1) / 2 : o / 2;
            var own = StackedBand(box, stack.Narrowing / 2);
            subtree.Left = Math.Min(own.Left + narrower, _belowLeft[box] + framed);
            // Among boxes wider than their groups, a text list still counts its boxes' own border on the right.
            subtree.Right = Math.Max(own.Right - narrower, (stack.Mixed ? right : _belowRight[box] - deepInset) - framed);
            var outer = StackedBand(box, o / 2);
            subtree.PlaceLeft = Math.Min(outer.Left + narrower, _belowLeft[box] + o / 2);
            subtree.PlaceRight = Math.Max(outer.Right - narrower, (stack.Mixed ? right : _belowRight[box] - deepInset) - o / 2);
            if (stack.Plain && ColumnLineInside(box) is int line)
            {
                // The frame stays clear of the column as far as the program counts it reaching: (W − o)/2 further
                // than that inside its whole width, a unit further under a hairline. A box over a longer column is centred as if its subtree reached
                // no further than o inside that, nor than the column's reach, its line's drawn edge or a unit outside
                // the box's narrowed reach, whichever is further right (docs/rendering/lists-and-stacks.md#exceptions).
                subtree.Left = Math.Min(subtree.Left, line - (whole - o) / 2 - HairlineUnit(o));
                subtree.PlaceLeft = HasSingleColumn(box) ? subtree.PlaceLeft
                    : Math.Min(outer.Left + narrower, Math.Min(line + o, Math.Max(Math.Max(line, ColumnLineEdge(box)), outer.Left - 1)));
            }

            if (stack.Plain && stack.OverTextLists && BelowReachesPast(box))
            {
                // When every box has a text list below, one reaching past its box has its own frame, and each box
                // is centred by it (docs/rendering/lists-and-stacks.md#a-text-list-below). A hairline's right is
                // measured at its outline below.
                var frame = ListFrame(box, o);
                subtree.Left = subtree.PlaceLeft = frame.Left + whole;
                subtree.Right = subtree.PlaceRight = frame.Right - whole + HairlineUnit(o);
                if (DeepTextList(box, 18) is (int deep, _, _) && deep >= 0 && _belowLeft[box] < own.Left)
                {
                    // Where a style 18 list deeper down reaches past the box on the left, the frame is the subtree's
                    // reach instead: on the left with that list's boxes' own border, on the right with a text list's
                    // boxes' where they reach furthest (docs/rendering/lists-and-stacks.md#a-text-list-below).
                    subtree.Left = subtree.PlaceLeft = _belowLeft[box] + TextListInset(deep);
                    subtree.Right = subtree.PlaceRight = right;
                }
            }

            if (stack.Plain && OverTextLists(box) && TextListsSpan(box) is int lists)
            {
                // The frame is at least as wide as the program's measure of the text lists, less W
                // (docs/rendering/lists-and-stacks.md#a-text-list-below).
                subtree.Left = Math.Min(subtree.Left, subtree.Right - (lists - o));
            }
        }
        if (stack.ListsPast)
        {
            // Styles 7 and 9 over text lists reaching past their boxes: the frame's right line is W outside the
            // lists. In style 7 its left is as far from that as in style 6; in style 9 it stays the near gap from
            // the line, less one more than the style 6 frame's widening (docs/rendering/lists-and-stacks.md#a-text-list-below).
            var frame = ListFrame(box, o);
            int frameRight = _belowRight[box] + 1 + whole - o / 2 - HairlineUnit(o);
            subtree.ListInside = o / 2 + Pen(stack.Group) / 2 - Math.Max(0, frame.Extra + ListUnit(stack.Group));
            // Where a column's box below the list reaches furthest right, the list's width counted it at its outline,
            // ⌊o/2⌋ − 1 beyond the reach the frame's right line stands from: that much narrower on the left, or for a
            // hairline a unit wider.
            int wider = ColumnBoxReaches(box, _belowRight[box]) ? _belowOutlineRight[box] - _belowRight[box] : 0;
            subtree.Left = subtree.PlaceLeft = stack.LeftOfLine ? frameRight - frame.Width + wider : rectLeft + subtree.ListInside + whole - o / 2;
        }
        else if (OverHungColumn(box))
        {
            // A hung column's line (styles 12 and 22), where it reaches furthest, counts as its outline would:
            // ⌊o/2⌋ − 1 nearer the box (docs/rendering/lists-and-stacks.md#exceptions).
            int toward = OutlineBeyondReach(o);
            bool leftOfLine = BoxesLeftOfLine(below[0]);
            if (leftOfLine)
            {
                subtree.Right -= toward; // the line stands right of the box, so always reaches furthest
            }
            else
            {
                int nearer = subtree.Left == _belowLeft[box] ? toward : 0;
                subtree.Left += nearer;
                subtree.Inset += nearer; // and so stands that much nearer a style 9 stack's line
            }

            subtree.PlaceLeft = subtree.Left;
            subtree.PlaceRight = subtree.Right;
            if (leftOfLine && (stack.Plain || StyleOf(stack.Group) == 7) && subtree.Left < _belowLeft[box] && AllHaveGroups(stack.Group))
            {
                // In style 22, a stacked box reaching past its column's boxes sizes its frame half its border's whole
                // width narrower each side, though it is placed as before; a hairline's a unit narrower on its right.
                // So does style 7. Not where another box in the stack has nothing below it.
                subtree.Left += whole / 2;
                subtree.Right -= whole / 2 + HairlineUnit(o);
            }
        }

        return subtree;
    }

    /// <summary>
    /// Whether the subtree that sets a stack's right side, at <paramref name="right"/>, is measured there at its
    /// outline: a unit short of its reach for a hairline, and the same place otherwise
    /// (docs/rendering/lists-and-stacks.md#exceptions). A subtree that ends in boxes is, except:
    /// <list type="bullet">
    /// <item>where a stack's frame below sets it, which is measured at its line already, unless that frame is over
    /// text lists;</item>
    /// <item>where the box sets it itself, which is measured at its reach: narrowed over groups within it, or
    /// reaching furthest right while its groups reach past it on the left; and in styles 7 and 9 any box that its
    /// subtree doesn't reach past (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9).</item>
    /// </list>
    /// </summary>
    private bool RightMeasuredAtOutline(in StackRules stack, int box, Contour shape, int right)
    {
        var own = OwnBand(box);
        bool pastBox = right > _width[box] - _width[box] / 2;
        bool frameBelow = shape.FrameRight != int.MinValue && shape.FrameRight >= shape.Right;
        bool boxItself = right < own.Right || right == own.Right && _belowLeft[box] < own.Left;
        if (HairlineUnit(Outer(box)) is int hairline && hairline > 0 && shape.FrameRight != int.MinValue && shape.FrameRight == right - hairline)
        {
            // A box reaching to a hairline frame's right line below, as a measured stack's boxes over columns do,
            // counts at the line (docs/rendering/lists-and-stacks.md#exceptions).
            return true;
        }

        return EndsInBox(box) && (pastBox || !stack.Listed) && !(frameBelow && !OverTextLists(box)) && !boxItself;
    }

    /// <summary>
    /// Stands a style 7 or 9 stack beside its column's line: the frame the near gap from it, left of it in 7 and right
    /// in 9. At the top the line is where a parent's stem would be, drawn nowhere
    /// (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9).
    /// </summary>
    private void StandBesideLine(in StackRules stack, int parent, List<int> boxes, Contour[] shapes, StackedSubtree[] subtrees, ref StackSpan span)
    {
        int group = stack.Group, o = stack.Outer, gap = GapOf(group);
        int line = parent >= 0 ? ColumnLine(group, parent, stack.LeftOfLine) : 0, near = ListNear(group);
        _lineX[group] = parent >= 0 ? line : int.MinValue;
        if (stack.LeftOfLine)
        {
            // Style 7: the frame, round the whole subtrees, stands off the line.
            span.Shift = line - near - (span.Left + span.Width + span.MarginRight);
            return;
        }

        // Style 9: the boxes, lined up, go where a frame round them alone would stand off the line, and further
        // by as far as a subtree reaches towards the line from the parent down to the last box's bottom. A frame
        // round subtrees reaching further left, below that, may cross the line.
        int ownLeft = int.MinValue, lineTop = parent >= 0 ? GroupStemTop(group) : int.MinValue, need = 0, last = boxes[boxes.Count - 1];
        bool nearer = true;
        for (int i = 0; i < boxes.Count; i++)
        {
            var own = OwnBand(boxes[i]);
            ownLeft = Math.Max(ownLeft, -(_width[boxes[i]] / 2) - own.Left - OuterEdgeLead(stack, boxes[i]));
            int clearance = Clearance(shapes[i], boxes[i], own, true, lineTop, _top[last] + _height[last]);
            // A mirrored text list beside the line counts its boxes' own border there too (docs/rendering/lists-and-stacks.md#style-18).
            int past = clearance > 0 ? clearance - subtrees[i].Inset : clearance;
            past -= ChainLead(boxes[i]); // the assistants beside a box line up as the box does
            if (i < boxes.Count - 1 && OverHungColumn(boxes[i]) && OnlyGroup(boxes[i]) is var hung && !BoxesLeftOfLine(hung) && _reachLeft[hung] != int.MinValue)
            {
                // A box over a style 12 column reaches towards the line as far as the program measures that column,
                // from the box's rectangle; the last box's column is below the line, and the frame round it may cross
                // it (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9).
                past = -(_width[boxes[i]] / 2) - _reachLeft[hung];
            }

            need = Math.Max(need, past);
            nearer &= i == boxes.Count - 1 || OverColumnOrListedRight(boxes[i]) || BelowStaysRight(boxes[i], shapes[i]);
        }

        span.Shift = line + near + need - (span.Left - span.MarginLeft) - (span.ReachLeft - ownLeft);
        span.LeftWithBoxes = span.ReachLeft > ownLeft;
        if (parent >= 0 && span.ReachLeft > ownLeft && span.ReachLeft <= 0)
        {
            // What reaches left of the boxes' own band but not of their rectangles, as a text list's line under a
            // wide pen, moves the boxes but not the frame's place round them (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9).
            span.FrameFollow = span.ReachLeft - ownLeft;
        }
        if (!nearer)
        {
            // A box over a style 9 stack (any but the last) still keeps that stack's reach the gap and W from the line,
            // its frame staying put (docs/rendering/lists-and-stacks.md#a-style-9-stack-below).
            span.BoxShift = Math.Max(0, NinePush(boxes, line, gap, span.Left + span.ReachLeft + span.Shift));
            return;
        }

        // Style 9's boxes are nearer, as a column's are, when every box but the last has a column, text list or
        // style 9 group below, so always when there is one: placed as a column's box, its rectangle the gap from
        // the line less half the pen, as a stacked box has no border. The frame goes with them, but when the
        // last box has groups below, its near side stays where it was.
        int boxLeft = line + gap - Pen(group) / 2;
        if (stack.ListsPast)
        {
            // Over text lists, a box whose list runs beside the line keeps the frame round it the near gap
            // from the line; the frame's left line goes no nearer the line than that
            // (docs/rendering/lists-and-stacks.md#a-text-list-below).
            int inside = int.MaxValue;
            for (int i = 0; i < boxes.Count; i++)
            {
                boxLeft = i < boxes.Count - 1 ? Math.Max(boxLeft, line + near - subtrees[i].ListInside) : boxLeft;
                inside = Math.Min(inside, subtrees[i].ListInside);
                boxLeft = i < boxes.Count - 1 ? Math.Max(boxLeft, TextListPush(boxes[i], line)) : boxLeft;
            }

            span.Shift = Math.Min(boxLeft + inside, line + near) - (span.Left - span.MarginLeft);
            span.BoxShift = boxLeft - (span.Left + span.ReachLeft) - span.Shift;
            span.LeftWithBoxes = false;
            return;
        }

        // A box over a text list running beside the line keeps that list's frame clear of it as it would in a
        // stack of such boxes (docs/rendering/lists-and-stacks.md#a-text-list-below).
        int clear = 0;
        for (int i = 0; i < boxes.Count - 1; i++)
        {
            if (OverTextLists(boxes[i]) && BelowReachesPast(boxes[i]))
            {
                clear = Math.Max(clear, ListFrame(boxes[i], o).Extra + ListUnit(group) - HairlineUnit(o));
            }
        }

        int moved = boxLeft + clear - (span.Left + span.ReachLeft);
        // A box over a column running beside the line (any but the last) keeps that column's line the gap, its
        // border's whole width and half a pen from the line: the stack's line's under a parent, the column's at the
        // top level, and the column's again for a column of one childless box. A narrow box moves the boxes out
        // (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9).
        int columnPush = 0;
        for (int i = 0; i < boxes.Count - 1; i++)
        {
            int b = boxes[i];
            if (TextListPush(b, line) is int listPush && listPush != int.MinValue)
            {
                // A box over a text list keeps it clear of the line as a column (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9).
                columnPush = Math.Max(columnPush, listPush - (span.Left + span.ReachLeft + moved));
            }

            if ((_traits[b] & BoxTraits.OverColumnLine) != 0)
            {
                int rect = span.Left + span.ReachLeft + moved; // the boxes' rectangles' left, lined up
                int pens = 0;
                foreach (int g in _chart.Boxes[b].ChildGroups)
                {
                    var column = _chart.Groups[g];
                    if (column.Style == 2)
                    {
                        bool leaf = column.Boxes.Count == 1 && !HasGroups(column.Boxes[0]);
                        pens = Math.Max(pens, (parent >= 0 ? Pen(group) / 2 : Pen(g) / 2) + (leaf ? Pen(g) / 2 : 0));
                    }
                }

                columnPush = Math.Max(columnPush, line + gap + pens + WholeWidth(b) - (rect + _width[b] / 8));
            }
        }

        // A box over a style 9 stack keeps that stack's reach the near gap and W from the line
        // (docs/rendering/lists-and-stacks.md#a-style-9-stack-below).
        columnPush = Math.Max(columnPush, NinePush(boxes, line, gap, span.Left + span.ReachLeft + moved));

        moved += columnPush;
        if (!HasGroupsOutside(last))
        {
            span.Shift = moved;
            return;
        }

        span.BoxShift = moved - span.Shift;
        if (stack.OverTextLists)
        {
            // Over text lists within their boxes, the frame's left line still goes as far in as the lists'
            // own frames would let it, when that is further left; the boxes stay
            // (docs/rendering/lists-and-stacks.md#a-text-list-below).
            int inside = int.MaxValue;
            foreach (int b in boxes)
            {
                inside = Math.Min(inside, o / 2 + Pen(group) / 2 - Math.Max(0, ListFrame(b, o).Extra + 1));
            }

            int listShift = Math.Min(line + gap - Pen(group) / 2 + inside, line + near) - (span.Left - span.MarginLeft);
            if (listShift < span.Shift)
            {
                span.BoxShift += span.Shift - listShift;
                span.Shift = listShift;
            }
        }
    }

    /// <summary>
    /// Where a stacked box's rectangle starts for lining the stack's rectangles up, relative to its centre: a box with a
    /// chain counts its row's first rectangle, as does a listed stack's box with its line on the right
    /// (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32), and a listed stack's box enclosing a
    /// group counts where a box without one would stand, its rectangle further from the line.
    /// </summary>
    private int StackRectLeft(StackRules stack, int box) =>
        -(_width[box] / 2) - ((stack.Listed ? !stack.LeftOfLine : HasChain(box)) ? ChainLead(box) : 0)
        + (stack.LeftOfLine ? OuterEdgeLead(stack, box) : -OuterEdgeLead(stack, box));

    /// <summary>
    /// How much further out than the others a box enclosing a group stands in a listed stack (styles 7 and 9): its
    /// border's whole width, as the boxes line up by an encloser's outer edge and the others' rectangles; the frame
    /// stands as if it were a box without one (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9).
    /// </summary>
    private int OuterEdgeLead(in StackRules stack, int box) => stack.Listed && Encloses(box) ? WholeWidth(box) : 0;

    /// <summary>
    /// How far a box's chain of assistants reaches left of its rectangle beside it, measured at the assistants' base: in
    /// styles 7 and 9 the box lines up with the others by there (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9).
    /// </summary>
    private int ChainLead(int box)
    {
        int lead = 0;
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
                    lead = Math.Max(lead, -(_width[box] / 2) - (_centre[a] + Base(a)));
                }
            }
        }

        return lead;
    }

    /// <summary>Whether a box has a column, text list (styles 2 and 5) or style 9 group below.</summary>
    private bool OverColumnOrListedRight(int box)
    {
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (IsPlainColumn(g) || StyleOf(g) == 9)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Adds a stack's frame, placed, to its contour: to the packing contour at its lines, with its first box's shadow's
    /// room, and to the program's outline (docs/rendering/lists-and-stacks.md#exceptions, docs/rendering/page.md#centred).
    /// </summary>
    private void AddFrame(Contour shape, in StackRules stack, int parent, int first)
    {
        int group = stack.Group, o = stack.Outer, hairline = HairlineUnit(o);
        // The frame has its first box's shadow, whose room it reserves as a box's does.
        var (sl, st, sr, sb) = ShadowOf(first);
        var frame = new Band(_frameTop[group] - st, _frameBottom[group] + sb, _frameLeft[group] - sl, _frameRight[group] + sr);
        if (stack.Listed)
        {
            // Beside a line, the frame's outline is measured as a box's is: ⌊o/2⌋ − 1 beyond it. A hairline frame's
            // outline reaches its right line, a unit further than a box's outline would
            // (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9).
            shape.AddBox(frame, o);
            if (hairline != 0)
            {
                shape.AddOutline(int.MaxValue, frame.Right);
                if (parent >= 0)
                {
                    // Below a box, a hairline frame reaches a unit past its right line, though its outline doesn't
                    // (docs/rendering/lists-and-stacks.md#exceptions).
                    shape.Pack(new Band(frame.Top, frame.Bottom, frame.Right + 1, frame.Right + 1));
                }
            }

            if (parent < 0)
            {
                shape.AddOutline(0, 0); // at the top, the stem the line would come down counts too
            }
            else if (stack.LeftOfLine)
            {
                // A style 7 stack's line counts, x − 1 + ⌊w/2⌋, where a wide pen takes it past its parent
                // (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9). Boxes packed against it from the
                // right stand off it as from a pairs line, as a box with the default border, down to its last box's middle.
                // Beside a staggered row's lower boxes, it keeps them only their near gap away, as a column's line does
                // (docs/rendering/rows.md#staggered-rows).
                int end = _lineX[group] - 1 + Pen(group) / 2, lineShort = Outer(parent) / 2 - 1;
                int top = LineTop(group, parent), bottom = Middle(BoxesOf(group)[BoxesOf(group).Count - 1]);
                shape.AddOutline(int.MaxValue, end);
                if (UnderUpperBox(group))
                {
                    int x = _lineX[group], po = Outer(parent);
                    int split = Math.Min(bottom, Math.Max(top, LowerRowBottom(GroupOf(parent))));
                    shape.Pack(new Band(top, split, x + EvenOuter(parent) - po / 2, x + po / 2 - EvenOuter(parent)));
                    top = split;
                }

                if (top < bottom)
                {
                    shape.Pack(new Band(top, bottom, end - lineShort, end - lineShort, Band.NoHalf, Band.Line(lineShort)));
                }
            }

            if (!stack.LeftOfLine)
            {
                // A style 9 frame keeps the near gap clear on its line's side, which counts once it reaches across the line.
                // That gap is counted from where the frame would be with the default pen: a wider pen brings the boxes
                // nearer the line, but not the chart's outline.
                int penBack = Pen(group) / 2 - 1;
                shape.AddOutline(_frameLeft[group] - ListNear(group) - penBack, int.MinValue);
                if (parent >= 0)
                {
                    // What is below a box starts, for a pairs or fours side, at a style 9 stack's line, as at a
                    // column's (docs/rendering/columns.md#the-right-side-can-stand-off-further).
                    shape.AddMark(Mark.Start, new Band(frame.Top, frame.Bottom, _lineX[group], _lineX[group]));
                }
            }

            return;
        }

        // Stacked assistants' frame (style 28) counts in packing where a stack's would be, a whole width inside its
        // lines. A hairline frame's outline starts a unit further right, past its line
        // (docs/rendering/lists-and-stacks.md#exceptions).
        int inset = StyleOf(group) == 28 ? WholeWidth(first) : 0;
        int left = frame.Left + inset, right = frame.Right - inset;
        var band = new Band(frame.Top, frame.Bottom, left + hairline, right);
        if (parent >= 0 && inset == 0 && o == 0)
        {
            // With no border the frame's outline falls a unit inside it, as a box's does, so it is added below.
            shape.Pack(band);
        }
        else
        {
            shape.Add(band);
        }

        shape.AddFrameRight(right);
        if (parent < 0)
        {
            return;
        }

        // Below a box, the frame packs from its left line whatever its width; and in a row or beside a column's line,
        // a hairline frame reaches a unit past its right line, as a hairline box's reach does (docs/rendering/reach.md,
        // docs/rendering/lists-and-stacks.md#exceptions).
        shape.Pack(new Band(frame.Top, frame.Bottom, left, left));
        if (hairline != 0)
        {
            shape.AddMark(Mark.Row, new Band(frame.Top, frame.Bottom, right + 1, right + 1));
            shape.AddMark(Mark.Line, new Band(frame.Top, frame.Bottom, right + 1, right + 1));
        }

        if (inset == 0)
        {
            // Below a box, the program's outline of the frame reaches ⌊o/2⌋ − 1 beyond it, as a box's does
            // (docs/rendering/page.md#centred).
            shape.AddOutline(frame.Left - OutlineBeyondReach(o), frame.Right + OutlineBeyondReach(o));
        }
    }

    /// <summary>
    /// Where hidden boxes cut a stack's frame, or null (0x4356B6), but not a listed stack's: from each run of hidden boxes
    /// after the first box and before the last, the piece above ends W − ⌈o/2⌉ below the first one's top, and the piece
    /// below starts ⌊o/2⌋ below the top of the box after them, o and W the frame's outer and whole widths
    /// (docs/rendering/drawing.md#hidden-boxes).
    /// </summary>
    private int[]? FrameCuts(int g)
    {
        if (IsListStack(g))
        {
            return null; // listed stacks aren't cut
        }

        var boxes = Placed(g); // an assistants' stack's silent position isn't counted
        List<int>? cuts = null;
        int o = Outer(boxes[0]), open = int.MinValue;
        for (int i = 1; i < boxes.Count; i++)
        {
            int top = Boxes[boxes[i]].OutlineTop + SmallerHalf(o);
            if (IsHidden(boxes[i]) && i != boxes.Count - 1)
            {
                if (open == int.MinValue)
                {
                    open = Boxes[boxes[i]].OutlineTop + WholeWidth(boxes[0]) - LargerHalf(o);
                }
            }
            else if (open != int.MinValue)
            {
                (cuts ??= new List<int>()).Add(open);
                cuts.Add(top);
                open = int.MinValue;
            }
        }

        return cuts?.ToArray();
    }

    /// <summary>The frames round the stacked groups.</summary>
    private GroupFrame[] PlaceFrames()
    {
        List<GroupFrame>? frames = null;
        for (int g = 0; g < _chart.Groups.Length; g++)
        {
            if (_frameLeft[g] != int.MinValue && Outer(BoxesOf(g)[0]) > 0)
            {
                (frames ??= new List<GroupFrame>()).Add(new GroupFrame(g, _frameLeft[g], _frameTop[g], _frameRight[g], _frameBottom[g],
                    FrameCuts(g)));
            }
        }

        return frames?.ToArray() ?? Array.Empty<GroupFrame>();
    }
}
