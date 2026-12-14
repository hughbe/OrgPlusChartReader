namespace OrgPlusChartReader;

/// <summary>
/// Preserved object 0 (0x1000, or OrgPlus 4's 0x2000): the order in which the Amounts feature calculates its formula
/// fields, which every chart OrgPlus 4 saves carries (docs/format/records/0x1000-preserved.md). Org Plus for Windows 3.0
/// writes it with 16-bit values, OrgPlus 4 with 32-bit ones.
/// </summary>
public class FormulaOrderRecord : OrganizationChartRecord
{
    /// <summary>The program's limit of fields, and so of each list's length.</summary>
    public const int FieldCount = 30;

    /// <summary>The object's handle in memory when it was saved: it means nothing in a file.</summary>
    public uint Handle { get; set; }

    /// <summary>The formula fields' numbers in the order they are calculated; −1 for an unused place.</summary>
    public int[] CalculationOrder { get; set; }

    /// <summary>
    /// For each field, the formula fields that depend on it, directly or through other formulas, in calculation order;
    /// −1 ends a list.
    /// </summary>
    public int[][] Dependents { get; set; }

    /// <summary>Whether there is no order, so that nothing is calculated.</summary>
    public bool IsEmpty { get; set; }

    /// <summary>Whether the values are 32-bit, as OrgPlus 4 writes them; Org Plus for Windows 3.0's are 16-bit.</summary>
    public bool Is32Bit { get; }

    internal static bool Fits(int length) => length == Length(2) || length == Length(4);

    private static int Length(int size) => size * (2 + FieldCount + FieldCount * FieldCount);

    internal FormulaOrderRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Is32Bit = bytes.Length == Length(4);
        int size = Is32Bit ? 4 : 2;
        int Value(int index) => Is32Bit ? ReadInt32(index * size) : ReadInt16(index * size);
        Handle = Is32Bit ? ReadUInt32(0) : ReadUInt16(0);
        CalculationOrder = new int[FieldCount];
        for (int i = 0; i < FieldCount; i++)
        {
            CalculationOrder[i] = Value(1 + i);
        }

        Dependents = new int[FieldCount][];
        for (int i = 0; i < FieldCount; i++)
        {
            Dependents[i] = new int[FieldCount];
            for (int j = 0; j < FieldCount; j++)
            {
                Dependents[i][j] = Value(1 + FieldCount + i * FieldCount + j);
            }
        }

        IsEmpty = Value(1 + FieldCount + FieldCount * FieldCount) != 0;
    }
}
