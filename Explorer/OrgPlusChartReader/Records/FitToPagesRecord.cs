namespace OrgPlusChartReader;

/// <summary>
/// Fit to pages when printing (0x009B): the chart is scaled to cover <see cref="PagesAcross"/> ×
/// <see cref="PagesDown"/> pages.
/// </summary>
public class FitToPagesRecord : OrganizationChartRecord
{
    public ushort Size { get; set; }

    public bool Enabled { get; set; }

    /// <summary>The resulting scale, in thousandths; 0 for none.</summary>
    public ushort Scale { get; set; }

    public ushort PagesAcross { get; set; }

    public ushort PagesDown { get; set; }

    internal FitToPagesRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Size = ReadUInt16(0);
        Enabled = ReadUInt16(2) != 0;
        Scale = ReadUInt16(4);
        PagesAcross = ReadUInt16(6);
        PagesDown = ReadUInt16(8);
    }
}
