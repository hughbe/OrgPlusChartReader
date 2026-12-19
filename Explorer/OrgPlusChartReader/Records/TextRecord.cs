namespace OrgPlusChartReader;

public partial class TextRecord : OrganizationChartRecord
{
    /// <summary>The text, without the NUL it ends with. Setting it writes the text and a NUL.</summary>
    [TextToEnd(0)]
    public partial string Value { get; set; }

    internal TextRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
