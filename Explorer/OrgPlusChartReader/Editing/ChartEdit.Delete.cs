using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader;

// Edit > Clear (docs/editing.md#deleting-boxes): 0x40D3EA takes the selected boxes out with 0x40C548, a group at a
// time from the top. What hung below a box moves up into its place.
internal sealed partial class ChartEdit
{
    // Set on a group while 0x40C548 works on it when a group below one of its boxes was replaced (0x40D98A): both may
    // have silent positions anywhere, or the replaced one ends in a silent position as the group does. 0x408ED3 then
    // joins them (0x4182A0, 0x4189CD).
    private const GroupFlags JoinAnywhere = (GroupFlags)0x80, JoinSilent = (GroupFlags)0x100;

    /// <summary>Takes a box out of the chart as Edit &gt; Clear does with the box selected alone.</summary>
    public static void Delete(Box box)
    {
        var edit = Begin(box.Chart);
        var (group, index) = edit.Locate(box);
        edit.Log(null, group, index);
        edit.Select(group, index);
        edit._current = (group.Id, index);
        edit.Clear();
        edit.Commit();
    }

    // Whether a box that isn't selected is left once the selected ones are taken out.
    private bool KeepsABox()
    {
        foreach (var group in _groups)
        {
            if (group is null)
                continue;
            for (int i = 0; i < group.Count; i++)
            {
                ref readonly var e = ref group.Entries[i];
                if ((e.Flags & EntryFlags.Silent) == 0 && (e.Kind & EntryKind.Selected) == 0)
                    return true;
            }
        }

        return false;
    }

    // Clearing every box leaves the top box with its texts emptied (0x4AEB3A), not selected but current.
    private void ClearLastBox(Group root)
    {
        _walk = false;
        int index = 0;
        while (index < root.Count && (root.Entries[index].Flags & EntryFlags.Silent) != 0)
            index++;
        if (index == root.Count)
            return;
        ref var entry = ref root.Entries[index];
        if (BoxOf(entry) is { } box)
        {
            for (int field = 0; box.TextRecord(field) is { } text; field++)
                text.Value = "";
        }

        foreach (var group in _groups)
        {
            if (group is null)
                continue;
            for (int i = 0; i < group.Count; i++)
                group.Entries[i].Kind &= ~EntryKind.Selected;
        }

        entry.Kind |= EntryKind.Unsized;
        _current = (root.Id, index);
        MarkUp(root);
    }

    // 0x40D3EA with no branch: takes out every selected box.
    private void Clear()
    {
        _walk = true;
        if (Group(RootId) is not { } root)
            return;
        if (!KeepsABox())
        {
            ClearLastBox(root);
            return;
        }

        int top = Remove(root, branch: false, parentGone: false);
        if (top < 0)
            throw new InvalidOperationException("A chart keeps at least one box.");
        RootId = top;
        var group = Group(top)!;
        (group.Parent, group.ParentEntry) = (-1, 0);
        group.Flags &= ~GroupFlags.ParentSilentAnywhere;
    }

