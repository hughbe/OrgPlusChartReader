namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 5: a chunk of its own document (0x00AA), at most 65280 bytes. <see cref="OrgPlus5Document.Read(OrganizationChart)"/>
/// joins a file's chunks and decompresses them (docs/format/records/0x4023-embedded-document.md).
/// </summary>
public partial class EmbeddedDocumentDataRecord : OrganizationChartRecord
{
    public Memory<byte> Data { get => Payload; set => SetPayload(value.Span); }

    internal EmbeddedDocumentDataRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
