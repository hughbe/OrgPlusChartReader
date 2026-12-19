namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 4: where a Link field's text leads (0x009D), such as an e-mail address or a web address. It follows the
/// field's <see cref="TextRecord"/> and a <see cref="LinkLengthRecord"/> in a box's text (docs/format/records/0x009d-0x009e-link.md).
/// </summary>
public class LinkRecord : OrganizationChartRecord
{
    public string Value { get => ReadNullTerminatedString(0, out _); set => WriteNullTerminatedString(0, value); }

    internal LinkRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