    // 0x40C548 on one group, with the selection as the mark. `branch` takes out every box of the group (the group below
    // a box taken out whose branch was hidden), `parentGone` says the box above was taken out. Returns the group that
    // now hangs where this one did: this one, another that took its place, or -1 for none.
    private int Remove(Group group, bool branch, bool parentGone)
    {
        int result = group.Id;
        group.Flags |= GroupFlags.Stale;
        bool anywhere = (group.Flags & GroupFlags.SilentAnywhere) != 0;
        bool allMarked = true;
        for (int i = 0; i < group.Count - group.Extra; i++)
        {
            if ((group.Entries[i].Kind & EntryKind.Selected) == 0)
            {
                allMarked = false;
                break;
            }
        }

        bool allGone = true;
        Group? collected = null;
        for (int i = 0; i < group.Count; i++)
        {
            ref var e = ref group.Entries[i];
            int below = e.Below;
            bool silent = (e.Flags & EntryFlags.Silent) != 0;
            bool marked = (e.Kind & EntryKind.Selected) != 0;
            bool remove = parentGone && branch || marked;
            if (silent && !anywhere && allGone)
                remove = true;
            bool branchBelow = branch || (e.Flags & EntryFlags.GroupsHidden) != 0 && remove;
            int now = below;
            if (below >= 0 && (MarkedBelow(below) || (branch || branchBelow) && remove))
                now = Remove(Group(below)!, branchBelow, marked || parentGone);
            if (now < 0 && anywhere)
                remove = true;
            if (!remove)
                allGone = false;

            if (!remove)
            {
                if (now != below && now >= 0)
                {
                    var child = Group(now)!;
                    Replaced(group, i, child);
                    Attach(group, i, child, keepBelow: false);
                }

                continue;
            }

            if (now >= 0)
            {
                Detach(group, i);
                var child = Group(now)!;
                (child.Parent, child.ParentEntry) = (-1, 0);
                if (anywhere || allMarked || ProgramSave.EndsSilent(child.Style))
                {
                    if (collected is null)
                        collected = child;
                    else
                        Merge(ref collected, child, -1);
                }
                else
                {
                    // The boxes below come up into the box's place, after it until the box goes.
                    var into = group;
                    Merge(ref into, child, i + 1);
                    if (into != group)
                        throw new InvalidOperationException("The group was replaced while boxes were taken out of it.");
                }
            }
        }

        if (allGone)
        {
            if (group.Parent >= 0)
                RemoveRun(group, 0, group.Count);
            RemoveGroup(group.Id);
            return collected?.Id ?? -1;
        }

        // Each run of boxes taken out goes, from the last.
        int runEnd = -1;
        for (int i = group.Count - 1; i >= -1; i--)
        {
            bool gone = false;
            if (i >= 0)
            {
                ref var e = ref group.Entries[i];
                gone = (e.Kind & EntryKind.Selected) != 0 || anywhere && e.Below < 0;
                if (e.Below < 0)
                    e.Kind &= ~EntryKind.UnsizedBelow;
            }

            if (!gone)
            {
                if (runEnd >= 0)
                {
                    RemoveRun(group, i + 1, runEnd + 1);
                    runEnd = -1;
                }
            }
            else if (runEnd < 0)
            {
                runEnd = i;
            }
        }

        FixUp(group);
        if (collected is not null)
        {
            var into = group;
            Merge(ref into, collected, -1);
            result = into.Id;
        }

        return result;
    }

    // Whether a box is selected in the groups below (an entry's +0x08).
    private bool MarkedBelow(int id)
    {
        if (Group(id) is not { } group)
            return false;
        foreach (ref readonly var e in group.Entries.AsSpan())
        {
            if ((e.Kind & EntryKind.Selected) != 0 || e.Below >= 0 && MarkedBelow(e.Below))
                return true;
        }

        return false;
    }

    // A group below a box kept was replaced (0x40D98A): a group with silent positions anywhere and one box or less
    // stops having them, and the group is flagged for 0x408ED3 to join the two.
    private void Replaced(Group group, int index, Group child)
    {
        bool anywhere = (group.Flags & GroupFlags.SilentAnywhere) != 0;
        bool lastOfSilent = ProgramSave.EndsSilent(group.Style) && index == group.Count - 1;
        bool childAnywhere = (child.Flags & GroupFlags.SilentAnywhere) != 0;
        if (childAnywhere && (child.Count <= 1 || anywhere))
            child = EndAnywhere(child);
        bool childSilent = ProgramSave.EndsSilent(child.Style);
        if (anywhere && childSilent)
            group.Flags |= JoinAnywhere;
        else if (lastOfSilent && childSilent)
            group.Flags |= JoinSilent;
    }

    // After a group's boxes are taken out (0x408ED3).
    private void FixUp(Group group)
    {
        var flags = group.Flags;
        group.Flags &= ~(JoinAnywhere | JoinSilent);
        bool anywhere = (flags & GroupFlags.SilentAnywhere) != 0, join = (flags & JoinAnywhere) != 0;
        if (anywhere && group.Count < 2)
        {
            group = EndAnywhere(group);
            anywhere = join = false;
        }

        if (join && anywhere)
            JoinAnywhereGroups(group);
        if ((flags & JoinSilent) != 0 && ProgramSave.EndsSilent(group.Style))
            JoinSilentGroups(group);
    }

