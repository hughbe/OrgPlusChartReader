namespace OrgPlusChartReader;

public partial class TitlePartIndexRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Index { get; set; }

    internal TitlePartIndexRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
