using System.Diagnostics.CodeAnalysis;

namespace OrgPlusChartReader.Rendering.Layout;

/// <summary>Where a level's shared size stands in the sizing (docs/rendering/box-size.md#shared-sizes).</summary>
[Flags]
[Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
public enum LevelFlags : uint
{
    None = 0,

    /// <summary>The size changed: the level's boxes that share it are to be measured again.</summary>
    Changed = 0x1,

    /// <summary>The size is a width a level below gave it, not one of its own boxes'.</summary>
    FromBelow = 0x2,

    /// <summary>The box that set the size shrank: the size is to be worked out again from the level's boxes.</summary>
    Shrank = 0x4,

    /// <summary>The size changed in this pass: the boxes that share it are measured again once the pass is done.</summary>
    ChangedAgain = 0x8,
}

/// <summary>One of a level's two shared sizes, its width or its height, and the box that set it.</summary>
[Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
public struct LevelSize
{
    /// <summary>❓ Nonzero for a level that takes part: mostly how many boxes the level has.</summary>
    public int Boxes;

    /// <summary>The box that set the size: its group's id and its entry there.</summary>
    public int Group, Entry;

    public int Value;

    public LevelFlags Flags;

    public override readonly string ToString() => $"{Value} by {Group}:{Entry} ({Boxes}) {Flags}";
}

/// <summary>
/// The table the sizing shares widths and heights through (the document's object 100, <c>0x68</c>): for each level of
/// the chart, the widest and the tallest of the boxes that share them. A chart whose boxes are all top-level counts
/// no levels but has room for one: its boxes share through it, but the sizing never measures them again, so each box
/// takes only the sizes of the boxes measured before it (docs/rendering/box-size.md#a-chart-of-top-level-boxes-only).
/// </summary>
[Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
public sealed class Levels(int count, int room)
{
    public LevelSize[] Width = new LevelSize[Math.Max(count, room)];

    public LevelSize[] Height = new LevelSize[Math.Max(count, room)];

    /// <summary>A copy of the table, its sizes copied too.</summary>
    internal Levels Copy() => new(Count, 0) { Width = (LevelSize[])Width.Clone(), Height = (LevelSize[])Height.Clone() };

    /// <summary>How many levels the sizing looks at.</summary>
    public int Count { get; set; } = count;

    /// <summary>A level's width (side 0) or height (side 1).</summary>
    public ref LevelSize Size(int level, int side) => ref side == 0 ? ref Width[level] : ref Height[level];

    /// <summary>
    /// Counts a box in its level's shared sizes (<c>0x419A8B</c>): its width when it shares the width, its height when
    /// it shares the height. A level the table doesn't reach yet is added. The first box of a size sets it, and a
    /// box not yet measured leaves it to be worked out again; a wider level below widens the levels above it, and a
    /// box whose shared size then differs from the level's is to be measured again. A box in a text list takes no part
    /// in its level's height. It starts a level's width at 0 unless its group stacks its boxes, and a box in a group
    /// that stacks them sets a level's width only when it is the level's first.
    /// </summary>
    public void Add(Group group, ref BoxEntry entry, int index)
    {
        int level = group.Level;
        if (level >= Count)
        {
            if (level >= Width.Length)
            {
                Array.Resize(ref Width, level + 1);
                Array.Resize(ref Height, level + 1);
            }

            for (int l = Count; l <= level; l++)
            {
                Width[l] = default;
                Height[l] = default;
            }

            Count = level + 1;
        }

        bool listed = (entry.Kind & EntryKind.Listed) != 0;
        bool remeasure = (entry.Flags & EntryFlags.SharesWidth) == 0; // the program tests the width flag for both sides
        bool stacked = group.Style is 4 or 9 or 14 or 19 or 28 or 33;
        int from = 2, to = 2;
        if ((entry.Flags & EntryFlags.SharesWidth) != 0)
            (from, to) = (0, 1);
        if ((entry.Flags & EntryFlags.SharesHeight) != 0)
            (from, to) = (Math.Min(from, 1), 2);

        for (int side = from; side < to; side++)
        {
            ref var size = ref Size(level, side);
            bool apart = side == 0 ? listed && !stacked : listed;
            int own = side == 0 ? entry.OwnWidth : entry.OwnHeight;
            int shared = side == 0 ? entry.SharedWidth : entry.SharedHeight;
            if (size.Boxes == 0)
            {
                size.Boxes = 1;
                size.Flags = LevelFlags.None;
                if (apart)
                {
                    size.Value = 0;
                }
                else if ((entry.Kind & EntryKind.Unsized) == 0)
                {
                    size.Value = own;
                    if (shared != size.Value || remeasure)
                        entry.Kind |= EntryKind.Unsized;
                }
                else
                {
                    size.Value = 0;
                    size.Flags = (size.Flags | LevelFlags.Shrank | LevelFlags.Changed) & ~LevelFlags.FromBelow;
                }

                size.Entry = index;
                size.Group = group.Id;
                if (!apart && side == 0)
                {
                    WidenAbove(level, size.Value);
                    for (int l = level + 1; l < Count; l++)
                    {
                        if (Width[l].Boxes != 0 && size.Value < Width[l].Value)
                        {
                            size.Value = Width[l].Value;
                            size.Flags |= LevelFlags.FromBelow | LevelFlags.Changed;
                            entry.Kind |= EntryKind.Unsized;
                        }
                    }
                }

                continue;
            }

            bool grew = false;
            if ((entry.Kind & EntryKind.Unsized) != 0)
            {
                size.Value = 0;
                size.Flags = (size.Flags | LevelFlags.Shrank | LevelFlags.Changed) & ~LevelFlags.FromBelow;
            }
            else if (side == 0 ? !listed && !stacked : !listed)
            {
                if (size.Value < own)
                {
                    grew = side == 0;
                    size.Value = own;
                    size.Flags = (size.Flags | LevelFlags.Changed) & ~LevelFlags.FromBelow;
                }

                if (shared != size.Value || remeasure)
                {
                    entry.Kind |= EntryKind.Unsized;
                    if (side == 1)
                        size.Flags |= LevelFlags.Changed;
                }
            }

            if (grew)
            {
                WidenAbove(level, size.Value);
                size.Group = group.Id;
                size.Entry = index;
            }

            size.Boxes++;
        }
    }

    /// <summary>
    /// Takes a box out of its level's shared sizes (<c>0x41A372</c>). A size its last box leaves is cleared, and the
    /// table then ends at its last level with boxes. A size the box set is to be worked out again, as is a level above
    /// that took the width from it. The box is to be measured again when it shares neither size.
    /// </summary>
    public void Remove(Group group, ref BoxEntry entry, int index)
    {
        int level = group.Level;
        if (level > Count - 1)
            return;
        int from = 2, to = 2;
        if ((entry.Flags & EntryFlags.SharesWidth) != 0)
            (from, to) = (0, 1);
        if ((entry.Flags & EntryFlags.SharesHeight) != 0)
            (from, to) = (Math.Min(from, 1), 2);

        bool emptied = false;
        for (int side = from; side < to; side++)
        {
            ref var size = ref Size(level, side);
            bool cleared = false;
            int value = 0;
            if (size.Boxes < 2)
            {
                cleared = (size.Flags & LevelFlags.FromBelow) == 0;
                value = size.Value;
                size = default;
                emptied = true;
                entry.Kind |= EntryKind.Unsized;
            }
            else
            {
                if ((size.Flags & LevelFlags.FromBelow) == 0 && size.Group == group.Id && size.Entry == index)
                {
                    size.Flags |= LevelFlags.Shrank | LevelFlags.Changed;
                    cleared = true;
                    value = size.Value;
                    size.Value = 0;
                }

                size.Boxes--;
            }

            if (!cleared)
            {
                entry.Kind |= EntryKind.Unsized;
            }
            else if (side == 0)
            {
                for (int l = 0; l < level; l++)
                {
                    ref var above = ref Width[l];
                    if (above.Boxes != 0 && above.Value == value && (above.Flags & LevelFlags.FromBelow) != 0)
                    {
                        above.Flags = (above.Flags & ~LevelFlags.FromBelow) | LevelFlags.Changed | LevelFlags.Shrank;
                        above.Value = 0;
                    }
                }
            }
        }

        if (emptied)
        {
            int last = 0;
            for (int l = 0; l < Count; l++)
            {
                if (Width[l].Boxes != 0 || Height[l].Boxes != 0)
                    last = l;
            }

            if (last < Count - 1)
                Count = last + 1;
        }

        if ((entry.Flags & (EntryFlags.SharesWidth | EntryFlags.SharesHeight)) == 0)
            entry.Kind |= EntryKind.Unsized;
    }

    /// <summary>Takes a group's boxes that share their level's width, and those of the shown groups below them, out
    /// of their levels (<c>0x4291AF</c>). The program tests the width flag where it means to test either.</summary>
    public void RemoveSubtree(IReadOnlyList<Group?> groups, Group group) => RemoveSubtree(groups, group, 0, 100);

    /// <summary>Takes the boxes of entries <paramref name="from"/> to <paramref name="to"/> (exclusive) of a group, and
    /// the whole of the shown groups below them, out of their levels (<c>0x4291AF</c>).</summary>
    public void RemoveSubtree(IReadOnlyList<Group?> groups, Group group, int from, int to)
    {
        for (int i = from; i < group.Count && i < to; i++)
        {
            ref var entry = ref group.Entries[i];
            if ((entry.Flags & EntryFlags.SharesWidth) != 0)
            {
                entry.Kind |= EntryKind.Unsized;
                Remove(group, ref entry, i);
            }

            int below = group.GroupBelow(entry);
            if (below != -1)
                RemoveSubtree(groups, groups[below] ?? throw new InvalidDataException($"Group {below} isn't in the chart."));
        }
    }

    private void WidenAbove(int level, int value)
    {
        for (int l = 0; l < level; l++)
        {
            if (Width[l].Boxes != 0 && Width[l].Value < value)
            {
                Width[l].Value = value;
                Width[l].Flags |= LevelFlags.FromBelow | LevelFlags.Changed;
            }
        }
    }
}
