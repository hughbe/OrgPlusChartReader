namespace OrgPlusChartReader.Rendering.Layout;

public partial class GroupLayout
{
    /// <summary>
    /// Lays out a group whose boxes stand in columns, <paramref name="across"/> boxes to a row of them, as the program's
    /// column routine does (<c>0x41D011</c>, docs/rendering/groups.md#the-column-routine): each row of boxes laid out
    /// as a row, the rows stacked down the page, the columns spread apart by their widest subtrees, and the lines drawn
    /// from the group's line to each box. A chain's column then hangs the chain's next group below its last box.
    /// </summary>
    public LayoutResult Column(Group group, int across, bool force)
    {
        if (across < 1)
            across = 1;
        var entries = group.Entries;

        // An enclosed stack under a silent position has nothing to enclose it, and is a stack.
        if (group.Style is 19 or 28)
        {
            bool open = true;
            if (group.Parent != -1)
            {
                ref var parentEntry = ref this[group.Parent].Entries[group.ParentEntry];
                if ((parentEntry.Flags & EntryFlags.Silent) == 0)
                {
                    open = false;
                }
                else
                {
                    parentEntry.Kind &= ~EntryKind.Encloses;
                    parentEntry.WantedWidth = 0;
                    parentEntry.Field100 = 0;
                }
            }
            if (open)
                group.Style = group.Style == 19 ? 14 : 33;
        }

        int boxes = group.Count - group.Extra;
        int style = group.Style, rowGap = group.VerticalGap;
        bool linked = false, linkBelow = false;
        switch (group.Style)
        {
            case 23: style = 16; linked = linkBelow = true; break;
            case 25: style = 5; linked = linkBelow = true; break;
            case 28: style = 19; linked = true; break;
            case 29: style = 6; linked = true; break;
            case 33: style = 14; linked = true; break;
        }
        if (linkBelow && group.GroupBelow(entries[group.Count - 1]) < 0)
            linkBelow = false;
        if (across == 4 && boxes == 1)
        {
            across = 2;
            if (style == 3)
                style = 5;
            else if (style == 8)
                style = 15;
        }

        int rows = boxes / across, columns = across < 2 ? 1 : 2;
        int lastColumn = boxes - across * rows;
        if (lastColumn != 0)
            rows++;
        Span<int> per = stackalloc int[3];
        if (style == 3)
        {
            columns = 3;
            per[0] = 1;
            per[1] = 2;
            per[2] = 1;
        }
        else
        {
            for (int c = 0; c < columns; c++)
                per[c] = across / columns;
        }

        // How the style draws its lines: down a trunk between two columns (8, 15); from a line centred over the
        // column (12, 22); on the left (4, 6, 12, 13); not at all, the boxes stacked in a frame (4, 9, 14, 19); text
        // lists (13, 18). The segments: the line down, then one into each box, then the trunk's or rows' pieces.
        int lineY = group.StemAbove + group.LineToBox + group.ParentToLine;
        bool trunk = false, centred = false, lineLeft = false, stacked = false, listed = false, centredStack = false;
        int boxBase = 1, topPieces = 0, rowBase = boxes, segments = rows + boxes;
        switch (style)
        {
            case 3:
                topPieces = boxes >= 3 ? 2 : boxes > 1 ? 1 : 0;
                rowBase = boxes + 1;
                segments = rows * 2 + topPieces + boxes + 1;
                break;
            case 4:
                lineLeft = true;
                goto case 9;
            case 9:
                stacked = true;
                segments = 2;
                boxBase = 2;
                rowGap = group.Field88;
                break;
            case 8:
            case 15:
                trunk = true;
                rowBase = boxes * 2;
                segments = rows + boxes * 2;
                break;
            case 12:
                centred = true;
                topPieces = 1;
                rowBase = boxes + 1;
                segments = rows + 1 + boxes + 1;
                goto case 6;
            case 6:
                lineLeft = true;
                break;
            case 13:
                lineLeft = true;
                goto case 18;
            case 18:
                listed = true;
                rowGap = group.Field88;
                break;
            case 14:
            case 19:
                stacked = true;
                segments = 1;
                boxBase = 1;
                centredStack = true;
                if (style == 19)
                    lineY = 0;
                rowGap = group.Field88;
                break;
            case 22:
                centred = true;
                topPieces = 1;
                rowBase = boxes + 1;
                segments = rows + 1 + boxes + 1;
                break;
        }

        // A top group of one box with nothing below it draws no lines.
        bool lone = false;
        if (group.Parent == -1 && boxes == 1)
        {
            lone = true;
            switch (group.Style)
            {
                case 6:
                case 16:
                    if (group.GroupBelow(entries[0]) != -1)
                        lone = false;
                    break;
                case 23:
                case 25:
                case 29:
                    if (group.GroupBelow(entries[group.Count - 1]) != -1)
                        lone = false;
                    break;
            }
        }
        if (group.SegmentRoom == 0 || lone)
        {
            segments = 0;
            rowBase = 0;
            boxBase = 0;
        }

        if (lastColumn == 0)
        {
            lastColumn = columns - 1;
        }
        else
        {
            for (int c = 0; c < columns; c++)
            {
                lastColumn -= per[c];
                if (lastColumn < 1)
                {
                    lastColumn = c;
                    break;
                }
            }
        }

        // Each column's reach left, its boxes' rights (the first column) or the second box's offset, and its reach
        // right, four to a column.
        Span<int> w = stackalloc int[12];
        w.Clear();
        Bounds room = default, frameLines = default;
        if (stacked)
            room = EnclosureRoom(group, out frameLines, out w[1], style == 19);

        int at = 0, y = stacked ? room.Top : 0, lineTop = 0, middleY = 0, rowHeight = 0, prevRight = 0;
        LayoutResult result = LayoutResult.Done;
        for (int row = 0; row < rows; row++)
        {
            middleY = 0x7FFF;
            rowHeight = 0;
            int colFirst = 0;
            prevRight = 0;
            for (int col = 0; col < columns; col++)
            {
                if (col != 0)
                    colFirst += per[col - 1];
                int colEnd = per[col] + colFirst;
                if (boxes <= at + colFirst)
                    break;
                if (row < rows - 1 || linked)
                {
                    if (at + colEnd <= boxes)
                    {
                        result = LayOutRows(group, at + colFirst, at + colEnd, y, force);
                        if (result != LayoutResult.Done)
                            return result;
                    }
                    if (style == 8 && at + colEnd < boxes)
                        group.Segments[at + colEnd + boxBase - 1].Flags |= 0x4000;
                }
                else if (col == 0)
                {
                    result = LayOutRows(group, at, boxes, y, force);
                    if (result != LayoutResult.Done)
                        return result;
                }

                int columnFirst = at + colFirst, firstLeft = entries[columnFirst].Rect.Left;
                for (int k = 0; k < per[col] && k + columnFirst < boxes; k++)
                {
                    ref var entry = ref entries[k + columnFirst];
                    if (!listed)
                    {
                        int middle = entry.Rect.Height;
                        if (entry.Frame.Bottom != 0)
                            middle = entry.Frame.Bottom;
                        if (entry.Frame.Top != 0)
                            middle -= entry.Frame.Top;
                        if ((entry.Kind & EntryKind.Borderless) == 0)
                            middle += entry.Shadow.Top - entry.Shadow.Bottom;
                        middle = middle / 2 + entry.Frame.Top;
                        if (middle < middleY)
                            middleY = middle;
                    }
                    else
                    {
                        middleY = entry.FirstRowMiddle;
                    }
                    if (col == 0)
                    {
                        if (w[k + 1] < entry.Rect.Right)
                            w[k + 1] = entry.Rect.Right;
                    }
                    else if (k == 1)
                    {
                        int offset = columns < 3 ? entry.Rect.Left - firstLeft : entry.Rect.Right - firstLeft;
                        if (w[col * 4 + 2] < offset)
                            w[col * 4 + 2] = offset;
                    }
                    if (y > 0)
                        entry.Rect.Offset(0, y);
                }
                if (row < rows - 1 || linked || col == 0)
                    entries[columnFirst].ReachRight = group.Rect.Right;
                if (rowHeight < group.Rect.Height)
                    rowHeight = group.Rect.Height;
                group.Contour.Clear();
            }

            if (!stacked)
            {
                if (trunk)
                {
                    if (row < 1)
                    {
                        group.SetSegment(0, -lineY, y - group.LineToBox, 0, 0, false, 0x2001);
                    }
                    else
                    {
                        group.SetSegment(row + rowBase, lineTop - group.LineToBox, y - group.LineToBox, 0, 0, false, 0x2000);
                        if (columns > 2)
                            group.SetSegment(rows + row + rowBase, lineTop - group.LineToBox, y - group.LineToBox, 0, 0, true, 0);
                    }
                    lineTop = y;
                }
                else
                {
                    if (row == 0 && columns < 3 && !centred)
                    {
                        group.SetSegment(0, lineTop, y + middleY, 0, 0, false, 0);
                    }
                    else
                    {
                        if ((style == 3 || centred) && lineTop == 0)
                            lineTop = -group.LineToBox;
                        group.SetSegment(row + rowBase, lineTop, y + middleY, 0, 0, false, 0x2000);
                        if (columns > 2)
                            group.SetSegment(rows + row + rowBase, lineTop, y + middleY, 0, 0, true, 0);
                    }
                    lineTop = y + middleY;
                }
            }

            at += across;
            y += rowHeight;
            if (row < rows - 1)
            {
                y += rowGap;
                if (trunk)
                    y += group.LineToBox;
            }
            if (y > 2160 || y < 0)
            {
                Error = group.ErrorObject;
                return LayoutResult.TooBig;
            }
        }
        int total = y;

        // The first column: each row's boxes moved right to the column's widest, and a trunk's line into each.
        if (rows < 2 && !linked)
        {
            if (trunk)
            {
                ref var first = ref entries[0];
                DownToBox(group, boxBase, first, LineRoom(first), false, 2);
            }
        }
        else
        {
            for (int row = 0; row < rows; row++)
            {
                at = across * row;
                ref var first = ref entries[at];
                var lines = LineRoom(first);
                int shift = lineLeft || centredStack ? 0 : w[1] - first.Rect.Right;
                if (shift != 0)
                {
                    first.ReachLeft -= shift;
                    first.ReachRight += shift;
                    first.Rect.Offset(shift, 0);
                    int count = rows - 1 == row ? boxes - at : per[0];
                    for (int k = 1; k < count; k++)
                    {
                        ref var entry = ref entries[k + at];
                        entry.Rect.Offset(shift, 0);
                        if (k == 1 && w[2] - entry.Rect.Right is var over && over < 0)
                            w[2] -= over;
                        int reach = RightOf(entry);
                        if (first.ReachRight < reach)
                            first.ReachRight = reach;
                    }
                }
                if (trunk)
                    DownToBox(group, at + boxBase, first, lines, false, 2);
            }
        }

        // The second box of each row's first column, lined up; and the line into it.
        if (per[0] > 1)
        {
            for (int row = 0; row < rows; row++)
            {
                at = across * row;
                if (at + 1 >= boxes)
                    continue;
                ref var first = ref entries[at];
                ref var second = ref entries[at + 1];
                var lines = LineRoom(second);
                int shift = rows < 2 ? 0 : w[2] - second.Rect.Right;
                if (shift > 0)
                {
                    int count = rows - 1 == row ? boxes - at : per[0];
                    for (int k = 1; k < count; k++)
                    {
                        ref var entry = ref entries[k + at];
                        entry.Rect.Offset(shift, 0);
                        int reach = RightOf(entry);
                        if (first.ReachRight < reach)
                            first.ReachRight = reach;
                    }
                }
                if (stacked)
                    continue;
                if (trunk)
                {
                    DownToBox(group, at + boxBase + 1, second, lines, false, 2);
                    int from = Shown(group, first) ? first.Middle : first.LineX;
                    int to = Shown(group, second) ? second.Rect.Left + second.Middle : second.LineX + second.Rect.Left;
                    group.SetSegment(at + boxes + boxBase, first.Rect.Top - group.LineToBox, first.Rect.Top - group.LineToBox,
                        first.Rect.Left + from, to, rows - 1 == row, 0);
                }
                else
                {
                    int lineAt = (row == 0 && columns < 3 && !centred) || segments == 0
                        ? group.Segments[0].Y2
                        : group.Segments[row + rowBase].Y2;
                    int to = Shown(group, second) ? second.Rect.Left
                        : (second.Flags & EntryFlags.GroupsBelow) == 0 ? second.LineX + second.Rect.Left
                        : second.Rect.Right;
                    group.SetSegment(at + boxBase, lineAt, lineAt, first.Rect.Right, to, true, 0);
                }
            }
        }

        // The second column's second boxes, lined up.
        if (columns > 1 && per[1] > 1 && rows > 1)
        {
            int shift = 0;
            for (int row = 0; row < rows; row++)
            {
                at = across * row + per[0];
                if (boxes <= at)
                    break;
                int top = at, owner, count;
                if (row < rows - 1)
                {
                    owner = at;
                    count = per[1];
                }
                else
                {
                    owner = across * row;
                    count = boxes - at;
                }
                for (int k = 1; k < count && k + at < boxes; k++)
                {
                    ref var entry = ref entries[k + at];
                    if (k == 1)
                    {
                        int edge = columns < 3 ? entry.Rect.Left : entry.Rect.Right;
                        shift = row < rows - 1 ? w[6] - edge : w[6] - (edge - entries[top].Rect.Left);
                    }
                    if (shift > 0)
                    {
                        entry.Rect.Offset(shift, 0);
                        int reach = RightOf(entry);
                        if (entries[owner].ReachRight < reach)
                            entries[owner].ReachRight = reach;
                    }
                }
            }
        }

        // Each column's reaches; in a single column, the gap to its line and the line's own room.
        int lineX = 0, colStart = 0;
        for (int col = 0; col < columns; col++)
        {
            if (columns == 1)
            {
                if (!lineLeft)
                {
                    if (w[3] < w[1])
                        w[3] = w[1];
                    if (!centredStack)
                        w[3] += group.HorizontalGap;
                }
                else
                {
                    w[0] = group.HorizontalGap;
                }
            }
            int width = per[col];
            int upTo = !linked || stacked ? rows - 1 : rows;
            for (int row = 0; row < upTo; row++)
            {
                at = across * row + colStart;
                if (at >= boxes)
                    break;
                ref var first = ref entries[at];
                if (columns == 1)
                {
                    if (!lineLeft)
                    {
                        if (!centredStack)
                        {
                            first.ReachRight += group.HorizontalGap;
                            first.ReachRight += group.LineThickness / 2;
                            if (group.LineShadow != 0 && group.LineShadowX > 0)
                                first.ReachRight += Math.Abs(group.LineShadowX);
                        }
                    }
                    else
                    {
                        first.ReachLeft += group.HorizontalGap;
                        first.ReachLeft += group.LineThickness / 2;
                        if (group.LineShadow != 0 && group.LineShadowX < 0)
                            first.ReachLeft += Math.Abs(group.LineShadowX);
                    }
                    if (stacked)
                    {
                        first.ReachRight += room.Right;
                        first.ReachLeft += room.Left;
                    }
                }
                if (w[col * 4 + 3] < first.ReachRight)
                    w[col * 4 + 3] = first.ReachRight;
                if (col > 0 && first.ReachLeft < 0)
                    first.ReachLeft = 0;
                for (int k = 1; k < width; k++)
                {
                    ref readonly var entry = ref entries[k + at];
                    if (first.ReachLeft < entry.ReachLeft - entry.Rect.Left)
                        first.ReachLeft = entry.ReachLeft - entry.Rect.Left;
                }
                if (w[col * 4] < first.ReachLeft)
                    w[col * 4] = first.ReachLeft;
            }

            at = (rows - 1) * across + colStart;
            colStart += per[col];
            if (at < boxes)
            {
                ref var first = ref entries[at];
                if (columns == 1)
                {
                    int half = group.LineThickness / 2, shadow = Math.Abs(group.LineShadowX);
                    if (!lineLeft)
                    {
                        if (!centredStack)
                        {
                            first.ReachRight += group.HorizontalGap;
                            lineX = w[3] - half;
                            first.ReachRight += half;
                            if (group.LineShadow != 0 && group.LineShadowX > 0)
                            {
                                first.ReachRight += shadow;
                                lineX -= shadow;
                            }
                            if (lineX < group.HorizontalGap)
                                lineX += group.HorizontalGap;
                        }
                    }
                    else
                    {
                        first.ReachLeft += group.HorizontalGap;
                        first.ReachLeft += half;
                        lineX = w[0] - half;
                        if (group.LineShadow != 0 && group.LineShadowX < 0)
                        {
                            first.ReachLeft += shadow;
                            lineX -= shadow;
                        }
                        if (lineX < group.HorizontalGap - half)
                            lineX += group.HorizontalGap;
                    }
                    if (stacked)
                    {
                        first.ReachRight += room.Right;
                        first.ReachLeft += room.Left;
                    }
                }
                int lastIndex = Math.Min(per[col] + at - 1, boxes - 1);
                ref readonly var last = ref entries[lastIndex];
                int right = col < columns - 1 ? last.Rect.Right : RightOf(last);
                if (w[col * 4 + 3] < right - first.Rect.Left)
                    w[col * 4 + 3] = right - first.Rect.Left;
                if (col > 0)
                {
                    int gap = first.Rect.Left - prevRight - first.ReachLeft - group.HorizontalGap * 2;
                    if (w[col * 4] < gap)
                        w[col * 4] = gap;
                }
                prevRight = last.Rect.Right;
            }
            if (col > 0)
                w[col * 4] += group.HorizontalGap * 2;
        }

        if (stacked)
        {
            total += room.Bottom;
            lineX = (lineLeft ? w[0] : w[3]) - group.LineThickness / 2;
        }

        // The other columns, moved right of the ones before; and their lines.
        if (columns > 1)
        {
            for (int row = 0; row < rows; row++)
            {
                int offset = 0;
                at = across * row;
                int owner = at;
                for (int col = 1; col < columns && at < boxes; col++)
                {
                    at += per[col - 1];
                    prevRight = w[per[col - 1] + (col - 1) * 4] + offset;
                    int columnRight = w[(col - 1) * 4 + 3] + offset;
                    offset = w[col * 4] + columnRight;
                    int x = columnRight + group.HorizontalGap;
                    if (at < boxes)
                    {
                        int count = per[col], shift = w[col * 4] + columnRight;
                        if (rows - 1 == row)
                        {
                            count = boxes - at;
                            shift -= entries[at].Rect.Left;
                            if (at > 0)
                            {
                                int least = group.HorizontalGap * 2 + entries[at - 1].Rect.Right - entries[at].Rect.Left;
                                if (shift < least)
                                    shift = least;
                            }
                        }
                        if (shift > 0)
                        {
                            for (int k = 0; k < count; k++)
                            {
                                ref var entry = ref entries[k + at];
                                entry.Rect.Offset(shift, 0);
                                if (rows - 1 == row)
                                {
                                    int reach = RightOf(entry);
                                    if (entries[owner].ReachRight < reach)
                                        entries[owner].ReachRight = reach;
                                }
                                else if (k == 0)
                                {
                                    entries[owner].ReachRight = entry.ReachRight + offset;
                                }
                            }
                        }
                    }
                    else
                    {
                        at = boxes;
                        if (col >= 2 && boxes - (rows - 1) * across == 2)
                        {
                            group.SetSegment(rows + row + rowBase, 0, 0, 0, 0, false, 0);
                            break;
                        }
                    }

                    if (stacked)
                        continue;
                    if (trunk)
                        TrunkLines(group, row, col, rows, boxes, at, rowBase, boxBase, columns, per[col], x);
                    else
                        ColumnLines(group, row, col, rows, boxes, at, rowBase, boxBase, columns, per[col], x, offset,
                            prevRight, centred, segments, linkBelow);
                }
            }
        }

        // The last row's reach left; and room right of a short last row.
        at = (rows - 1) * across;
        ref var lastRow = ref entries[at];
        for (int k = at; k < boxes; k++)
        {
            ref readonly var entry = ref entries[k];
            if (lastRow.ReachLeft < entry.ReachLeft - entry.Rect.Left)
                lastRow.ReachLeft = entry.ReachLeft - entry.Rect.Left;
        }
        if (w[0] < lastRow.ReachLeft)
            w[0] = lastRow.ReachLeft;
        if (rows == 1 && lastColumn < columns - 1)
        {
            int beyond = lastRow.ReachRight - entries[boxes - 1].Rect.Right;
            if (beyond < group.HorizontalGap)
                lastRow.ReachRight += group.HorizontalGap - beyond;
        }

        // A single column's line, and the line from it into each box.
        if (columns == 1)
        {
            // The program takes the lines' room of the last box for every row.
            var lines = LineRoom(entries[boxes - 1]);
            for (int row = 0; row < rows; row++)
            {
                at = across * row;
                ref readonly var first = ref entries[at];
                int line = (row == 0 && !centred) || stacked || group.SegmentRoom == 0 ? 0 : row + rowBase;
                int lineEnd = group.Segments[line].Y2, lineStart = group.Segments[line].Y1;
                if (!stacked)
                {
                    bool shown = Shown(group, first), below = (first.Flags & EntryFlags.GroupsBelow) != 0;
                    if (!lineLeft)
                    {
                        if (shown)
                            group.SetSegment(at + boxBase, lineEnd, lineEnd, first.Rect.Right - lines.Right, lineX, true, 1);
                        else if (!below)
                            group.SetSegment(at + boxBase, lineEnd, lineEnd, first.LineX + first.Rect.Left, lineX, true, 0);
                        else
                            group.SetSegment(at + boxBase, lineEnd, lineEnd, first.Rect.Left - lines.Left, lineX, true, 0);
                        group.SetSegment(line, lineStart, lineEnd, lineX, lineX, !linkBelow, 0x2000);
                    }
                    else
                    {
                        if (shown)
                            group.SetSegment(at + boxBase, lineEnd, lineEnd, -lineX, first.Rect.Left + lines.Left, true, 2);
                        else if (!below)
                            group.SetSegment(at + boxBase, lineEnd, lineEnd, -lineX, first.LineX + first.Rect.Left, true, 0);
                        else
                            group.SetSegment(at + boxBase, lineEnd, lineEnd, -lineX, first.Rect.Right - lines.Right, true, 0);
                        group.SetSegment(line, lineStart, lineEnd, -lineX, -lineX, false, 0);
                    }
                }
                else if (style == 19)
                {
                    // An enclosed stack's frame top.
                    lineY = 2;
                    group.SetSegment(0, -2, -2, room.Left - w[0] - frameLines.Left, w[3] - room.Right + frameLines.Right, false, 0);
                }
            }
        }

        int leftReach = w[0], rightReach = w[3];
        for (int col = 1; col < columns; col++)
            rightReach += w[col * 4 + 3] + w[col * 4];
        if (rightReach < entries[(rows - 1) * across].ReachRight)
            rightReach = entries[(rows - 1) * across].ReachRight;
        group.RowRight = rightReach + leftReach;
        group.LineY = lineY;

        // The stem, where the line from the parent comes down.
        if (!centred)
        {
            if (centredStack)
            {
                group.StemX = group.RowRight / 2 - leftReach;
                var lines = LineRoom(entries[0]);
                if (style == 14)
                    group.SetSegment(0, -lineY, lines.Top, group.StemX, group.StemX, false, 3);
            }
            else if (lineLeft)
            {
                group.StemX = -lineX;
            }
            else if (across == 1)
            {
                group.StemX = lineX;
            }
            else if (columns < 3)
            {
                StemBetweenColumns(group, w[3], rows, across, boxes, trunk);
            }
            else
            {
                StemOverThree(group, rows, boxes, rowBase, segments, topPieces, lineY);
            }
        }
        else
        {
            group.StemX = w[1] / 2;
            if (segments > 0)
            {
                group.SetSegment(0, -lineY, -group.LineToBox, group.StemX, group.StemX, style == 12, 0);
                int from, to;
                if (!lineLeft)
                {
                    from = group.StemX;
                    to = group.Segments[rowBase].X1;
                    group.FirstLineX = w[1];
                }
                else
                {
                    from = group.Segments[rowBase].X1;
                    to = group.StemX;
                    group.FirstLineX = 0;
                }
                if (group.Parent == -1)
                {
                    group.SetSegment(boxes + boxBase, 0, 0, 0, 0, false, 0);
                    group.SetSegment(segments - 1, 0, 0, 0, 0, false, 0);
                }
                else
                {
                    group.SetSegment(segments - 1, -group.LineToBox, -group.LineToBox, from, to, false, 0x2000);
                }
            }
        }

        // A stack beside a line: the line down its side, and across into the stack's middle.
        if (stacked && !centredStack)
        {
            int middle = entries[boxes - 1].Rect.Bottom / 2, shadow = 0;
            if (group.LineShadow != 0 && (group.LineShadowX < 0 ? lineLeft : group.LineShadowX > 0 && !lineLeft))
                shadow = -group.LineShadowX;
            int stem = group.StemX + shadow;
            group.SetSegment(0, -lineY, middle, stem, stem, !lineLeft, 1);
            var lines = LineRoom(entries[0]);
            if (group.Parent == -1)
                group.SetSegment(1, 0, 0, 0, 0, true, 0);
            else if (!lineLeft)
                group.SetSegment(1, middle, middle, stem - group.HorizontalGap - lines.Right, stem, true, 0x2001);
            else
                group.SetSegment(1, middle, middle, stem, group.HorizontalGap + lines.Left + stem, true, 2);
        }

        group.LineCount = segments;
        if (!stacked)
        {
            ColumnContour(group, rows, across, total + lineY, lineX, lineLeft, across == 1 && !lineLeft);
        }
        else
        {
            AddRowTop(group, leftReach, rightReach, total + lineY, 0, false);
            group.Rect = ToBounds(group.Contour.Outline(group.LineY));
            if (centredStack)
            {
                // Each box placed in the frame by its alignment: left, right, or centred on its subtree.
                int width = group.Rect.Width;
                for (int i = 0; i < boxes; i++)
                {
                    ref var entry = ref entries[i];
                    int left = Math.Max(entry.ReachLeft, room.Left);
                    if ((entry.Flags & EntryFlags.GroupsBelow) != 0)
                        continue;
                    if (entry.Alignment == 0)
                        entry.Rect.Offset(group.Rect.Left + left, 0);
                    else if (entry.Alignment == 2)
                        entry.Rect.Offset(group.Rect.Right - entry.ReachRight, 0);
                    else
                        entry.Rect.Offset(group.Rect.Left + (width - entry.ReachRight - left) / 2 - entry.Rect.Left + left, 0);
                }
            }
        }

        if (group.Rect.Height > 2880 || group.Rect.Width > 2880)
        {
            Error = group.ErrorObject;
            result = LayoutResult.TooBig;
        }

        // A chain's link: the place its next group hangs from.
        int next = -1;
        if (linked && result == LayoutResult.Done && boxes >= group.Count)
        {
            // A style 33 group with no link after its boxes (an ordinary group given style 33): the program takes the
            // entry past its last, at whatever offset the dword after its entry offsets holds, writes zeros there, and
            // fails to find the group it names, refusing the chart (docs/rendering/lists-and-stacks.md#style-33). The
            // stray writes aren't copied: docs/rendering/groups.md#slips-the-program-makes.
            group.Flags &= ~GroupFlags.Stale;
            return LayoutResult.NotFound;
        }
        if (linked && result == LayoutResult.Done)
        {
            ref var link = ref entries[boxes];
            link.Rect = default;
            link.Frame = default;
            link.LineX = 0;
            link.Middle = 0;
            next = link.Below;
            switch (group.Style)
            {
                case 23:
                case 25:
                case 29:
                    ref readonly var end = ref group.Segments[rows == 1 ? 0 : rows + rowBase - 1];
                    link.Rect.Offset(end.X1, end.Y2);
                    break;
                case 28:
                case 33:
                    link.Rect.Offset(group.Rect.Left + group.Rect.Width / 2, group.Rect.Bottom);
                    link.Frame.Left = group.Rect.Left + room.Left;
                    link.Frame.Right = group.Rect.Right - room.Right;
                    break;
            }
        }
        group.Flags &= ~GroupFlags.Stale;
        if (next != -1)
            result = HangBelow(group, next, force);
        return result;
    }


