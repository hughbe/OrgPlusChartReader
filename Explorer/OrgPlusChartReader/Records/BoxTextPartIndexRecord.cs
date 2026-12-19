namespace OrgPlusChartReader;

public partial class BoxTextPartIndexRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial BoxTextPartIndex Index { get; set; }

    internal BoxTextPartIndexRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }

    public enum BoxTextPartIndex : ushort
    {
        Name = 0x00,
        Title = 0x01,
        Comment1 = 0x02,
        Comment2 = 0x03
    }
}