    // Takes entries first..end out of a group (0x4294D2). A group left with none is taken off the box above it.
    private void RemoveRun(Group group, int first, int end)
    {
        int left = group.Count - (end - first);
        if (first >= group.Count)
            return;
        if (left < 1)
        {
            if (Group(group.Parent) is { } parent)
                Detach(parent, group.ParentEntry);
            return;
        }

        group.Flags |= GroupFlags.Stale;
        var entries = new BoxEntry[left];
        group.Entries.AsSpan(0, first).CopyTo(entries);
        group.Entries.AsSpan(end).CopyTo(entries.AsSpan(first));
        group.Entries = entries;
        GroupReader.ResizeSegments(group, GroupReader.SegmentRoom(group.Count));
        Reparent(group, first);
    }

    // The groups below entries from `first` on name their places again.
    private void Reparent(Group group, int first)
    {
        for (int i = first; i < group.Count; i++)
        {
            if (Group(group.Entries[i].Below) is { } below)
                (below.Parent, below.ParentEntry) = (group.Id, i);
        }
    }

    // Copies `count` entries of `source` from `from` into `target` at `at` (0x426DD1 with a group to copy from).
    private void InsertEntries(Group target, int at, Group source, int from, int count)
    {
        target.Flags |= GroupFlags.Stale;
        at = Math.Min(at, target.Count);
        var entries = new BoxEntry[target.Count + count];
        target.Entries.AsSpan(0, at).CopyTo(entries);
        source.Entries.AsSpan(from, count).CopyTo(entries.AsSpan(at));
        target.Entries.AsSpan(at).CopyTo(entries.AsSpan(at + count));
        target.Entries = entries;
        GroupReader.ResizeSegments(target, GroupReader.SegmentRoom(target.Count));
        Reparent(target, at);
    }

    // Puts the boxes of `source` into `target` (0x4191F5). A group that ends in a silent position keeps it last: the
    // other group hangs below it. `target` may become `source`. With `keepAnywhere` (Paste), a group with silent
    // positions anywhere keeps them, and the other group hangs below a new silent position in it.
    private void Merge(ref Group target, Group source, int index, bool keepAnywhere = false)
    {
        bool targetSilent = ProgramSave.EndsSilent(target.Style), sourceSilent = ProgramSave.EndsSilent(source.Style);
        if (!(targetSilent && sourceSilent))
        {
            if (targetSilent)
            {
                HangBelowLast(target, source, atStart: false, keepAnywhere);
            }
            else if (!sourceSilent)
            {
                Join(ref target, source, index, keepAnywhere);
            }
            else
            {
                HangBelowLast(source, target, atStart: true, keepAnywhere);
                target = source;
            }

            return;
        }

        // Both are assistants with a silent position last: what hangs below the source's goes below the target's, and
        // the source's assistants go before the target's silent position.
        int sourceLast = source.Entries[^1].Below;
        if (sourceLast >= 0)
        {
            Detach(source, source.Count - 1);
            var rest = Group(sourceLast)!;
            (rest.Parent, rest.ParentEntry) = (-1, 0);
            HangBelowLast(target, rest, atStart: false, keepAnywhere);
        }

        AppendAssistants(target, source);
    }

    // Hangs `child` below the last entry of `group`, or puts its boxes into the group already there, first or last
    // (0x4190CC).
    private void HangBelowLast(Group group, Group child, bool atStart, bool keepAnywhere = false)
    {
        int last = group.Entries[^1].Below;
        if (last < 0)
        {
            Attach(group, group.Count - 1, child, keepBelow: false);
            return;
        }

        var below = Group(last)!;
        Join(ref below, child, atStart ? 0 : -1, keepAnywhere);
    }

    // The boxes of `source`, except its silent position, before the silent position of `target` (0x419014).
    private void AppendAssistants(Group target, Group source)
    {
        InsertEntries(target, target.Count - 1, source, 0, source.Count - 1);
        RemoveGroup(source.Id);
    }