    /// <summary>Whether a box's line meets it (its box is shown, or nothing hangs below it), not its line below.</summary>
    private static bool Shown(Group group, in BoxEntry entry) =>
        (entry.Flags & EntryFlags.Hidden) == 0 || group.GroupBelow(entry) == -1;

    /// <summary>How far right a box's subtree reaches, from the group's origin.</summary>
    private static int RightOf(in BoxEntry entry)
    {
        int beyond = entry.ReachRight - entry.Rect.Width;
        return beyond < 1 ? entry.Rect.Right : beyond + entry.Rect.Right;
    }

    /// <summary>The line from above down into a box: to its frame's top, or for a hidden box with a group below,
    /// down its line below.</summary>
    private static void DownToBox(Group group, int index, in BoxEntry entry, Bounds lines, bool clipped, uint hiddenFlags)
    {
        int top = entry.Rect.Top - group.LineToBox;
        if (Shown(group, entry))
        {
            int x = entry.Middle + entry.Rect.Left;
            group.SetSegment(index, top, entry.Rect.Top + entry.Frame.Top + lines.Top, x, x, clipped, 2);
        }
        else
        {
            int x = entry.LineX + entry.Rect.Left;
            group.SetSegment(index, top, entry.Frame.Bottom + entry.Rect.Top - lines.Bottom, x, x, clipped, hiddenFlags);
        }
    }

