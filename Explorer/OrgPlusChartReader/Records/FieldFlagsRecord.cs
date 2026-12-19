namespace OrgPlusChartReader;

/// <summary>
/// A box text field's flags (0x0099), written by the full Org Plus for amount fields. Ignored on read by
/// Microsoft Organization Chart.
/// </summary>
public class FieldFlagsRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    public FieldFlags Flags { get => (FieldFlags)ReadUInt16(2); set => WriteUInt16(2, (ushort)value); }

    internal FieldFlagsRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(4);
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
