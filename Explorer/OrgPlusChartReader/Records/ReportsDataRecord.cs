namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 5: a chunk of the chart's reports (0x00A7), at most 65280 bytes, in a form of OrgPlus 5's own
/// (docs/format/records/0x4022-reports.md).
/// </summary>
public partial class ReportsDataRecord : OrganizationChartRecord
{
    public Memory<byte> Data { get => Payload; set => SetPayload(value.Span); }

    internal ReportsDataRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
