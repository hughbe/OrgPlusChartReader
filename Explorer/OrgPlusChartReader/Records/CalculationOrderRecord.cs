namespace OrgPlusChartReader;

/// <summary>
/// The order in which Org Plus works out a chart's formulas (0x1000, the first preserved record): Org Plus's class
/// 0x6F object 0, written as it stands. Microsoft's edition skips it. See docs/format/records/0x1000-preserved.md.
/// </summary>
public class CalculationOrderRecord : OrganizationChartRecord
{
    /// <summary>The number of fields a chart can have, and so of order slots and dependency rows.</summary>
    public const int FieldCount = 30;

    private const ushort Unused = 0xFFFF;

    /// <summary>The object's memory handle when it was saved: meaningless in a file.</summary>
    public ushort Handle { get; set; }

    /// <summary>The fields with formulas, in the order they are worked out.</summary>
    public IReadOnlyList<ushort> Order { get; set; }

    /// <summary>
    /// For each field number, the calculated fields whose formulas depend on it, directly or through other formulas.
    /// </summary>
    public IReadOnlyList<IReadOnlyList<ushort>> Dependants { get; set; }

    /// <summary>
    /// Whether the order is worked out. False when no field has a formula, or after a circular reference: Org Plus
    /// then works it out again before it recalculates.
    /// </summary>
    public bool HasOrder { get; set; }

    internal CalculationOrderRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Handle = ReadUInt16(0);
        Order = ReadList(2);
        var dependants = new IReadOnlyList<ushort>[FieldCount];
        for (int field = 0; field < FieldCount; field++)
        {
            dependants[field] = ReadList(2 + 2 * FieldCount + 2 * FieldCount * field);
        }

        Dependants = dependants;
        HasOrder = ReadUInt16(2 + 2 * FieldCount + 2 * FieldCount * FieldCount) == 0;
    }

    private List<ushort> ReadList(int offset)
    {
        var values = new List<ushort>();
        for (int i = 0; i < FieldCount && offset + 2 * i + 2 <= Bytes.Length; i++)
        {
            ushort value = ReadUInt16(offset + 2 * i);
            if (value == Unused)
            {
                break;
            }

            values.Add(value);
        }

        return values;
    }
}
