namespace OrgPlusChartReader;

/// <summary>
/// The size a host document gave the chart as an embedded object (0x0091): the extent from IOleObject::SetExtent,
/// converted from HIMETRIC to view units. Only written when the chart is saved into the host. Microsoft Organization
/// Chart never uses it on read, and drops it on an ordinary save.
/// </summary>
public partial class EmbeddedSizeRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Size { get; set; }

    [U16(2)]
    public partial ushort Width { get; set; }

    [U16(4)]
    public partial ushort Height { get; set; }

    internal EmbeddedSizeRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
