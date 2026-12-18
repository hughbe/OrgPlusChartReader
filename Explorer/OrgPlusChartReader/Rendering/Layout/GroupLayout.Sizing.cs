namespace OrgPlusChartReader.Rendering.Layout;

public partial class GroupLayout
{
    /// <summary>The table of levels the boxes share their widths and heights through, or null when the chart has
    /// none (docs/rendering/box-size.md#shared-sizes).</summary>
    public Levels? Levels { get; set; }

    /// <summary>
    /// The sizing driver (<c>0x43F494</c>): measures the boxes of a group and the groups below it that are to be
    /// measured, every box when <paramref name="force"/>d. A level whose size changed has its sharing boxes measured
    /// again, in the levels from the deepest that changed up; a level whose widest box shrank works its width out again
    /// from its boxes first (<see cref="Reshare"/>); and the levels that changed in that pass are measured once more.
    /// </summary>
    public LayoutResult Size(Group group, bool force)
    {
        if (Levels is not { } levels)
            return LayoutResult.NotFound;
        TextWidth = 32000; // the driver's text control, made for the sizing
        MakeControl();
        var result = Walk(group, force, -1);
        if (result != LayoutResult.Done)
            return result;

        // The levels it looks at: all of them from the top, or those below a group's own.
        int start = group.Level == 0 ? 0 : group.Level + 1;
        int deepest = -1, shrank = -1, widthShrank = -1;
        bool again = false;
        for (int level = start; level < levels.Count; level++)
        {
            for (int side = 0; side < 2; side++)
            {
                ref var size = ref levels.Size(level, side);
                size.Flags &= ~LevelFlags.ChangedAgain;
                if (size.Boxes != 0 && (size.Flags & LevelFlags.Changed) != 0)
                {
                    again = true;
                    deepest = level;
                }
                if (size.Boxes != 0 && (size.Flags & LevelFlags.Shrank) != 0)
                {
                    shrank = deepest = level;
                    if (side == 0)
                        widthShrank = level;
                }
            }
        }

        if (shrank >= 0)
        {
            if (widthShrank >= 0)
            {
                // A level whose widest box shrank starts again from the next level below that takes part, and so do
                // the levels above it that shrank.
                int width = 0;
                for (int below = widthShrank + 1; below < levels.Count; below++)
                {
                    if (levels.Width[below].Boxes != 0)
                    {
                        width = levels.Width[below].Value;
                        break;
                    }
                }
                for (int level = 0; level <= shrank; level++)
                {
                    ref var size = ref levels.Width[level];
                    if ((size.Flags & LevelFlags.Shrank) != 0)
                    {
                        size.Value = width;
                        size.Flags |= LevelFlags.FromBelow;
                    }
                }
            }
            result = Reshare(group, shrank);
            again = true;
        }

        if (result == LayoutResult.Done && again)
            result = Walk(group, false, deepest);
        if (result == LayoutResult.Done)
        {
            deepest = -1;
            again = false;
            for (int level = start; level < levels.Count; level++)
            {
                for (int side = 0; side < 2; side++)
                {
                    ref var size = ref levels.Size(level, side);
                    size.Flags &= ~(LevelFlags.Changed | LevelFlags.Shrank);
                    if (size.Boxes != 0 && (size.Flags & LevelFlags.ChangedAgain) != 0)
                    {
                        size.Flags = (size.Flags | LevelFlags.Changed) & ~LevelFlags.ChangedAgain;
                        again = true;
                        deepest = level;
                    }
                }
            }
            if (again)
                result = Walk(group, false, deepest);
        }

        for (int level = start; level < levels.Count; level++)
        {
            levels.Width[level].Flags &= ~(LevelFlags.Changed | LevelFlags.Shrank | LevelFlags.ChangedAgain);
            levels.Height[level].Flags &= ~(LevelFlags.Changed | LevelFlags.Shrank | LevelFlags.ChangedAgain);
        }
        return result;
    }

    /// <summary>
    /// Measures the boxes of a group and the groups below it (<c>0x440070</c>): those to be measured, those that share
    /// a size their level changed, or every box when <paramref name="force"/>d. Given a level
    /// (<paramref name="through"/>), it goes no deeper than that level; otherwise only into the groups below that have
    /// boxes to measure. The result is the last box's or group's: a box that fails to measure doesn't stop the rest.
    /// </summary>
    private LayoutResult Walk(Group group, bool force, int through)
    {
        bool inReach = through >= group.Level;
        if (through >= 0 && !inReach)
            return LayoutResult.Done;
        bool widthChanged = false, heightChanged = false;
        if (inReach)
        {
            widthChanged = (Levels!.Width[group.Level].Flags & LevelFlags.Changed) != 0;
            heightChanged = (Levels.Height[group.Level].Flags & LevelFlags.Changed) != 0;
        }

        var result = LayoutResult.Done;
        for (int i = 0; i < group.Count; i++)
        {
            ref var entry = ref group.Entries[i];
            bool silent = (entry.Flags & EntryFlags.Silent) != 0;
            int below = (entry.Kind & EntryKind.UnsizedBelow) == 0 && !force && !inReach ? -1 : group.GroupBelow(entry);
            if (heightChanged && (entry.Flags & EntryFlags.SharesHeight) != 0
                || widthChanged && (entry.Flags & EntryFlags.SharesWidth) != 0)
                entry.Kind |= EntryKind.Unsized;
            if (silent)
                entry.Kind &= ~EntryKind.Unsized;
            if (((entry.Kind & EntryKind.Unsized) != 0 || force) && !silent)
            {
                result = MeasureBox(group, i);
                group.Flags |= GroupFlags.Stale;
                if (result == LayoutResult.Done)
                    group.Entries[i].Kind &= ~EntryKind.Unsized;
            }

            if (below != -1)
            {
                if ((uint)below >= (uint)_groups.Length || _groups[below] is not { } child)
                    return LayoutResult.NotFound;
                result = Walk(child, force, through);
                if (result != LayoutResult.Done)
                    return result;
                group.Entries[i].Kind &= ~EntryKind.UnsizedBelow;
                if ((child.Flags & GroupFlags.Stale) != 0)
                    group.Flags |= GroupFlags.Stale;
            }
        }
        return result;
    }

