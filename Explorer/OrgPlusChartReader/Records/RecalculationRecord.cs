namespace OrgPlusChartReader;

/// <summary>
/// Whether formulas are recalculated automatically (0x0098). Microsoft Organization Chart always writes
/// "not automatic" (1), and can't keep the setting: it turns automatic recalculation off when it opens a chart.
/// </summary>
public partial class RecalculationRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Size { get; set; }

    /// <summary>True when the stored value is 0: every formula is recalculated after each edit.</summary>
    [U16(2, TrueWhen = 0)]
    public partial bool Automatic { get; set; }

    internal RecalculationRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
