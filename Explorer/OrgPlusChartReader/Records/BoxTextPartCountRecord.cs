namespace OrgPlusChartReader;

public class BoxTextPartCountRecord : OrganizationChartRecord
{
    public ushort Count { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    internal BoxTextPartCountRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(2);
    }
}
