namespace OrgPlusChartReader.Rendering;

public sealed partial class ChartLayout
{
    /// <summary>
    /// How far a box's nearest edge is from its line in a column arrangement: the horizontal gap + half its outline
    /// width (a column's boxes can be one nearer, see <see cref="PlaceColumn"/>).
    /// </summary>
    private int Near(int box) =>
        // A text list's boxes stand off as with the default border, whatever their own; only what hangs below them
        // may move them further (docs/rendering/lists-and-stacks.md#place).
        GapOf(GroupOf(box)) + Outer(box) / 2;

    /// <summary>
    /// How far a text list's box stands from its line when something hangs below one of them: as far as puts what is
    /// below, reaching furthest toward the line, its own near gap from the line (a text list's at the default border's,
    /// <paramref name="belowOuter"/>), but no nearer than a box with the default border would, less
    /// <paramref name="nearer"/> (docs/rendering/lists-and-stacks.md#place). Null when nothing hangs below.
    /// </summary>
    private int? TextListNearBelow(int box, int count, bool anyBelow, int rawNeed, int belowOuter, int nearer)
    {
        int parent = ParentOf(GroupOf(box));
        if (!IsTextList(box) || count <= 1 || parent < 0 || IsTextList(parent) || !anyBelow)
        {
            return null;
        }

        int gap = GapOf(GroupOf(box));
        return Math.Max(gap + Outer(box) / 2 - nearer, rawNeed == int.MinValue ? int.MinValue : gap + belowOuter / 2 + rawNeed);
    }

    /// <summary>
    /// How far what is in a box's subtree, at the heights its line runs, reaches past the box's edge toward the line:
    /// how far the box must move out for nothing to cross the line (docs/rendering/columns.md#subtrees-and-the-line).
    /// With <paramref name="belowOnly"/>, only what is below the box counts, and the result is negative when that
    /// stops short of the edge, or <see cref="int.MinValue"/> when nothing is beside the line; otherwise it is at least 0.
    /// </summary>
    private int Clearance(Contour shape, int box, in Band own, bool rightOfLine, int lineTop, int lineBottom, bool belowOnly = false,
        int skipTop = int.MaxValue)
    {
        // Bands from skipTop down to the box's own bottom, an enclosure and what it holds, aren't counted.
        int half = ClearanceHalf(box);
        return Math.Max(belowOnly ? int.MinValue : 0, shape.PastLine(own, half, rightOfLine, lineTop, lineBottom, belowOnly, skipTop));
    }

    /// <summary>⌊o/2⌋ of a box's border as it stands off a line; −1 for a text list's or a stacked box, which don't count it.</summary>
    private int ClearanceHalf(int box) => IsTextList(box) || IsStacked(box) ? -1 : SmallerHalf(Outer(box));

    /// <summary>
    /// How far a box's subtree reaches left of the box at any height, what is below counting its own border's
    /// near gap rather than the box's (docs/rendering/columns.md#subtrees-and-the-line).
    /// </summary>
    private int ReachLeftOf(Contour shape, int box) => shape.ReachLeftOf(OwnBand(box), ClearanceHalf(box));

    /// <summary>
    /// Where a column's line leaves a rounded or octagonal parent (the program at <c>0x423619</c>), in the parent's
    /// own terms: from the left of its outline grown by half its outer width, rounded up, each side, that rectangle's
    /// width / 8, or, when the shape's corner for that rectangle is larger, the corner + 3; the rectangle's width and
    /// height also take in its shadow's room on each side. A line with its boxes on its left (style 16),
    /// <paramref name="mirrored"/>, is in from the right of the same rectangle by its width / 8 when the corner is at
    /// least that, and otherwise by the corner + 3 (docs/rendering/columns.md#style-16).
    /// </summary>
    private int ShapedColumnLine(int parent, int left, BorderRecord.BoxShape shape, bool mirrored)
    {
        var (el, et, er, eb) = BoxExtent(parent);
        var (sl, st, sr, sb) = ShadowOf(parent);
        int grow = LargerHalf(Outer(parent));
        int width = _width[parent] + el + er + 2 * grow + sl + sr, height = _height[parent] + et + eb + 2 * grow + st + sb;
        int offset = width / 8, from = left - el - grow;
        int corner = ChartDrawing.Corner(width, height,
            shape == BorderRecord.BoxShape.Rounded ? ChartDrawing.RoundedCorner : ChartDrawing.OctagonCorner);
        return mirrored ? from + width - (corner >= offset ? offset : corner + 3) : from + (corner > offset ? corner + 3 : offset);
    }

    /// <summary>Where a column's line leaves its parent, relative to the parent's centre (docs/rendering/columns.md#where-the-line-is).</summary>
    private int ColumnLine(int group, int parent, bool leftOfLine, bool fromChain = false)
    {
        if (BelowCoManagers(group))
        {
            // Below co-managers the line leaves their silent position, which has no border and spans from the first
            // co-manager's centre to the last's, under the parent's centre
            // (docs/rendering/assistants-and-co-managers.md#the-groups-below).
            var co = _chart.Groups[_chart.Groups[group].ParentGroup].Boxes;
            int span = _centre[co[co.Count - 1]] - _centre[co[0]];
            return _centre[co[0]] + span / 8;
        }

        if (IsSilent(parent) && ArrangementOf(GroupOf(parent)) == Arrangement.Chain && ParentOf(GroupOf(parent)) is >= 0 and var manager)
        {
            // Below a chain of assistants the line leaves the manager, at whose centre their silent position stands, as
            // from the manager itself (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
            return ColumnLine(group, manager, leftOfLine, fromChain: true);
        }

        if (IsSilent(parent) || IsHidden(parent))
        {
            // A silent position's line, which has no border (docs/rendering/rows.md#silent-positions); a hidden box's
            // too (docs/rendering/drawing.md#hidden-boxes).
            return 0;
        }

        int width = _width[parent], left = -(width / 2);
        var (outer, gap, inner) = BorderWidths(_chart.Boxes[parent].Border.Style);
        var parentShape = ShapeOf(parent);
        // A shadow's room either side counts in the width (docs/rendering/columns.md#where-the-line-is).
        var (shadowLeft, _, shadowRight, _) = ShadowOf(parent);
        int offset = IsTextList(parent) ? (width - 6) / 8 // a text list's box: its text's width / 8, rounded down, + 1
            : IsStacked(parent) ? width / 8 // a stacked box: whatever its border
            : parentShape != BorderRecord.BoxShape.Rectangle ? ShapedColumnLine(parent, left, parentShape, mirrored: false) - left
            : FloorDiv(width - 6 * (outer + gap + inner) + shadowLeft + shadowRight, 8);
        // Boxes left of the line mirror it under a bordered parent; under one without a border it stays where
        // style 2 has it (docs/rendering/columns.md#the-org-plus-columns).
        return !leftOfLine || outer + gap + inner == 0 || (IsTextList(parent) || IsStacked(parent)) && !fromChain ? left + offset
            : parentShape != BorderRecord.BoxShape.Rectangle ? ShapedColumnLine(parent, left, parentShape, mirrored: true)
            : left + width - offset;
    }

