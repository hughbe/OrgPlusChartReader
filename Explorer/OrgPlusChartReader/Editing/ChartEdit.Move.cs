using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader;

/// <summary>Where <see cref="Box.MoveTo"/> puts a box: beside the target box, or below it as its subordinate.</summary>
public enum Placement
{
    /// <summary>Before the target, in its group.</summary>
    Before,

    /// <summary>After the target, in its group.</summary>
    After,

    /// <summary>Below the target: last of its subordinates, or alone in a new group below it.</summary>
    Subordinate,
}

// Dragging a box with the selection tool and dropping it on another (docs/editing.md#moving-a-box): 0x4A5E36 on the
// button's release calls 0x415177 with the dragged box's place, the place it was dropped on and the drop zone
// CHF_InvPos (0x43B844) chose.
internal sealed partial class ChartEdit
{
    /// <summary>Drags <paramref name="box"/> onto <paramref name="target"/> and drops it there.</summary>
    public static void Move(Box box, Box target, Placement placement)
    {
        var edit = Begin(box.Chart);
        var (group, index) = edit.Locate(box);
        var (to, at) = edit.Locate(target);
        edit.Log(null, group, index, move: new MoveTarget(to.Id, at, placement));
        bool moved = edit.Move(group, index, to, at, placement);
        edit.Commit();
        if (!moved)
        {
            // The program has no drop zone there: it says how to move a box (0x4A5E36, message 0x1E), and the box
            // stays selected.
            throw new InvalidOperationException("To move a box, drag it OVER its new manager or co-worker, then release the mouse button.");
        }
    }

    // Whether the box at (target, at) is the box at (group, index) or below it: whether `target` is a group below
    // the box. The box itself is in no group below it, and the program has no drop zone on the dragged box.
    private bool Within(Group target, Group group, int index)
    {
        int below = group.Entries[index].Below;
        for (var g = target; g is not null; g = Group(g.Parent))
        {
            if (g.Id == below)
                return true;
        }

        return false;
    }

    // 0x415177 for a box dropped beside or below another (the drag's kind 10). The mouse's press selected the box
    // alone and made it the current box; the move keeps both, the selection going with the box. A box dropped on
    // itself or a box below it isn't moved, and false is returned.
    private bool Move(Group source, int from, Group target, int to, Placement placement)
    {
        Select(source, from);
        _current = (source.Id, from);
        if ((target == source && to == from) || Within(target, source, from))
            return false;
        bool after = placement == Placement.After, below = placement == Placement.Subordinate;
        if (source == target && !below)
        {
            // Within a group the box changes places (0x428CFF).
            if (!after && from < to)
                to--;
            else if (after && to < from)
                to++;
            Reorder(target, from, to);
            MarkUp(target);
            return true;
        }

        if (after)
            to++;
        bool into = false;
        if (below)
        {
            // Dropped on a box with boxes below it, the box goes last among them.
            if (target.Style == 34)
                to = target.Count - 1;
            int under = target.Entries[to].Below;
            if (under != -1)
            {
                target = Group(under)!;
                below = false;
                into = true;
            }
        }

        if (into)
        {
            if (ProgramSave.EndsSilent(target.Style))
            {
                // The boxes below are assistants: an assistant joins them, another box goes below their silent
                // position, into the group there or as a group of its own.
                int last = target.Entries[^1].Below;
                if (last == -1)
                {
                    if (!ProgramSave.EndsSilent(source.Style))
                    {
                        below = true;
                        into = false;
                        to = target.Count - 1;
                    }
                }
                else
                {
                    target = Group(last)!;
                }
            }

            if (into)
            {
                if ((target.Flags & GroupFlags.SilentAnywhere) != 0)
                {
                    int last = target.Entries[^1].Below;
                    target = Group(last) ?? throw new InvalidOperationException("The program can't move a box there (error 0x6D).");
                }

                to = target.Count - target.Extra;
            }
        }

        Forget(source);
        int count = 1;
        bool coManagers = false, assistants = false, pair = false;
        if (source.Count == 2)
        {
            coManagers = source.Style == 34;
            assistants = ProgramSave.EndsSilent(source.Style);
            if (coManagers || assistants)
                (count, pair) = (2, true);
        }

        _levels?.RemoveSubtree(_groups, source, from, from + count);
        if (!below)
        {
            if (coManagers)
            {
                EndCoManagers(source);
                count = 1;
            }

            if (assistants)
                count = 1;
            InsertEntries(target, to, source, from, count);
            for (int i = to; i < to + count; i++)
                Count(target, i);
            Forget(target);
            if (target.Style == 34)
                throw new NotSupportedException("Moving a box into co-managers (0x4194DC) isn't ported yet.");
        }
        else
        {
            // A group of its own below the target: a copy of the box's group with only the box left in it.
            var made = source.CopyAs(NewGroupId());
            AddGroup(made);
            (made.Parent, made.ParentEntry) = (-1, 0);
            int n = made.Count, levelBelow = 0, last = -1;
            bool silent = false;
            int first;
            if (!pair)
            {
                first = made.Entries[from].Below;
                made.Extra = 0;
                silent = ProgramSave.EndsSilent(made.Style) || made.Style == 34;
                levelBelow = ProgramSave.EndsSilent(made.Style) ? -1 : 0;
            }
            else
            {
                last = made.Entries[from].Below;
                first = made.Entries[from + 1].Below;
            }

            made.Flags |= GroupFlags.Stale;
            if (first != -1 || last != -1)
            {
                if (assistants)
                {
                    if (first != -1)
                        Detach(made, from + 1);
                    first = -1;
                    Reparent(made, 0);
                }

                if (Group(first) is { } hung)
                {
                    (hung.Parent, hung.ParentEntry) = (made.Id, 0);
                    hung.Flags |= GroupFlags.Stale;
                }
            }

            RemoveRun(made, from + count, n);
            RemoveRun(made, 0, from);
            if (silent)
            {
                Insert(made, 1, -1, default, 0, EntryFlags.None);
                MakeSilent(made, 1, levelBelow);
                made.Extra = 1;
            }

            Attach(target, to, made, keepBelow: false, levels: true);
        }

        // The box leaves its group. A group left empty goes, and with it the silent position above it in a group with
        // silent positions anywhere (0x416D6F when one box is left there); a group of assistants left with only its
        // silent position goes too, and what hung below that hangs from the box above.
        bool emptied = false, assistantsGone = false;
        int parent = -1, parentEntry = 0, rest = -1;
        if (source.Count == count)
        {
            emptied = true;
            parentEntry = source.ParentEntry;
            parent = (source.Flags & GroupFlags.ParentSilentAnywhere) != 0 ? source.Parent : -1;
        }

        if (ProgramSave.EndsSilent(source.Style) && source.Count == 2)
        {
            (assistantsGone, count, emptied) = (true, 2, true);
            (parent, parentEntry) = (source.Parent, source.ParentEntry);
            rest = source.Entries[1].Below;
        }

        RemoveRun(source, from, from + count);
        MarkUp(source);
        if (emptied)
        {
            RemoveGroup(source.Id);
            if (Group(parent) is { } above)
            {
                if (!assistantsGone)
                {
                    if (above.Count > 1)
                        RemoveRun(above, parentEntry, parentEntry + 1);
                    if (above.Count < 2)
                        EndAnywhere(above);
                }
                else if (Group(rest) is { } hung)
                {
                    Attach(above, parentEntry, hung, keepBelow: false, levels: true);
                }
            }
        }

        MarkUp(target);
        return true;
    }

