using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// A group (0x0041): a set of sibling boxes that share one parent box. Groups are written in pre-order,
/// so a parent group always comes before its children. The boxes follow in a <see cref="OrganizationChartRecordId.BoxesSection"/>.
/// </summary>
public partial class GroupRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Size { get; set; }

    /// <summary>
    /// The group's id in the program's object table. Connectors (<see cref="ConnectorRecord"/>) refer to
    /// groups by this id. Ids are assigned when groups are created, so in a new chart they match file order.
    /// </summary>
    [U16(2)]
    public partial ushort GroupId { get; set; }

    /// <summary>
    /// The id the program uses for the group's assistant part when it reads the file. The program writes
    /// <see cref="GroupId"/> here too.
    /// </summary>
    [U16(4)]
    public partial ushort AssistantPartGroupId { get; set; }

    /// <summary>
    /// The <see cref="GroupId"/> of the parent group, or -1 for the root group.
    /// </summary>
    [I16(6)]
    public partial short ParentGroupId { get; set; }

    /// <summary>
    /// The number of the parent box (see <see cref="BoxIndexRecord"/>), or 0 for the root group. For a group
    /// below co-managers this is the number of the co-manager group's first box.
    /// </summary>
    [U16(8)]
    public partial ushort ParentBoxNumber { get; set; }

    /// <summary>
    /// The number of boxes in the group. A group of assistants counts the silent position that ends it;
    /// a co-manager group does not.
    /// </summary>
    [U16(10)]
    public partial ushort Count { get; set; }

    /// <summary>
    /// How many of the group's <see cref="Count"/> boxes are assistants. Microsoft Organization Chart writes
    /// either 0 or <see cref="Count"/>.
    /// </summary>
    [U16(12)]
    public partial ushort AssistantCount { get; set; }

    /// <summary>
    /// Group flag 0x20. When set, a silent position is allowed anywhere in the group.
    /// </summary>
    [U8(14)]
    public partial bool AllowsSilentPositionAnywhere { get; set; }

    /// <summary>
    /// Group flag 0x40. The program ignores it when reading.
    /// </summary>
    [U8(15)]
    public partial bool Flag0x40 { get; set; }

    /// <summary>
    /// Whether the group uses the co-manager layout.
    /// </summary>
    [U8(16)]
    public partial bool IsCoManager { get; set; }

    internal GroupRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
