namespace OrgPlusChartReader.Rendering.Layout;

/// <summary>A rectangle in view units, kept as the program keeps one: its left, top, right and bottom.</summary>
public struct Bounds(int left, int top, int right, int bottom)
{
    public int Left = left;
    public int Top = top;
    public int Right = right;
    public int Bottom = bottom;

    public readonly int Width => Right - Left;
    public readonly int Height => Bottom - Top;

    /// <summary>Moves the rectangle by (<paramref name="dx"/>, <paramref name="dy"/>).</summary>
    public void Offset(int dx, int dy)
    {
        Left += dx;
        Right += dx;
        Top += dy;
        Bottom += dy;
    }

    public override readonly string ToString() => $"({Left}, {Top}, {Right}, {Bottom})";
}

/// <summary>A group's state in the layout.</summary>
[Flags]
public enum GroupFlags : uint
{
    None = 0,

    /// <summary>The group is to be laid out again before its parent's row reads it.</summary>
    Stale = 0x2,

    /// <summary>Nothing below the group's boxes is shown.</summary>
    NothingBelow = 0x4,

    /// <summary>The last layout slid a group below one of the boxes, and the next keeps the slides.</summary>
    Slid = 0x8,

    /// <summary>A silent position may stand anywhere in the group, not only last (<c>0x0041</c> offset 14). The groups
    /// below its boxes stay on its level, and the line down to each starts at the box's bottom.</summary>
    SilentAnywhere = 0x20,

    /// <summary>The parent group has <see cref="SilentAnywhere"/>.</summary>
    ParentSilentAnywhere = 0x40,
}

/// <summary>What a box entry is (its flags at <c>+0x2C</c>).</summary>
[Flags]
public enum EntryKind : uint
{
    None = 0,

    /// <summary>The box is selected (<c>0x0088</c>).</summary>
    Selected = 0x1,

    /// <summary>The box is to be measured again (<c>0x440DAD</c>): its level's size changed, or it wants another width
    /// to enclose its group (<see cref="BoxEntry.WantedWidth"/>).</summary>
    Unsized = 0x2,

    /// <summary>A group below the box has boxes to be measured again.</summary>
    UnsizedBelow = 0x8,

    /// <summary>A field of the box shows text or a label. The paint walk (<c>0x42BA58</c>) reads the box's texts only
    /// when it is set, so a box without it is drawn with no text.</summary>
    Shown = 0x10,

    /// <summary>The box isn't painted (<c>0x42BA58</c>); the open never sets it.</summary>
    Unpainted = 0x20,

    /// <summary>Every field of the box wraps.</summary>
    AllWrap = 0x40,

    /// <summary>A field of the box was sized.</summary>
    Sized = 0x100,

    /// <summary>A box in a stack or a text list: its rectangle is its height, not its frame.</summary>
    Listed = 0x800,

    /// <summary>The box encloses the group below it.</summary>
    Encloses = 0x1000,

    /// <summary>No border or shadow is allowed for: the box's lines start at its rectangle (<c>0x421DB4</c>), and it
    /// has no room inside (<c>0x43833A</c>).</summary>
    Borderless = 0x2000,
}

/// <summary>A box entry's state in the layout (its flags at <c>+0xF4</c>).</summary>
[Flags]
public enum EntryFlags : uint
{
    None = 0,

    /// <summary>The box shares its level's width (<c>0x0051</c> offset 10).</summary>
    SharesWidth = 0x1,

    /// <summary>The box shares its level's height (<c>0x0051</c> offset 12).</summary>
    SharesHeight = 0x2,

    /// <summary>The box isn't drawn.</summary>
    Hidden = 0x4,

    /// <summary>The groups below the box aren't shown.</summary>
    GroupsHidden = 0x10,

    /// <summary>A silent position: a place in the row with no box of its own.</summary>
    Silent = 0x80,

    /// <summary>A chain hangs below the box: the group below is of style 24, 26 or 32 (<c>0x4281FA</c>).</summary>
    ChainBelow = 0x100,

    /// <summary>The box is left out of calculations (<c>0x0051</c> offset 18, or <c>0x009A</c>).</summary>
    Excluded = 0x200,

