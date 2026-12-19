namespace OrgPlusChartReader;

public partial class BoxTextPartCountRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Count { get; set; }

    internal BoxTextPartCountRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
