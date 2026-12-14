namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 4: the length of a stored background (0x00A4): the total of its <see cref="BackgroundDataRecord"/> chunks
/// (docs/format/records/0x4016-backgrounds.md).
/// </summary>
public class BackgroundLengthRecord : OrganizationChartRecord
{
    public uint Length { get; set; }

    internal BackgroundLengthRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Length = ReadUInt32(0);
    }
}
