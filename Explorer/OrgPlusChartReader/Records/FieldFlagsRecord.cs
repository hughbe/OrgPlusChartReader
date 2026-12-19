namespace OrgPlusChartReader;

/// <summary>
/// A box text field's flags (0x0099), written by the full Org Plus for amount fields. Ignored on read by
/// Microsoft Organization Chart.
/// </summary>
public partial class FieldFlagsRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Size { get; set; }

    [U16(2)]
    public partial FieldFlags Flags { get; set; }

    internal FieldFlagsRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }

    [Flags]
    public enum FieldFlags : ushort
    {
        None = 0,

        /// <summary>The text isn't a valid number.</summary>
        NotANumber = 0x01,

        /// <summary>The field's amount counts in calculations.</summary>
        CountsInCalculations = 0x02,

        /// <summary>The field has a formula.</summary>
        HasFormula = 0x20,
    }
}
