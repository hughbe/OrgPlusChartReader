namespace OrgPlusChartReader;

/// <summary>
/// The size of a box and the spacing of its group (0x0054). The canvas section holds the default;
/// a box only has its own record when it differs from that default. All values are in view units.
/// </summary>
public class BoxLayoutRecord : OrganizationChartRecord
{
    public ushort Size { get; set; }

    /// <summary>
    /// The box's width (180, 1.25 inch, in the samples). A minimum: the box is drawn at this width or the width
    /// of its text plus its insets, whichever is wider.
    /// </summary>
    public ushort BoxWidth { get; set; }

    /// <summary>
    /// The box's height (36, 0.25 inch, or 180 in the samples). Only used for a box with no text, and at least 25;
    /// a box with text is drawn 16 + 33 view units per line of 12-point text high, whatever this says.
    /// </summary>
    public ushort BoxHeight { get; set; }

    /// <summary>The vertical gap from the parent box down to the horizontal connecting line.</summary>
    public ushort ParentToLineGap { get; set; }

    /// <summary>The vertical gap from the horizontal connecting line down to the group's boxes.</summary>
    public ushort LineToBoxGap { get; set; }

    /// <summary>The horizontal gap between neighbouring boxes, and between neighbouring branches.</summary>
    public ushort HorizontalGap { get; set; }

    /// <summary>The vertical gap between boxes that a layout style stacks in a column.</summary>
    public ushort VerticalGap { get; set; }

    internal BoxLayoutRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Size = ReadUInt16(0);
        BoxWidth = ReadUInt16(6);
        BoxHeight = ReadUInt16(8);
        ParentToLineGap = ReadUInt16(10);
        LineToBoxGap = ReadUInt16(12);
        HorizontalGap = ReadUInt16(14);
        VerticalGap = ReadUInt16(16);
        // Offset 18 is never written by the program (leftover data) and ignored on read.
    }
}
