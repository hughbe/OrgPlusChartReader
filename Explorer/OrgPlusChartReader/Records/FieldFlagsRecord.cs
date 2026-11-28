namespace OrgPlusChartReader;

/// <summary>
/// A box text field's flags (0x0099), written by the full Org Plus for amount fields. Ignored on read by
/// Microsoft Organization Chart.
/// </summary>
public class FieldFlagsRecord : OrganizationChartRecord
{
    public ushort Size { get; set; }

    public FieldFlags Flags { get; set; }

    internal FieldFlagsRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Size = ReadUInt16(0);
        Flags = (FieldFlags)ReadUInt16(2);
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
