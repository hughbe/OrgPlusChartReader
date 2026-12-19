namespace OrgPlusChartReader;

/// <summary>
/// The size a host document gave the chart as an embedded object (0x0091): the extent from IOleObject::SetExtent,
/// converted from HIMETRIC to view units. Only written when the chart is saved into the host. Microsoft Organization
/// Chart never uses it on read, and drops it on an ordinary save.
/// </summary>
public class EmbeddedSizeRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    public ushort Width { get => ReadUInt16(2); set => WriteUInt16(2, value); }

    public ushort Height { get => ReadUInt16(4); set => WriteUInt16(4, value); }

    internal EmbeddedSizeRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(6);
    }
}
