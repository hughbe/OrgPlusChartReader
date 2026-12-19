namespace OrgPlusChartReader;

/// <summary>
/// Anchors a drawing shape to a box (0x0097), so the shape moves with the box. It follows the shape's
/// other records. The program draws an anchored shape centred on the box's centre plus <see cref="OffsetX"/> and
/// <see cref="OffsetY"/>. A group or box that doesn't exist makes the program refuse the file.
/// </summary>
public class AnchorRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>The id of the box's group (see <see cref="GroupRecord.GroupId"/>).</summary>
    public ushort GroupId { get => ReadUInt16(2); set => WriteUInt16(2, value); }

    /// <summary>The one-based number of the box (see <see cref="BoxIndexRecord"/>).</summary>
    public ushort BoxIndex { get => ReadUInt16(4); set => WriteUInt16(4, value); }

    /// <summary>The horizontal offset of the shape's centre from the box's centre, in view units.</summary>
    public int OffsetX { get => (int)ReadUInt32(6); set => WriteUInt32(6, (uint)value); }

    /// <summary>The vertical offset of the shape's centre from the box's centre, in view units.</summary>
    public int OffsetY { get => (int)ReadUInt32(10); set => WriteUInt32(10, (uint)value); }

    /// <summary>The width of the box, less its inner margins, when the shape was anchored.</summary>
    public int BoxWidth { get => (int)ReadUInt32(14); set => WriteUInt32(14, (uint)value); }

    /// <summary>The height of the box, less its inner margins, when the shape was anchored.</summary>
    public int BoxHeight { get => (int)ReadUInt32(18); set => WriteUInt32(18, (uint)value); }

    internal AnchorRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(22);
    }
}
