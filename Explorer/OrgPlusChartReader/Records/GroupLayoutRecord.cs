using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// Layout settings for a group (0x0042). It follows the group's <see cref="GroupRecord"/>.
/// </summary>
public partial class GroupLayoutRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Size { get; set; }

    /// <summary>
    /// In view units. Meant as the position of the group's stem when <see cref="StemPosition"/> is 0xFFFF, but
    /// Microsoft Organization Chart only copies it and writes it back: with 0xFFFF its stem comes down 21 units left of
    /// the last box's outline. Reset to 0 when the style changes.
    /// </summary>
    [U32(2)]
    public partial uint StemOffset { get; set; }

    /// <summary>
    /// An extra drop, in view units: added to the vertical distance between the parent box and the group,
    /// on top of the two gaps in <see cref="BoxLayoutRecord"/>. Reset to 0 when the style changes.
    /// </summary>
    [U32(6)]
    public partial uint ExtraDrop { get; set; }

    /// <summary>
    /// The number of segments the group's connecting lines are drawn with: the most entries the group's
    /// lines section can have. The program recalculates it during layout and ignores it when reading.
    /// </summary>
    [U16(10)]
    public partial ushort LineSegmentCount { get; set; }

    /// <summary>
    /// The group's layout style, as a file style code (the same codes as <see cref="GlobalInfoRecord.GroupsStyle"/>).
    /// Besides Microsoft Organization Chart's eight, the Org Plus styles 1, 7-9, 12, 15, 16, 18, 19 and 22, and the
    /// assistant styles 23-26, 28, 29, 32 and 33, are valid; other values read as 0. docs/format/layout-styles.md describes each.
    /// </summary>
    [U16(12)]
    public partial ushort Style { get; set; }

    /// <summary>
    /// The layout style of the group's assistant part. The 1995 program writes the same value as <see cref="Style"/>.
    /// </summary>
    [U16(14)]
    public partial ushort AssistantStyle { get; set; }

    /// <summary>
    /// Where the line from the parent box meets the group: 0 centred, 1 at the first box, 2 at the last
    /// box, 0xFFFF at the position in <see cref="StemOffset"/> (measured from the left of the group).
    /// </summary>
    [U16(16)]
    public partial ushort StemPosition { get; set; }

    internal GroupLayoutRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
