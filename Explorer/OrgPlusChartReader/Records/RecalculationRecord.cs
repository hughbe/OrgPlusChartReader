namespace OrgPlusChartReader;

/// <summary>
/// Whether formulas are recalculated automatically (0x0098). Microsoft Organization Chart always writes
/// "not automatic" (1), and can't keep the setting: it turns automatic recalculation off when it opens a chart.
/// </summary>
public class RecalculationRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>True when the stored value is 0: every formula is recalculated after each edit.</summary>
    public bool Automatic { get => ReadUInt16(2) == 0; set { if (value != Automatic) WriteUInt16(2, value ? (ushort)0 : (ushort)1); } }

    internal RecalculationRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(4);
    }
}
