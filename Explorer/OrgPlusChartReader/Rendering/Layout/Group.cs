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

    /// <summary>❓ The groups below keep the start of the line down to them.</summary>
    Flag20 = 0x20,
}

/// <summary>What a box entry is (its flags at <c>+0x2C</c>).</summary>
[Flags]
public enum EntryKind : uint
{
    None = 0,

    /// <summary>The box wants another width, to enclose its group (<see cref="BoxEntry.WantedWidth"/>).</summary>
    WantsWidth = 0x2,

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

    /// <summary>The box isn't drawn.</summary>
    Hidden = 0x4,

    /// <summary>The groups below the box aren't shown.</summary>
    GroupsHidden = 0x10,

    /// <summary>A silent position: a place in the row with no box of its own.</summary>
    Silent = 0x80,

    /// <summary>The box has groups below it.</summary>
    GroupsBelow = 0x100,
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

    /// <summary>The box's index, or -1 for a silent position.</summary>
    public int Box;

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

    /// <summary>Added before the box when it isn't the first.</summary>
    public int GapBefore;

    /// <summary>Where the line down to the group below leaves the box, from its left.</summary>
    public int LineX;

    /// <summary>The box's middle, from its left.</summary>
    public int Middle;

    /// <summary>❓ <c>+0x68</c>: taken off a hidden box's line in styles 13 and 18.</summary>
    public int Field68;

    /// <summary>The border's outer width.</summary>
    public int BorderOuter;

    /// <summary>The border's gap and inner width.</summary>
    public int BorderGap, BorderInner;

    /// <summary>What the shadow adds on each side: the room the lines allow beside the box (<c>0x421DB4</c>).</summary>
    public Bounds Shadow;

    /// <summary>❓ <c>+0x90</c>: an object told where the box was placed.</summary>
    public int Placed;

    /// <summary>Where the box stands in an enclosed stack: 0 left, 2 right, else centred.</summary>
    public int Alignment;

    /// <summary>The frame the box is drawn in, from its rectangle.</summary>
    public Bounds Frame;

    public EntryFlags Flags;

    /// <summary>How tall the group the box encloses is.</summary>
    public int EnclosedHeight;

    /// <summary>The width an enclosed group asks of the box, or 0.</summary>
    public int WantedWidth;

    /// <summary>❓ <c>+0x100</c>: the enclosed height and the row's.</summary>
    public int Field100;

    /// <summary>❓ <c>+0x104</c>: in a box that encloses a stack, a width the stack's frame keeps beside it.</summary>
    public int Field104;

    /// <summary>How many of the box's text lines there are, for <see cref="LineBelow"/>.</summary>
    public int TextLineCount;

    /// <summary>The box's shape, and how much of the smaller side its corners take.</summary>
    public int Shape;

    public double ShapeRatio;

    /// <summary>Each text line's top and whether it is empty (<c>0x421C7C</c>): at most four are kept here.</summary>
    public TextLines TextLines;
}

/// <summary>The tops of a box's first four text lines, and whether each is empty.</summary>
[System.Runtime.CompilerServices.InlineArray(4)]
public struct TextLines
{
    private TextLine _line;
}

/// <summary>A text line's top in its box, and whether it is empty.</summary>
public struct TextLine
{
    public int Top;
    public int Empty;
}

/// <summary>
/// A group of boxes, laid out together in one of the layout styles: its boxes, the line segments that join them, and
/// the contour of the subtree it heads (docs/rendering/contours.md).
/// </summary>
public sealed class Group
{
    public Group(int id, int count, int contourDepth, int segmentRoom)
    {
        Id = id;
        Entries = new BoxEntry[count];
        ContourDepth = contourDepth;
        ContourSteps = new Step[Contour.Slots(contourDepth)];
        Segments = new Segment[Math.Max(segmentRoom, 1)];
        SegmentRoom = segmentRoom;
    }

    public int Id { get; }

    public GroupFlags Flags;

    /// <summary>Where the line from the parent comes down to, and the joining line's height, from the origin.</summary>
    public int StemX, LineY;

    /// <summary>What the subtree covers, from its origin.</summary>
    public Bounds Rect;

    /// <summary>The group the parent box is in, or -1 for a top group; and the parent's entry there.</summary>
    public int Parent = -1, ParentEntry;

    /// <summary>The internal layout style (docs/rendering/README.md).</summary>
    public int Style;

    /// <summary>Reported when the group is too big.</summary>
    public int ErrorObject;

    /// <summary>1: a parent is centred on the group's outline.</summary>
    public int CentreOnOutline;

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

    /// <summary>The gap from the parent down to the joining line, and from it down to the boxes.</summary>
    public int ParentToLine, LineToBox;

    /// <summary>The gap between neighbouring boxes, and between boxes one above another.</summary>
    public int HorizontalGap, VerticalGap;

    /// <summary>❓ <c>+0x88</c>.</summary>
    public int Field88;

    /// <summary>The boxes, in order.</summary>
    public BoxEntry[] Entries;

    public int Count => Entries.Length;

    /// <summary>How many of the last entries are not the group's own boxes (a chain's silent position, say).</summary>
    public int Extra;

    /// <summary>How many levels the subtree goes down, and its contour.</summary>
    public int ContourDepth;

    public Step[] ContourSteps;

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
        if (ErrorObject == 0 && index == 0)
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
