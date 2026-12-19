namespace OrgPlusChartReader;

/// <summary>
/// Fit to pages when printing (0x009B): the chart is scaled to cover <see cref="PagesAcross"/> ×
/// <see cref="PagesDown"/> pages.
/// </summary>
public class FitToPagesRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    public bool Enabled { get => ReadUInt16(2) != 0; set { if (value != Enabled) WriteUInt16(2, value ? (ushort)1 : (ushort)0); } }

    /// <summary>The resulting scale, in thousandths; 0 for none.</summary>
    public ushort Scale { get => ReadUInt16(4); set => WriteUInt16(4, value); }

    public ushort PagesAcross { get => ReadUInt16(6); set => WriteUInt16(6, value); }

    public ushort PagesDown { get => ReadUInt16(8); set => WriteUInt16(8, value); }

    internal FitToPagesRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(10);
    }
}