    /// <summary>A trunk's lines in a column after the first: the trunk's piece, across from the box before, and
    /// down into the column's boxes.</summary>
    private static void TrunkLines(Group group, int row, int col, int rows, int boxes, int at, int rowBase, int boxBase,
        int columns, int perColumn, int x)
    {
        var entries = group.Entries;
        int line = row != 0 ? (col - 1) * rows + row + rowBase : 0;
        int lineEnd = group.Segments[line].Y2, lineStart = group.Segments[line].Y1;
        group.SetSegment(line, lineStart, lineEnd, x, x, columns - 1 == col, (row == 0 ? 1u : 0) | 0x2000);
        ref readonly var before = ref entries[at - 1];
        int from = Shown(group, before) ? before.Middle + before.Rect.Left
            : (before.Flags & EntryFlags.GroupsBelow) == 0 ? before.LineX + before.Rect.Left
            : before.Rect.Left;
        group.SetSegment(at + boxBase - 1 + boxes, lineEnd, lineEnd, from, x, rows - 1 == row, 0);
        if (at >= boxes)
            return;
        ref readonly var entry = ref entries[at];
        var lines = LineRoom(entry);
        int over = Shown(group, entry) ? entry.Middle : entry.LineX;
        group.SetSegment(at + boxes + boxBase, lineEnd, lineEnd, x, over + entry.Rect.Left, rows - 1 == row, 0);
        DownToBox(group, at + boxBase, entry, lines, col > 0, 0);
        if (perColumn < 2 || boxes <= at + 1)
            return;
        ref readonly var second = ref entries[at + 1];
        DownToBox(group, at + boxBase + 1, second, LineRoom(second), col > 1, 0);
        int to = Shown(group, second) ? second.Rect.Left + second.Middle : second.LineX + second.Rect.Left;
        group.SetSegment(at + boxes + boxBase + 1, entry.Rect.Top - group.LineToBox, entry.Rect.Top - group.LineToBox,
            entry.Rect.Left + over, to, rows - 1 == row, 0);
    }

