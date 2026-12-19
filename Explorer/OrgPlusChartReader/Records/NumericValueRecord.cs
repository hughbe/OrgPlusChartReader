namespace OrgPlusChartReader;

/// <summary>
/// The numeric value of a field (0x0070), written only when the field's text parses as a number.
/// </summary>
public class NumericValueRecord : OrganizationChartRecord
{
    public double Value { get => ReadDouble(0); set => WriteDouble(0, value); }

    internal NumericValueRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(8);
    }
}
