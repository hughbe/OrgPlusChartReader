namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 4: a chunk of a stored background (0x00A3), at most 65534 bytes. <see cref="Background.Read(IEnumerable{BackgroundDataRecord})"/> joins a
/// background section's chunks and decodes them (docs/format/records/0x4016-backgrounds.md).
/// </summary>
public partial class BackgroundDataRecord : OrganizationChartRecord
{
    public Memory<byte> Data { get => Payload; set => SetPayload(value.Span); }

    internal BackgroundDataRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
