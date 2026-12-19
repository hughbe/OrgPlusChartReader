namespace OrgPlusChartReader;

/// <summary>
/// The numeric value of a field (0x0070), written only when the field's text parses as a number.
/// </summary>
public partial class NumericValueRecord : OrganizationChartRecord
{
    [F64(0)]
    public partial double Value { get; set; }

    internal NumericValueRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