    // Puts the boxes of `source` into `target` at `index`, or last (0x418BFB). Neither ends in a silent position. A
    // group with silent positions anywhere and one without meet as groups without, unless `keepAnywhere` (0x418BFB's
    // fifth argument) hangs the one without below a new silent position (0x4289B6); co-managers stop being
    // co-managers.
    private void Join(ref Group target, Group source, int index, bool keepAnywhere = false)
    {
        if (ProgramSave.EndsSilent(target.Style) || ProgramSave.EndsSilent(source.Style))
            throw new InvalidOperationException("Boxes can't be moved into a group of assistants this way.");
        bool targetAnywhere = (target.Flags & GroupFlags.SilentAnywhere) != 0;
        bool sourceAnywhere = (source.Flags & GroupFlags.SilentAnywhere) != 0;
        if (sourceAnywhere != targetAnywhere && keepAnywhere)
        {
            // The group without them hangs below a new silent position: last in the target, or first in the source,
            // which takes the target's place.
            if (targetAnywhere)
            {
                HangSilent(target, target.Count, source);
            }
            else
            {
                HangSilent(source, 0, target);
                target = source;
            }

            return;
        }

        if (sourceAnywhere != targetAnywhere)
        {
            if (!sourceAnywhere)
                target = EndAnywhere(target);
            else
                source = EndAnywhere(source);
        }

        if (source.Style == 34)
            EndCoManagers(source);
        if (target.Style == 34)
            EndCoManagers(target);
        if (index < 0)
            index = target.Count;
        InsertEntries(target, index, source, 0, source.Count);
        RemoveGroup(source.Id);
    }

    // Co-managers stop being co-managers (0x429DB9): the group gets style 0 and loses its silent position, and what
    // hung below that hangs below the first box.
    private void EndCoManagers(Group group)
    {
        int extra = group.Extra;
        group.Extra = 0;
        group.Style = 0;
        if (extra <= 0)
            return;
        ref var last = ref group.Entries[^1];
        bool hidden = (last.Flags & EntryFlags.GroupsHidden) != 0;
        if (last.Below >= 0)
        {
            var below = Group(last.Below)!;
            Detach(group, group.Count - 1);
            Attach(group, 0, below, keepBelow: false);
            ref var first = ref group.Entries[0];
            first.Flags = hidden ? first.Flags | EntryFlags.GroupsHidden : first.Flags & ~EntryFlags.GroupsHidden;
        }

        RemoveRun(group, group.Count - 1, group.Count);
    }

    // A group with silent positions anywhere stops having them (0x416D6F): the groups below its entries join the first
    // one's, which takes the group's place and its number (the program copies its block into the group's). Returns
    // that group.
    private Group EndAnywhere(Group group)
    {
        int parent = group.Parent, parentEntry = group.ParentEntry;
        (group.Parent, group.ParentEntry) = (-1, 0);
        while (group.Count > 1)
            JoinBelow(group, 0, 1);
        if (Group(parent) is { } above)
            Detach(above, parentEntry);
        var child = Group(group.Entries[0].Below)
            ?? throw new InvalidOperationException("A silent position anywhere has nothing below it.");
        int id = group.Id;
        RemoveGroup(id);
        Renumber(child, id);
        (child.Parent, child.ParentEntry) = (-1, 0);
        child.Flags &= ~GroupFlags.ParentSilentAnywhere;
        if (Group(parent) is { } to)
            Attach(to, parentEntry, child, keepBelow: false);
        child.Flags |= GroupFlags.Stale;
        return child;
    }

    // Gives a group another number, as copying its block into another group's does: the groups below it name it again.
    private void Renumber(Group group, int id)
    {
        if (group.Id == id)
            return;
        RemoveGroup(group.Id);
        group.Id = id;
        AddGroup(group);
        Reparent(group, 0);
    }

