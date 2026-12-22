namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 5: the length of the chart's reports (0x00A8): the total of the <see cref="ReportsDataRecord"/> chunks that
/// follow it (docs/format/records/0x4022-reports.md).
/// </summary>
public partial class ReportsLengthRecord : OrganizationChartRecord
{
    [U32(0)]
    public partial uint Length { get; set; }

    internal ReportsLengthRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
