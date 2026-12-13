namespace OrgPlusChartReader;

/// <summary>
/// The formula of a calculated field (0x0013), such as "@sum(sub,field 2)": a function applied to a field
/// over a set of boxes. See docs/format/records/0x0013-formula.md.
/// </summary>
public class FormulaRecord : OrganizationChartRecord
{
    /// <summary>
    /// A formula's function, numbered as Org Plus stores it and named as Org Plus for Windows 3.0's Formula dialog
    /// names it.
    /// </summary>
    public enum FormulaFunction : ushort
    {
        /// <summary><c>avg</c>.</summary>
        Average = 1,

        /// <summary><c>cnt</c>: every box in the scope, whatever its value.</summary>
        Count = 2,

        /// <summary><c>cmp</c>: the boxes whose value isn't zero.</summary>
        NonZeroCount = 3,

        /// <summary><c>fot</c>: the box's value divided by the sum over the scope.</summary>
        FractionOfTotal = 4,

        /// <summary><c>max</c>.</summary>
        Maximum = 5,

        /// <summary><c>min</c>.</summary>
        Minimum = 6,

        /// <summary><c>prd</c>.</summary>
        Product = 7,

        /// <summary><c>std</c>.</summary>
        StandardDeviation = 8,

        /// <summary><c>sum</c>.</summary>
        Total = 9,

        /// <summary><c>var</c>.</summary>
        Variance = 10,
    }

    /// <summary>The boxes a formula covers, numbered as Org Plus stores them and named as its dialog names them.</summary>
    public enum FormulaScope : ushort
    {
        /// <summary><c>ame</c>: every manager above the box.</summary>
        AllManagersExclusive = 0,

        /// <summary><c>ami</c>: every manager above the box, and the box.</summary>
        AllManagersInclusive = 1,

        /// <summary><c>brn</c>: the box's branch, the box included.</summary>
        BranchAndManager = 2,

        /// <summary><c>bre</c>: the box's branch without the box.</summary>
        BranchExcludingManager = 3,

        /// <summary><c>sib</c>: the boxes of the box's group.</summary>
        CoWorkers = 4,

        /// <summary><c>mgr</c>: the box's immediate manager.</summary>
        CurrentManager = 5,

        /// <summary><c>sub</c>: the box's direct subordinates.</summary>
        DirectSubordinates = 6,

        /// <summary><c>sui</c>: the box's direct subordinates and the box.</summary>
        DirectSubordinatesAndManager = 7,

        /// <summary><c>all</c>: every box.</summary>
        EntireChart = 8,

        /// <summary><c>lvl</c>: the boxes on the box's level.</summary>
        Level = 9,

        /// <summary><c>top</c>: the root group's boxes.</summary>
        TopOfChart = 10,
    }

    private static readonly string[] FunctionNames = { "avg", "cnt", "cmp", "fot", "max", "min", "prd", "std", "sum", "var" };

    private static readonly string[] ScopeNames = { "ame", "ami", "brn", "bre", "sib", "mgr", "sub", "sui", "all", "lvl", "top" };

    /// <summary>The length of the fixed part of the record (5), which is the offset of the formula text.</summary>
    public ushort HeaderSize { get; set; }

    /// <summary>0 when <see cref="Text"/> holds the formula; 2, 3 or 4 for three predefined formulas.</summary>
    public ushort PredefinedCode { get; set; }

    /// <summary>For a predefined formula, a field number; otherwise 0xFF.</summary>
    public byte PredefinedField { get; set; }

    /// <summary>The raw formula text, or null for a predefined formula.</summary>
    public string? Text { get; set; }

    /// <summary>The function, from the formula text or the predefined code; null when neither can be read.</summary>
    public FormulaFunction? Function { get; set; }

    /// <summary>The scope, from the formula text or the predefined code; null when neither can be read.</summary>
    public FormulaScope? Scope { get; set; }

    /// <summary>The number of the field the formula is applied to, when it could be read.</summary>
    public byte? FieldIndex { get; set; }

    internal FormulaRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        HeaderSize = ReadUInt16(0);
        PredefinedCode = ReadUInt16(2);
        PredefinedField = ReadByte(4);
        if (PredefinedCode != 0)
        {
            (Function, Scope) = PredefinedCode switch
            {
                2 => (FormulaFunction.Total, FormulaScope.BranchAndManager),
                3 => (FormulaFunction.Average, FormulaScope.BranchAndManager),
                4 => (FormulaFunction.Product, FormulaScope.AllManagersInclusive),
                _ => ((FormulaFunction?)null, (FormulaScope?)null),
            };
            if (Function != null)
            {
                FieldIndex = PredefinedField;
            }

            return;
        }

        // "@" function "(" scope "," 0x01 field ")"
        int length = 0;
        while (5 + length < Bytes.Length && Bytes[5 + length] != 0)
        {
            length++;
        }

        byte[] raw = Bytes.Skip(5).Take(length).ToArray();
        Text = new string(raw.Select(b => (char)b).ToArray());
        int open = Array.IndexOf(raw, (byte)'(');
        int comma = Array.IndexOf(raw, (byte)',');
        if (raw.Length >= 8 && raw[0] == '@' && open > 1 && comma > open && comma + 3 < raw.Length
            && raw[comma + 1] == 0x01 && raw[comma + 3] == ')')
        {
            int function = Array.IndexOf(FunctionNames, Text.Substring(1, open - 1).ToLowerInvariant());
            int scope = Array.IndexOf(ScopeNames, Text.Substring(open + 1, comma - open - 1).ToLowerInvariant());
            if (function >= 0 && scope >= 0)
            {
                Function = (FormulaFunction)(function + 1);
                Scope = (FormulaScope)scope;
                FieldIndex = raw[comma + 2];
            }
        }
    }
}
