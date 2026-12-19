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
    public ushort HeaderSize { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>0 when <see cref="Text"/> holds the formula; 2, 3 or 4 for three predefined formulas.</summary>
    public ushort PredefinedCode { get => ReadUInt16(2); set => WriteUInt16(2, value); }

    /// <summary>For a predefined formula, a field number; otherwise 0xFF.</summary>
    public byte PredefinedField { get => ReadByte(4); set => WriteByte(4, value); }

    /// <summary>The raw formula text, or null for a predefined formula.</summary>
    public string? Text
    {
        get => PredefinedCode != 0 ? null : ReadNullTerminatedString(5, out _);
        set => WriteNullTerminatedString(5, value ?? "");
    }

    /// <summary>The function, from the formula text or the predefined code; null when neither can be read.</summary>
    public FormulaFunction? Function => Parse().Function;

    /// <summary>The scope, from the formula text or the predefined code; null when neither can be read.</summary>
    public FormulaScope? Scope => Parse().Scope;

    /// <summary>The number of the field the formula is applied to, when it could be read.</summary>
    public byte? FieldIndex => Parse().Field;

    internal FormulaRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(5);
    }

    // The function, scope and field of a predefined code, or of a text formula of the form
    // "@" function "(" scope "," 0x01 field ")".
    private (FormulaFunction? Function, FormulaScope? Scope, byte? Field) Parse()
    {
        if (PredefinedCode != 0)
        {
            return PredefinedCode switch
            {
                2 => (FormulaFunction.Total, FormulaScope.BranchAndManager, PredefinedField),
                3 => (FormulaFunction.Average, FormulaScope.BranchAndManager, PredefinedField),
                4 => (FormulaFunction.Product, FormulaScope.AllManagersInclusive, PredefinedField),
                _ => (null, null, null),
            };
        }

        var raw = PayloadSpan[5..];
        int end = raw.IndexOf((byte)0);
        raw = end < 0 ? raw : raw[..end];
        int open = raw.IndexOf((byte)'(');
        int comma = raw.IndexOf((byte)',');
        if (raw.Length >= 8 && raw[0] == '@' && open > 1 && comma > open && comma + 3 < raw.Length
            && raw[comma + 1] == 0x01 && raw[comma + 3] == ')')
        {
            int function = Array.IndexOf(FunctionNames, Lower(raw[1..open]));
            int scope = Array.IndexOf(ScopeNames, Lower(raw[(open + 1)..comma]));
            if (function >= 0 && scope >= 0)
            {
                return ((FormulaFunction)(function + 1), (FormulaScope)scope, raw[comma + 2]);
            }
        }

        return (null, null, null);

        static string Lower(ReadOnlySpan<byte> name) => string.Create(name.Length, name.ToArray(), static (chars, bytes) =>
        {
            for (int i = 0; i < bytes.Length; i++)
            {
                chars[i] = char.ToLowerInvariant((char)bytes[i]);
            }
        });
    }
}
