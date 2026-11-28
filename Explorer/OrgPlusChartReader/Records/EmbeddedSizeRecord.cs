namespace OrgPlusChartReader;

/// <summary>
/// The size a host document gave the chart as an embedded object (0x0091): the extent from IOleObject::SetExtent,
/// converted from HIMETRIC to view units. Only written when the chart is saved into the host. Microsoft Organization
/// Chart never uses it on read, and drops it on an ordinary save.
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
