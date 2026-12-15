namespace OrgPlusChartReader.Rendering.Layout;

/// <summary>What laying out a group came to.</summary>
public enum LayoutResult
{
    Done = 0,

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

    /// <summary>The object of the group that was too big, when the result is <see cref="LayoutResult.TooBig"/>.</summary>
    public int Error { get; set; }

    /// <summary>A group by id.</summary>
    public Group this[int id] => _groups[id] ?? throw new InvalidOperationException($"No group {id}.");

    /// <summary>
    /// Lays out the group below a box, which a row has found stale or must lay out again. The program goes through
    /// its table of style routines (<c>0x52DE00</c>).
    /// </summary>
    protected virtual LayoutResult LayOutBelow(Group below, bool force) =>
        throw new NotSupportedException($"Style {below.Style} isn't laid out yet.");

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
        if (group.ErrorObject == 0 && SizingPending())
        {
            var sized = Size(group);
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
        var sized = Size(group);
        if (sized != LayoutResult.Done)
            return sized;
        Relaying = true;
        var result = Row(group, first, last, levelTop, false);
        Relaying = false;
        return result;
    }

    /// <summary>Whether a level of the chart is waiting for its boxes to be sized (<c>0x4374AB</c>).</summary>
    protected virtual bool SizingPending() => throw new NotSupportedException("Sizing boxes isn't ported yet.");

    /// <summary>Sizes a group's boxes again (<c>0x43F494</c>).</summary>
    protected virtual LayoutResult Size(Group group) => throw new NotSupportedException("Sizing boxes isn't ported yet.");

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
        for (int c = 0; c < entry.TextLineCount; c++)
        {
            ref readonly var line = ref entry.TextLines[c];
            if (entry.Frame.Bottom > line.Top)
                continue;
            if (first == 0)
                first = c;
            if (((c - first) % 2 != 0) == (side == 0) && line.Empty == 0)
                found = true;
        }
        return !found;
    }
}