    /// <summary>A column's lines after the first: its line down, across from the column before, and into its boxes.</summary>
    private static void ColumnLines(Group group, int row, int col, int rows, int boxes, int at, int rowBase, int boxBase,
        int columns, int perColumn, int x, int offset, int prevRight, bool centred, int segments, bool linkBelow)
    {
        var entries = group.Entries;
        int line = (row == 0 && columns < 3 && !centred) || segments == 0 ? 0 : (col - 1) * rows + row + rowBase;
        int lineEnd = group.Segments[line].Y2, lineStart = group.Segments[line].Y1;
        group.SetSegment(line, lineStart, lineEnd, x, x, columns - 1 == col && !linkBelow, 0x2000);
        ref readonly var before = ref entries[at - 1];
        var beforeLines = LineRoom(before);
        if (Shown(group, before))
            group.SetSegment(at + boxBase - 1, lineEnd, lineEnd, prevRight - beforeLines.Right, x, true, 1);
        else if ((before.Flags & EntryFlags.GroupsBelow) == 0)
            group.SetSegment(at + boxBase - 1, lineEnd, lineEnd, before.Rect.Left + prevRight - before.Rect.Right + before.LineX, x, true, 0);
        else
            group.SetSegment(at + boxBase - 1, lineEnd, lineEnd, before.Rect.Left + prevRight - before.Rect.Right + beforeLines.Left, x, true, 0);
        if (at < boxes)
        {
            ref readonly var entry = ref entries[at];
            var lines = LineRoom(entry);
            if (Shown(group, entry))
                group.SetSegment(at + boxBase, lineEnd, lineEnd, x, lines.Left + offset, true, 2);
            else if ((entry.Flags & EntryFlags.GroupsBelow) == 0)
                group.SetSegment(at + boxBase, lineEnd, lineEnd, x, entry.LineX + offset, true, 0);
            else
                group.SetSegment(at + boxBase, lineEnd, lineEnd, x, entry.LineX * 2 + offset - lines.Right, true, 0);
        }
        if (perColumn > 1 && at + 1 < boxes && columns < 3)
        {
            ref readonly var next = ref entries[at + 1];
            int to = Shown(group, next) ? next.Rect.Left
                : (next.Flags & EntryFlags.GroupsBelow) == 0 ? next.LineX + next.Rect.Left
                : next.LineX * 2 + next.Rect.Left;
            group.SetSegment(at + boxBase + 1, lineEnd, lineEnd, entries[at].Rect.Right, to, true, 0);
        }
    }

