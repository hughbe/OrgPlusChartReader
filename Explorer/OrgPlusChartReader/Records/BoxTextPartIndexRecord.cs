namespace OrgPlusChartReader;

public class BoxTextPartIndexRecord : OrganizationChartRecord
{
    public BoxTextPartIndex Index { get => (BoxTextPartIndex)ReadUInt16(0); set => WriteUInt16(0, (ushort)value); }

    internal BoxTextPartIndexRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(2);
    }

    public enum BoxTextPartIndex : ushort
    {
        Name = 0x00,
        Title = 0x01,
        Comment1 = 0x02,
        Comment2 = 0x03
    }
}
