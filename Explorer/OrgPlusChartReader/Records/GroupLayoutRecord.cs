using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// Layout settings for a group (0x0042). It follows the group's <see cref="GroupRecord"/>.
/// </summary>
public class GroupLayoutRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>
    /// In view units. Meant as the position of the group's stem when <see cref="StemPosition"/> is 0xFFFF, but
    /// Microsoft Organization Chart only copies it and writes it back: with 0xFFFF its stem comes down 21 units left of
    /// the last box's outline. Reset to 0 when the style changes.
    /// </summary>
    public uint StemOffset { get => ReadUInt32(2); set => WriteUInt32(2, value); }

    /// <summary>
    /// An extra drop, in view units: added to the vertical distance between the parent box and the group,
    /// on top of the two gaps in <see cref="BoxLayoutRecord"/>. Reset to 0 when the style changes.
    /// </summary>
    public uint ExtraDrop { get => ReadUInt32(6); set => WriteUInt32(6, value); }

    /// <summary>
    /// The number of segments the group's connecting lines are drawn with: the most entries the group's
    /// lines section can have. The program recalculates it during layout and ignores it when reading.
    /// </summary>
    public ushort LineSegmentCount { get => ReadUInt16(10); set => WriteUInt16(10, value); }

    /// <summary>
    /// The group's layout style, as a file style code (the same codes as <see cref="GlobalInfoRecord.GroupsStyle"/>).
    /// Besides Microsoft Organization Chart's eight, the Org Plus styles 1, 7-9, 12, 15, 16, 18, 19 and 22, and the
    /// assistant styles 23-26, 28, 29, 32 and 33, are valid; other values read as 0. docs/format/layout-styles.md describes each.
    /// </summary>
    public ushort Style { get => ReadUInt16(12); set => WriteUInt16(12, value); }

    /// <summary>
    /// The layout style of the group's assistant part. The 1995 program writes the same value as <see cref="Style"/>.
    /// </summary>
    public ushort AssistantStyle { get => ReadUInt16(14); set => WriteUInt16(14, value); }

    /// <summary>
    /// Where the line from the parent box meets the group: 0 centred, 1 at the first box, 2 at the last
    /// box, 0xFFFF at the position in <see cref="StemOffset"/> (measured from the left of the group).
    /// </summary>
    public ushort StemPosition { get => ReadUInt16(16); set => WriteUInt16(16, value); }

    internal GroupLayoutRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(18);
    }
}