    /// <summary>The stem of two columns with their line between: right of the first column, and for one row the
    /// line's ends moved to it.</summary>
    private static void StemBetweenColumns(Group group, int firstColumn, int rows, int across, int boxes, bool trunk)
    {
        var entries = group.Entries;
        int stem = group.HorizontalGap + firstColumn;
        group.StemX = stem;
        if (rows != 1)
            return;
        ref readonly var entry = ref entries[across == 2 || boxes < 2 ? 0 : 1];
        if (stem < entry.Rect.Right + group.HorizontalGap)
            stem = group.StemX = entry.Rect.Right + group.HorizontalGap;
        if (group.SegmentRoom == 0)
            return;
        var s = group.Segments;
        s[0].X1 = stem;
        s[0].X2 = stem;
        if (trunk)
        {
            if (across == 2)
            {
                s[boxes + 1].X2 = stem;
                if (boxes > 1)
                    s[boxes + 2].X1 = stem;
            }
            else if (boxes == 1)
            {
                s[2].X2 = stem;
            }
            else
            {
                s[boxes + 2].X2 = stem;
                if (boxes > 2)
                    s[boxes + 3].X1 = stem;
            }
        }
        else
        {
            s[1].X2 = stem;
            if (boxes > 1)
            {
                s[2].X1 = stem;
                ref readonly var second = ref entries[1];
                var lines = LineRoom(second);
                s[2].X2 = second.Rect.Left + (Shown(group, second) ? lines.Left
                    : (second.Flags & EntryFlags.GroupsBelow) == 0 ? second.LineX
                    : second.LineX * 2 - lines.Right);
            }
        }
    }

