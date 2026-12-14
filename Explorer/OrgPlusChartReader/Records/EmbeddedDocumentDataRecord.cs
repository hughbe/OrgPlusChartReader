namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 5: a chunk of its own document (0x00AA), at most 65280 bytes. <see cref="OrgPlus5Document.Read(OrganizationChart)"/>
/// joins a file's chunks and decompresses them (docs/format/records/0x4023-embedded-document.md).
/// </summary>
public class EmbeddedDocumentDataRecord : OrganizationChartRecord
{
    public byte[] Data { get; set; }

    internal EmbeddedDocumentDataRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Data = bytes;
    }
}
