namespace OrgPlusChartReader;

public class TextRecord : OrganizationChartRecord
{
    /// <summary>The text, without the NUL it ends with. Setting it writes the text and a NUL.</summary>
    public string Value { get => ReadString(0, RecordSize); set => WriteStringToEnd(0, value, terminate: true); }

    internal TextRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
