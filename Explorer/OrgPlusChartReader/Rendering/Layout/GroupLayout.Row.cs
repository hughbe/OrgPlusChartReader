namespace OrgPlusChartReader.Rendering.Layout;

public partial class GroupLayout
{
    /// <summary>A chain: the boxes joined one to the next, and the group below them hung from the last.</summary>
    private static bool IsChain(int style) => style is 24 or 26 or 32;

    /// <summary>
    /// Lays out the boxes <paramref name="first"/> to <paramref name="last"/> of a group side by side, each subtree
    /// below them laid out first and packed against the ones before it by its contour (<c>0x421E72</c>,
    /// docs/rendering/rows.md). Styles 0, 2 and 34 are rows of the whole group, and the chains 24, 26 and 32; the
    /// column styles lay out each of their rows here.
    /// </summary>
    /// <param name="levelTop">Where the row's level starts, for the groups below.</param>
    /// <param name="force">Lay out every group below, stale or not.</param>
    public LayoutResult Row(Group group, int first, int last, int levelTop, bool force)
    {
        var entries = group.Entries;
        if (group.Count < last)
            last = group.Count;
        int boxes = group.Count - group.Extra;
        bool staggered = group.Style == 2, style34 = group.Style == 34;
        group.ChainLineLeft = 0;
        group.ChainLineRight = 0;

        bool chain = IsChain(group.Style), noLines = !chain && group.Style is not (0 or 2 or 34);
        int half = group.Style == 26 ? (boxes + 1) / 2 : 0; // style 26: the boxes before the chain's turn
        if (chain)
            group.StemAbove = 0;
        if (boxes == 1 && group.ParentOver == -1)
            group.ParentOver = 0;

        // A group that slid one below it last time keeps the slides (and doesn't slide them all back alike).
        bool keepSlides = (group.Flags & GroupFlags.Slid) != 0, evenSlides = !keepSlides;
        group.Flags &= ~GroupFlags.Slid;

        // Where a group that slides is put to start with: 1 its least slide, 2 and 3 its most, 0 where it is. And how
        // a chain below is turned: 1 or 2 by the side the row is on, -1 straightened (style 25).
        int slideTo = last - first == 1 ? 0 : 3, chainSide = 3;
        bool alternate = false;
        bool even = first % 2 == 0;
        switch (group.Style)
        {
            case 3:
                if (first % 4 == 0)
                {
                    if (last < boxes)
                        slideTo = 2;
                    chainSide = 1;
                    alternate = last - first > 1;
                }
                else if ((first + 1) % 4 == 0)
                {
                    if (last < boxes)
                        slideTo = 1;
                    chainSide = 2;
                }
                else
                {
                    chainSide = 2;
                    alternate = last - first > 1;
                }
                break;
            case 4 or 14 or 19 or 28 or 33:
                slideTo = 1;
                break;
            case 5 or 25:
                chainSide = even ? 1 : 2;
                alternate = last - first > 1;
                break;
            case 6 or 12 or 13 or 29:
                if (last < boxes)
                    slideTo = 1;
                chainSide = 2;
                break;
            case 8:
                chainSide = first % 4 == 0 ? 1 : 2;
                alternate = last - first > 2;
                break;
            case 9:
                slideTo = 2;
                break;
            case 15:
                if (last < boxes)
                    slideTo = even ? 2 : 1;
                chainSide = even ? 1 : 2;
                alternate = last - first > 1;
                break;
            case 16 or 18 or 22 or 23:
                if (last < boxes)
                    slideTo = 2;
                chainSide = 1;
                break;
            case 24 or 26 or 32 or 34:
                chainSide = -1;
                break;
        }
        if (slideTo != 3)
            evenSlides = false;

        // The row's height: its tallest box, or a staggered row's two, one above the other. A chain's joining line
        // is half way down its shortest box. A chain below a box that has changed size is laid out again.
        int upperHeight = 0, lowerHeight = 0, chainLineY = 0x7FFF;
        bool upperNext = true, chainStale = false;
        for (int i = first; i < last; i++)
        {
            ref var entry = ref entries[i];
            int height = entry.Rect.Height;
            if ((entry.Flags & EntryFlags.ChainBelow) != 0)
            {
                int belowId = group.GroupBelow(entry);
                if (belowId == -1)
                {
                    if (entry.Below == -1)
                        entry.Flags &= ~EntryFlags.ChainBelow;
                }
                else
                {
                    var below = this[belowId];
                    if (IsChain(below.Style))
                    {
                        ref var tail = ref below.Entries[below.Count - 1];
                        if (tail.Rect.Width != entry.Rect.Width)
                            below.Flags |= GroupFlags.Stale;
                        if (tail.Rect.Height != entry.Rect.Height)
                        {
                            below.Flags |= GroupFlags.Stale;
                            tail.Rect.Bottom = entry.Rect.Bottom;
                            tail.Rect.Top = entry.Rect.Top;
                        }
                        if ((below.Flags & GroupFlags.Stale) == 0)
                            height = below.RowHeight;
                        else
                            chainStale = true;
                    }
                    else
                    {
                        entry.Flags &= ~EntryFlags.ChainBelow;
                    }
                }
            }
            if (chain && height < chainLineY)
                chainLineY = height;
            if (!upperNext)
            {
                lowerHeight = Math.Max(lowerHeight, height);
                upperNext = true;
            }
            else
            {
                upperNext = false;
                upperHeight = Math.Max(upperHeight, height);
            }
        }
        int rowHeight = !staggered ? Math.Max(upperHeight, lowerHeight)
            : last - first < 2 ? upperHeight
            : group.VerticalGap + lowerHeight + upperHeight;
        if (style34 && boxes > 1)
            rowHeight += group.LineToBox;
        chainLineY /= 2;

        int lineY = !noLines && !chain ? group.StemAbove + group.LineToBox + group.ParentToLine : 0;
        int firstSegment = boxes > 1 ? 1 : 0;
        var contour = group.Contour;

        int x = 0, nextMin = 0, left = 0, right = 0, upperRight = 0, advance = 0;
        int placed = 0, lastPlaced = -1, slidEntry = -1;
        int width = 0, trailing = 0, style34X = 0;
        bool slid = false, widthChanged = false, wrapped = false;
        bool sideLines = false;
        int lineSide = 0;
        var result = LayoutResult.Done;
        int e = first; // the entry last placed
        upperNext = true;

        for (int i = first; ; )
        {
            if (i >= last)
                break;
            int resume = i;
            int chainShift = 0, chainRight = 0, chainLeft = 0;
            bool chainBelow = false, firstPlaced;
            if (group.Style == 26)
            {
                if (half == i && !wrapped)
                {
                    // The turn: the chain's last entry, its silent position, is placed here.
                    firstPlaced = false;
                    resume = i - 1;
                    i = last - 1;
                    wrapped = true;
                }
                else
                {
                    firstPlaced = i == 0;
                }
            }
            else if (group.Style == 32)
            {
                if (i == 0 && !wrapped)
                {
                    resume = -1;
                    i = last - 1;
                    firstPlaced = true;
                    wrapped = true;
                }
                else
                {
                    firstPlaced = false;
                }
            }
            else
            {
                firstPlaced = first == i;
            }

            e = i;
            ref var entry = ref entries[i];
            var room = LineRoom(entry);
            bool hidden = (entry.Flags & EntryFlags.Hidden) != 0, silent = (entry.Flags & EntryFlags.Silent) != 0;
            entry.ReachRight = 0;
            entry.ReachLeft = 0;
            x += advance;
            if (!firstPlaced)
                x += entry.GapBefore;
            trailing = 0;
            if (chain && silent)
            {
                // A chain's silent position stands for the box the chain hangs from.
                if (group.Parent == -1)
                {
                    entry.Rect = default;
                }
                else
                {
                    ref var parent = ref this[group.Parent].Entries[group.ParentEntry];
                    entry.Rect = parent.Rect;
                    entry.Frame = parent.Frame;
                    entry.LineX = parent.LineX;
                    entry.Middle = parent.Middle;
                }
            }
            width = entry.Rect.Width;
            int boxHeight;
            if ((entry.Kind & EntryKind.Listed) == 0)
            {
                if (!style34 || boxes != i)
                {
                    boxHeight = entry.Frame.Bottom;
                }
                else
                {
                    boxHeight = rowHeight;
                    entry.Rect = default;
                    style34X = x - group.HorizontalGap;
                    x = style34X;
                }
            }
            else
            {
                boxHeight = entry.Rect.Height;
            }
            if (!upperNext)
                boxHeight += group.VerticalGap + upperHeight;

            int belowGroupId = group.GroupBelow(entry);
            if (belowGroupId == -1)
            {
                if (!upperNext)
                {
                    x -= entry.Middle;
                    if ((first + 1 < i || nextMin != 0) && x < nextMin)
                        x = nextMin;
                }
                if (firstPlaced)
                    contour.Clear();
            }
            else
            {
                var below = this[belowGroupId];
                if (below.Style == 19)
                {
                    if (!silent && below.Rect.Width != width)
                        below.Flags |= GroupFlags.Stale;
                }
                else if (below.Style == 28 && !silent && below.Entries[below.Count - 1].Frame.Width != width)
                {
                    below.Flags |= GroupFlags.Stale;
                }
                if (IsChain(below.Style))
                {
                    if (chainSide == -1)
                    {
                        below.Flags |= GroupFlags.Stale;
                        below.Style = 25;
                    }
                    else if (chainSide is 1 or 2)
                    {
                        int style = chainSide == 1 ? 24 : 32;
                        if (alternate)
                        {
                            if (chainSide == 2)
                            {
                                if (first < i)
                                    style = 24;
                            }
                            else if (group.Style switch
                                     {
                                         3 => first + 1 == i || first + 3 == i,
                                         5 or 15 => first < i,
                                         8 => first + 1 < i,
                                         _ => false,
                                     })
                            {
                                style = 32;
                            }
                        }
                        if (below.Style != style)
                        {
                            below.Flags |= GroupFlags.Stale;
                            below.Style = style;
                        }
                    }
                }
                bool stale = (below.Flags & GroupFlags.Stale) != 0 || force;
                int belowStyle = below.Style;
                bool slides = below.ParentOver == 3;
                if (stale)
                {
                    var r = LayOutBelow(below, force);
                    if (r != LayoutResult.Done)
                        return r;
                }
                entry = ref entries[i];

                if (slides && !keepSlides && !stale)
                {
                    // A group that may slide is put back under its row's middle.
                    ref var top = ref below.ContourSteps[1];
                    int stem = (below.RowRight + top.Reach) / 2 - top.Reach;
                    below.StemX = stem;
                    below.Segments[0].X1 = stem;
                    below.Segments[0].X2 = stem;
                }

                // Where the line down leaves the box.
                switch (belowStyle)
                {
                    case 4 or 6 or 13:
                        sideLines = true;
                        lineSide = 1;
                        if (!hidden)
                        {
                            int inset = entry.Rect.Width / 8;
                            if (ShapeOf(group, entry) != 0 && Corner(entry) is var corner && inset < corner)
                                inset = corner + 3;
                            entry.LineX = (entry.Kind & (EntryKind.Borderless | EntryKind.Listed)) == 0
                                ? entry.Shadow.Left + inset : inset;
                        }
                        else
                        {
                            entry.LineX = entry.Middle;
                        }
                        if (style34)
                            style34X = boxes < 2 ? style34X / 8
                                : group.Segments[1].X1 + (group.Segments[boxes].X1 - group.Segments[1].X1) / 8;
                        break;
                    case 9 or 16 or 18:
                        sideLines = true;
                        lineSide = 0;
                        if (!hidden)
                        {
                            int inset = entry.Rect.Width / 8;
                            if (ShapeOf(group, entry) != 0 && Corner(entry) is var corner && corner < inset)
                                inset = corner + 3;
                            entry.LineX = (entry.Kind & (EntryKind.Borderless | EntryKind.Listed)) == 0
                                ? entry.Rect.Width - entry.Shadow.Right - inset : entry.Rect.Width / 8;
                        }
                        else
                        {
                            entry.LineX = entry.Middle;
                        }
                        if (style34)
                            style34X = boxes < 2 ? style34X - style34X / 8
                                : group.Segments[boxes].X1 - (group.Segments[boxes].X1 - group.Segments[1].X1) / 8;
                        break;
                    case 12 or 22:
                    {
                        int stem;
                        if (!style34)
                        {
                            entry.LineX = (entry.Kind & (EntryKind.Borderless | EntryKind.Listed)) == 0
                                ? (entry.Rect.Width - entry.Shadow.Right + entry.Shadow.Left) / 2
                                : entry.Rect.Width / 2;
                            stem = entry.Rect.Right == entry.Rect.Left ? below.StemX
                                : belowStyle == 12 ? entry.LineX : below.FirstLineX - entry.LineX;
                        }
                        else
                        {
                            style34X /= 2;
                            stem = belowStyle == 12 ? style34X : below.FirstLineX - style34X;
                        }
                        below.StemX = stem;
                        below.Segments[0].X1 = stem;
                        below.Segments[0].X2 = stem;
                        if (below.LineCount > 0)
                        {
                            ref var hung = ref below.Segments[below.LineCount - 1];
                            if (belowStyle == 12)
                                hung.X2 = stem;
                            else
                                hung.X1 = stem;
                        }
                        if (belowStyle == 12 && below.Rect.Right < stem)
                            below.Rect.Right = stem;
                        if (belowStyle == 22 && stem < below.Rect.Left)
                            below.Rect.Left = stem;
                        break;
                    }
                    case 24:
                        chainShift = SegmentX2(below, below.Count - 2);
                        x += chainShift;
                        chainBelow = true;
                        if (!chainStale)
                            entry.LineX = below.Entries[below.Count - 1].LineX;
                        break;
                    case 26:
                    {
                        int turn = below.Count / 2;
                        if (turn > 0)
                            chainShift = SegmentX2(below, turn - 1);
                        x += chainShift;
                        if (turn < below.Count - 1)
                            trailing = RectRight(below, below.Count - 2) - below.Entries[below.Count - 1].Rect.Right;
                        chainBelow = true;
                        if (!chainStale)
                            entry.LineX = below.Entries[below.Count - 1].LineX;
                        break;
                    }
                    case 32:
                        trailing = RectRight(below, below.Count - 2) - below.Entries[below.Count - 1].Rect.Right;
                        chainBelow = true;
                        if (!chainStale)
                            entry.LineX = below.Entries[below.Count - 1].LineX;
                        break;
                    default:
                        entry.LineX = entry.Rect.Width / 2;
                        if ((entry.Kind & (EntryKind.Borderless | EntryKind.Listed)) == 0 && entry.Box >= 0)
                            entry.LineX = (entry.Rect.Width + entry.Shadow.Left - entry.Shadow.Right) / 2;
                        if (style34)
                            style34X /= 2;
                        break;
                }

                if (!slides)
                {
                    entry.Slide = 0;
                }
                else if (!keepSlides)
                {
                    entry.SlideMin = below.FirstLineX - below.StemX;
                    entry.SlideMax = below.LastLineX - below.StemX;
                    entry.SlideStem = below.StemX;
                    entry.Slide = 0;
                }
                if (!upperNext)
                {
                    x -= entry.Middle + chainShift;
                    if ((first + 1 < i || nextMin != 0) && x < chainShift + nextMin)
                        x = chainShift + nextMin;
                }

                if ((entry.Kind & EntryKind.Encloses) == 0)
                {
                    entry.Field100 = 0;
                    entry.EnclosedHeight = 0;
                    entry.WantedWidth = 0;
                    if (below.LineCount != 0 && !chainBelow)
                    {
                        // The line down to the group starts at the box's bottom.
                        ref var stem = ref below.Segments[0];
                        stem.Y1 = -(rowHeight - boxHeight) - (below.StemAbove + below.LineToBox + below.ParentToLine)
                            - room.Bottom;
                        if ((group.Flags & GroupFlags.SilentAnywhere) == 0)
                            stem.Flags |= 1;
                        if (sideLines && entry.Frame.Bottom != 0 && !NoLineBelow(entry, lineSide))
                            stem.Y1 += entry.Rect.Height - entry.Frame.Bottom;
                        if (hidden)
                        {
                            switch (group.Style)
                            {
                                case 3 or 5 or 6 or 12 or 16 or 22 or 23 or 24 or 25 or 26 or 29 or 32:
                                    stem.Y1 -= entry.Rect.Height / 2;
                                    break;
                                case 13 or 18:
                                    stem.Y1 -= entry.Rect.Height - entry.FirstRowMiddle;
                                    break;
                            }
                        }
                        below.Rect.Top = stem.Y1;
                        below.LevelTop = levelTop + rowHeight;
                        if (slides && keepSlides && entry.Slide != 0)
                        {
                            below.StemX += entry.Slide;
                            stem.X1 = below.StemX;
                            stem.X2 = below.StemX;
                        }
                    }
                    if (chainBelow)
                    {
                        below.LevelTop = upperNext ? levelTop : group.VerticalGap + levelTop + upperHeight;
                        chainRight = below.ChainLineRight;
                        chainLeft = below.ChainLineLeft;
                        int top = rowHeight - below.LevelTop + levelTop;
                        if (!chainStale)
                        {
                            // The groups below the chain's boxes hang from the bottom of this row.
                            below.Rect.Bottom = top;
                            for (int k = 0; k < below.Count; k++)
                            {
                                ref readonly var link = ref below.Entries[k];
                                int id = below.GroupBelow(link);
                                if (id == -1)
                                    continue;
                                var hung = this[id];
                                hung.LevelTop = top;
                                int gaps = hung.StemAbove + hung.LineToBox + hung.ParentToLine;
                                hung.Rect.Top = link.Frame.Bottom + link.Rect.Top - top - gaps;
                                below.Rect.Bottom = Math.Max(below.Rect.Bottom, gaps + hung.Rect.Bottom + top);
                                if (hung.Style != 19 && hung.Style != 28 && (link.Flags & EntryFlags.Hidden) == 0)
                                    hung.Segments[0].Y1 = hung.Rect.Top;
                            }
                        }
                    }
                }
                else
                {
                    if (stale && !silent)
                    {
                        // A box enclosing its group is as wide as the group, and its border.
                        int wanted = below.Rect.Width;
                        if (below.Style == 28)
                        {
                            var inside = BoxRoom(entry);
                            wanted = below.Entries[below.Count - 1].Frame.Width + inside.Right + inside.Left;
                        }
                        if (entry.Rect.Width == wanted || Relaying)
                        {
                            entry.WantedWidth = 0;
                        }
                        else
                        {
                            widthChanged = true;
                            entry.Kind |= EntryKind.Unsized;
                            entry.WantedWidth = wanted;
                        }
                        entry.EnclosedHeight = below.Style switch
                        {
                            19 => below.Rect.Height,
                            28 => below.Entries[below.Count - 1].Rect.Bottom - below.Rect.Top,
                            _ => 0,
                        };
                    }
                    below.LevelTop = levelTop + rowHeight;
                    entry.Field100 = entry.EnclosedHeight + rowHeight;
                }

                if (keepSlides)
                    slides = false;
                int belowStem;
                if (!slides)
                {
                    belowStem = below.StemX - entry.LineX;
                }
                else
                {
                    if (slideTo == 1)
                        entry.Slide = entry.SlideMin;
                    else if (slideTo is 2 or 3)
                        entry.Slide = entry.SlideMax;
                    belowStem = entry.SlideStem - entry.LineX + entry.Slide;
                }
                entry.ReachRight = below.Rect.Right - belowStem;
                entry.ReachLeft = belowStem - below.Rect.Left;
                if (chainBelow)
                    entry.ReachLeft -= chainShift;

                var next = below.Contour;
                if (placed < 1)
                {
                    if (upperNext)
                        x = KeepClear(group, entry, x, nextMin, chainBelow, chainLeft);
                    contour.Start(next, (style34 ? style34X : x) - belowStem);
                }
                else
                {
                    int clear = contour.Clearance(next, belowStem) + SubtreeGap;
                    if (!firstPlaced)
                        clear += entry.GapBefore;
                    int back = 0;
                    if (x < clear)
                    {
                        if (slides)
                        {
                            // A group that may slide slides back toward the row first.
                            back = clear - x;
                            int was = entry.Slide;
                            entry.Slide -= back;
                            if (entry.Slide < entry.SlideMin)
                            {
                                entry.Slide = entry.SlideMin;
                                back = was - entry.Slide;
                            }
                            clear -= back;
                        }
                        int pushed = clear - x;
                        if (pushed > 0 && slidEntry >= 0)
                        {
                            ref var before = ref entries[slidEntry];
                            if (before.Slide < 0)
                            {
                                before.Slide += pushed;
                                if (before.Slide > 0)
                                    before.Slide = 0;
                            }
                        }
                        x = clear;
                        back = -back;
                    }
                    else if (clear < x && lastPlaced == slidEntry)
                    {
                        // Room to spare: the group before slides toward this one.
                        ref var before = ref entries[slidEntry];
                        int was = before.Slide;
                        if (placed == 1)
                        {
                            if (before.SlideMin < before.Slide)
                            {
                                before.Slide -= x - clear;
                                if (before.Slide < before.SlideMin)
                                    before.Slide = before.SlideMin;
                            }
                        }
                        else if (before.Slide > 0)
                        {
                            before.Slide -= x - clear;
                            if (before.Slide < 0)
                                before.Slide = 0;
                        }
                        back = was - before.Slide;
                        before.ReachRight += back;
                        before.ReachLeft -= back;
                    }
                    if (upperNext)
                        x = KeepClear(group, entry, x, nextMin, chainBelow, chainLeft);
                    contour.Merge(next, x - belowStem - back);
                }

                if (!chainBelow || chainLeft != 0)
                {
                    placed++;
                    lastPlaced = i;
                    if (!slides)
                    {
                        slidEntry = -1;
                        evenSlides = false;
                    }
                    else
                    {
                        slidEntry = i;
                        if (entry.Slide != 0)
                            slid = true;
                    }
                }
            }

            right = x;
            if (!upperNext)
            {
                entry.Rect.Offset(x - entry.Rect.Left, group.VerticalGap + upperHeight - entry.Rect.Top);
                advance = group.HorizontalGap + entry.Middle;
                upperNext = true;
                nextMin = group.HorizontalGap * 2 + entry.Rect.Right + trailing;
                left = Math.Min(left, entry.Rect.Left - chainShift);
                upperRight = Math.Max(upperRight, entry.Rect.Right + trailing);
            }
            else
            {
                if (!style34 || boxes != i)
                    entry.Rect.Offset(x - entry.Rect.Left, -entry.Rect.Top);
                else
                    entry.Rect.Offset(style34X, rowHeight);
                advance = entry.Rect.Width + group.HorizontalGap + trailing;
                if (staggered)
                {
                    upperNext = false;
                    if (!chainBelow)
                    {
                        if (belowGroupId != -1)
                            nextMin = (entry.Kind & EntryKind.Encloses) == 0
                                ? group.HorizontalGap + entry.LineX + entry.Rect.Left
                                : group.HorizontalGap + entry.Rect.Right;
                    }
                    else if (chainRight != 0)
                    {
                        nextMin = entry.Rect.Left - chainShift + group.HorizontalGap + chainRight;
                    }
                }
            }
            if ((entry.Kind & EntryKind.Encloses) != 0)
                entry.Field100 -= entry.Frame.Bottom + entry.Rect.Top;

            if (!chain)
            {
                // The line from the joining line down to the box.
                bool clipped = boxes - 1 == i && boxes > 1;
                if (!hidden || belowGroupId == -1 && !style34)
                    group.SetSegment(firstSegment + i, -group.LineToBox, entry.Rect.Top + entry.Frame.Top + room.Top,
                        entry.Middle + entry.Rect.Left, entry.Middle + entry.Rect.Left, clipped, 2);
                else
                    group.SetSegment(firstSegment + i, -group.LineToBox,
                        entry.Rect.Top + entry.Frame.Bottom - room.Bottom, entry.LineX + entry.Rect.Left,
                        entry.LineX + entry.Rect.Left, clipped, 2);
                if (style34 && boxes > 1)
                {
                    int shadow = (entry.Kind & EntryKind.Borderless) == 0 ? entry.Shadow.Bottom : 0;
                    group.SetSegment(boxes * 2 + firstSegment + i, entry.Rect.Top + boxHeight - 1 - shadow,
                        entry.Rect.Top + rowHeight, entry.Middle + entry.Rect.Left, entry.Middle + entry.Rect.Left,
                        clipped, 0x2001);
                }
            }
            else
            {
                if (belowGroupId != -1)
                {
                    int lineAt = entry.LineX + entry.Rect.Left;
                    if (group.ChainLineLeft == 0 || lineAt < group.ChainLineLeft)
                        group.ChainLineLeft = lineAt;
                    if (group.ChainLineRight < lineAt)
                        group.ChainLineRight = lineAt;
                }
                ChainLink(group, i, resume, half, chainLineY, room);
            }

            if (resume != i)
                last--;
            if (right > 2880)
            {
                Error = group.Depth;
                return LayoutResult.TooBig;
            }
            i = resume + 1;
        }

        right = !staggered ? right + width + trailing : entries[e].Rect.Right + trailing;
        if (!widthChanged && !slid)
            FinishRow(group, ref result, boxes, chain, noLines, style34, entries[e].Rect.Top, trailing, left,
                Math.Max(right, upperRight), lineY, rowHeight, lowerHeight, firstSegment);

        if (!widthChanged)
        {
            if (slid)
            {
                result = LayoutResult.Again;
                group.Flags |= GroupFlags.Slid;
                if (lastPlaced == slidEntry && placed == 1 && slideTo == 3)
                {
                    // One group, slid: as far back toward the row's middle as the row lets it.
                    ref var only = ref entries[slidEntry];
                    int spare = right - left - (only.ReachRight + only.Rect.Left);
                    if (only.Slide > 0 && spare > 0)
                    {
                        if (only.Slide < spare)
                        {
                            spare -= only.Slide;
                            only.ReachLeft -= only.Slide;
                            only.ReachRight += only.Slide;
                            only.Slide = 0;
                        }
                        else
                        {
                            only.Slide -= spare;
                            spare = 0;
                        }
                        if (spare > 0 && only.Rect.Left - only.ReachLeft < left)
                        {
                            only.Slide = only.Rect.Left - only.ReachLeft - left;
                            if (only.Slide < -spare)
                                only.Slide = -spare;
                        }
                    }
                }
                else if (evenSlides && (group.Flags & GroupFlags.NothingBelow) == 0 && placed != 0)
                {
                    SlideBack(group, boxes, left, right);
                }
            }
        }
        else
        {
            result = LayoutResult.EnclosureGrew;
        }
        if (chainStale)
            result = LayoutResult.Again;
        return result;
    }