    /// <summary>
    /// Works out again the sizes of the levels whose widest or tallest box shrank (<c>0x43F098</c>), down to level
    /// <paramref name="deepest"/>: each sharing box gives its own size, a box in a stack or a text list none (a stacked
    /// box still gives its width), and a width goes to the levels above too.
    /// </summary>
    private LayoutResult Reshare(Group group, int deepest)
    {
        if (group.Level > deepest)
            return LayoutResult.Done;
        var levels = Levels!;
        bool stacked = group.Style is 4 or 9 or 14 or 19 or 28 or 33;
        for (int i = 0; i < group.Count; i++)
        {
            ref readonly var entry = ref group.Entries[i];
            int below = group.GroupBelow(entry);
            if (below != -1)
            {
                if ((uint)below >= (uint)_groups.Length || _groups[below] is not { } child)
                    return LayoutResult.NotFound;
                var result = Reshare(child, deepest);
                if (result != LayoutResult.Done)
                    return result;
            }

            if (entry.Flags == EntryFlags.None || (entry.Flags & EntryFlags.Silent) != 0)
                continue;
            bool listed = (entry.Kind & EntryKind.Listed) != 0;
            for (int side = 0; side < 2; side++)
            {
                ref var size = ref levels.Size(group.Level, side);
                var shares = side == 0 ? EntryFlags.SharesWidth : EntryFlags.SharesHeight;
                if (size.Boxes == 0 || (size.Flags & LevelFlags.Shrank) == 0 || (entry.Flags & shares) == 0)
                    continue;
                int value = side == 0 ? listed && !stacked ? 0 : entry.OwnWidth : listed ? 0 : entry.OwnHeight;
                if (size.Value >= value)
                    continue;
                size.Group = group.Id;
                size.Entry = i;
                size.Value = value;
                size.Flags &= ~LevelFlags.FromBelow;
                if (side == 0)
                {
                    for (int above = 0; above < group.Level; above++)
                    {
                        ref var width = ref levels.Width[above];
                        if (width.Value < value)
                        {
                            width.Value = value;
                            width.Flags |= LevelFlags.FromBelow | LevelFlags.Changed;
                        }
                    }
                }
            }
        }
        return LayoutResult.Done;
    }

    /// <summary>
    /// Gives a box's width (side 0) or height (side 1) to its level, and returns the level's (<c>0x44050A</c>), or the
    /// box's own when it <paramref name="keepsOwn"/> (it gives nothing then). A box that set the level's size and
    /// shrank marks the level to be worked out again, and the levels above that took the width from it; a size that
    /// grew is the level's, and a width goes to the levels above that are narrower.
    /// </summary>
    protected int Share(Group group, int index, int value, int side, bool keepsOwn)
    {
        int own = value;
        if (keepsOwn)
            value = 0;
        var levels = Levels!;
        ref var size = ref levels.Size(group.Level, side);
        bool grew = false;
        if (size.Group == group.Id && size.Entry == index && (size.Flags & LevelFlags.FromBelow) == 0)
        {
            if (value < size.Value)
            {
                size.Flags |= LevelFlags.Shrank | LevelFlags.Changed | LevelFlags.ChangedAgain;
                if (side == 0)
                {
                    for (int above = 0; above < group.Level; above++)
                    {
                        ref var width = ref levels.Width[above];
                        if (width.Boxes != 0 && width.Value == size.Value && (width.Flags & LevelFlags.FromBelow) != 0)
                        {
                            width.Flags = width.Flags & ~LevelFlags.FromBelow | LevelFlags.Changed
                                | LevelFlags.ChangedAgain | LevelFlags.Shrank;
                            width.Value = 0;
                        }
                    }
                }
                size.Value = value;
            }
            else if (size.Value < value)
            {
                size.Flags |= LevelFlags.Changed | LevelFlags.ChangedAgain;
                size.Value = value;
                grew = true;
            }
        }
        if (size.Value < value)
        {
            size.Value = value;
            size.Group = group.Id;
            size.Entry = index;
            size.Flags = size.Flags & ~LevelFlags.FromBelow | LevelFlags.Changed | LevelFlags.ChangedAgain;
            grew = true;
        }

        int shared = size.Value;
        if (grew && side == 0)
        {
            for (int above = 0; above < group.Level; above++)
            {
                ref var width = ref levels.Width[above];
                if (width.Boxes != 0 && width.Value < shared)
                {
                    width.Value = shared;
                    width.Flags |= LevelFlags.FromBelow | LevelFlags.Changed | LevelFlags.ChangedAgain;
                }
            }
        }
        return keepsOwn ? own : shared;
    }

    /// <summary>Whether a level of the chart is waiting for its boxes to be measured (<c>0x4374AB</c>).</summary>
    protected bool SizingPending()
    {
        if (Levels is not { } levels)
            return false;
        for (int level = 0; level < levels.Count; level++)
        {
            if (((levels.Width[level].Flags | levels.Height[level].Flags) & (LevelFlags.Changed | LevelFlags.Shrank)) != 0)
                return true;
        }
        return false;
    }
}