    /// <summary>The stem of style 3, three columns a row: over the middle column, with a joining line out to the
    /// lines down the first and third.</summary>
    private static void StemOverThree(Group group, int rows, int boxes, int rowBase, int segments, int topPieces, int lineY)
    {
        var entries = group.Entries;
        var s = group.Segments;
        int x = s[rowBase].X1, x2;
        if (boxes < 3)
        {
            group.StemX = boxes == 2 ? entries[1].Rect.Right + group.HorizontalGap : x;
            x2 = group.StemX;
        }
        else
        {
            x2 = s[rows + rowBase].X1;
            group.StemX = entries[1].Rect.Left + (entries[2].Rect.Right - entries[1].Rect.Left) / 2;
        }
        if (rows == 1)
        {
            ref readonly var first = ref entries[0];
            s[1].X1 = first.Rect.Right - LineRoom(first).Right;
            s[1].X2 = first.Rect.Left + x;
            if (boxes > 1)
            {
                s[2].X1 = s[1].X2;
                s[2].X2 = entries[1].Rect.Left + LineRoom(entries[1]).Left;
            }
            x = s[1].X2;
            s[rowBase].X1 = x;
            s[rowBase].X2 = x;
            if (boxes > 2)
            {
                s[3].X1 = entries[2].Rect.Right - LineRoom(entries[2]).Right;
                s[3].X2 = first.Rect.Left + x2;
                x2 = s[3].X2;
                if (boxes > 3)
                {
                    s[4].X1 = x2;
                    s[4].X2 = entries[3].Rect.Left + LineRoom(entries[3]).Left;
                }
                s[rows + rowBase].X1 = x2;
                s[rows + rowBase].X2 = x2;
            }
        }
        group.SetSegment(0, -lineY, -group.LineToBox, group.StemX, group.StemX, boxes < 3, 0);
        if (topPieces > 0)
        {
            group.SetSegment(segments - topPieces, -group.LineToBox, -group.LineToBox, x, group.StemX, false, 0);
            group.FirstLineX = x + 10;
            group.LastLineX = group.StemX;
        }
        if (topPieces > 1)
        {
            group.SetSegment(segments - 1, -group.LineToBox, -group.LineToBox, group.StemX, x2, false, 0x2000);
            group.LastLineX = x2 - 10;
        }
        if (boxes % 4 == 1)
            group.SetSegment(rows * 2 + boxes, 0, 0, 0, 0, false, 0);
    }

