namespace OrgPlusChartReader;

/// <summary>
/// The size of a box and the spacing of its group (0x0054). The canvas section holds the default;
/// a box only has its own record when it differs from that default. All values are in view units.
/// </summary>
public partial class BoxLayoutRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Size { get; set; }

    /// <summary>
    /// The box's width (180, 1.25 inch, in the samples). Only used for a box with no text (at least 34); a box with
    /// text is as wide as its widest line plus 16. Boxes then share widths: each takes the widest width at its level
    /// of the tree or any level below it (docs/rendering/box-size.md).
    /// </summary>
    [U16(6)]
    public partial ushort BoxWidth { get; set; }

    /// <summary>
    /// The box's height (36, 0.25 inch, or 180 in the samples). Only used for a box with no text (at least 25); a box
    /// with text is 16 plus one line height per line: the font's cell height plus 2, which is 33 view units for the
    /// samples' 14-point Arial. Each box takes the tallest height at its level.
    /// </summary>
    [U16(8)]
    public partial ushort BoxHeight { get; set; }

    /// <summary>The vertical gap from the parent box down to the horizontal connecting line.</summary>
    [U16(10)]
    public partial ushort ParentToLineGap { get; set; }

    /// <summary>The vertical gap from the horizontal connecting line down to the group's boxes.</summary>
    [U16(12)]
    public partial ushort LineToBoxGap { get; set; }

    /// <summary>The horizontal gap between neighbouring boxes, and between neighbouring branches.</summary>
    [U16(14)]
    public partial ushort HorizontalGap { get; set; }

    /// <summary>The vertical gap between boxes that a layout style stacks in a column.</summary>
    [U16(16)]
    public partial ushort VerticalGap { get; set; }

    internal BoxLayoutRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        // Offset 18 is never written by the program (leftover data) and ignored on read.
    }
}
