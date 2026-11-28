namespace OrgPlusChartReader;

/// <summary>
/// Two measurements (0x0091), probably the size of the chart as an object embedded in another document. Only written
/// when the chart is saved for embedding. Microsoft Organization Chart never uses it, and drops it on an ordinary save.
/// </summary>
public class EmbeddedSizeRecord : OrganizationChartRecord
{
    public ushort Size { get; set; }

    public ushort Width { get; set; }

    public ushort Height { get; set; }

    internal EmbeddedSizeRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Size = ReadUInt16(0);
        Width = ReadUInt16(2);
        Height = ReadUInt16(4);
    }
}