    /// <summary>
    /// The room a stack's frame leaves (<c>0x41CDD0</c>): inside the parent box's border when the parent encloses it
    /// (<paramref name="fromParent"/>), its top taken off, and the box's text width beside; else inside the first
    /// box's border. <paramref name="lines"/> is the room the frame's lines take.
    /// </summary>
    private Bounds EnclosureRoom(Group group, out Bounds lines, out int width, bool fromParent)
    {
        width = 0;
        lines = default;
        if (fromParent && group.Parent != -1)
        {
            ref readonly var parent = ref this[group.Parent].Entries[group.ParentEntry];
            width = parent.LevelWidth;
            var room = BoxRoom(parent);
            int border = parent.BorderInner == 0 ? parent.BorderOuter : parent.BorderInner;
            int half = border / 2, rest = border - half;
            lines = new Bounds(half, half, rest, rest);
            room.Top = 0;
            width += room.Right;
            return room;
        }
        lines = LineRoom(group.Entries[0]);
        return BoxRoom(group.Entries[0]);
    }

    /// <summary>Whether a style's last entry is a link to the group below it.</summary>
    private static bool LinksBelow(int style) => style is 23 or 24 or 25 or 26 or 28 or 29 or 32 or 33;

    /// <summary>
    /// A column's contour (<c>0x436EB0</c>): a step for each row, from its top to the next's, as wide as its first
    /// box's subtree reaches, and out to the column's line on the line's side; the last row's step reaches only its
    /// boxes when nothing hangs below them. Steps of the same reach are one, and a side with no room left folds the
    /// rest into its last step. The row's top goes on above.
    /// </summary>
    private void ColumnContour(Group group, int rows, int across, int height, int lineX, bool lineLeft, bool lineRight)
    {
        var entries = group.Entries;
        var contour = group.Contour;
        var left = contour.Left;
        var right = contour.Right;
        int boxes = group.Count - group.Extra, room = group.ContourDepth + 6;
        bool links = LinksBelow(group.Style);
        int previous = -group.LineY, leftSteps = 0, rightSteps = 0, bottom = 0, leftReach = 0, rightReach = 0;
        for (int row = 0; row <= rows; row++)
        {
            if (row < rows)
            {
                ref readonly var first = ref entries[across * row];
                if (row < rows - 1 || links)
                {
                    bottom = row < rows - 1 ? entries[(row + 1) * across].Rect.Top : height - group.LineY;
                    (leftReach, rightReach) = Reaches(first, lineX, lineLeft, lineRight);
                }
                else
                {
                    bottom = 0;
                    for (int j = across * row; j < boxes; j++)
                    {
                        ref readonly var entry = ref entries[j];
                        if (bottom < entry.Rect.Bottom)
                            bottom = entry.Rect.Bottom;
                        if (j == across * row)
                            leftReach = (entry.Flags & EntryFlags.GroupsBelow) == 0 ? -entry.Rect.Left : Reaches(first, lineX, lineLeft, lineRight).Left;
                        if (j == boxes - 1)
                            rightReach = (entry.Flags & EntryFlags.GroupsBelow) == 0 ? entry.Rect.Right : Reaches(first, lineX, lineLeft, lineRight).Right;
                    }
                    if (height - group.LineY == bottom)
                    {
                        (leftReach, rightReach) = Reaches(first, lineX, lineLeft, lineRight);
                    }
                    else if (group.Count == 1)
                    {
                        switch (group.Style)
                        {
                            case 3:
                            case 5:
                            case 16:
                            case 22:
                                rightReach += group.HorizontalGap;
                                break;
                            case 6:
                            case 12:
                                leftReach += group.HorizontalGap;
                                break;
                        }
                    }
                }
            }
            else
            {
                if (height - group.LineY <= bottom)
                    break;
                bottom = height - group.LineY;
                (leftReach, rightReach) = Reaches(entries[(rows - 1) * across], lineX, lineLeft, lineRight);
            }

            int step = bottom - previous;
            previous = bottom;
            AddStep(left, ref leftSteps, leftReach, step, room);
            AddStep(right, ref rightSteps, rightReach, step, room);
        }
        left.Height = height - left[0].Height;
        left.Last = leftSteps - 1;
        right.Last = rightSteps - 1;
        right.Height = height - right[0].Height;
        AddRowTop(group, left[0].Reach, right[0].Reach, left[0].Height, 0, false);
        group.RowHeight = height;
        group.Rect = ToBounds(contour.Outline(group.LineY));

        static (int Left, int Right) Reaches(in BoxEntry entry, int lineX, bool lineLeft, bool lineRight)
        {
            int left = Math.Max(entry.ReachLeft, -entry.Rect.Left), right = entry.ReachRight;
            if (lineLeft && left < lineX)
                left = lineX;
            if (lineRight && right < lineX)
                right = lineX;
            return (left, right);
        }

        static void AddStep(ContourSide side, ref int steps, int reach, int height, int room)
        {
            if (steps > 1 && side[steps - 1].Reach == reach)
            {
                side[steps - 1].Height += height;
            }
            else if (room < steps)
            {
                ref var last = ref side[steps - 1];
                if (last.Reach < reach)
                    last.Reach = reach;
                last.Height += height;
            }
            else
            {
                side[steps] = new Step(height, reach);
                steps++;
            }
        }
    }

