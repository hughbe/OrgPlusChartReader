using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// A group (0x0041): a set of sibling boxes that share one parent box. Groups are written in pre-order,
/// so a parent group always comes before its children. The boxes follow in a <see cref="OrganizationChartRecordId.BoxesSection"/>.
/// </summary>
public class GroupRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>
    /// The group's id in the program's object table. Connectors (<see cref="ConnectorRecord"/>) refer to
    /// groups by this id. Ids are assigned when groups are created, so in a new chart they match file order.
    /// </summary>
    public ushort GroupId { get => ReadUInt16(2); set => WriteUInt16(2, value); }

    /// <summary>
    /// The id the program uses for the group's assistant part when it reads the file. The program writes
    /// <see cref="GroupId"/> here too.
    /// </summary>
    public ushort AssistantPartGroupId { get => ReadUInt16(4); set => WriteUInt16(4, value); }

    /// <summary>
    /// The <see cref="GroupId"/> of the parent group, or -1 for the root group.
    /// </summary>
    public short ParentGroupId { get => ReadInt16(6); set => WriteInt16(6, value); }

    /// <summary>
    /// The number of the parent box (see <see cref="BoxIndexRecord"/>), or 0 for the root group. For a group
    /// below co-managers this is the number of the co-manager group's first box.
    /// </summary>
    public ushort ParentBoxNumber { get => ReadUInt16(8); set => WriteUInt16(8, value); }

    /// <summary>
    /// The number of boxes in the group. A group of assistants counts the silent position that ends it;
    /// a co-manager group does not.
    /// </summary>
    public ushort Count { get => ReadUInt16(10); set => WriteUInt16(10, value); }

    /// <summary>
    /// How many of the group's <see cref="Count"/> boxes are assistants. Microsoft Organization Chart writes
    /// either 0 or <see cref="Count"/>.
    /// </summary>
    public ushort AssistantCount { get => ReadUInt16(12); set => WriteUInt16(12, value); }

    /// <summary>
    /// Group flag 0x20. When set, a silent position is allowed anywhere in the group.
    /// </summary>
    public bool AllowsSilentPositionAnywhere { get => ReadByte(14) != 0; set { if (value != AllowsSilentPositionAnywhere) WriteByte(14, value ? (byte)1 : (byte)0); } }

    /// <summary>
    /// Group flag 0x40. The program ignores it when reading.
    /// </summary>
    public bool Flag0x40 { get => ReadByte(15) != 0; set { if (value != Flag0x40) WriteByte(15, value ? (byte)1 : (byte)0); } }

    /// <summary>
    /// Whether the group uses the co-manager layout.
    /// </summary>
    public bool IsCoManager { get => ReadByte(16) != 0; set { if (value != IsCoManager) WriteByte(16, value ? (byte)1 : (byte)0); } }

    internal GroupRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(17);
    }
}
