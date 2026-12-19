namespace OrgPlusChartReader;

/// <summary>
/// Anchors a drawing shape to a box (0x0097), so the shape moves with the box. It follows the shape's
/// other records. The program draws an anchored shape centred on the box's centre plus <see cref="OffsetX"/> and
/// <see cref="OffsetY"/>. A group or box that doesn't exist makes the program refuse the file.
/// </summary>
public partial class AnchorRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Size { get; set; }

    /// <summary>The id of the box's group (see <see cref="GroupRecord.GroupId"/>).</summary>
    [U16(2)]
    public partial ushort GroupId { get; set; }

    /// <summary>The one-based number of the box (see <see cref="BoxIndexRecord"/>).</summary>
    [U16(4)]
    public partial ushort BoxIndex { get; set; }

    /// <summary>The horizontal offset of the shape's centre from the box's centre, in view units.</summary>
    [U32(6)]
    public partial int OffsetX { get; set; }

    /// <summary>The vertical offset of the shape's centre from the box's centre, in view units.</summary>
    [U32(10)]
    public partial int OffsetY { get; set; }

    /// <summary>The width of the box, less its inner margins, when the shape was anchored.</summary>
    [U32(14)]
    public partial int BoxWidth { get; set; }

    /// <summary>The height of the box, less its inner margins, when the shape was anchored.</summary>
    [U32(18)]
    public partial int BoxHeight { get; set; }

    internal AnchorRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