    /// <summary>
    /// Hangs a chain's next group below the group's link (<c>0x4216EC</c>): lays it out if it is stale, puts its top
    /// level with the group's bottom, moves a column's stem over its parent box, and adds its contour under the
    /// group's.
    /// </summary>
    private LayoutResult HangBelow(Group group, int id, bool force)
    {
        if ((uint)id >= (uint)_groups.Length || _groups[id] is not { } below)
            return LayoutResult.NotFound;
        int style = below.Style;
        if ((below.Flags & GroupFlags.Stale) != 0 || force)
        {
            var result = LayOutBelow(below, force);
            if (result != LayoutResult.Done)
                return result;
        }
        ref readonly var last = ref group.Entries[group.Count - 1];
        below.LevelTop = group.Rect.Bottom;
        below.Rect.Top = -(below.StemAbove + below.LineToBox + below.ParentToLine) - (group.Rect.Bottom - last.Rect.Bottom);
        if (below.Style != 19)
            below.Segments[0].Y1 = below.Rect.Top;
        if (style is 12 or 22 && group.Parent != -1)
        {
            var parent = this[group.Parent];
            int middle = parent.Style == 34 ? parent.RowRight / 2 : parent.Entries[group.ParentEntry].Middle;
            if (style == 22)
            {
                middle = below.FirstLineX - middle;
                below.StemX = middle;
                below.Segments[0].X1 = middle;
                below.Segments[0].X2 = middle;
                if (below.LineCount != 0)
                    below.Segments[below.LineCount - 1].X1 = middle;
                if (middle < below.Rect.Left)
                    below.Rect.Left = middle;
            }
            else
            {
                below.StemX = middle;
                below.Segments[0].X1 = middle;
                below.Segments[0].X2 = middle;
                if (below.LineCount != 0)
                    below.Segments[below.LineCount - 1].X2 = middle;
                if (below.Rect.Right < middle)
                    below.Rect.Right = middle;
            }
        }
        AppendBelow(group, below, last.Rect.Left - below.StemX);
        group.Rect = ToBounds(group.Contour.Outline(group.LineY));
        return LayoutResult.Done;
    }

    /// <summary>
    /// Adds a group's contour under another's, <paramref name="offset"/> to the right (<c>0x4377A6</c>). A side with
    /// no room left folds the rest into its last step; on the left side the program then sets the step's height to
    /// each folded one's instead of adding it, a slip kept here.
    /// </summary>
    private static void AppendBelow(Group group, Group below, int offset)
    {
        var to = group.Contour;
        var from = below.Contour;
        Append(to.Left, from.Left, group.ContourDepth, -offset, add: false);
        Append(to.Right, from.Right, group.ContourDepth, offset, add: true);

        static void Append(ContourSide to, ContourSide from, int depth, int offset, bool add)
        {
            int room = depth + 6 - to.Last, at = to.Last + 1, count = from.Last + 1;
            to.Height += from.Height;
            for (int i = 0; i < count; i++)
            {
                if (room < 1)
                {
                    ref var last = ref to[at - 1];
                    last.Height = add ? last.Height + from[i].Height : from[i].Height;
                    if (last.Reach < from[i].Reach + offset)
                        last.Reach = from[i].Reach + offset;
                }
                else
                {
                    to.Last++;
                    to[at] = new Step(from[i].Height, from[i].Reach + offset);
                    room--;
                    at++;
                }
            }
        }
    }
}
