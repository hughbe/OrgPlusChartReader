using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader;

// Making co-managers (docs/editing.md#co-managers): a group of style 34 ends in a silent position, and the groups below
// its boxes all go below that.
internal sealed partial class ChartEdit
{
    // 0x4194DC: the group gets a silent position last if it has none, and the groups below its boxes are taken off them
    // and gathered into one (0x419774), which hangs below the silent position. The groups below must all be shown or
    // all hidden (error 0x6E).
    private void MakeCoManagers(Group group)
    {
        int count = group.Count, silent = count - group.Extra;
        bool seen = false, hidden = false;
        for (int i = 0; i < count; i++)
        {
            ref readonly var e = ref group.Entries[i];
            if (e.Below == -1)
                continue;
            bool h = (e.Flags & EntryFlags.GroupsHidden) != 0;
            if (seen && h != hidden)
                throw new InvalidOperationException("Co-managers can't have some groups below them hidden and others shown.");
            (seen, hidden) = (true, h);
        }

        if (group.Extra < 1)
        {
            Insert(group, count, -1, default, 0, EntryFlags.None);
            MakeSilent(group, count, 0);
            group.Extra = 1;
        }

        Group? gathered = null;
        for (int i = 0; i < count; i++)
        {
            if (Group(group.Entries[i].Below) is not { } below)
                continue;
            Detach(group, i);
            below.Parent = -1;
            Gather(ref gathered, below);
        }

        if (gathered is not null)
            Attach(group, silent, gathered, keepBelow: false);
    }

    // 0x419774: puts `group` with the groups gathered so far. Groups of assistants merge (0x4191F5); otherwise the
    // gathered group becomes one with silent positions anywhere, each group hanging below a silent position of its own.
    private void Gather(ref Group? gathered, Group group)
    {
        if (gathered is null)
        {
            gathered = group;
            return;
        }

        Forget(gathered);
        Forget(group);
        if (ProgramSave.EndsSilent(gathered.Style) || ProgramSave.EndsSilent(group.Style))
        {
            Merge(ref gathered, group, -1);
            return;
        }

        bool gatheredAnywhere = (gathered.Flags & GroupFlags.SilentAnywhere) != 0;
        bool anywhere = (group.Flags & GroupFlags.SilentAnywhere) != 0;
        if (!gatheredAnywhere)
        {
            if (!anywhere)
            {
                int n = gathered.Count;
                Split(gathered, 0, n, n);
                HangSilent(gathered, 1, group);
            }
            else
            {
                HangSilent(group, 0, gathered);
                gathered = group;
            }
        }
        else if (!anywhere)
        {
            HangSilent(gathered, gathered.Count, group);
        }
        else
        {
            // Both have silent positions anywhere: the group's entries go last in the gathered one (0x426DD1).
            int at = gathered.Count;
            InsertEntries(gathered, at, group, 0, group.Count);
            for (int i = at; i < gathered.Count; i++)
            {
                ref var e = ref gathered.Entries[i];
                if (Group(e.Below) is { } below)
                    SetLevels(below, gathered.Depth + 1, e.LevelBelow + gathered.Level + 1, null);
            }

            RemoveGroup(group.Id);
        }
    }

    // 0x4289B6: a new silent position at `at`, with `child` below it.
    private void HangSilent(Group group, int at, Group child)
    {
        Insert(group, at, -1, default, 0, EntryFlags.None);
        MakeSilent(group, at, -1);
        Attach(group, at, child, keepBelow: false);
    }

    // 0x417636: the group's entries before `first`, from `first` to `second` and from `second` to `end` each go into a
    // copy of the group, and the group becomes one with silent positions anywhere and of style 0, with a silent position
    // for each copy, which hangs below it.
    private void Split(Group group, int first, int second, int end)
    {
        Span<int> runs = [first, second - first, end - second];
        int kept = 0;
        foreach (int run in runs)
        {
            if (run != 0)
                kept++;
        }

        var before = group.CopyAs(-1);
        RemoveRun(group, kept, end);
        for (int i = 0; i < kept; i++)
            Detach(group, i);

        // The lines after the first take the group's line settings, dashed as the first is (0x4E43FC with 8 and 0x10).
        var segments = group.Segments;
        if (group.SegmentRoom != 0 && segments.Length > 0)
        {
            uint flags = (uint)group.Field40 & ~0x18u;
            if ((segments[0].Flags & 8) != 0)
                flags |= 0x18;
            for (int s = 1; s < group.SegmentRoom && s < segments.Length; s++)
                segments[s].Flags = flags;
        }

        Forget(group);
        for (int i = 0; i < kept; i++)
            MakeSilent(group, i, -1);
        if (group.Style == 34)
            group.Style = 2;
        group.Extra = 0;
        group.Flags |= GroupFlags.SilentAnywhere;
        SetBranchStyle(group, 0);
        group.ParentOver = 0;
        group.LineToBox = 0;

        int at = 0;
        for (int r = 0; r < 3; r++)
        {
            if (runs[r] == 0)
                continue;
            var copy = before.CopyAs(NewGroupId());
            AddGroup(copy);
            copy.Parent = -1;
            copy.Flags |= GroupFlags.ParentSilentAnywhere;
            bool plain = r switch { 0 => first < end, 1 => second < end, _ => end <= second };
            if (plain)
            {
                copy.Extra = 0;
                if (copy.Style == 34)
                    copy.Style = 0;
            }

            switch (r)
            {
                case 0:
                    RemoveRun(copy, first, end);
                    break;
                case 1:
                    RemoveRun(copy, second, end);
                    if (first > 0)
                        RemoveRun(copy, 0, first);
                    break;
                default:
                    RemoveRun(copy, 0, second);
                    break;
            }

            Reparent(copy, 0);
            Attach(group, at++, copy, keepBelow: false);
        }
    }
}
