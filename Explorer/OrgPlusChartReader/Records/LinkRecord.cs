namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 4: where a Link field's text leads (0x009D), such as an e-mail address or a web address. It follows the
/// field's <see cref="TextRecord"/> and a <see cref="LinkLengthRecord"/> in a box's text (docs/format/records/0x009d-0x009e-link.md).
/// </summary>
public class LinkRecord : OrganizationChartRecord
{
    public string Value { get; set; }

    internal LinkRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Value = ReadNullTerminatedString(0, out _);
    }
}
