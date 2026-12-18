namespace OrgPlusChartReader.Rendering.Layout;

/// <summary>What laying out a group came to.</summary>
public enum LayoutResult
{
    Done = 0,

    /// <summary>A box's measure of a text didn't fit in the box's texts, 30,000 bytes (<c>0x4D9D6A</c>), and was the
    /// last the measure stored.</summary>
    Refused = 1,

    /// <summary>A group the layout looks up isn't there: the program refuses the chart (a style 33 encloser shorter than
    /// its row, say).</summary>
    NotFound = 0x0B,

    /// <summary>The group is too big: taller than 2,160 or wider than 2,880 view units.</summary>
    TooBig = 0x67,

    /// <summary>A box that encloses its group wants another width: the boxes are to be sized again.</summary>
    EnclosureGrew = 0x6B,

    /// <summary>A group below slid, or a chain below changed: the group is to be laid out again.</summary>
    Again = 0x6C,
}

/// <summary>
/// Lays out a chart's groups as the program does: each group by its style's routine, each subtree below a group
/// before the group itself, packed by their contours (docs/rendering/contours.md).
/// </summary>
public partial class GroupLayout
{
    private readonly Group?[] _groups;

    /// <param name="groups">The chart's groups by id; a missing id is null.</param>
    public GroupLayout(Group?[] groups)
    {
        _groups = groups;
    }

    /// <summary>The gap kept between neighbouring subtrees beyond what their contours need.</summary>
    public int SubtreeGap { get; set; }

    /// <summary>Set while a group is laid out again after its boxes were sized again for an enclosed group: a box
    /// then keeps its width.</summary>
    public bool Relaying { get; set; }

    /// <summary>The depth of the group that was too big (<see cref="Group.Depth"/>), which the program reports, when the
    /// result is <see cref="LayoutResult.TooBig"/>.</summary>
    public int Error { get; set; }

    /// <summary>A group by id.</summary>
    public Group this[int id] => _groups[id] ?? throw new InvalidOperationException($"No group {id}.");

    /// <summary>
    /// Lays out a chart from its top group (<c>0x4375BE</c>), when the group is stale or <paramref name="force"/>d:
    /// a top chain as style 25, by its style's routine, and again, after the boxes are sized again, when a level's size
    /// changed and the group is then stale, or was forced. A box that wants another width to enclose its group is no
    /// failure here.
    /// </summary>
    /// <param name="top">The top group.</param>
    /// <param name="subtreeGap">The gap between subtrees (<c>0x0020</c> offset 20).</param>
    /// <param name="force">Whether to lay out every group, stale or not.</param>
    public LayoutResult LayOut(Group top, int subtreeGap, bool force)
    {
        bool stale = (top.Flags & GroupFlags.Stale) != 0;
        if (!stale && !force)
            return LayoutResult.Done;
        if (top.Parent == -1 && top.Style is 24 or 26 or 32)
            top.Style = 25;
        SubtreeGap = subtreeGap;
        var result = ByStyle(top, force);
        if (SizingPending())
        {
            var sized = Size(top, false);
            if (sized != LayoutResult.Done)
                return sized;
            if ((top.Flags & GroupFlags.Stale) == 0 && !stale)
                return LayoutResult.Done;
            result = ByStyle(top, false);
        }

        return result == LayoutResult.EnclosureGrew ? LayoutResult.Done : result;
    }

    /// <summary>
    /// Lays out the group below a box, which a row has found stale or must lay out again, through the program's table
    /// of style routines (<c>0x52DE00</c>).
    /// </summary>
    protected virtual LayoutResult LayOutBelow(Group below, bool force) => ByStyle(below, force);

    /// <summary>
    /// A group's style routine (<c>0x52DE00</c>, filled at <c>0x4C46A8</c>): <c>0x438614</c> for the rows and chains,
    /// which lays the group out as one row, and <c>0x438703</c> for the others, which lays it out in columns. Each
    /// first sizes the group's boxes again when a box goes in or out of a stack (<see cref="Relist"/>).
    /// </summary>
    private LayoutResult ByStyle(Group group, bool force)
    {
        switch (group.Style)
        {
            case 0 or 1 or 2 or 24 or 26 or 32 or 34:
                if (Relist(group, false) && Size(group, false) is var sized and not LayoutResult.Done)
                    return sized;
                return LayOutRows(group, 0, 100, 0, force);
            case 3 or 4 or 5 or 6 or 8 or 9 or 12 or 13 or 14 or 15 or 16 or 18 or 19 or 22 or 23 or 25 or 28 or 29 or 33:
                if (Relist(group, Stacks(group.Style))
                    && Size(group, false) is var resized and not LayoutResult.Done)
                    return resized;
                return Column(group, Across(group.Style), force);
            default:
                // The table has no routine for the style, and the program calls address 0.
                throw new InvalidDataException($"The program has no layout routine for internal style {group.Style} and crashes.");
        }
    }

    /// <summary>Whether a style stacks its boxes one above another (<c>0x438703</c>, <c>0x495F50</c>).</summary>
    public static bool Stacks(int style) => style is 4 or 9 or 13 or 14 or 18 or 19 or 28 or 33;

