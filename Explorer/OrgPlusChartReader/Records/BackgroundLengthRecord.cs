namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 4: the length of a stored background (0x00A4): the total of its <see cref="BackgroundDataRecord"/> chunks
/// (docs/format/records/0x4016-backgrounds.md).
/// </summary>
public partial class BackgroundLengthRecord : OrganizationChartRecord
{
    [U32(0)]
    public partial uint Length { get; set; }

    internal BackgroundLengthRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
