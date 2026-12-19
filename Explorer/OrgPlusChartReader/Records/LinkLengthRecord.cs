namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 4: the length of the <see cref="LinkRecord"/> that follows (0x009E), without its terminator
/// (docs/format/records/0x009d-0x009e-link.md).
/// </summary>
public class LinkLengthRecord : OrganizationChartRecord
{
    public uint Length { get => ReadUInt32(0); set => WriteUInt32(0, value); }

    internal LinkLengthRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(4);
    }
}