    /// <summary>
    /// Marks each box that goes in or out of a stack to be measured again: in a stacking style (<c>0x436A37</c>) every
    /// box not yet listed, else (<c>0x436AE9</c>) every listed box but one that encloses its group, and every box that
    /// encloses its group not yet listed. Silent positions are left alone. Whether any box was marked.
    /// </summary>
    internal static bool Relist(Group group, bool stacking)
    {
        bool changed = false;
        int boxes = group.Count - group.Extra;
        for (int i = 0; i < boxes; i++)
        {
            ref var entry = ref group.Entries[i];
            if ((entry.Flags & EntryFlags.Silent) != 0)
                continue;
            bool listed = (entry.Kind & EntryKind.Listed) != 0, encloses = (entry.Kind & EntryKind.Encloses) != 0;
            if (stacking ? !listed : listed != encloses)
            {
                entry.Kind |= EntryKind.Unsized;
                entry.Kind = stacking || encloses ? entry.Kind | EntryKind.Listed : entry.Kind & ~EntryKind.Listed;
                changed = true;
            }
        }

        return changed;
    }

    /// <summary>How many boxes stand across a row of a style's columns (<c>0x4383F0</c>).</summary>
    public static int Across(int style) => style switch
    {
        3 or 8 => 4,
        5 or 15 or 25 => 2,
        _ => 1,
    };

    /// <summary>
    /// The group layout (<c>0x421A80</c>): lays out boxes <paramref name="first"/> to <paramref name="last"/> of a group
    /// as a row, <paramref name="levelTop"/> from its top, and again, the boxes sized again first, when sizing is
    /// pending for a group with no object to report, when a box that encloses its group wants another width (the boxes
    /// then keeping their widths), or when the row asks to be laid out again and then finds an enclosure grew. Each
    /// retry is not forced.
    /// </summary>
    protected virtual LayoutResult LayOutRows(Group group, int first, int last, int levelTop, bool force)
    {
        var result = Row(group, first, last, levelTop, force);
        if (group.Depth == 0 && SizingPending())
        {
            var sized = Size(group, false);
            if (sized != LayoutResult.Done)
                return sized;
            result = Row(group, first, last, levelTop, false);
        }
        if (result == LayoutResult.EnclosureGrew)
            result = Relay(group, first, last, levelTop);
        if (result == LayoutResult.Again && (result = Row(group, first, last, levelTop, false)) == LayoutResult.EnclosureGrew)
            result = Relay(group, first, last, levelTop);
        return result;
    }

    private LayoutResult Relay(Group group, int first, int last, int levelTop)
    {
        var sized = Size(group, false);
        if (sized != LayoutResult.Done)
            return sized;
        Relaying = true;
        var result = Row(group, first, last, levelTop, false);
        Relaying = false;
        return result;
    }

    /// <summary>The room a box's lines leave beside it: its shadow, and half its border's outer width (<c>0x421DB4</c>).</summary>
    private static Bounds LineRoom(in BoxEntry entry)
    {
        if ((entry.Kind & EntryKind.Borderless) != 0 || (entry.Flags & (EntryFlags.Hidden | EntryFlags.Silent)) != 0
            || entry.Box < 0)
            return default;
        int smaller = entry.BorderOuter / 2, larger = entry.BorderOuter - smaller;
        return new Bounds(entry.Shadow.Left + smaller, entry.Shadow.Top + smaller, entry.Shadow.Right + larger,
            entry.Shadow.Bottom + larger);
    }

    /// <summary>The room inside a box's border: the border's widths and the shadow on each side (<c>0x43833A</c>).</summary>
    private static Bounds BoxRoom(in BoxEntry entry)
    {
        if ((entry.Kind & EntryKind.Borderless) != 0 || entry.Box < 0)
            return default;
        int border = entry.BorderOuter + entry.BorderGap + entry.BorderInner;
        return new Bounds(border + entry.Shadow.Left, border + entry.Shadow.Top, border + entry.Shadow.Right,
            border + entry.Shadow.Bottom);
    }

    /// <summary>A box's shape, or 0 where the group's style draws none (<c>0x42B99F</c>).</summary>
    private static int ShapeOf(Group group, in BoxEntry entry) => group.Style switch
    {
        4 or 9 or 13 or 14 or 18 or 19 or 28 or 33 => 0,
        _ => (entry.Kind & EntryKind.Encloses) != 0 ? 0 : entry.Shape,
    };

    /// <summary>
    /// How far a shaped box's corner reaches in: its smaller side times the shape's ratio, at most 0.4, made even
    /// upward (<c>0x42D580</c>).
    /// </summary>
    private static int Corner(in BoxEntry entry)
    {
        double ratio = entry.ShapeRatio > 0.4 ? 0.4 : entry.ShapeRatio;
        int side = Math.Min(Math.Abs(entry.Rect.Width), Math.Abs(entry.Rect.Height));
        int corner = (int)(side * ratio);
        return (corner & 1) != 0 ? corner + 1 : corner;
    }

    /// <summary>
    /// Whether a box has no text on a line at or below its frame's bottom on a side: from the first such line, the
    /// odd ones for side 0 and the even ones for side 1 (<c>0x421C7C</c>).
    /// </summary>
    private static bool NoLineBelow(in BoxEntry entry, int side)
    {
        if ((entry.Flags & EntryFlags.Hidden) != 0)
            return true;
        int first = 0;
        bool found = false;
        for (int c = 0; c < entry.FieldCount; c++)
        {
            ref readonly var line = ref entry.Places[c];
            if (entry.Frame.Bottom > line.Y)
                continue;
            if (first == 0)
                first = c;
            if (((c - first) % 2 != 0) == (side == 0) && line.Empty == 0)
                found = true;
        }
        return !found;
    }
}
