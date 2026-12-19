using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 4: which stored background fills a box or drawing shape (0x00A1) or the chart (0x00A2). The key is that of
/// a <see cref="Background"/> in the canvas's backgrounds section (docs/format/records/0x4016-backgrounds.md).
/// </summary>
public partial class BackgroundKeyRecord : OrganizationChartRecord
{
    [TypeConverter(typeof(HexTypeConverter))]
    [U32(0)]
    public partial uint Key { get; set; }

    internal BackgroundKeyRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