    // Moves entry `from` of a group to `to`, the entries between shifting up or down one (0x428CFF). The level's shared
    // sizes the group set are worked out again.
    private void Reorder(Group group, int from, int to)
    {
        Forget(group);
        if (from == to)
            return;
        var moved = group.Entries[from];
        if (from < to)
            group.Entries.AsSpan(from + 1, to - from).CopyTo(group.Entries.AsSpan(from));
        else
            group.Entries.AsSpan(to, from - to).CopyTo(group.Entries.AsSpan(to + 1));
        group.Entries[to] = moved;
        Reparent(group, Math.Min(from, to));
    }

    // An entry copied into a group is counted in its level, and the groups below it take their new levels (0x427918).
    private void Count(Group group, int index)
    {
        ref var entry = ref group.Entries[index];
        _levels?.Add(group, ref entry, index);
        if (Group(entry.Below) is { } below)
            SetLevels(below, group.Depth + 1, entry.LevelBelow + group.Level + 1, _levels);
    }

    // The shared sizes of a group's level that a box of the group set are to be worked out again, and the levels above
    // that took the width from it (0x429FB8).
    private void Forget(Group group)
    {
        if (_levels is not { } levels || group.Level >= levels.Count)
            return;
        for (int side = 0; side < 2; side++)
        {
            ref var size = ref levels.Size(group.Level, side);
            if ((size.Flags & LevelFlags.FromBelow) != 0 || size.Boxes == 0 || size.Group != group.Id)
                continue;
            size.Flags |= LevelFlags.Shrank | LevelFlags.Changed;
            int old = size.Value;
            size.Value = 0;
            if (side != 0)
                continue;
            for (int l = 0; l < group.Level; l++)
            {
                ref var above = ref levels.Size(l, 0);
                if (above.Boxes != 0 && above.Value == old && (above.Flags & LevelFlags.FromBelow) != 0)
                {
                    above.Flags = (above.Flags & ~LevelFlags.FromBelow) | LevelFlags.Changed | LevelFlags.Shrank;
                    above.Value = 0;
                }
            }
        }
    }
}
