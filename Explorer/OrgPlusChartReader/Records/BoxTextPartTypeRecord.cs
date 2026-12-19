namespace OrgPlusChartReader;

/// <summary>
/// A field's kind (0x0012), which the program calls its label type (docs/format/records/0x0010-0x0012-field-definitions.md).
/// </summary>
public class BoxTextPartTypeRecord : OrganizationChartRecord
{
    public BoxTextPartType Type { get => (BoxTextPartType)ReadUInt16(0); set => WriteUInt16(0, (ushort)value); }

    internal BoxTextPartTypeRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(2);
    }

    public enum BoxTextPartType : ushort
    {
        /// <summary>A person's name, laid out by a name format.</summary>
        Name = 1,

        /// <summary>An ordinary text field.</summary>
        Text = 2,

        /// <summary>A number with a number format, which can be calculated. Org Plus only.</summary>
        Amount = 3,

        /// <summary>A picture.</summary>
        Picture = 4,

        /// <summary>
        /// OrgPlus 4: a link, such as an e-mail or web address. The box's text is the link's title, and
        /// <see cref="LinkRecord"/> holds where it leads.
        /// </summary>
        Link = 6,
    }
}