    /// <summary>The box's amounts stop counting when the chart is opened (<c>0x0051</c> offset 14).</summary>
    AmountsNotCounted = 0x800,
}

/// <summary>One of a group's line segments, from (<see cref="X1"/>, <see cref="Y1"/>) to (<see cref="X2"/>, <see cref="Y2"/>).</summary>
public struct Segment
{
    public int Y1;
    public int X1;
    public int Y2;
    public int X2;

    /// <summary>1 and 2: clipped at the start and at the end; <c>0x2000</c>, <c>0x4000</c>.</summary>
    public uint Flags;

    public override readonly string ToString() => $"({X1}, {Y1})–({X2}, {Y2}) {Flags:X}";
}

/// <summary>
/// A box's place in its group, as the layout keeps it: where the box is, the line out of it, and how far the
/// subtree below it reaches.
/// </summary>
public struct BoxEntry
{
    /// <summary>The group below the box, or -1.</summary>
    public int Below;

    /// <summary>How many levels of groups hang below the box: 0 for none.</summary>
    public int DepthBelow;

    /// <summary>The box's index, or -1 for a silent position.</summary>
    public int Box;

    /// <summary>Which of the file's box records (<c>0x0051</c>) the entry was read from, counted in the order they are
    /// read; -1 for an entry the file has no record for.</summary>
    public int Record;

    /// <summary>How far the subtree below reaches right of the box's left.</summary>
    public int ReachRight;

    /// <summary>How far the subtree below reaches left of the box's left.</summary>
    public int ReachLeft;

    /// <summary>How far the group below may slide under the box: the least, the most, its stem when it was laid
    /// out, and how far it has slid.</summary>
    public int SlideMin, SlideMax, SlideStem, Slide;

    public EntryKind Kind;

    /// <summary>The box, in the group.</summary>
    public Bounds Rect;

    /// <summary>The box's height and width as measured, inside its border: its text and insets.</summary>
    public int OwnHeight, OwnWidth;

    /// <summary>Its stored size (<c>0x0054</c> offsets 6 and 8): the least it is measured at when it shares neither.</summary>
    public int StoredWidth, StoredHeight;

    /// <summary>Its width and height as its level shares them (<c>0x44050A</c>), or its own where it doesn't share.</summary>
    public int SharedWidth, SharedHeight;

    /// <summary>Added before the box when it isn't the first (<c>+0x58</c>, <c>0x0051</c> offset 20). A group style clears it.</summary>
    public int GapBefore;

    /// <summary>The box's number in the file (<c>0x0050</c>): how a group below names its parent box.</summary>
    public int Order;

    /// <summary>Where the line down to the group below leaves the box, from its left.</summary>
    public int LineX;

    /// <summary>The box's middle, from its left.</summary>
    public int Middle;

    /// <summary>Half the height of the box's first row of text, rounded up: where a line meets the box's side in
    /// styles 13 and 18, and a hidden box's line ends.</summary>
    public int FirstRowMiddle;

    /// <summary>The border's outer width.</summary>
    public int BorderOuter;

    /// <summary>The border's gap and inner width.</summary>
    public int BorderGap, BorderInner;

    /// <summary>The border's style as the program names it (<c>+0x7C</c>): the string id of its entry in the Border
    /// Style menu, <c>0x5DC</c> for none to <c>0x62E</c>.</summary>
    public int BorderStyle;

    /// <summary>The border's pattern (<c>+0x94</c>): 1 solid, 2 dotted, 3 dashed.</summary>
    public int BorderPattern;

    /// <summary>The border's colour and the box's fill (<c>+0xB0</c>, <c>+0xB4</c>), as COLORREFs. A fill with
    /// <c>0xFF</c> in its top byte is the background's colour and isn't drawn.</summary>
    public int BorderColour, FillColour;

    /// <summary>The box's shadow (<c>+0x130</c>): its type (0 for none, 1 to 9), its colour and its second colour, and
    /// how far it is offset across and down.</summary>
    public int ShadowType, ShadowColour, ShadowHighlight, ShadowX, ShadowY;

    /// <summary>What the shadow adds on each side: the room the lines allow beside the box (<c>0x421DB4</c>).</summary>
    public Bounds Shadow;

