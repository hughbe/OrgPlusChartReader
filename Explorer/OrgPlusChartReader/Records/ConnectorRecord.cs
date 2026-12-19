using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// A user-drawn connector between two boxes (0x0055), called an "aux line" in the program's menus. It is followed by its <see cref="LineRecord"/>.
/// </summary>
public class ConnectorRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>The one-based index of the box the connector starts at.</summary>
    public ushort FromBoxIndex { get => ReadUInt16(2); set => WriteUInt16(2, value); }

    /// <summary>The id (<see cref="GroupRecord.GroupId"/>) of the group that contains the start box.</summary>
    public ushort FromGroupId { get => ReadUInt16(4); set => WriteUInt16(4, value); }

    /// <summary>The edge of the start box the connector leaves from.</summary>
    public Anchor FromAnchor { get => (Anchor)ReadUInt16(6); set => WriteUInt16(6, (ushort)value); }

    /// <summary>The one-based index of the box the connector ends at.</summary>
    public ushort ToBoxIndex { get => ReadUInt16(8); set => WriteUInt16(8, value); }

    /// <summary>The id (<see cref="GroupRecord.GroupId"/>) of the group that contains the end box.</summary>
    public ushort ToGroupId { get => ReadUInt16(10); set => WriteUInt16(10, value); }

    /// <summary>The edge of the end box the connector arrives at.</summary>
    public Anchor ToAnchor { get => (Anchor)ReadUInt16(12); set => WriteUInt16(12, (ushort)value); }

    /// <summary>
    /// The offsets, in view units, of the connector's (up to three) movable middle segments. Each is the
    /// distance of one segment from the edge it is measured from; the first is how far the line runs out
    /// from the start box before its first bend.
    /// </summary>
    public uint Distance1 { get => ReadUInt32(14); set => WriteUInt32(14, value); }

    /// <summary>See <see cref="Distance1"/>.</summary>
    public uint Distance2 { get => ReadUInt32(18); set => WriteUInt32(18, value); }

    /// <summary>See <see cref="Distance1"/>.</summary>
    public uint Distance3 { get => ReadUInt32(22); set => WriteUInt32(22, value); }

    internal ConnectorRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(26);
    }

    /// <summary>
    /// A box edge, in the order of a Windows RECT. The program draws the connector from the end with the
    /// higher-priority anchor: top, bottom, left, right, then any.
    /// </summary>
    public enum Anchor : ushort
    {
        Any = 0,
        Left = 1,
        Top = 2,
        Right = 3,
        Bottom = 4,
    }
}
