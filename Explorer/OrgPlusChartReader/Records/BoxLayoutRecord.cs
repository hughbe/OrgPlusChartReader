namespace OrgPlusChartReader;

/// <summary>
/// The size of a box and the spacing of its group (0x0054). The canvas section holds the default;
/// a box only has its own record when it differs from that default. All values are in view units.
/// </summary>
public class BoxLayoutRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>
    /// The box's width (180, 1.25 inch, in the samples). Only used for a box with no text (at least 34); a box with
    /// text is as wide as its widest line plus 16. Boxes then share widths: each takes the widest width at its level
    /// of the tree or any level below it (docs/rendering/box-size.md).
    /// </summary>
    public ushort BoxWidth { get => ReadUInt16(6); set => WriteUInt16(6, value); }

    /// <summary>
    /// The box's height (36, 0.25 inch, or 180 in the samples). Only used for a box with no text (at least 25); a box
    /// with text is 16 plus one line height per line: the font's cell height plus 2, which is 33 view units for the
    /// samples' 14-point Arial. Each box takes the tallest height at its level.
    /// </summary>
    public ushort BoxHeight { get => ReadUInt16(8); set => WriteUInt16(8, value); }

    /// <summary>The vertical gap from the parent box down to the horizontal connecting line.</summary>
    public ushort ParentToLineGap { get => ReadUInt16(10); set => WriteUInt16(10, value); }

    /// <summary>The vertical gap from the horizontal connecting line down to the group's boxes.</summary>
    public ushort LineToBoxGap { get => ReadUInt16(12); set => WriteUInt16(12, value); }

    /// <summary>The horizontal gap between neighbouring boxes, and between neighbouring branches.</summary>
    public ushort HorizontalGap { get => ReadUInt16(14); set => WriteUInt16(14, value); }

    /// <summary>The vertical gap between boxes that a layout style stacks in a column.</summary>
    public ushort VerticalGap { get => ReadUInt16(16); set => WriteUInt16(16, value); }

    internal BoxLayoutRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        // Offset 18 is never written by the program (leftover data) and ignored on read.
        Require(18);
    }
}
