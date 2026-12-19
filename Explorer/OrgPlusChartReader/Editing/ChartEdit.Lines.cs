using System.Drawing;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader;

// The Lines menu (docs/editing.md#the-lines-menu). Its commands act on the selected segments of each group's
// connecting lines (0x41B63B's walk, 0x406917): the thickness and colour are the group's, and the pattern each
// segment's own.
internal sealed partial class ChartEdit
{
    // Segment flags: selected, dotted, no line and dashed.
    private const uint Selected = 0x100, Dotted = 0x400, NoLine = 0x800, Dashed = 0x1000;

    // Lines > Thickness (_PGSetLine, 0x404CFF, with 1700 + the thickness): the group takes the thickness and each
    // selected segment loses "no line"; None (0) marks each selected segment as no line instead, and keeps the
    // group's thickness.
    public static Action<ChartEdit, Group, int> Thickness(LineThickness thickness) => (_, group, _) =>
    {
        foreach (ref var segment in SelectedSegments(group))
        {
            if (thickness == LineThickness.None)
            {
                segment.Flags = segment.Flags & ~(Dotted | Dashed) | NoLine;
            }
            else
            {
                group.LineThickness = (int)thickness;
                segment.Flags &= ~NoLine;
            }
        }
    };

    // Lines > Style (_PGSetLine with 1800 + the style): each selected segment solid, dotted or dashed.
    public static Action<ChartEdit, Group, int> Pattern(LinePattern pattern) => (_, group, _) =>
    {
        uint bits = pattern switch { LinePattern.Dotted => Dotted, LinePattern.Dashed => Dashed, _ => 0 };
        foreach (ref var segment in SelectedSegments(group))
            segment.Flags = segment.Flags & ~(Dotted | Dashed | NoLine) | bits;
    };

    // Lines > Color (_PGSetLineColor, 0x405340): the group's colour, when any of its segments is selected.
    public static Action<ChartEdit, Group, int> LineColour(Color colour) => (_, group, _) =>
    {
        foreach (ref var _ in SelectedSegments(group))
        {
            group.LineColour = GroupReader.ColourRef(colour);
            return;
        }
    };

    // The segments the group draws (its laid-out count, +0x98) that are selected.
    private static SelectedSegmentEnumerable SelectedSegments(Group group) => new(group);

    private readonly ref struct SelectedSegmentEnumerable(Group group)
    {
        public Enumerator GetEnumerator() => new(group);

        public ref struct Enumerator(Group group)
        {
            private int _at = -1;

            public ref Segment Current => ref group.Segments[_at];

            public bool MoveNext()
            {
                int count = Math.Min(group.LineCount, group.Segments.Length);
                while (++_at < count)
                {
                    if ((group.Segments[_at].Flags & Selected) != 0)
                        return true;
                }

                return false;
            }
        }
    }

    /// <summary>A Lines command on the lines of a box's group, selected with Select &gt; Group.</summary>
    public static void GroupLines(Box box, Action<ChartEdit, Group, int> change)
    {
        var edit = Begin(box.Chart);
        var (group, index) = edit.Locate(box);
        edit.Log(null, group, index, change: change, whole: true);
        edit.Command(group, index, change, whole: true);
        edit.Commit();
    }

    /// <summary>
    /// A Boxes command on every box of a box's group, selected with Select &gt; Group: the program's routine goes
    /// through the group's selected boxes, its silent positions left out, and each is measured again.
    /// </summary>
    public static void GroupBoxes(Box box, Action<ChartEdit, Group, int> change) => GroupLines(box, (edit, group, _) =>
    {
        for (int i = 0; i < group.Count; i++)
        {
            if ((group.Entries[i].Flags & EntryFlags.Silent) != 0)
                continue;
            change(edit, group, i);
            group.Entries[i].Kind |= EntryKind.Unsized;
        }
    });

    /// <summary>A Lines command on every connecting line, selected with Select &gt; Connecting Lines.</summary>
    public static void AllLines(OrganizationChart chart, Action<ChartEdit, Group, int> change)
    {
        var edit = Begin(chart);
        var top = edit.Group(edit.RootId) ?? throw new InvalidOperationException("The chart has no boxes.");
        edit.Log(null, top, 0, change: change, lines: true);
        edit.AllLines(change);
        edit.Commit();
    }

    // The current box's place as the program holds it: the one an edit left, or the one the open made, which is the
    // last selected box its walk finds (ProgramSave.SetGlobalInfo).
    private short CurrentPlace()
    {
        if (_info is null)
            return 0;
        if (_current is var (_, index))
            return (short)index;
        if (_chart.CurrentBoxIsSet)
            return _info.CurrentBoxPosition;
        short group = _info.CurrentBoxGroupId, position = group;
        int selected = 0;
        if (Group(RootId) is { } top)
            ProgramSave.WalkSelection(_read with { Groups = [.. _groups], Root = RootId }, top, ref group, ref position, ref selected);
        return position;
    }

    // Select > Connecting Lines (1109, message 0x455 to 0x43DB0F): every segment each group draws is selected
    // (CHF_SelMsgL, 0x43A4CA) and no box; the current box's group is unset (+0x42 is -1) and its place kept. The
    // command then runs on each group.
    private void AllLines(Action<ChartEdit, Group, int> change)
    {
        short place = CurrentPlace();
        foreach (var g in _groups)
        {
            if (g is null)
                continue;
            foreach (ref var entry in g.Entries.AsSpan())
                entry.Kind &= ~EntryKind.Selected;
            for (int s = 0; s < g.LineCount && s < g.Segments.Length; s++)
                g.Segments[s].Flags |= Selected;
        }

        _current = (-1, place);
        foreach (var g in _groups)
        {
            if (g is not null)
                change(this, g, 0);
        }
    }
}