    /// <summary>How many drawing objects are anchored to the box (<c>0x0097</c>, <c>0x491F42</c>).</summary>
    public int Anchored;

    /// <summary>The box's text as the Format menu shows it, the same in every field or a value saying not: its face,
    /// size, style and colour (-1, -1, <c>0x4000</c> and <c>-0x1000000</c> when the fields differ), its name format
    /// (-1), and whether its fields have labels (<c>0x44092D</c>).</summary>
    public int TextFace, TextSize, TextStyle, NameFormat, TextColour, Labelled;

    /// <summary>The box's alignment, the same in every field, or -1: 0 left, 2 right, 6 centred. In an enclosed
    /// stack, where the box stands: 0 left, 2 right, else centred.</summary>
    public int Alignment;

    /// <summary>The box's template: the document object (<see cref="TemplateKind"/>, <see cref="Template"/>) it is
    /// measured by.</summary>
    public int Template, TemplateKind;

    /// <summary>The frame the box is drawn in, from its rectangle.</summary>
    public Bounds Frame;

    public EntryFlags Flags;

    /// <summary>How tall the group the box encloses is.</summary>
    public int EnclosedHeight;

    /// <summary>The width an enclosed group asks of the box, or 0.</summary>
    public int WantedWidth;

    /// <summary>❓ <c>+0x100</c>: the enclosed height and the row's.</summary>
    public int Field100;

    /// <summary>The width the box's level gave it, before a group it encloses widened it.</summary>
    public int LevelWidth;

    /// <summary>The first field in the box's frame, and the first after it (the field count when none).</summary>
    public int FrameFirstField, FrameEndField;

    /// <summary>❓ <c>+0x118</c>.</summary>
    public int Field118;

    /// <summary>Added to the level below the box: -1 keeps a group below on the box's own level (a silent position
    /// anywhere, and an assistants' silent position), 0 puts it one level down.</summary>
    public int LevelBelow;

    /// <summary>The box's shape, and how much of the smaller side its corners take.</summary>
    public int Shape;

    public double ShapeRatio;

    /// <summary>❓ <c>+0x12C</c>: what a shaped box's corners add to each of its insets (<c>0x440CD6</c>).</summary>
    public int ShapeInset;

    /// <summary>Where each of the box's fields is placed, one for each of its template's fields; empty before the
    /// box is first measured.</summary>
    public FieldPlace[] Places;

    /// <summary>The field places this entry had in the layout before, which the measure uses instead of new ones of the
    /// same length.</summary>
    internal FieldPlace[]? SparePlaces;

    public readonly int FieldCount => Places?.Length ?? 0;
}

/// <summary>Where a box's field is placed, as the measure leaves it (<c>0x440DAD</c>).</summary>
public struct FieldPlace
{
    /// <summary>The field's left and top in the box.</summary>
    public int X, Y;

    /// <summary>Its first line's ascent; its width (10 for an empty field, the widest word for one that wraps
    /// before it is wrapped); its height.</summary>
    public int Ascent, Width, Height;

    /// <summary>The room the field has across: what its text is aligned and wrapped in.</summary>
    public int Room;

    /// <summary>The height of its row.</summary>
    public int RowHeight;

    /// <summary>The name format it is shown in, or 0.</summary>
    public int NameFormat;

    /// <summary>1 when the field shows nothing.</summary>
    public int Empty;

    /// <summary>1 when the field has a label, and the label's width.</summary>
    public int Labelled, LabelWidth;
}

/// <summary>
/// A group of boxes, laid out together in one of the layout styles: its boxes, the line segments that join them, and
/// the contour of the subtree it heads (docs/rendering/contours.md).
/// </summary>
public sealed class Group
{
    public Group(int id, int count, int contourDepth, int segmentRoom)
        : this(id, new BoxEntry[count], new Step[Contour.Slots(contourDepth)], new Segment[Math.Max(segmentRoom, 1)])
    {
        ContourDepth = contourDepth;
        SegmentRoom = segmentRoom;
    }

    private Group(int id, BoxEntry[] entries, Step[] steps, Segment[] segments)
    {
        Id = id;
        Entries = entries;
        ContourSteps = steps;
        Segments = segments;
    }

