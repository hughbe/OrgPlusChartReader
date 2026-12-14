namespace OrgPlusChartReader;

/// <summary>
/// The order in which Org Plus works out a chart's formulas (0x1000, the first preserved record, or OrgPlus 4's
/// 0x2000): Org Plus's class 0x6F object 0, written as it stands. Org Plus for Windows 3.0 writes its values as 16
/// bits, OrgPlus 4 as 32. Microsoft's edition skips it. See docs/format/records/0x1000-preserved.md.
/// </summary>
public class CalculationOrderRecord : OrganizationChartRecord
{
    /// <summary>The number of fields a chart can have, and so of order slots and dependency rows.</summary>
    public const int FieldCount = 30;

    /// <summary>The object's memory handle when it was saved: meaningless in a file.</summary>
    public uint Handle { get; set; }

    /// <summary>Whether the values are 32-bit, as OrgPlus 4 writes them; Org Plus for Windows 3.0's are 16-bit.</summary>
    public bool Is32Bit { get; }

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

    /// <summary>Whether a record of this length holds the object, in either program's value size.</summary>
    internal static bool Fits(int length) => length == Length(2) || length == Length(4);

    private static int Length(int size) => size * (2 + FieldCount + FieldCount * FieldCount);

    private readonly int _size;

    internal CalculationOrderRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Is32Bit = bytes.Length == Length(4);
        _size = Is32Bit ? 4 : 2;
        Handle = Is32Bit ? ReadUInt32(0) : ReadUInt16(0);
        Order = ReadList(1);
        var dependants = new IReadOnlyList<ushort>[FieldCount];
        for (int field = 0; field < FieldCount; field++)
        {
            dependants[field] = ReadList(1 + FieldCount + FieldCount * field);
        }

        Dependants = dependants;
        HasOrder = Value(1 + FieldCount + FieldCount * FieldCount) == 0;
    }

    private uint Value(int index) => _size == 4 ? ReadUInt32(index * 4) : ReadUInt16(index * 2);

    // A list ends at its first unused slot, all ones in either size.
    private List<ushort> ReadList(int index)
    {
        uint unused = _size == 4 ? uint.MaxValue : ushort.MaxValue;
        var values = new List<ushort>();
        for (int i = 0; i < FieldCount; i++)
        {
            uint value = Value(index + i);
            if (value == unused)
            {
                break;
            }

            values.Add((ushort)value);
        }

        return values;
    }
}