    /// <summary>Keeps a box's line, or an enclosing box, clear of the box before it in a staggered row.</summary>
    private static int KeepClear(Group group, in BoxEntry entry, int x, int nextMin, bool chainBelow, int chainLeft)
    {
        int limit = nextMin - group.HorizontalGap;
        if (!chainBelow)
        {
            if ((entry.Kind & EntryKind.Encloses) == 0)
            {
                if (entry.LineX + x < limit)
                    x = limit - entry.LineX;
            }
            else if (x < limit)
            {
                x = limit;
            }
        }
        else if (chainLeft != 0 && chainLeft + x < limit)
        {
            x = limit - chainLeft;
        }
        return x;
    }

    /// <summary>Slides every group below the row back alike, as far as the least slid of them and the row allow.</summary>
    private void SlideBack(Group group, int boxes, int left, int right)
    {
        int least = 0x7FFF, furthest = 0, firstBelow = -1;
        for (int i = 0; i < boxes; i++)
        {
            ref readonly var entry = ref group.Entries[i];
            if (group.GroupBelow(entry) == -1)
                continue;
            least = Math.Min(least, entry.Slide);
            furthest = Math.Max(furthest, entry.ReachRight + entry.Rect.Left);
            if (firstBelow < 0)
                firstBelow = i;
        }
        if (least <= 0 || firstBelow < 0)
            return;
        if (right < furthest)
        {
            ref readonly var entry = ref group.Entries[firstBelow];
            int room = left - (entry.Rect.Left - entry.ReachLeft);
            if (room > 0 && room < least)
                least = room;
        }
        else
        {
            least = Math.Min(least, right - furthest);
        }
        // The program tests for group 0 here rather than for none: a box with no group below slides too.
        for (int i = 0; i < boxes; i++)
        {
            ref var entry = ref group.Entries[i];
            if (group.GroupBelow(entry) != 0)
                entry.Slide -= least;
        }
    }

