namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 4: the length of the <see cref="LinkRecord"/> that follows (0x009E), without its terminator
/// (docs/format/records/0x009d-0x009e-link.md).
/// </summary>
public partial class LinkLengthRecord : OrganizationChartRecord
{
    [U32(0)]
    public partial uint Length { get; set; }

    internal LinkLengthRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