    /// <summary>
    /// A group as the reader makes one, with no contour or segments yet, in the arrays of <paramref name="old"/>, a
    /// group of a layout before, where they are the lengths it needs: its entries, cleared, when it has as many boxes;
    /// and its contour and segments, which <see cref="Resize{T}"/> takes when the group grows to their lengths. Each
    /// entry keeps its field places for the measure (<see cref="BoxEntry.SparePlaces"/>).
    /// </summary>
    internal static Group Recycle(int id, int count, Group? old)
    {
        if (old is null)
            return new Group(id, count, 0, 0);

        BoxEntry[] entries;
        if (old.Entries.Length == count)
        {
            entries = old.Entries;
            foreach (ref var entry in entries.AsSpan())
            {
                var spare = entry.Places is { Length: > 0 } places ? places : entry.SparePlaces;
                entry = default;
                entry.SparePlaces = spare;
            }
        }
        else
        {
            entries = new BoxEntry[count];
        }

        // The contour keeps the old one's steps, as many as it may grow to.
        var steps = old.ContourSteps;
        steps.AsSpan(0, Contour.Slots(0)).Clear();
        return new Group(id, entries, steps, new Segment[1]) { SpareSegments = old.Segments };
    }

    /// <summary>A group's segments from a layout before, taken by <see cref="Resize{T}"/> when the group grows to their
    /// length.</summary>
    internal Segment[]? SpareSegments;

    /// <summary>
    /// Takes the contour from <see cref="ContourDepth"/> to <paramref name="depth"/>, keeping the steps already there,
    /// as the program's block grows or shrinks at its end, the steps it gains cleared. A longer array of steps keeps
    /// them; a shorter one is replaced by one as long as they need.
    /// </summary>
    internal void SetContourDepth(int depth)
    {
        int used = ContourSlots, slots = Contour.Slots(depth);
        if (slots > ContourSteps.Length)
        {
            var grown = new Step[slots];
            ContourSteps.AsSpan(0, used).CopyTo(grown);
            ContourSteps = grown;
        }
        else if (slots > used)
        {
            ContourSteps.AsSpan(used, slots - used).Clear();
        }

        ContourDepth = depth;
    }

    /// <summary>
    /// <paramref name="array"/> made <paramref name="length"/> long, keeping what fits, as <see cref="Array.Resize{T}"/>
    /// does; in <paramref name="spare"/>, cleared, when it is that long, which it then gives up.
    /// </summary>
    internal static T[] Resize<T>(T[] array, int length, ref T[]? spare)
    {
        if (array.Length == length)
            return array;
        if (spare is { } taken && taken.Length == length && !ReferenceEquals(taken, array))
        {
            spare = null;
            Array.Clear(taken);
            array.AsSpan(0, Math.Min(array.Length, length)).CopyTo(taken);
            return taken;
        }

        Array.Resize(ref array, length);
        return array;
    }

    /// <summary>A copy of the group under another id, as the program copies a group's object (<c>0x47954D</c>): its
    /// entries, contour and segments copied too.</summary>
    internal Group CopyAs(int id)
    {
        var copy = (Group)MemberwiseClone();
        copy.Id = id;
        copy.Entries = (BoxEntry[])Entries.Clone();
        copy.ContourSteps = (Step[])ContourSteps.Clone();
        copy.Segments = (Segment[])Segments.Clone();
        copy.SpareSegments = null;
        return copy;
    }

    public int Id { get; internal set; }

    public GroupFlags Flags;

    /// <summary>Where the line from the parent comes down to, and the joining line's height, from the origin.</summary>
    public int StemX, LineY;

    /// <summary>What the subtree covers, from its origin.</summary>
    public Bounds Rect;

    /// <summary>The group the parent box is in, or -1 for a top group; and the parent's entry there.</summary>
    public int Parent = -1, ParentEntry;

    /// <summary>The internal layout style (docs/rendering/README.md).</summary>
    public int Style;

    /// <summary>How many groups are above the group: 0 for a top group. The program refuses to hang a group whose
    /// subtree would go 50 groups deep (<c>0x4281FA</c>), and reports the depth when a group is too big.</summary>
    public int Depth;

    /// <summary>The group's level: 0 at the top, one more below a box, the same below a chain's link, an assistants'
    /// silent position or a silent position anywhere (docs/rendering/box-size.md#shared-sizes). It indexes the table
    /// of levels the sizing shares widths and heights through.</summary>
    public int Level;