    /// <summary>A chain's link to a box: from the box before it, at the chain's line (styles 24, 26 and 32).</summary>
    private static void ChainLink(Group group, int i, int resume, int half, int lineY, Bounds room)
    {
        var entries = group.Entries;
        ref readonly var entry = ref entries[i];
        bool hidden = (entry.Flags & EntryFlags.Hidden) != 0, silent = (entry.Flags & EntryFlags.Silent) != 0;
        int at = resume, style = group.Style;
        if (group.Style == 26)
        {
            if (!silent)
            {
                style = i < half ? 24 : 32;
            }
            else
            {
                style = 24;
                at = resume + 1;
            }
        }
        int boxes = group.Count - group.Extra;
        if (style == 24)
        {
            if (at <= 0)
                return;
            ref readonly var before = ref entries[at - 1];
            var beside = LineRoom(before);
            bool beforeHidden = (before.Flags & EntryFlags.Hidden) != 0;
            int from = !beforeHidden || at < 2
                ? !beforeHidden || group.GroupBelow(before) == -1
                    ? before.Rect.Right - beside.Right
                    : before.Rect.Left + before.Rect.Width / 2 + beside.Left
                : before.Rect.Left + beside.Left;
            group.SetSegment(at - 1, lineY, lineY, from, entry.Rect.Left + room.Left, false, 3);
        }
        else if (style == 32 && !silent)
        {
            // An ordinary group in style 26 has no silent position after its boxes: the program reads what lies
            // where one would be (GroupLayout.Block.cs).
            BoxEntry spare = default;
            ref readonly var before = ref EntryAt(group, i == 0 ? group.Count - 1 : group.Style == 26 && half == i ? boxes : i - 1, ref spare);
            var beside = LineRoom(before);
            int to = !hidden || group.Count - 1 - group.Extra <= i
                ? !hidden || group.GroupBelow(entry) == -1
                    ? entry.Rect.Left + room.Left
                    : entry.Rect.Left + entry.Rect.Width / 2 + room.Left
                : entry.Rect.Right - room.Right;
            group.SetSegment(i, lineY, lineY, before.Rect.Right - beside.Right, to, false, 3);
        }
    }

