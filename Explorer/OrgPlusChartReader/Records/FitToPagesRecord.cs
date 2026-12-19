namespace OrgPlusChartReader;

/// <summary>
/// Fit to pages when printing (0x009B): the chart is scaled to cover <see cref="PagesAcross"/> ×
/// <see cref="PagesDown"/> pages.
/// </summary>
public partial class FitToPagesRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Size { get; set; }

    [U16(2)]
    public partial bool Enabled { get; set; }

    /// <summary>The resulting scale, in thousandths; 0 for none.</summary>
    [U16(4)]
    public partial ushort Scale { get; set; }

    [U16(6)]
    public partial ushort PagesAcross { get; set; }

    [U16(8)]
    public partial ushort PagesDown { get; set; }

    internal FitToPagesRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