    /// <summary>Whether a box has a chain of assistants (styles 24, 26 and 32) below it.</summary>
    private bool HasChain(int box)
    {
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (ArrangementOf(g) == Arrangement.Chain)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether any box of a group has a plain stack (style 6) below it.</summary>
    private bool OverStacks(int group)
    {
        foreach (int b in BoxesOf(group))
        {
            foreach (int g in _chart.Boxes[b].ChildGroups)
            {
                if (IsPlainStack(g))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// How far left of a box's centre the program counts the groups below it as reaching, when they are all columns
    /// right of their lines, or with <paramref name="rows"/> rows and plain stacks too, which count toward a column's
    /// own measure but not toward how near its boxes stand (docs/rendering/columns.md#how-far-a-column-reaches);
    /// otherwise null.
    /// </summary>
    private int? ColumnsReach(int box, bool rows = false)
    {
        var below = _chart.Boxes[box].ChildGroups;
        int reach = int.MaxValue;
        foreach (int g in below)
        {
            if (IsEnclosed(g))
            {
                continue; // within the box
            }

            if (_reachLeft[g] == int.MinValue || !rows && (ArrangementOf(g) is Arrangement.Row or Arrangement.Pairs or Arrangement.Fours || IsPlainStack(g)))
            {
                return null;
            }

            reach = Math.Min(reach, _reachLeft[g]);
        }

        return reach != int.MaxValue ? reach : null;
    }

    /// <summary>
    /// How far right of a box's centre the program counts the groups below it as reaching, when they are all columns
    /// left of their lines (styles 16 and 22), as <see cref="ColumnsReach"/> mirrored; otherwise null.
    /// </summary>
    private int? ColumnsReachRight(int box)
    {
        int reach = int.MinValue;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (IsEnclosed(g))
            {
                continue; // within the box
            }

            if (!BoxesLeftOfLine(g) || _reachRight[g] == int.MinValue)
            {
                return null;
            }

            reach = Math.Max(reach, _reachRight[g]);
        }

        return reach != int.MinValue ? reach : null;
    }

    /// <summary>
    /// Where what is below a box starts, relative to its centre, for a pairs or fours box right of its line: a unit
    /// inside the program's measure of the columns below, where it has one, else the subtree's furthest left below the
    /// box; counted from the box's border, so the measure the box's outer width less the default's further right, and
    /// the subtree ⌊o/2⌋ − 1 further (docs/rendering/columns.md#the-right-side-can-stand-off-further).
    /// </summary>
    private int StartBelow(int box, Contour shape)
    {
        int o = Outer(box);
        if (HasGroupsOutside(box) && ColumnsReach(box) is int reach)
        {
            return reach + 1 + o - DefaultOuter;
        }

        int start = shape.StartBelow(OwnBand(box).Bottom);
        return start == int.MaxValue ? start : start + o / 2 - 1;
    }

    /// <summary>Whether a box has groups below it that it doesn't enclose.</summary>
    private bool HasGroupsOutside(int box)
    {
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (!IsEnclosed(g))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// For a group below a top-level box, how far the program counts it reaching left, relative to the box's centre:
    /// its measure as a column, or, for a group of one box it doesn't measure so (a row of one), that box's edge,
    /// ⌊o/2⌋ outside its rectangle, or where it counts that box's groups reaching if further; null where unknown
    /// (docs/rendering/columns.md#how-far-a-column-reaches).
    /// </summary>
    private int? TopGroupReach(int group)
    {
        if (_reachLeft[group] != int.MinValue && ArrangementOf(group) != Arrangement.Row && !IsPlainStack(group))
        {
            return _reachLeft[group];
        }

        if (BoxesOf(group).Count != 1)
        {
            return null;
        }

        int box = BoxesOf(group)[0];
        int? below = HasGroupsOutside(box) ? ColumnsReach(box) : Base(box);
        return below is int at ? _centre[box] + Math.Min(at, Base(box)) : null;
    }

    /// <summary>For a top-level box, the furthest left <see cref="TopGroupReach"/> counts its groups reaching, or null.</summary>
    private int? TopGroupsReach(int box)
    {
        int reach = int.MaxValue;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (IsEnclosed(g))
            {
                continue; // within the box
            }

            if (TopGroupReach(g) is not int at)
            {
                return null;
            }

            reach = Math.Min(reach, at);
        }

        return reach != int.MaxValue ? reach : null;
    }

    /// <summary>Whether a hung column (style 12 or 22) hangs below a box.</summary>
    private bool HangsBelow(int box)
    {
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (HangsFromStem(g))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Where the program measures a childless box's reach from, relative to its centre: ⌊o/2⌋ outside its rectangle, at
    /// its outline except under a hairline, where it is the rectangle (docs/rendering/columns.md#how-far-a-column-reaches).
    /// </summary>
    private int Base(int box) => OwnBand(box).Left - Outer(box) / 2;

    /// <summary><see cref="Base"/> mirrored: ⌊o/2⌋ outside the box's rectangle on its right.</summary>
    private int BaseRight(int box) => OwnBand(box).Right + Outer(box) / 2;

    /// <summary>
    /// Whether a box enclosing a group, with nothing hung below it, keeps its enclosure inside its own width, as what
    /// is below a box stays right of its left edge (docs/rendering/columns.md#when-the-boxes-are-nearer).
    /// </summary>
    private bool EnclosureStaysInside(int box)
    {
        if (_divider[box] == int.MinValue || HasGroupsOutside(box))
        {
            return false;
        }

        int width = _enclosureWidth[box] > 0 ? _enclosureWidth[box] : _width[box];
        return width > _enclosedWidth[box] && _dividerReach[box] < WholeWidth(box);
    }

    /// <summary>
    /// Whether something hangs below a box and stays right of its left edge, as a column or text list always does
    /// (docs/rendering/columns.md#when-the-boxes-are-nearer).
    /// </summary>
    private bool BelowStaysRight(int box, Contour shape)
    {
        var own = OwnBand(box);
        int belowLeft = int.MaxValue;
        foreach (var b in shape.Bands)
        {
            if (b.Top >= own.Bottom)
            {
                belowLeft = Math.Min(belowLeft, b.Left);
            }
        }

        // What is below counts at its outline: a box's rectangle less its whole border, plus one.
        return belowLeft != int.MaxValue && Math.Min(belowLeft, _belowOutlineLeft[box]) > own.Left;
    }

    /// <summary>
    /// A column's box's band. A silent position counts a unit short of nothing on each side, so it stands a unit
    /// nearer its line than a box's edge and narrows the middle of fours by two (docs/rendering/rows.md#silent-positions).
    /// </summary>
    private Band ColumnBand(int box)
    {
        var own = OwnBand(box);
        return StandsInRow(box) ? new Band(own.Top, own.Bottom, own.Left + 1, own.Right - 1) : own;
    }

    /// <summary>
    /// Whether what hangs below a box of a column stays right of its left edge, as a column or text list does, by the
    /// program's measure where it has one (docs/rendering/columns.md#when-the-boxes-are-nearer).
    /// </summary>
    private bool StaysInside(int box, Contour shape) =>
        ColumnsReach(box) is int columns ? columns - Base(box) > 0 : BelowStaysRight(box, shape) || EnclosureStaysInside(box);

    /// <summary>
    /// A column (style 2): the line comes down from the parent's rectangle left + ⌊(width − 6<i>t</i>) / 8⌋, with
    /// <i>t</i> its border's whole width (outer + gap + inner), and the boxes
    /// stack to its right with their left edges lined up, far enough right that no subtree crosses the line.
    /// </summary>
    private Contour PlaceColumn(int group, int parent, Contour[] shapes)
    {
        var boxes = BoxesOf(group);
        // The Org Plus styles 16 and 22 hang the boxes left of the line, as mirror images of 2 and 12; 12 and 22 hang
        // the line from a short horizontal under the parent's centre, with the boxes lined up under the parent
        // (docs/rendering/columns.md#the-org-plus-columns).
        bool leftOfLine = BoxesLeftOfLine(group), hung = parent >= 0 && HangsFromStem(group);
        int side = leftOfLine ? -1 : 1;
        int line = parent >= 0 && !hung ? ColumnLine(group, parent, leftOfLine) : 0;

        int top = hung ? _joining[group] : LineTop(group, parent), bottom = Middle(boxes[boxes.Count - 1]);
        if (IsTextList(boxes[boxes.Count - 1]) && _firstLine[boxes[boxes.Count - 1]] == 0)
        {
            // An empty text-list box joins its line at its first line's top, but the line counts down to the middle of
            // the box (docs/rendering/lists-and-stacks.md#lines).
            int last = boxes[boxes.Count - 1];
            bottom = FloorHalf(2 * _top[last] + _height[last]);
        }

        int need = 0, measured = 0, overhang = 0, rawNeed = int.MinValue, belowOuter = 0, enclosure = int.MinValue;
        int outlineNeed = int.MinValue; // what is below counted at its outline, ⌊o/2⌋ − 1 beyond its rectangle
        int below = int.MinValue; // how far what is below the boxes reaches behind them
        bool anyBelow = false;
        for (int i = 0; i < boxes.Count; i++)
        {
            anyBelow |= HasGroups(boxes[i]);
            var own = ColumnBand(boxes[i]);
            int outline = 0;
            if (StyleOf(group) == 5 && parent < 0 && i < boxes.Count - 1 && OnlyGroup(boxes[i]) is >= 0 and var under
                && StyleOf(under) is not (2 or 5 or 9 or 12 or 19))
            {
                // Beside a top-level text list's line, what hangs below a box other than the last counts at its outline,
                // ⌊o/2⌋ − 1 beyond its reach, where it starts with boxes or a frame rather than a line
                // (docs/rendering/lists-and-stacks.md#a-top-level-text-list).
                outline = OutlineBeyondReach(Outer(BoxesOf(under)[0]));
            }

            if (hung && _enclosureWidth[boxes[i]] > 0)
            {
                // A style 33 enclosure counts as its box's own reach: the group from k left of its frame to the frame's
                // right, cleared by the gap (docs/rendering/lists-and-stacks.md#style-33).
                int frame = _dividerFrame[boxes[i]], k = _dividerReach[boxes[i]], frameLeft = -FloorHalf(frame - k);
                enclosure = Math.Max(enclosure, leftOfLine ? frameLeft + frame - own.Right : own.Left - (frameLeft - k));
                need = Math.Max(need, Clearance(shapes[i], boxes[i], own, !leftOfLine, top, bottom, skipTop: _divider[boxes[i]]) + outline);
            }
            else
            {
                int clearance = Clearance(shapes[i], boxes[i], own, !leftOfLine, top, bottom);
                need = Math.Max(need, clearance + outline);
                if (hung && HasGroups(boxes[i]))
                {
                    // By the outer width of what is below, as it is placed: a text list's boxes by the default border's.
                    int o = OnlyGroup(boxes[i]) is >= 0 and var only && BoxesOf(only).Count > 0 ? Outer(BoxesOf(only)[0]) : Outer(boxes[i]);
                    outlineNeed = Math.Max(outlineNeed, clearance + OutlineBeyondReach(o));
                }
            }
            if (hung && measured != int.MinValue && HasGroupsOutside(boxes[i]))
            {
                // How far the program's measure of the groups below reaches past the box toward the line.
                int? groupsReach = leftOfLine ? ColumnsReachRight(boxes[i]) : ColumnsReach(boxes[i]);
                measured = groupsReach is int at ? Math.Max(measured, leftOfLine ? at - own.Right : own.Left - at) : int.MinValue;
            }
            int raw = Clearance(shapes[i], boxes[i], own, !leftOfLine, top, bottom, belowOnly: true);
            if (raw > rawNeed)
            {
                rawNeed = raw;
                var groups = _chart.Boxes[boxes[i]].ChildGroups;
                belowOuter = groups.Count > 0 && BoxesOf(groups[0]).Count > 0 ? Outer(BoxesOf(groups[0])[0]) : OwnOuter(boxes[i]);
            }
            overhang = Math.Max(overhang, leftOfLine ? shapes[i].Right - own.Right : own.Left - shapes[i].Left);
            if (i == boxes.Count - 1 && !IsTextListStyle(StyleOf(group)))
            {
                // Below a column's last box, not a text list's, what hangs from its chain's silent positions counts
                // the gap further out (docs/rendering/columns.md#overhang).
                var rows = ChainRows(boxes[i], GapOf(group));
                if (rows.Left != int.MaxValue)
                {
                    int behindRows = leftOfLine ? rows.Right - own.Right : own.Left - rows.Left;
                    overhang = Math.Max(overhang, behindRows);
                    below = Math.Max(below, behindRows);
                }
            }

            foreach (var b in shapes[i].Bands)
            {
                if (b.Top >= own.Bottom)
                {
                    below = Math.Max(below, leftOfLine ? b.Right - own.Right : own.Left - b.Left);
                }
            }
        }

        // The boxes stand nearer the line by half its pen width when every box but the last has something below it
        // that stays right of its left edge, as a text list always does; so always for a column of one box. Over a
        // column, a box lets them only as near as that column's reach stays right of its outline
        // (docs/rendering/columns.md#when-the-boxes-are-nearer). Boxes left of their line are nearer only then.
        int pen = Pen(group), closer = pen / 2, least = int.MaxValue;
        bool nearer = true, known = !hung && boxes.Count > 1;
        for (int i = 0; i < boxes.Count - 1; i++)
        {
            if (!leftOfLine && ColumnsReach(boxes[i]) is int columns)
            {
                int margin = columns - Base(boxes[i]);
                nearer &= margin > 0;
                closer = Math.Min(closer, margin);
                least = Math.Min(least, margin);
            }
            else if (leftOfLine && ColumnsReachRight(boxes[i]) is int right)
            {
                // Mirrored: a box over columns left of their lines moves the boxes out by the program's measure.
                least = Math.Min(least, BaseRight(boxes[i]) - right);
                nearer = false;
            }
            else
            {
                known &= !HasGroups(boxes[i]);
                least = !HasGroups(boxes[i]) ? Math.Min(least, 0) : least;
                nearer &= !leftOfLine && (BelowStaysRight(boxes[i], shapes[i]) || EnclosureStaysInside(boxes[i]));
            }
        }

        closer = nearer ? closer : 0;
        if (known && least != int.MaxValue)
        {
            // Where the program can measure what hangs below every box beside the line, that alone moves the column
            // out: as far as it reaches behind a box's outline (docs/rendering/columns.md#how-far-a-column-reaches).
            need = Math.Max(0, -least);
        }

        // A hung line (styles 12 and 22) clears what is below its boxes by the gap + 1 beyond its outline, ⌊o/2⌋ − 1
        // beyond its rectangle with o the outer width it is placed by, rather than by their near gap; where the program
        // measures every box's groups, by the gap from that measure, or under a stacked box or co-managers from that
        // measure less one (docs/rendering/columns.md#the-org-plus-columns). A text list whose boxes' groups the program measures
        // stands its boxes as a column does (docs/rendering/lists-and-stacks.md#a-text-list-below).
        int horizontalGap = GapOf(group);
        int Distance(int box) => hung
            ? Math.Max(Math.Max(Near(box) - closer, need > 0 ? horizontalGap + 1 + (measured <= 0 ? (outlineNeed != int.MinValue ? outlineNeed : need + Outer(box) / 2 - 1)
                : parent >= 0 && (IsStacked(parent) || BelowCoManagers(group)) ? measured - 1 : need) : 0),
                enclosure == int.MinValue ? 0 : horizontalGap + enclosure)
            : !(known && least != int.MaxValue) && TextListNearBelow(box, boxes.Count, anyBelow, rawNeed, belowOuter, closer) is int listNear ? listNear
            : Near(box) + need - closer;
        if (hung && BelowCoManagers(group))
        {
            // Below co-managers the boxes' near edges line up with the outer co-managers': the first one's left in
            // style 12, the last one's right in style 22 (docs/rendering/assistants-and-co-managers.md#the-groups-below).
            var co = _chart.Groups[_chart.Groups[group].ParentGroup].Boxes;
            int first = co[0], last = co[co.Count - 1];
            line = leftOfLine ? _centre[last] + OwnBand(last).Right + Distance(boxes[0]) : _centre[first] + OwnBand(first).Left - Distance(boxes[0]);
        }
        else if (hung)
        {
            // The boxes' near edges line up with the parent's, and the line stands off from them. Under a stacked
            // hairline box, whose band is a unit short on its right, the right edges still line up (docs/rendering/lists-and-stacks.md#exceptions).
            // Below assistants their silent position stands at the manager's centre, and the boxes line up with the
            // manager's edges (docs/rendering/columns.md#styles-12-and-22).
            int aligned = IsSilent(parent) && _chart.Groups[GroupOf(parent)].IsAssistant && ParentOf(GroupOf(parent)) is >= 0 and var manager
                ? manager : parent;
            var own = OwnBand(aligned);
            int alignedWidth = _width[aligned];
            if (aligned != parent && IsEnclosed(GroupOf(parent)) && WholeWidth(aligned) != 0)
            {
                // A bordered manager enclosing its assistants (style 33) is as wide as the widest of them by the time it
                // is drawn, and the boxes line up with that; without a border, with its own width
                // (docs/rendering/columns.md#styles-12-and-22).
                int widest = _width[aligned];
                foreach (int b in BoxesOf(GroupOf(parent)))
                {
                    widest = IsSilent(b) ? widest : Math.Max(widest, _width[b]);
                }

                int half = _width[aligned] / 2;
                own = new Band(own.Top, own.Bottom, own.Left + half - widest / 2, own.Right - (_width[aligned] - half) + widest - widest / 2);
                alignedWidth = widest;
            }

            if (IsTextList(aligned))
            {
                // A text-list box is placed as if its border were the default, but its column's boxes line up with
                // where its real border would put its edge (docs/rendering/lists-and-stacks.md#below-a-text-list-box).
                int real = OwnOuter(aligned) / 2 - 1;
                own = new Band(own.Top, own.Bottom, own.Left + real, own.Right - real);
            }

            if (leftOfLine)
            {
                // Mirrored, the parent's right counts the room its shadow keeps on its left, not on its right
                // (docs/rendering/columns.md#styles-12-and-22).
                var (shadowLeft, _, shadowRight, _) = ShadowOf(aligned);
                own = new Band(own.Top, own.Bottom, own.Left, own.Right - shadowRight + shadowLeft);
            }

            line = leftOfLine ? own.Right - alignedWidth % 2 + (IsStacked(aligned) ? Outer(aligned) % 2 : 0) + Distance(boxes[0]) : own.Left - Distance(boxes[0]);
        }

        var shape = _work.NewContour();
        int reach = leftOfLine ? int.MinValue : int.MaxValue;
        for (int i = 0; i < boxes.Count; i++)
        {
            int edge = line + side * Distance(boxes[i]);
            int centre = edge - (leftOfLine ? ColumnBand(boxes[i]).Right : ColumnBand(boxes[i]).Left);
            if (parent < 0 && _divider[boxes[i]] != int.MinValue && _width[boxes[i]] % 2 != 0)
            {
                // A top-level box enclosing a group, an odd width across, stands a unit further from its line
                // (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
                centre += side;
            }

            _centre[boxes[i]] = centre;
            shape.AddAll(shapes[i], centre);
            reach = leftOfLine ? Math.Max(reach, centre + shapes[i].OutlineRight) : Math.Min(reach, centre + shapes[i].OutlineLeft);
            if (leftOfLine && i == boxes.Count - 1 && !IsTextListStyle(StyleOf(group)) && ChainRows(boxes[i], GapOf(group)).Right is var rowsRight && rowsRight != int.MinValue)
            {
                reach = Math.Max(reach, centre + rowsRight);
            }
        }

        _lineX[group] = line;
        _reachLeft[group] = int.MinValue;
        _reachRight[group] = int.MinValue;
        if (!leftOfLine)
        {
            // The program's own measure of how far the column reaches left: each box's groups' reach (a childless
            // box's outline) the gap and half the pen further left, and a floor half the pen inside the line where
            // the line would stand without moving nearer; a column (style 2 or 12) of one box with groups below counts that
            // line itself beside its box; a hung column's other boxes count at their own edge if that is further
            // (docs/rendering/columns.md#how-far-a-column-reaches). At the top, a box's groups count as a top-level
            // box's do, a row of one as its box, and unknown where a hung column hangs below it.
            bool lone = boxes.Count == 1 && (StyleOf(group) == 2 || hung) && HasGroups(boxes[0]);
            int far = line - closer + (lone ? 0 : pen / 2), byGroups = far;
            foreach (int b in boxes)
            {
                int? entry = !HasGroupsOutside(b) ? Base(b)
                    : parent >= 0 ? ColumnsReach(b, rows: true) : HangsBelow(b) ? null : TopGroupsReach(b);
                if (entry is not int at)
                {
                    far = int.MinValue;
                    break;
                }

                byGroups = Math.Min(byGroups, _centre[b] + at - horizontalGap - pen / 2);
                if (hung && !lone)
                {
                    at = Math.Min(at, Base(b));
                }

                far = Math.Min(far, _centre[b] + at - horizontalGap - pen / 2);
            }

            if (parent < 0)
            {
                // At the top, the chart's outline reaches a unit inside that measure.
                if (far != int.MinValue)
                {
                    shape.AddOutline(far + 1, int.MinValue);
                }
            }
            else
            {
                _reachLeft[group] = far;
                _hungReach[group] = far == int.MinValue ? int.MinValue : byGroups;
                if (StyleOf(group) is 2 or 5)
                {
                    // How far right the program counts a column or text list reaching: each box's own, ⌊o/2⌋ past its
                    // rectangle (a text list's item ⌈o/2⌉, as wide as a box's), or what is below it, if further
                    // (docs/rendering/columns.md#how-far-a-column-reaches, docs/rendering/lists-and-stacks.md#a-text-list-below).
                    int right = int.MinValue, past = StyleOf(group) == 2 ? 0 : 1;
                    foreach (int b in boxes)
                    {
                        int own = OwnBand(b).Right + (Outer(b) + past) / 2;
                        foreach (int g in _chart.Boxes[b].ChildGroups)
                        {
                            if (IsEnclosed(g))
                            {
                                continue; // within the box, which it widened
                            }

                            // A stack whose boxes have stacks below counts at its frame's outline, a unit past its line
                            // under a hairline (docs/rendering/columns.md#how-far-a-column-reaches).
                            int outline = IsPlainStack(g) && OverStacks(g) ? HairlineUnit(Outer(BoxesOf(g)[0])) : 0;
                            own = _reachRight[g] == int.MinValue || own == int.MaxValue ? int.MaxValue : Math.Max(own, _reachRight[g] + outline);
                        }

                        right = own == int.MaxValue ? int.MaxValue : Math.Max(right, _centre[b] + own);
                    }

                    _reachRight[group] = right == int.MaxValue ? int.MinValue : right;
                }
            }
        }
        else if (parent >= 0)
        {
            // The same measure mirrored, for a column left of its line: how far right it reaches.
            bool lone = boxes.Count == 1 && StyleOf(group) == 16 && HasGroups(boxes[0]);
            int far = line + closer - (lone ? 0 : pen / 2);
            foreach (int b in boxes)
            {
                int? entry = !HasGroupsOutside(b) ? BaseRight(b) : ColumnsReachRight(b);
                if (entry is not int at)
                {
                    far = int.MinValue;
                    break;
                }

                if (hung)
                {
                    at = Math.Max(at, BaseRight(b));
                }

                far = Math.Max(far, _centre[b] + at + horizontalGap + pen / 2);
            }

            _reachRight[group] = far;
        }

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
            && (!HasGroups(boxes[0]) || group == _chart.RootGroup && leftOfLine && !hung);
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

        int lastFurther = 0; // how much further the line counts beside the last box than as usual
        if (hung || leftOfLine || single || group == _chart.RootGroup)
        {
            AddLine(shape, group, Math.Max(top, split), bottom, line, halves, leftOfLine);
        }
        else
        {
            // Row by row: beside a box other than the last whose groups below stay right of its left edge, the line
            // counts only to x + 1, whatever its pen; beside the last box, when it has nothing below, half the pen
            // further when the boxes stand nearer; elsewhere as usual (docs/rendering/columns.md#how-far-a-line-reaches).
            int from = Math.Max(top, split), width = Pen(group);
            for (int i = 0; i < boxes.Count && from < bottom; i++)
            {
                int to = i < boxes.Count - 1 ? Math.Min(bottom, Math.Max(from, OwnBand(boxes[i + 1]).Top)) : bottom;
                int further = i < boxes.Count - 1
                    ? HasGroups(boxes[i]) && StaysInside(boxes[i], shapes[i]) ? -(width / 2) : 0
                    : HasGroups(boxes[i]) ? (i > 0 && HasGroups(boxes[i - 1]) && StaysInside(boxes[i - 1], shapes[i - 1]) ? -(width / 2) : 0) : closer;
                if (to > from || i == boxes.Count - 1)
                {
                    AddLine(shape, group, from, to, line, halves, leftOfLine, further);
                }

                lastFurther = i == boxes.Count - 1 ? further : 0;

                from = to;
            }
        }
        int lastBottom = OwnBand(boxes[boxes.Count - 1]).Bottom;
        if (boxes.Count > 1 && lastBottom > bottom)
        {
            // Below the last box's middle, where the line ends, it counts once as far down as that box's bottom
            // (docs/rendering/columns.md#how-far-a-line-reaches).
            int width = Pen(group);
            int at = leftOfLine ? line - 1 + width / 2 : line + 1 - width / 2 - lastFurther, atLeft = at;
            if (!leftOfLine && group != _chart.RootGroup && StyleOf(group) != 29 && !HangsFromStem(group))
            {
                // As above it, toward a box packed against it, ⌊o/2⌋ − 1 nearer its boxes (docs/rendering/columns.md#how-far-a-line-reaches).
                int po = Outer(ParentOf(group));
                atLeft = at + (po == 0 ? 0 : po / 2 - 1);
            }

            shape.Pack(new Band(bottom + 1, lastBottom, atLeft, at));
        }
        if (boxes.Count == 1 && !single && leftOfLine && !hung && group != _chart.RootGroup)
        {
            // A style 16 line to one box with groups below reaches twice as far only beside pairs, fours and trunks
            // one of whose boxes has a group below.
            int width = Pen(group);
            int twice = line - 1 + 2 * (width / 2);
            shape.AddMark(Mark.Far, new Band(top, Math.Max(top, bottom), twice, twice));

            // Below the box, down to the bottom of its subtree, the line counts twice as far for anything beside it.
            int boxBottom = OwnBand(boxes[0]).Bottom, subtreeBottom = shapes[0].Bottom;

            if (subtreeBottom > boxBottom)
            {
                shape.Pack(new Band(boxBottom + 1, subtreeBottom, twice, twice));
            }
        }

        if (!leftOfLine && !hung && HasGroupsOutside(boxes[boxes.Count - 1]))
        {
            // Below the last box, down to the bottom of its subtree, the line still counts for anything beside it: to
            // x + 1 when the box's groups stay inside it, else as far as beside a childless last box
            // (docs/rendering/columns.md#how-far-a-line-reaches).
            int last = boxes[boxes.Count - 1], width = Pen(group);
            int boxBottom = OwnBand(last).Bottom, subtreeBottom = shapes[boxes.Count - 1].Bottom;
            int at = StaysInside(last, shapes[boxes.Count - 1]) ? line + 1 : line + 1 - width / 2 - closer;
            if (subtreeBottom > boxBottom)
            {
                shape.AddMark(Mark.Below, new Band(boxBottom + 1, subtreeBottom, at, at + 1));
            }
        }

        if (nearer && !leftOfLine && !hung)
        {
            // What is below a pairs or fours box starts where the column's boxes are less the usual near gap, so a
            // nearer column starts half the pen further left than its line (docs/rendering/columns.md#the-right-side-can-stand-off-further).
            shape.AddMark(Mark.Start, new Band(top, Math.Max(top, bottom), line + need - closer, line + need - closer));
        }
        if (hung)
        {
            // The horizontal from under the parent's centre to the line; what is packed against its far end stands off
            // it as from a box with the default border (docs/rendering/columns.md#how-far-a-line-reaches).
            shape.Add(new Band(top, top, line < 0 ? line + 1 : 0, line > 0 ? line - 1 : 0, line < 0 ? Band.Line(0) : Band.NoHalf, line > 0 ? Band.Line(0) : Band.NoHalf));
        }

        // To what is beside it, a column of one box counts as a block as far out as its subtree reaches at the heights
        // its line runs, down to the bottom of its subtree; a longer column a block a row at a time
        // (docs/rendering/columns.md#packing-against-other-columns). Under a silent position, a column right of its
        // line counts box by box (the column routine's needs, docs/rendering/columns.md).
        if (parent >= 0 && StandsInRow(parent) && !leftOfLine && !hung)
        {
            PackBoxByBox(shape, boxes, shapes, line);
        }
        else if (boxes.Count == 1)
        {
            PackSide(shape, boxes, shapes, leftOfLine ? 0 : 1, top, bottom);
        }
        else
        {
            PackRows(shape, boxes, shapes, leftOfLine);
        }

        // When what is below a box reaches behind it at least as far as the box itself, and as far as moving the column
        // out has cleared, the program keeps that clear on the other side of the line instead, the gap and half the
        // line's pen further (docs/rendering/columns.md#overhang).
        // Under a parent, what is below a plain column's box must reach strictly behind it (docs/rendering/columns.md#overhang).
        bool plain = parent >= 0 && !hung && !leftOfLine;
        // A hung column of one box whose chain of assistants reaches below it keeps that clear from the line itself
        // (docs/rendering/columns.md#overhang).
        bool chainBelow = hung && boxes.Count == 1 && HasChain(boxes[0]) && shapes[0].Bottom > OwnBand(boxes[0]).Bottom;
        if (overhang > need || (below >= (plain ? 1 : 0) && below >= need) || chainBelow)
        {
            if (chainBelow)
            {
                reach = line;
            }

            if (plain)
            {
                // There the kept space is counted from the boxes' rectangles and the outline of what is below them,
                // not from the boxes' own outlines (docs/rendering/columns.md#overhang).
                int behind = int.MaxValue;
                for (int i = 0; i < boxes.Count; i++)
                {
                    int under = _belowOutlineLeft[boxes[i]];
                    if (i == boxes.Count - 1 && !IsTextListStyle(StyleOf(group)))
                    {
                        under = Math.Min(under, ChainRows(boxes[i], horizontalGap).Left);
                    }

                    if (_enclosureWidth[boxes[i]] > 0)
                    {
                        // A style 33 enclosure counts from a unit inside its group, k left of its frame
                        // (docs/rendering/lists-and-stacks.md#style-33).
                        int frame = _dividerFrame[boxes[i]], k = _dividerReach[boxes[i]];
                        under = -FloorHalf(frame - k) - k + 1;
                    }

                    behind = Math.Min(behind, _centre[boxes[i]] + Math.Min(OwnBand(boxes[i]).Left, under));
                }

                reach = behind;
            }

            if (parent < 0 && !leftOfLine)
            {
                // At the top, a box over a hung column keeps clear to a unit inside the program's measure of it: in
                // style 12, with each box over groups counted by where they reach alone, not its own edge; in style 22,
                // where the groups below its boxes reach (docs/rendering/columns.md#overhang).
                foreach (int b in boxes)
                {
                    foreach (int g in _chart.Boxes[b].ChildGroups)
                    {
                        if (StyleOf(g) == 12 && _hungReach[g] != int.MinValue)
                        {
                            reach = Math.Min(reach, _centre[b] + _hungReach[g] + 1);
                        }
                        else if (StyleOf(g) == 22)
                        {
                            foreach (int x in BoxesOf(g))
                            {
                                if (HasGroupsOutside(x) && ColumnsReach(x) is int r)
                                {
                                    reach = Math.Min(reach, _centre[b] + _centre[x] + r + 1);
                                }
                            }
                        }
                    }
                }
            }

            // It counts for centring, and is kept below the boxes, down to the bottom of their subtrees; at the line's
            // heights it waits for the group above (see PlaceGroup, docs/rendering/columns.md#overhang).
            var kept = leftOfLine ? new Band(top, Math.Max(top, bottom), line, reach + horizontalGap + pen / 2)
                : new Band(top, Math.Max(top, bottom), reach - horizontalGap - pen / 2, line);
            shape.AddUnpacked(kept.Left, kept.Right);
            int boxBottom = int.MinValue, subtreeBottom = int.MinValue;
            for (int i = 0; i < boxes.Count; i++)
            {
                boxBottom = Math.Max(boxBottom, OwnBand(boxes[i]).Bottom);
                subtreeBottom = Math.Max(subtreeBottom, shapes[i].Bottom);
            }

            if (subtreeBottom > boxBottom)
            {
                shape.Pack(new Band(boxBottom + 1, subtreeBottom, kept.Left, kept.Right));
            }

            shape.AddMark(Mark.OwnOverhang, kept);
        }

        return shape;
    }

    /// <summary>
    /// How far what hangs from the silent positions of a box's chain of assistants reaches, from the box's centre, the
    /// gap further out on each side, and at least as far as its boxes would centred under the silent position: the program measures it so for the box's overhang in a column and for the outline
    /// a pairs or fours group is centred by (docs/rendering/columns.md#overhang). <see cref="int.MaxValue"/> and
    /// <see cref="int.MinValue"/> when there is none.
    /// </summary>
    private (int Left, int Right) ChainRows(int box, int gap)
    {
        int left = int.MaxValue, right = int.MinValue;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (ArrangementOf(g) != Arrangement.Chain)
            {
                continue;
            }

            foreach (int position in BoxesOf(g))
            {
                if (IsSilent(position) && HasGroups(position) && _belowOutlineLeft[position] != int.MaxValue)
                {
                    // At least as far as its boxes would reach centred under the silent position, at their outlines;
                    // a text list's counted by the default border's.
                    int from = _belowOutlineLeft[position], to = _belowOutlineRight[position];
                    foreach (int hanging in _chart.Boxes[position].ChildGroups)
                    {
                        foreach (int b in BoxesOf(hanging))
                        {
                            var own = OwnBand(b);
                            int beyond = OutlineBeyondReach(IsTextList(b) ? DefaultOuter : Outer(b));
                            from = Math.Min(from, own.Left - beyond);
                            to = Math.Max(to, own.Right + beyond);
                        }
                    }

                    left = Math.Min(left, _centre[position] + from - gap);
                    right = Math.Max(right, _centre[position] + to + gap);
                }
            }
        }

        return (left, right);
    }

    /// <summary>
    /// The least centre at which a subtree clears others already placed, band by band, the horizontal gap + its
    /// outline width apart, as subtrees in a row are packed. Subtrees on the two sides of a column's line are packed
    /// against each other this way where they are at the same heights; a box right of a line also clears the whole
    /// subtree left of it in its row.
    /// </summary>
    private int Spacing(int box) => GapOf(GroupOf(box)) + EvenOuter(box);

    private int Clear(List<(Contour Contour, int Centre)> placed, Contour shape, int box, int centre, int spacing = -1, bool far = true,
        int across = 0)
    {
        spacing = spacing < 0 ? Spacing(box) : spacing;
        for (int p = 0; p < placed.Count; p++)
        {
            var (other, at) = placed[p];
            // A style 16 line to one box with groups below reaches twice as far for the boxes of pairs, fours and
            // trunks with groups below (docs/rendering/columns.md#how-far-a-line-reaches). The first
            // <paramref name="across"/> lie across a trunk, cleared by the gap further.
            int clear = other.ClearBeside(shape, p < across ? spacing + GapOf(GroupOf(box)) : spacing, SmallerHalf(Outer(box)), far);
            if (clear != int.MinValue)
            {
                centre = Math.Max(centre, at + clear);
            }
        }

        return centre;
    }

    /// <summary>Pairs, with any silent position on the line and its subtree below the others.</summary>
    private Contour PlacePairsAndSilent(int group, int parent, Contour[] shapes)
    {
        var all = BoxesOf(group);
        var boxes = Placed(group);
        if (ReferenceEquals(boxes, all))
        {
            return PlacePairs(group, parent, boxes, shapes, int.MinValue);
        }

        var placedShapes = _work.ShapeArrays.Rent(boxes.Count);
        for (int i = 0, k = 0; i < all.Count; i++)
        {
            if (!IsSilent(all[i]))
            {
                placedShapes[k++] = shapes[i];
            }
        }

        // The line runs on through the silent position, down to the lowest reach of the boxes' subtrees, whether or
        // not groups hang from it, so those subtrees clear it down to there
        // (docs/rendering/assistants-and-co-managers.md#the-silent-position-and-what-hangs-from-it).
        int lineBottom = int.MinValue;
        foreach (int b in all)
        {
            if (IsSilent(b))
            {
                lineBottom = Math.Max(lineBottom, _top[b] + _height[b]);
            }
        }

        var shape = PlacePairs(group, parent, boxes, placedShapes, lineBottom);
        _work.ShapeArrays.Return(placedShapes);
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

    /// <summary>Whether a box has a text list (style 5 or 18) below it.</summary>
    private bool OverTextList(int box)
    {
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (IsTextListStyle(StyleOf(g)))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Pairs (style 3): the line comes down from the parent's centre, with the first, third… boxes to its left and
    /// the second, fourth… to its right, each side's edges lined up against the line. The right side moves out as
    /// far as its subtrees need to clear the left side's.
    /// </summary>
    /// <summary>
    /// The program's measure of how far left a box's only group reaches, relative to the box's centre, when that group is
    /// a style 12 column hung below it (docs/rendering/columns.md#how-far-a-column-reaches); null otherwise.
    /// </summary>
    private int? HungReach(int box) =>
        OverHungColumn(box) && OnlyGroup(box) is var hung && !BoxesLeftOfLine(hung) && _reachLeft[hung] != int.MinValue ? _reachLeft[hung] : null;

    /// <summary>
    /// How far beyond the near gap a box on the right of a pairs line stands for what reaches towards the line, given
    /// <paramref name="reach"/>, how far its subtree does past its own band: a box over a style 12 column keeps the
    /// program's measure of that column the gap from the line; a style 18 list deeper down reaching furthest counts its
    /// boxes' own border where the reach runs past them (docs/rendering/columns.md#pairs-style-3).
    /// </summary>
    private int RightOfPairsLine(int group, int box, Contour shape, int reach)
    {
        if (HungReach(box) is int hung)
        {
            return GapOf(group) - hung - Near(box) + OwnBand(box).Left;
        }

        // Where the reach runs past that list's own boxes, as a line's kept space does, they count by their own border.
        return reach > 0 && DeepTextList(box, 18) is (int deep, int end, false) && deep >= 0 && shape.Left < end ? reach - TextListInset(deep) : reach;
    }

    private Contour PlacePairs(int group, int parent, List<int> boxes, Contour[] shapes, int lineBottom)
    {
        int top = LineTop(group, parent), bottom = Math.Max(Middle(boxes[boxes.Count - 1]), lineBottom);
        int needLeft = 0, needRight = 0, needLeftBesideLists = 0;
        bool oneSided = IsOneSided(group);
        for (int i = 0; i < boxes.Count; i++)
        {
            bool right = OnRight(group, i);
            int need = Clearance(shapes[i], boxes[i], OwnBand(boxes[i]), right, top, bottom);
            need = right ? RightOfPairsLine(group, boxes[i], shapes[i], need) : need;
            if (right)
            {
                needRight = Math.Max(needRight, need);
            }
            else
            {
                needLeft = Math.Max(needLeft, need);
                if (!OverTextList(boxes[i]))
                {
                    needLeftBesideLists = Math.Max(needLeftBesideLists, need);
                }
            }
        }

        var shape = _work.NewContour();
        var left = _work.Placed;
        left.Clear();
        for (int i = 0; i < boxes.Count; i++)
        {
            if (OnRight(group, i))
            {
                continue;
            }

            int centre = -Near(boxes[i]) - needLeft - OwnBand(boxes[i]).Right;
            _centre[boxes[i]] = centre;
            left.Add((shapes[i], centre));
            shape.AddAll(shapes[i], centre);
        }

        // The right side stands as far from the line as the group's last box's subtree below starts right of the
        // box's own left, + 1, when that box is on the right and that is more than the near gap (docs/rendering/columns.md).
        for (int i = boxes.Count - 1; i == boxes.Count - 1 && OnRight(group, i); i++)
        {
            var own = OwnBand(boxes[i]);
            int below = StartBelow(boxes[i], shapes[i]);

            if (below != int.MaxValue)
            {
                needRight = Math.Max(needRight, below - own.Left + 1 - Near(boxes[i]));
            }
        }

        // The program's column routine (0x41D011) also keeps the right side as far beyond the near gap as any right
        // subtree but the last row's reaches left of its box, and, when the last box is on the right, as the gap its
        // subtree leaves when packed against the left side (the horizontal gap apart) less twice that gap: measured
        // from the left box, but added beyond the left side's push (docs/rendering/columns.md).
        int gap = GapOf(group);
        int lastRow = oneSided ? boxes.Count - 1 : boxes.Count - 2 + boxes.Count % 2;
        for (int i = 0; i < lastRow; i++)
        {
            if (OnRight(group, i))
            {
                needRight = Math.Max(needRight, RightOfPairsLine(group, boxes[i], shapes[i], ReachLeftOf(shapes[i], boxes[i])));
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
            // The last box on the right, in a group of more than two, clears the left side as it stood before
            // text lists below its boxes pushed it out: that push moves the left side only
            // (docs/rendering/columns.md#the-last-box-keeps-its-own-push).
            int shift = i == boxes.Count - 1 && boxes.Count > 2 ? needLeft - needLeftBesideLists : 0;
            for (int j = 0; j < left.Count && shift != 0; j++)
            {
                left[j] = (left[j].Item1, left[j].Item2 + shift);
            }

            var own = OwnBand(boxes[i]);
            int centre = Near(boxes[i]) + needRight - own.Left;
            int packed = Clear(left, shapes[i], boxes[i], centre);
            int cleared = centre;
            if (HasGroups(boxes[i]))
            {
                // A box with groups below clears the whole subtree beside it in its row, as a bounding box
                // (docs/rendering/columns.md); a childless one only what is at its own height.
                var (beside, at) = left[i / 2];
                cleared = ColumnsReach(boxes[i]) is int reach
                    ? Math.Max(cleared, ClearLineAtEdge(left, boxes[i], shapes[i], reach, centre))
                    : OverColumnsOnly(boxes[i]) ? cleared
                    : Math.Max(cleared, at + RightBeside(beside, BlockBottom(boxes[i], shapes[i]), own) + Spacing(boxes[i]) - own.Left);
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

            for (int j = 0; j < left.Count && shift != 0; j++)
            {
                left[j] = (left[j].Item1, left[j].Item2 - shift);
            }
        }

        for (int i = 0; i < boxes.Count; i++)
        {
            if (!OnRight(group, i))
            {
                continue;
            }

            int centre = Near(boxes[i]) + needRight - OwnBand(boxes[i]).Left
                + (i == boxes.Count - 1 ? lastPush : 0);
            _centre[boxes[i]] = centre;
            _ownPush[boxes[i]] = i == boxes.Count - 1 ? lastPush : 0;
            shape.AddAll(shapes[i], centre);
        }

        // To what is beside the group, a side of a one-sided group counts as a block as far out as its subtrees reach at
        // the heights the line runs, from its first box's top down (the column routine's needs, docs/rendering/columns.md);
        // a two-sided group counts only by the program's outline, a pair at a time
        // (docs/rendering/columns.md#packing-against-other-columns).
        if (oneSided)
        {
            PackSide(shape, boxes, shapes, OnRight(group, 0) ? 1 : 0, top, bottom);
            if (!OnRight(group, 0))
            {
                // To what is beside it, style 23's empty side counts as far out as a box with the default border would
                // stand, its near gap from the line, and what is packed against it stands off it as from such a box:
                // from the last box's outline down to the line's bottom. Above that, and beside a staggered row's lower
                // boxes when the group hangs from an upper box, only the line counts
                // (docs/rendering/assistants-and-co-managers.md#one-sided-styles-23-and-29).
                int edge = GapOf(group) + DefaultOuter / 2, last = boxes[boxes.Count - 1];
                int from = Math.Max(OwnBand(last).Top - SmallerHalf(Outer(last)),
                    UnderUpperBox(group) ? Math.Min(bottom, Math.Max(top, LowerRowBottom(GroupOf(parent)))) : top);
                if (from < bottom)
                {
                    shape.Pack(new Band(from, bottom, edge, edge, Band.NoHalf, Band.MirroredLine));
                }
            }
        }
        else
        {
            PackRows(shape, boxes, shapes, leftOfLine: true, step: 2, both: true);
            if (parent >= 0 && IsSilent(parent))
            {
                // Below a silent position, which takes no room, the first pair's outline starts where the line leaves
                // it (docs/rendering/columns.md#packing-against-other-columns).
                PackAboveFirstRow(shape, boxes, shapes, 2, top);
            }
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
    private Contour PlaceSplitRows(int group, int parent, Contour[] shapes)
    {
        var boxes = BoxesOf(group);
        int top = LineTop(group, parent), bottom = Middle(boxes[boxes.Count - 1]);
        // The left half's columns are 0 and 1, the right's 2 and 3.
        int columns = Math.Min(4, boxes.Count), leftColumns = Math.Min(2, columns);
        var shape = _work.NewContour();
        var placed = _work.Placed;
        placed.Clear();
        int leftPlaced = 0; // how many of placed are the left half's
        for (int side = 0; side < 2; side++)
        {
            bool right = side == 1;
            if (right)
            {
                leftPlaced = placed.Count;
            }

            int from = 2 * side, to = right ? columns : leftColumns; // the half's columns
            for (int k = 0; k < to - from; k++)
            {
                int column = right ? from + k : to - 1 - k; // nearest the trunk first
                bool nearest = k == 0;
                int edge = right ? int.MinValue : int.MaxValue; // the column's edge nearest the trunk
                for (int i = column; i < boxes.Count; i += 4)
                {
                    var own = OwnBand(boxes[i]);
                    int at;
                    if (nearest)
                    {
                        int near = Near(boxes[i]) + Clearance(shapes[i], boxes[i], own, right, top, bottom);
                        if (right && i == boxes.Count - 1)
                        {
                            // As in pairs, the group's last box stands further out when what is below it starts well
                            // right of its own left (docs/rendering/columns.md#the-right-side-can-stand-off-further).
                            int below = StartBelow(boxes[i], shapes[i]);

                            if (below != int.MaxValue)
                            {
                                near = Math.Max(near, below - own.Left + 1);
                            }
                        }

                        // The right half's also clears the left half's subtrees, as a pairs group's right side does.
                        int packed = right ? Clear(placed, shapes[i], boxes[i], int.MinValue) : int.MinValue;
                        at = right ? (packed == int.MinValue ? near : Math.Max(near, packed + own.Left)) : -near;
                        int beside = i - column + leftColumns - 1; // the box left of the trunk in its row
                        if (right && HasGroups(boxes[i]) && beside >= 0)
                        {
                            // A box with groups below clears the whole subtree beside it in its row, as in pairs.
                            at = Math.Max(at, _centre[boxes[beside]] + RightBeside(shapes[beside], shapes[i].Bottom, own) + Spacing(boxes[i]));
                        }
                    }
                    else
                    {
                        // Packed against the columns placed so far, as a row's boxes are; on the right, what is left of
                        // the trunk by the gap further (docs/rendering/columns.md#trunks-styles-8-and-15).
                        int centre = right ? Clear(placed, shapes[i], boxes[i], int.MinValue, across: leftPlaced) : ClearMirrored(placed, shapes[i], boxes[i]);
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
            for (int column = from; column < to; column++)
            {
                for (int i = column; i < boxes.Count; i += 4)
                {
                    int near = Near(boxes[i]), centre = _centre[boxes[i]];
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
                shape.Reset();
                for (int p = 0; p < placed.Count; p++)
                {
                    var (s, c) = placed[p];
                    bool moved = false;
                    for (int column = from; column < to; column++)
                    {
                        for (int i = column; i < boxes.Count; i += 4)
                        {
                            moved |= ReferenceEquals(shapes[i], s);
                        }
                    }

                    placed[p] = (s, moved ? c + by : c);
                    shape.AddAll(s, placed[p].Item2);
                }

                for (int column = from; column < to; column++)
                {
                    for (int i = column; i < boxes.Count; i += 4)
                    {
                        _centre[boxes[i]] += by;
                    }
                }
            }
        }

        _lineX[group] = 0;
        if (boxes.Count == 1 && HasGroups(boxes[0]))
        {
            // A trunk to one box with groups below counts down to its joining line, and again from below the box down
            // to the bottom of what hangs below it, but not beside the box (docs/rendering/columns.md#trunks-styles-8-and-15).
            int below = shape.Bottom;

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
    private int ClearMirrored(List<(Contour Contour, int Centre)> placed, Contour shape, int box)
    {
        int spacing = Spacing(box), half = SmallerHalf(Outer(box)), centre = int.MaxValue;
        foreach (var (other, at) in placed)
        {
            foreach (var b in shape.Bands)
            {
                foreach (var a in other.Bands)
                {
                    if (a.Overlaps(b))
                    {
                        centre = Math.Min(centre, at + a.Left - b.Right - spacing - OwnHalf(a.HalfLeft, half) - OwnHalf(b.HalfRight, half));
                    }
                }
            }
        }

        return centre;
    }

    /// <summary>
    /// The least centre at which what is below a pairs or fours box right of its line, over columns, clears the
    /// subtrees placed on its left, as the program packs it: moved left as far as its measure of those columns is
    /// inside the box's outline, so that their line counts as if it stood at the box's edge
    /// (docs/rendering/columns.md#packing-against-other-columns).
    /// </summary>
    private int ClearLineAtEdge(List<(Contour Contour, int Centre)> placed, int box, Contour shape, int reach, int centre)
    {
        var moved = _work.NewContour();
        moved.AddBelow(shape, OwnBand(box).Bottom, Base(box) - reach);
        centre = Clear(placed, moved, box, centre);
        _work.Release(moved);
        return centre;
    }

    /// <summary>
    /// How far down a pairs or fours box right of its line clears the subtree beside it as a bounding box: to the
    /// bottom of its own subtree when any group below it is a column or other style the column routine outlines down
    /// to its bottom; over rows alone, only to the bottom of those rows' boxes. Below that, the box's subtree packs by
    /// its outline (docs/rendering/columns.md#packing-against-other-columns).
    /// </summary>
    private bool OverColumnsOnly(int box)
    {
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (ArrangementOf(g) != Arrangement.Column)
            {
                return false;
            }
        }
        return true;
    }

    private int BlockBottom(int box, Contour shape)
    {
        int bottom = OwnBand(box).Bottom;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            if (ArrangementOf(g) != Arrangement.Row)
            {
                return shape.Bottom;
            }

            foreach (int b in BoxesOf(g))
            {
                bottom = Math.Max(bottom, OwnBand(b).Bottom);
            }
        }

        return bottom;
    }

    /// <summary>
    /// How far right the subtree beside a box right of a line reaches, for the box to clear it as a bounding box: over
    /// the heights from the box's top down to <paramref name="bottom"/>. What hangs lower doesn't count
    /// (docs/rendering/columns.md#packing-against-other-columns).
    /// </summary>
    private static int RightBeside(Contour beside, int bottom, Band own)
    {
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

    /// <summary>
    /// A column below a silent position, packed box by box: on its right, each box but the last from its top to the
    /// next box's as far as its subtree reaches, and the last box below its rectangle as far as its subtree reaches; on
    /// its left, from the first box's top to the bottom of the subtrees, a unit right of where its line counts
    /// (docs/rendering/rows.md#silent-positions).
    /// </summary>
    private void PackBoxByBox(Contour shape, List<int> boxes, Contour[] shapes, int line)
    {
        int bottom = int.MinValue;
        for (int i = 0; i < boxes.Count; i++)
        {
            var own = OwnBand(boxes[i]);
            bool last = i == boxes.Count - 1;
            int from = last ? own.Bottom + 1 : own.Top, to = last ? int.MinValue : OwnBand(boxes[i + 1]).Top - 1;
            int right = int.MinValue;
            foreach (var band in shapes[i].Bands)
            {
                bottom = Math.Max(bottom, band.Bottom);
                if (!last || band.Bottom >= from)
                {
                    right = Math.Max(right, _centre[boxes[i]] + band.Right);
                    to = last ? Math.Max(to, band.Bottom) : to;
                }
            }

            if (right != int.MinValue && to >= from)
            {
                shape.Pack(new Band(from, to, right - 1, right));
            }
        }

        int width = Pen(GroupOf(boxes[0]));
        int at = line + 2 - width / 2;
        shape.Pack(new Band(OwnBand(boxes[0]).Top, bottom, at, at));
    }

    /// <summary>
    /// The program's outline of a column or pairs group, a row at a time (<c>0x436EB0</c>): beside each row but the
    /// last, from its top down to the next row's top, as far out as its first box's subtree reaches; beside the last
    /// row, its rectangles, down to their bottom; and from there down to the bottom of the group's subtrees, as far
    /// out as the last row's first box's subtree reaches. A column's rows are its boxes; a pairs group's are its pairs,
    /// and only the side its first boxes are on counts so. Packs the far side of the line, both sides when
    /// <paramref name="both"/> (docs/rendering/columns.md#packing-against-other-columns).
    /// </summary>
    private void PackRows(Contour shape, List<int> boxes, Contour[] shapes, bool leftOfLine, int step = 1, bool both = false, int shortRow = int.MinValue)
    {
        int groupBottom = int.MinValue;
        for (int i = 0; i < boxes.Count; i++)
        {
            groupBottom = Math.Max(groupBottom, OwnBand(boxes[i]).Bottom);
            foreach (var band in shapes[i].Bands)
            {
                groupBottom = Math.Max(groupBottom, band.Bottom);
            }
        }

        int last = (boxes.Count - 1) / step * step;
        for (int i = 0; i <= last; i += step)
        {
            var own = OwnBand(boxes[i]);
            int left = int.MaxValue, right = i + step > boxes.Count ? shortRow : int.MinValue;
            for (int j = i; j < Math.Min(boxes.Count, i + step); j++)
            {
                var box = OwnBand(boxes[j]);
                left = Math.Min(left, _centre[boxes[j]] + box.Left);
                right = Math.Max(right, _centre[boxes[j]] + box.Right);
                foreach (var band in shapes[j].Bands)
                {
                    left = Math.Min(left, _centre[boxes[j]] + band.Left);
                    right = Math.Max(right, _centre[boxes[j]] + band.Right);
                }
            }

            int from, to;
            if (i < last)
            {
                from = own.Top;
                to = OwnBand(boxes[i + step]).Top;
            }
            else
            {
                from = own.Bottom;
                for (int j = i; j < boxes.Count; j++)
                {
                    from = Math.Max(from, OwnBand(boxes[j]).Bottom);
                }

                to = groupBottom;
            }

            if (to > from)
            {
                if (leftOfLine || both)
                {
                    shape.Pack(new Band(from, to, left, left + 1));
                }

                if (!leftOfLine || both)
                {
                    shape.Pack(new Band(from, to, right - 1, right));
                }
            }
        }
    }

    /// <summary>
    /// The outline of a group's first row of <paramref name="step"/> boxes from <paramref name="top"/> down to the row's
    /// top, as <see cref="Mark.Row"/> marks, on both sides, as far out as the row's boxes and their subtrees reach, and on the right at least to
    /// <paramref name="shortRow"/>.
    /// </summary>
    private void PackAboveFirstRow(Contour shape, List<int> boxes, Contour[] shapes, int step, int top, int shortRow = int.MinValue)
    {
        int from = OwnBand(boxes[0]).Top;
        if (from <= top)
        {
            return;
        }

        int left = int.MaxValue, right = shortRow;
        for (int j = 0; j < Math.Min(step, boxes.Count); j++)
        {
            var own = OwnBand(boxes[j]);
            left = Math.Min(left, _centre[boxes[j]] + own.Left);
            right = Math.Max(right, _centre[boxes[j]] + own.Right);
            foreach (var band in shapes[j].Bands)
            {
                left = Math.Min(left, _centre[boxes[j]] + band.Left);
                right = Math.Max(right, _centre[boxes[j]] + band.Right);
            }
        }

        // Only a row packs against it: an assistant chain beside the parent doesn't
        // (docs/rendering/columns.md#packing-against-other-columns).
        shape.AddMark(Mark.Row, new Band(top, from, left, left + 1));
        shape.AddMark(Mark.Row, new Band(top, from, right - 1, right));
    }

    /// <summary>
    /// A column's, or a one-sided pairs group's, block: its boxes from the first one's top down to the bottom of their
    /// subtrees, as far out as they reach at the line's heights (docs/rendering/columns.md#packing-against-other-columns).
    /// <paramref name="side"/> is 0 for a block left of the line, 1 for one right of it.
    /// </summary>
    private void PackSide(Contour shape, List<int> boxes, Contour[] shapes, int side, int top, int bottom)
    {
        var line = new Band(top, bottom, 0, 0);
        int blockTop = int.MaxValue, blockBottom = int.MinValue, left = int.MaxValue, right = int.MinValue;
        for (int i = 0; i < boxes.Count; i++)
        {
            blockTop = Math.Min(blockTop, OwnBand(boxes[i]).Top);
            foreach (var band in shapes[i].Bands)
            {
                blockBottom = Math.Max(blockBottom, band.Bottom);
                if (band.Overlaps(line))
                {
                    left = Math.Min(left, _centre[boxes[i]] + band.Left);
                    right = Math.Max(right, _centre[boxes[i]] + band.Right);
                }
            }
        }

        if (left != int.MaxValue)
        {
            shape.Pack(side == 0 ? new Band(blockTop, blockBottom, left, left + 1) : new Band(blockTop, blockBottom, right - 1, right));
        }
    }

    /// <summary>
    /// Fours (style 4): two lines hung from a joining line under the parent, each with a column either side, the
    /// boxes going left of the first line, right of it, left of the second, right of it, then the next row. The two
    /// middle columns' boxes are the horizontal gap + an outline width apart, each column moves out as far as its
    /// subtrees need to clear the column before it, and the parent is midway between the lines; with only two boxes,
    /// it is where the second line would be, a near gap right of the second box.
    /// </summary>
    private Contour PlaceFours(int group, int parent, Contour[] shapes)
    {
        var boxes = BoxesOf(group);
        int top = _joining[group];
        Span<int> lineBottom = stackalloc int[] { top, top };
        for (int i = 0; i < boxes.Count; i++)
        {
            int line = i % 4 < 2 ? 0 : 1;
            lineBottom[line] = Math.Max(lineBottom[line], Middle(boxes[i]));
        }

        Span<int> need = stackalloc int[4], width = stackalloc int[4];
        for (int i = 0; i < boxes.Count; i++)
        {
            int slot = i % 4;
            var own = ColumnBand(boxes[i]);
            // Both columns of the second line keep clear of it as far down as either line runs
            // (docs/rendering/columns.md#fours-style-4).
            need[slot] = Math.Max(need[slot], Clearance(shapes[i], boxes[i], own, slot % 2 == 1, top, slot >= 2 ? Math.Max(lineBottom[0], lineBottom[1]) : lineBottom[slot / 2]));
            width[slot] = Math.Max(width[slot], own.Right - own.Left);
        }

        // The middle columns are spaced row by row: the widest pair of a row's second and third boxes counts. Boxes
        // share their level's width, so that is the widest of each, but for a box enclosing a group, which keeps its own
        // (docs/rendering/columns.md#fours-style-4).
        // Each box stands its own near gap from its line, and the middle boxes ⌊(gap + o)/2⌋ of each one's apart
        // (docs/rendering/columns.md#fours-style-4).
        int across = 0, gap = GapOf(group);
        for (int i = 2; i < boxes.Count; i += 4)
        {
            Band a = ColumnBand(boxes[i - 1]), b = ColumnBand(boxes[i]);
            across = Math.Max(across, Near(boxes[i - 1]) + a.Right - a.Left + (gap + Outer(boxes[i - 1])) / 2
                + (gap + Outer(boxes[i])) / 2 + b.Right - b.Left + Near(boxes[i]));
        }


        // As in pairs, a column right of its line stands as far from it as the subtree below its box in the last row
        // starts right of the box's own left, + 1 (docs/rendering/columns.md#the-right-columns-can-stand-off-further).
        for (int slot = 1; slot < 4; slot += 2)
        {
            int index = 4 * ((boxes.Count - 1) / 4) + slot; // its box in the last row
            if (index >= boxes.Count)
            {
                continue;
            }

            var own = ColumnBand(boxes[index]);
            int below = StartBelow(boxes[index], shapes[index]);

            if (below != int.MaxValue && below - own.Left + 1 - Near(boxes[index]) > need[slot])
            {
                need[slot] = below - own.Left + 1 - Near(boxes[index]);
            }
        }

        var centres = _work.CentreArrays.Rent(boxes.Count);
        var placed = _work.Placed;
        var firstColumn = _work.PlacedBeside;
        placed.Clear();
        firstColumn.Clear();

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
                // The middle: slot 2's boxes the gap + an outline width right of slot 1's.
                line2 = line1 + need[1] + across + need[2];
                line = line2;
            }

            int extra = 0, clippedExtra = 0;
            for (int i = slot; i < boxes.Count; i += 4)
            {
                var own = ColumnBand(boxes[i]);
                int near = Near(boxes[i]);
                int centre = slot % 2 == 0 ? line - near - need[slot] - own.Right : line + near + need[slot] - own.Left;
                int cleared = Clear(placed, shapes[i], boxes[i], centre);
                if (slot == 2)
                {
                    // The program packs the middle columns against the first with the boxes the horizontal gap apart,
                    // then sets them the near gaps apart: the first column counts 22 further right (docs/rendering/columns.md).
                    cleared = Math.Max(cleared, Clear(firstColumn, shapes[i], boxes[i], centre));
                }

                if (slot % 2 == 1 && i >= lastRow)
                {
                    // A box of the last row with groups below right of its line clears the whole subtree left of the
                    // line in its row, as a bounding box: the group's last box always, another only when nothing below
                    // it reaches behind its left edge (docs/rendering/columns.md#packing-against-other-columns). Below
                    // other boxes of its column, that is all the last box moves the column; any further push from
                    // packing its subtree stays with that box alone, as in pairs
                    // (docs/rendering/columns.md#the-last-box-keeps-its-own-push).
                    int bounded = centre;
                    if (HasGroups(boxes[i]) && (i == boxes.Count - 1 || shapes[i].Left >= own.Left))
                    {
                        // The box beside counts where it would be without its own column's push.
                        int beside = i - 1;
                        bounded = ColumnsReach(boxes[i]) is int reach
                            ? Math.Max(bounded, ClearLineAtEdge(placed, boxes[i], shapes[i], reach, centre))
                            : OverColumnsOnly(boxes[i]) ? bounded
                            : Math.Max(bounded, centres[beside] + need[slot - 1] + RightBeside(shapes[beside], BlockBottom(boxes[i], shapes[i]), own) + Spacing(boxes[i]) - own.Left);
                    }
                    if (i >= 4 && i == boxes.Count - 1)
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
                var own = ColumnBand(boxes[i]);
                centres[i] = slot % 2 == 0 ? line - Near(boxes[i]) - need[slot] - own.Right : line + Near(boxes[i]) + need[slot] - own.Left;
                if (i == boxes.Count - 1)
                {
                    centres[i] += lastPush;
                    _ownPush[boxes[i]] = lastPush;
                }

                placed.Add((shapes[i], centres[i]));
                if (slot == 0)
                {
                    firstColumn.Add((shapes[i], centres[i] + GapOf(group)));
                }
            }
        }

        // The parent goes midway between the lines; with two boxes, a near gap right of the second.
        int middle = boxes.Count == 2
            ? line1 + 2 * Near(boxes[1]) + need[1] + width[1]
            : FloorHalf(line1 + need[1] + line2 - need[2]);
        var shape = _work.NewContour();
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
        bool byNeeds = AnyHasGroups(boxes);
        if (boxes.Count > 3 || boxes.Count == 3 && !byNeeds)
        {
            _lineX2[group] = drawn2 - middle;
            AddLine(shape, group, top, lineBottom[1], line2 - middle); // packed where the boxes are placed from
        }
        else if (boxes.Count == 3)
        {
            _lineX2[group] = drawn2 - middle;
            shape.AddUnpacked(line2 - middle - 1, line2 - middle - 1);
            // A line above keeps clear of it all the same, as of a line (docs/rendering/columns.md#fours-beside-a-neighbour).
            shape.AddMark(Mark.Line, new Band(top, lineBottom[1], line2 - middle - 1, line2 - middle - 1));
        }
        else if (boxes.Count == 2 && !byNeeds)
        {
            AddLine(shape, group, top, lineBottom[0], 0);
        }

        int shortRow = (boxes.Count == 2 ? 0 : line2 - middle) - 1;
        PackRows(shape, boxes, shapes, leftOfLine: true, step: 4, both: true, shortRow: shortRow);
        if (parent >= 0 && IsSilent(parent))
        {
            // Below a silent position the first four's outline starts where the line leaves it, as pairs' does.
            PackAboveFirstRow(shape, boxes, shapes, 4, LineTop(group, parent), boxes.Count < 4 ? shortRow : int.MinValue);
        }

        _work.CentreArrays.Return(centres);
        return shape;
    }

    /// <summary>
    /// A group's line, as a band down from where it starts. A pairs or fours line reaches to x − 1 whatever its pen;
    /// a column's or text list's reaches x + 1 less <paramref name="halves"/> half pen widths; a top-level group's line
    /// reaches x + 1 less half its pen on its left, and <paramref name="further"/> further. A line with its boxes on its left is the mirror image, and a
    /// top-level one reaches x − 1 + two half pen widths on its right (docs/rendering/columns.md#how-far-a-line-reaches).
    /// </summary>
    private void AddLine(Contour shape, int group, int top, int bottom, int x, int halves = -1, bool mirrored = false, int further = 0)
    {
        int width = Pen(group);
        int left, right, lineShort = 0;
        short halfLeft = Band.NoHalf, halfRight = Band.NoHalf;
        if (mirrored)
        {
            left = x - 1 + halves * (width / 2);
            // A top-level mirrored line counts a pen's width right, less one; a unit less beside several top boxes
            // (docs/rendering/columns.md#how-far-a-line-reaches).
            right = group == _chart.RootGroup ? x - 1 + 2 * (width / 2) - (BoxesOf(group).Count > 1 ? 1 : 0) : left;
            if (group != _chart.RootGroup)
            {
                halfRight = Band.MirroredLine;
            }
        }
        else
        {
            // A trunk below a parent (styles 8 and 15) counts as x − ⌊o/2⌋, so that a box packed against it stands its
            // near gap from it (docs/rendering/columns.md#trunks).
            right = halves >= 0 ? x + 1 - halves * (width / 2) - further
                : HangsFromTrunk(group) && group != _chart.RootGroup ? x - Outer(BoxesOf(group)[0]) / 2 : x - 1;
            // A top-level group's line counts on its left as a column's does, x + 1 − ⌊w/2⌋ (docs/rendering/columns.md);
            // so does style 29's, whose boxes are all right of it (docs/rendering/assistants-and-co-managers.md#other-assistant-styles).
            left = group == _chart.RootGroup || StyleOf(group) == 29 ? x + 1 - width / 2 : right;
            if (halves < 0 && group != _chart.RootGroup && !HangsFromTrunk(group))
            {
                // A pairs or fours line reaches ⌊o/2⌋ − 1 short of x − 1 by its parent's border, but what is packed
                // against it from the right stands off it as from a box with the default border, whatever the borders
                // around it; the chart's outline keeps it at x − 1 (docs/rendering/columns.md#how-far-a-line-reaches).
                lineShort = Outer(ParentOf(group)) / 2 - 1;
                halfRight = Band.Line(lineShort);
                // Style 23's, with nothing on its right, reaches a unit further: what is packed against it stands its
                // near gap + 1 from it (docs/rendering/assistants-and-co-managers.md#one-sided-styles-23-and-29).
                right += StyleOf(group) == 23 ? 1 : 0;
            }
            if (halves >= 0 && group != _chart.RootGroup && StyleOf(group) != 29 && !HangsFromStem(group))
            {
                // Toward a box packed against it on its left, a column's or text list's line counts ⌊o/2⌋ − 1 nearer
                // its boxes, so that the box stands the gap + ⌊o/2⌋ + 1 from it, not its near gap; under a box without
                // a border, at its reach, but a box packed against it a unit further out. Toward a line it counts from
                // itself (docs/rendering/columns.md#how-far-a-line-reaches).
                int po = Outer(ParentOf(group)), nearer = po == 0 ? 0 : po / 2 - 1;
                left = right + nearer;
                halfLeft = po == 0 ? Band.ReachLine : Band.ColumnLine(nearer);
            }
        }

        bottom = Math.Max(top, bottom);
        bool underSilent = group != _chart.RootGroup && StandsInRow(ParentOf(group));
        if (UnderUpperBox(group) || underSilent)
        {
            // Beside a staggered row's lower boxes, a line under an upper box keeps them only their near gap away, as
            // its stem does, whatever is below it; further down it counts as usual, and it still reaches as far as
            // usual for centring its parent and the chart (docs/rendering/rows.md#staggered-rows). Beside a silent
            // position's row, a line from it counts as the silent position's own line does
            // (docs/rendering/rows.md#silent-positions).
            int parent = ParentOf(group), o = Outer(parent);
            int split = Math.Min(bottom, Math.Max(top, underSilent ? _runBottom[parent] : LowerRowBottom(GroupOf(parent))));
            shape.Pack(new Band(top, split, x + EvenOuter(parent) - o / 2, x + o / 2 - EvenOuter(parent)));
            if (split < bottom)
            {
                // Below them it is packed against as any line is, by its ends' own rules.
                shape.Pack(new Band(split, bottom, left, right - lineShort, halfLeft, halfRight));
            }

            shape.AddUnpacked(left, right);
            return;
        }

        shape.Pack(new Band(top, bottom, left, right - lineShort, halfLeft, halfRight));
        shape.AddOutline(left, right);
    }
}