    /// <summary>
    /// Where the parent goes over the row, the joining line split at the stem, the contour's top and the group's
    /// outline, once every box is placed.
    /// </summary>
    private void FinishRow(Group group, ref LayoutResult result, int boxes, bool chain, bool noLines, bool style34,
        int lastTop, int trailing, int left, int right, int lineY, int rowHeight, int lowerHeight, int firstSegment)
    {
        var entries = group.Entries;
        group.FirstLineX = entries[0].Rect.Left + entries[0].Middle + 10;
        // A chain whose one box is taken for the silent position has no boxes: the program reads the entry before
        // the first (GroupLayout.Block.cs).
        BoxEntry spare = default;
        ref readonly var lastBox = ref EntryAt(group, boxes - 1, ref spare);
        group.LastLineX = lastBox.Rect.Left + lastBox.Middle - 10;
        int stem = group.LastLineX - group.FirstLineX;
        int over = boxes == 1 ? 0 : group.ParentOver;
        var contour = group.Contour;
        if (!chain)
        {
            switch (over)
            {
                case 0 or 3:
                    if (boxes == 1)
                    {
                        stem = lastBox.Rect.Left + lastBox.Middle;
                    }
                    else
                    {
                        stem = left + (right - trailing - left) / 2;
                        if (group.Level == 1 && group.Style is 0 or 2)
                        {
                            // Below a top-level box, over the middle of the row's outline as it stood.
                            contour.Left[0].Reach = -left;
                            contour.Right[0].Reach = right;
                            group.Rect = ToBounds(contour.Outline(group.LineY));
                            stem = group.Rect.Left + group.Rect.Width / 2;
                        }
                    }
                    if (boxes > 1 && !noLines)
                    {
                        if (stem < group.FirstLineX)
                            stem = group.FirstLineX;
                        else if (group.LastLineX < stem)
                            stem = group.LastLineX;
                    }
                    break;
                case 1:
                    stem = group.FirstLineX;
                    break;
                case 2:
                    stem = group.LastLineX;
                    break;
                case -1:
                    stem = group.StemX;
                    if (stem < group.FirstLineX)
                        stem = group.FirstLineX;
                    if (group.LastLineX < stem)
                        stem = group.LastLineX;
                    break;
            }
        }
        else
        {
            ref readonly var link = ref entries[group.Count - 1];
            stem = link.LineX + link.Rect.Left;
        }
        group.StemX = stem;
        group.LineY = lineY;
        group.RowRight = right;

        if (boxes > 1 && !noLines && !chain)
        {
            // The joining line, in pieces between the boxes' lines, split at the stem.
            var segments = group.Segments;
            int at = firstSegment, pieces = firstSegment + boxes;
            int from = segments[at].X1;
            for (int i = 0; i < boxes; i++)
            {
                int to = segments[at + 1].X1;
                if (to < stem)
                {
                    at++;
                }
                else
                {
                    to = stem;
                    stem = 0x7FFF;
                }
                group.SetSegment(pieces + i, -group.LineToBox, -group.LineToBox, from, to, false, 0);
                if (style34)
                    group.SetSegment(boxes * 2 + pieces + i, lastTop, lastTop, from, to, false, 0);
                from = to;
            }
        }

        AddRowTop(group, -left, right, lineY + rowHeight, group.VerticalGap + lowerHeight, noLines);
        group.Rect = ToBounds(contour.Outline(group.LineY));
        if (chain)
            contour.DropFirstStep();
        if (noLines)
            return;

        if (!chain)
        {
            if (boxes < 2)
            {
                if (group.Segments.Length > 0)
                {
                    ref var only = ref group.Segments[0];
                    if (group.Depth == 0)
                    {
                        only.Y1 = 0;
                        only.Y2 = 0;
                    }
                    else
                    {
                        only.Y1 = -lineY;
                    }
                    only.Flags = (only.Flags & ~0x2003u) | 3;
                }
                if (group.SegmentRoom != 0)
                    group.LineCount = 1;
            }
            else
            {
                group.SetSegment(0, -lineY, -group.LineToBox, group.StemX, group.StemX, false, 1);
                group.LineCount = boxes * (style34 ? 4 : 2) + 1;
            }
        }
        else
        {
            group.LineCount = group.Parent == -1 ? 0 : boxes;
        }
        if (group.Rect.Height > 2160 || group.Rect.Width > 2880)
        {
            Error = group.Depth;
            result = LayoutResult.TooBig;
        }
        group.Flags &= ~GroupFlags.Stale;
    }