    // The boxes of the group below entry `from` go last into the group below entry `into`, and entry `from` goes
    // (0x4169A0). Co-managers on either side stop being co-managers.
    private void JoinBelow(Group group, int into, int from)
    {
        var source = Group(group.Entries[from].Below)
            ?? throw new InvalidOperationException("A silent position anywhere has nothing below it.");
        bool sourceCo = source.Style == 34;
        Detach(group, from);
        RemoveRun(group, from, from + 1);
        if (sourceCo)
            EndCoManagers(source);
        var target = Group(group.Entries[into].Below)
            ?? throw new InvalidOperationException("A silent position anywhere has nothing below it.");
        if (target.Style == 34)
            EndCoManagers(target);
        InsertEntries(target, target.Count, source, 0, source.Count);
        RemoveGroup(source.Id);
    }

    // A group that ends in a silent position, with another such group below it (0x4189CD): the lower one's assistants
    // join this one's, and what hung below the lower silent position hangs below this one's.
    private void JoinSilentGroups(Group group)
    {
        int last = group.Entries[^1].Below;
        if (last < 0)
            return;
        Detach(group, group.Count - 1);
        var lower = Group(last)!;
        (lower.Parent, lower.ParentEntry) = (-1, 0);
        int lowerLast = lower.Entries[^1].Below;
        if (lowerLast >= 0)
        {
            Detach(lower, lower.Count - 1);
            Attach(group, group.Count - 1, Group(lowerLast)!, keepBelow: false);
        }

        AppendAssistants(group, lower);
    }

    // A group with silent positions anywhere whose boxes' groups below were replaced by groups of assistants
    // (0x4182A0): the assistants all join one group, which hangs below this group's last box, and what hung below each
    // assistants group's silent position hangs below that box instead.
    private void JoinAnywhereGroups(Group group)
    {
        int parent = group.Parent, parentEntry = group.ParentEntry;
        (group.Parent, group.ParentEntry) = (-1, 0);
        bool parentSilent = false;
        if (Group(parent) is { } above)
        {
            parentSilent = ProgramSave.EndsSilent(above.Style);
            Detach(above, parentEntry);
        }

        Group? assistants = null;
        bool emptied = false;
        for (int i = 0; i < group.Count; i++)
        {
            if (Group(group.Entries[i].Below) is not { } below || !ProgramSave.EndsSilent(below.Style))
                continue;
            int rest = below.Entries[^1].Below;
            (below.Parent, below.ParentEntry) = (-1, 0);
            if (rest >= 0)
                Detach(below, below.Count - 1);
            Detach(group, i);
            if (rest < 0)
            {
                if (group.Count < 2)
                {
                    emptied = true;
                }
                else
                {
                    RemoveRun(group, i, i + 1);
                    i--;
                }
            }
            else
            {
                var r = Group(rest)!;
                (r.Parent, r.ParentEntry) = (-1, 0);
                Attach(group, i, r, keepBelow: false);
            }

            if (assistants is null)
            {
                assistants = below;
                (assistants.Parent, assistants.ParentEntry) = (-1, 0);
                assistants.Flags &= ~GroupFlags.ParentSilentAnywhere;
            }
            else
            {
                AppendAssistants(assistants, below);
            }
        }

        // The program copies the blocks: the assistants take the group's number and place, with the group below their
        // silent position under the assistants' number, or alone when the group would be left with no box.
        var result = group;
        if (assistants is null)
        {
            parentSilent = false;
        }
        else if (!emptied)
        {
            (group.Id, assistants.Id) = (assistants.Id, group.Id);
            AddGroup(group);
            AddGroup(assistants);
            Reparent(group, 0);
            Reparent(assistants, 0);
            if (group.Count == 1)
                group = EndAnywhere(group);
            Attach(assistants, assistants.Count - 1, group, keepBelow: false);
            result = assistants;
        }
        else
        {
            int groupId = group.Id;
            RemoveGroup(groupId);
            Renumber(assistants, groupId);
            result = assistants;
        }

        if (Group(parent) is { } to)
        {
            if (parentSilent)
                to.Flags |= JoinSilent;
            Attach(to, parentEntry, result, keepBelow: false);
        }
        else
        {
            RootId = result.Id;
        }
    }
}
