namespace OrgPlusChartReader;

/// <summary>
/// Whether formulas are recalculated automatically (0x0098). Microsoft Organization Chart always writes
/// "not automatic" (1), and can't keep the setting: it turns automatic recalculation off when it opens a chart.
/// </summary>
public class RecalculationRecord : OrganizationChartRecord
{
    public ushort Size { get; set; }

    /// <summary>True when the stored value is 0: every formula is recalculated after each edit.</summary>
    public bool Automatic { get; set; }

    internal RecalculationRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Size = ReadUInt16(0);
        Automatic = ReadUInt16(2) == 0;
    }
}