    /// <summary>
    /// Puts the row on top of its contour (<c>0x4360FD</c>): a first step as tall as the row and as wide as its
    /// boxes, and above it the stem down from the parent's line when the group has one. A staggered row's lower boxes
    /// take a step of their own, from their top, reaching to the lines out of its first and last boxes.
    /// </summary>
    private void AddRowTop(Group group, int left, int right, int height, int lowerTop, bool noStem)
    {
        var contour = group.Contour;
        var leftSide = contour.Left;
        var rightSide = contour.Right;
        int stemAbove = group.StemAbove, rowHeight = height;
        leftSide.Height += height;
        rightSide.Height = leftSide.Height;
        var entries = group.Entries;
        if (group.Style == 2 && group.Count > 1)
        {
            contour.InsertStep();
            ref readonly var second = ref entries[1];
            leftSide[1].Reach = -second.Rect.Left;
            if ((second.Flags & EntryFlags.ChainBelow) != 0 && group.GroupBelow(second) is var id && id != -1)
            {
                var below = this[id];
                int tail = below.Entries[below.Count - 1].Rect.Left, head = below.Entries[0].Rect.Left;
                if (head < tail)
                    leftSide[1].Reach -= head - tail;
            }
            leftSide[1].Height = lowerTop;
            ref readonly var firstBox = ref entries[0];
            if (group.GroupBelow(firstBox) is var firstBelow && firstBelow != -1)
            {
                if ((firstBox.Flags & EntryFlags.ChainBelow) == 0)
                {
                    leftSide[1].Reach = firstBox.LineX + firstBox.Rect.Left;
                }
                else
                {
                    var below = this[firstBelow];
                    if (below.ChainLineLeft != 0)
                        leftSide[1].Reach = firstBox.Rect.Left + below.ChainLineLeft - below.Entries[below.Count - 1].Rect.Left;
                }
            }
            // The last lower box, and the last upper one.
            int lower = group.Count % 2 == 0 ? group.Count - 1 : group.Count - 2;
            int upper = group.Count % 2 == 0 ? group.Count - 2 : group.Count - 1;
            ref readonly var lastLower = ref entries[lower];
            rightSide[1].Reach = lastLower.Rect.Right;
            if ((lastLower.Flags & EntryFlags.ChainBelow) != 0 && group.GroupBelow(lastLower) is var lowerBelow
                && lowerBelow != -1)
            {
                var below = this[lowerBelow];
                int tail = below.Entries[below.Count - 1].Rect.Right, before = RectRight(below, below.Count - 2);
                if (tail < before)
                    rightSide[1].Reach += before - tail;
            }
            if (lower < group.Count - 1)
            {
                ref readonly var lastBox = ref entries[group.Count - 1];
                if (group.GroupBelow(lastBox) is var lastBelow && lastBelow != -1)
                {
                    if ((lastBox.Flags & EntryFlags.ChainBelow) == 0)
                    {
                        rightSide[1].Reach = lastBox.LineX + lastBox.Rect.Left;
                    }
                    else
                    {
                        var below = this[lastBelow];
                        if (below.ChainLineRight != 0)
                            rightSide[1].Reach = below.ChainLineRight + lastBox.Rect.Left - below.Entries[below.Count - 1].Rect.Left;
                    }
                }
            }
            rightSide[1].Height = lowerTop;
            ref readonly var last = ref entries[group.Count - 1];
            if (upper < group.Count - 1)
            {
                right = last.Rect.Left + last.Middle;
            }
            else
            {
                right = last.Rect.Right;
                if ((last.Flags & EntryFlags.ChainBelow) != 0 && group.GroupBelow(last) is var below2 && below2 != -1)
                {
                    var below = this[below2];
                    int tail = below.Entries[below.Count - 1].Rect.Right, before = RectRight(below, below.Count - 2);
                    if (tail < before)
                        right += before - tail;
                }
            }
            left = 0;
            height -= lowerTop;
        }
        int top = 0;
        if (stemAbove != 0 && !noStem)
        {
            contour.InsertStep();
            leftSide[0] = new Step(stemAbove, -group.StemX);
            rightSide[0] = new Step(stemAbove, group.StemX);
            top = 1;
        }
        leftSide[top] = new Step(height - stemAbove, left);
        rightSide[top] = new Step(height - stemAbove, right);
        group.RowHeight = rowHeight;
    }

    private static Bounds ToBounds((int Left, int Top, int Right, int Bottom) r) => new(r.Left, r.Top, r.Right, r.Bottom);
}
