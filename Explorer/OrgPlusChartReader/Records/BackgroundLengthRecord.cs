namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 4: the length of a stored background (0x00A4): the total of its <see cref="BackgroundDataRecord"/> chunks
/// (docs/format/records/0x4016-backgrounds.md).
/// </summary>
public class BackgroundLengthRecord : OrganizationChartRecord
{
    public uint Length { get => ReadUInt32(0); set => WriteUInt32(0, value); }

    internal BackgroundLengthRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(4);
    }
}
