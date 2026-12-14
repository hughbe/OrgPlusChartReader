namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 4: a chunk of a stored background (0x00A3), at most 65534 bytes. <see cref="Background.Read"/> joins a
/// background section's chunks and decodes them (docs/format/records/0x4016-backgrounds.md).
/// </summary>
public class BackgroundDataRecord : OrganizationChartRecord
{
    public byte[] Data { get; set; }

    internal BackgroundDataRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Data = bytes;
    }
}