    /// <summary>The row's height, the first step of the contour; and its right.</summary>
    public int RowHeight, RowRight;

    /// <summary>❓ <c>+0x54</c>: the level's top, as the row above leaves it.</summary>
    public int LevelTop;

    /// <summary>Where the joining line starts and ends.</summary>
    public int FirstLineX, LastLineX;

    /// <summary>A chain's lines' leftmost and rightmost x.</summary>
    public int ChainLineLeft, ChainLineRight;

    /// <summary>Where the parent goes: 0 centred, 1 over the first box, 2 over the last, 3 slides, -1 where it was.</summary>
    public int ParentOver;

    /// <summary>The stem above the row, from the parent's line.</summary>
    public int StemAbove;

    /// <summary>❓ The group's stem offset (<c>0x0042</c> offset 2), which the layout doesn't read.</summary>
    public int StemOffset;

    /// <summary>The gap from the parent down to the joining line, and from it down to the boxes.</summary>
    public int ParentToLine, LineToBox;

    /// <summary>The gap between neighbouring boxes, and between boxes one above another.</summary>
    public int HorizontalGap, VerticalGap;

    /// <summary>❓ <c>+0x88</c>.</summary>
    public int Field88;

    /// <summary>❓ <c>+0x40</c>: 2 when the group is made (<c>0x4957A4</c>). None of the routines ported reads it; a
    /// stray link can clear it (docs/rendering/groups.md#slips-the-program-makes).</summary>
    public int Field40 = 2;

    /// <summary>The boxes, in order.</summary>
    public BoxEntry[] Entries;

    public int Count => Entries.Length;

    /// <summary>How many of the last entries are not the group's own boxes (a chain's silent position, say): <c>+0x90</c>.</summary>
    public int Extra;

    /// <summary>How many levels the subtree goes down, and its contour: the first <see cref="ContourSlots"/> steps of
    /// <see cref="ContourSteps"/>, which may be longer.</summary>
    public int ContourDepth;

    public Step[] ContourSteps;

    /// <summary>How many steps the contour takes (<see cref="Contour.Slots"/>).</summary>
    public int ContourSlots => Contour.Slots(ContourDepth);

    public Contour Contour => new(ContourSteps, ContourDepth);

    /// <summary>The group's lines: their thickness in half points, and colour (<c>0x0056</c>).</summary>
    public int LineThickness, LineColour;

    /// <summary>The lines' shadow (<c>0x0093</c>): its type, colour and second colour, and 🟡 its offsets across and
    /// down. The layout leaves room for the offset across beside a column's line.</summary>
    public int LineShadow, LineShadowColour, LineShadowHighlight, LineShadowX, LineShadowY;

    /// <summary>The line segments in use, and the room for them.</summary>
    public int LineCount, SegmentRoom;

    public Segment[] Segments;

    public bool HasSegments => SegmentRoom != 0;

    /// <summary>The group below an entry, or -1 when none is shown (<c>0x4385D2</c>).</summary>
    public int GroupBelow(in BoxEntry entry) =>
        (Flags & GroupFlags.NothingBelow) != 0 || (entry.Flags & EntryFlags.GroupsHidden) != 0 ? -1 : entry.Below;

    /// <summary>
    /// Sets a segment (<c>0x436918</c>), keeping its other flags. A group with no object to report has no stem: its
    /// first segment starts where it ends. So does the line of a top group of one box in style 6 or 16, across.
    /// </summary>
    public void SetSegment(int index, int y1, int y2, int x1, int x2, bool clipped, uint flags)
    {
        if (Depth == 0 && index == 0)
            y1 = y2;
        else if (Parent < 0 && index == 1 && Count == 1 && Style is 6 or 16)
            x1 = x2;
        if ((uint)index >= (uint)SegmentRoom)
            return;
        ref var s = ref Segments[index];
        s.X1 = x1;
        s.X2 = x2;
        s.Y1 = y1;
        s.Y2 = y2;
        s.Flags = ((clipped ? s.Flags | 0x4000 : s.Flags & ~0x4000u) & ~0x2003u) | flags;
    }
}
