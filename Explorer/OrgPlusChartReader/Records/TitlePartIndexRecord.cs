namespace OrgPlusChartReader;

public class TitlePartIndexRecord : OrganizationChartRecord
{
    public ushort Index { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    internal TitlePartIndexRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(2);
    }
}
