using System.Buffers.Binary;
using System.Text;

namespace OrgPlusChartReader;

/// <summary>
/// A report that OrgPlus 5 keeps in a chart it saves in OrgPlus 4's format (docs/format/records/0x4022-reports.md).
/// Fields are given by their index in the chart.
/// </summary>
public sealed class OrgPlus5Report
{
    /// <summary>The report's name.</summary>
    public string Name { get; }

    /// <summary>The fields the report is grouped by, outermost first.</summary>
    public IReadOnlyList<ReportGroup> Groups { get; }

    /// <summary>The fields it shows.</summary>
    public IReadOnlyList<ReportField> Columns { get; }

    /// <summary>The fields it is sorted by.</summary>
    public IReadOnlyList<ReportSort> SortedBy { get; }

    /// <summary>The condition a box must meet to be in the report, or null for every box.</summary>
    public ReportCondition? Filter { get; }

    /// <summary>The totals and other summaries: one entry for each group, and one for the whole report.</summary>
    public IReadOnlyList<ReportSummary> Summaries { get; }

    /// <summary>The text styles of four other parts of the report.</summary>
    public IReadOnlyList<ReportTextStyle?> Styles { get; }

    private const uint Signature = 0xFD0100FD;
    private const uint ReportSignature = 0xFE0106FE;

    /// <summary>Reads the reports of a chart: the joined 0x00A7 data of its reports section. A chart without any gives none.</summary>
    /// <exception cref="InvalidDataException">The data is damaged.</exception>
    public static IReadOnlyList<OrgPlus5Report> Read(OrganizationChart chart)
    {
        ArgumentNullException.ThrowIfNull(chart);
        var data = chart.EnumerateRecords().OfType<ReportsDataRecord>().SelectMany(record => record.Data.ToArray()).ToArray();
        return data.Length == 0 ? [] : Read(data);
    }

    /// <summary>Reads reports from their joined data.</summary>
    /// <exception cref="InvalidDataException">The data is damaged.</exception>
    public static IReadOnlyList<OrgPlus5Report> Read(ReadOnlySpan<byte> data)
    {
        var reader = new Reader(data);
        if (reader.UInt32() != Signature)
        {
            throw new InvalidDataException("The data isn't a chart's reports.");
        }

        var reports = new OrgPlus5Report[reader.Count(4)];
        for (int i = 0; i < reports.Length; i++)
        {
            reports[i] = new OrgPlus5Report(new Reader(reader.Bytes(reader.Int32())));
        }

        return reports;
    }

    private OrgPlus5Report(Reader reader)
    {
        uint signature = reader.UInt32();
        if (signature != ReportSignature)
        {
            throw new InvalidDataException($"The report is of version 0x{signature:X8}, not 0x{ReportSignature:X8}.");
        }

        Name = Encoding.Latin1.GetString(reader.Bytes(reader.Int32()));

        var groups = new ReportGroup[reader.Count(9)];
        for (int i = 0; i < groups.Length; i++)
        {
            groups[i] = new ReportGroup(reader.Int32(), reader.Style(), reader.Int32());
        }

        var columns = new ReportField[reader.Count(5)];
        for (int i = 0; i < columns.Length; i++)
        {
            columns[i] = new ReportField(reader.Int32(), reader.Style());
        }

        var sorts = new ReportSort[reader.Count(5)];
        for (int i = 0; i < sorts.Length; i++)
        {
            bool flag = reader.Boolean();
            sorts[i] = new ReportSort(reader.Int32(), flag);
        }

        Groups = groups;
        Columns = columns;
        SortedBy = sorts;
        Filter = reader.Condition(0);

        var summaries = new ReportSummary[reader.Count(4)];
        for (int i = 0; i < summaries.Length; i++)
        {
            int field = reader.Int32();
            var kinds = new List<ReportSummaryLine>();
            for (int kind = 0; kind < 5; kind++)
            {
                var fields = new int[reader.Count(4)];
                for (int j = 0; j < fields.Length; j++)
                {
                    fields[j] = reader.Int32();
                }

                var style = reader.Style();
                if (fields.Length != 0)
                {
                    kinds.Add(new ReportSummaryLine((ReportSummaryKind)kind, fields, style));
                }
            }

            summaries[i] = new ReportSummary(field == -1 ? null : field, kinds);
        }

        Summaries = summaries;
        reader.Bytes(2);
        Styles = [reader.Style(), reader.Style(), reader.Style(), reader.Style()];
        reader.Bytes(1);
    }

    private ref struct Reader(ReadOnlySpan<byte> data)
    {
        private ReadOnlySpan<byte> _data = data;

        public ReadOnlySpan<byte> Bytes(int count)
        {
            if ((uint)count > (uint)_data.Length)
            {
                throw new InvalidDataException("The reports end inside a value.");
            }

            var bytes = _data[..count];
            _data = _data[count..];
            return bytes;
        }

        public int Int32() => BinaryPrimitives.ReadInt32LittleEndian(Bytes(4));

        public uint UInt32() => BinaryPrimitives.ReadUInt32LittleEndian(Bytes(4));

        public bool Boolean() => Bytes(1)[0] != 0;

        /// <summary>A count of items of at least <paramref name="size"/> bytes each, checked against what is left.</summary>
        public int Count(int size)
        {
            int count = Int32();
            return (uint)count <= (uint)(_data.Length / size)
                ? count
                : throw new InvalidDataException($"The reports give {count} items, but {_data.Length} bytes are left.");
        }

        /// <summary>A byte that is 0 before a text style and 1 when there is none; then a LOGFONTA and two colours.</summary>
        public ReportTextStyle? Style()
        {
            if (Boolean())
            {
                return null;
            }

            var font = Bytes(60);
            var face = font[28..];
            int end = face.IndexOf((byte)0);
            int color = Int32();
            Bytes(4);
            return new ReportTextStyle(
                Encoding.Latin1.GetString(end < 0 ? face : face[..end]),
                BinaryPrimitives.ReadInt32LittleEndian(font),
                BinaryPrimitives.ReadInt32LittleEndian(font[16..]),
                font[20] != 0,
                font[21] != 0,
                font[22] != 0,
                System.Drawing.Color.FromArgb(color & 0xFF, color >> 8 & 0xFF, color >> 16 & 0xFF));
        }

        public ReportCondition? Condition(int depth)
        {
            // Each level is a call, so damaged data could otherwise use up the stack.
            if (depth > 500)
            {
                throw new InvalidDataException("The report's condition is nested too deeply.");
            }

            var kind = (ReportConditionKind)Int32();
            switch (kind)
            {
                case 0:
                    return null;
                case ReportConditionKind.Logical or ReportConditionKind.Comparison:
                    int operation = Int32();
                    return new ReportCondition(kind, operation, null, null, [Condition(depth + 1), Condition(depth + 1)]);
                case ReportConditionKind.Not:
                    return new ReportCondition(kind, 0, null, null, [Condition(depth + 1)]);
                case ReportConditionKind.Field:
                    return new ReportCondition(kind, 0, Int32(), null, []);
                case ReportConditionKind.Constant:
                    return new ReportCondition(kind, 0, null, Constant(), []);
                case ReportConditionKind.IsHidden:
                    bool hidden = Boolean();
                    return new ReportCondition(kind, 0, Int32(), hidden, []);
                default:
                    throw new InvalidDataException($"The report's condition has a node of kind {(int)kind}.");
            }
        }

        // An OLE variant's type and its value.
        private object Constant()
        {
            ushort type = BinaryPrimitives.ReadUInt16LittleEndian(Bytes(2));
            switch (type)
            {
                case 5:
                    return BinaryPrimitives.ReadDoubleLittleEndian(Bytes(8));
                case 11:
                    return Boolean();
                case 8:
                    int length = 0;
                    while (length + 1 < _data.Length && (_data[length] | _data[length + 1]) != 0)
                    {
                        length += 2;
                    }

                    string text = Encoding.Unicode.GetString(Bytes(length));
                    Bytes(2);
                    return text;
                default:
                    throw new InvalidDataException($"The report's condition has a constant of type {type}.");
            }
        }
    }
}

/// <summary>A field a report is grouped by. <paramref name="Option"/> is 0, 1 or 2; what they choose isn't known.</summary>
public sealed record ReportGroup(int Field, ReportTextStyle? Style, int Option);

/// <summary>A field a report shows.</summary>
public sealed record ReportField(int Field, ReportTextStyle? Style);

/// <summary>A field a report is sorted by. Which direction <paramref name="Flag"/> stands for isn't known.</summary>
public sealed record ReportSort(int Field, bool Flag);

/// <summary>The summaries of a group, or of the whole report when <paramref name="GroupField"/> is null.</summary>
public sealed record ReportSummary(int? GroupField, IReadOnlyList<ReportSummaryLine> Lines);

/// <summary>One kind of summary, and the fields it is worked out for.</summary>
public sealed record ReportSummaryLine(ReportSummaryKind Kind, IReadOnlyList<int> Fields, ReportTextStyle? Style);

/// <summary>The text of part of a report. <paramref name="Height"/> is a Windows font height.</summary>
public sealed record ReportTextStyle(
    string FaceName, int Height, int Weight, bool Italic, bool Underline, bool Strikeout, System.Drawing.Color Color);

/// <summary>
/// A condition, as a tree: <paramref name="Operation"/> is a logical or comparison operator's number,
/// <paramref name="Field"/> the field it is about and <paramref name="Value"/> a constant (text, a number or a truth value).
/// </summary>
public sealed record ReportCondition(
    ReportConditionKind Kind, int Operation, int? Field, object? Value, IReadOnlyList<ReportCondition?> Operands);

/// <summary>What a node of a <see cref="ReportCondition"/> is.</summary>
public enum ReportConditionKind
{
    /// <summary>Two conditions joined by a logical operator.</summary>
    Logical = 1,

    /// <summary>The opposite of a condition.</summary>
    Not = 2,

    /// <summary>Two values compared.</summary>
    Comparison = 3,

    /// <summary>A field's value.</summary>
    Field = 4,

    /// <summary>A constant.</summary>
    Constant = 5,

    /// <summary>Whether a field is hidden.</summary>
    IsHidden = 6,
}

/// <summary>What a report works out for a field.</summary>
public enum ReportSummaryKind
{
    /// <summary>The total.</summary>
    Total = 0,

    /// <summary>The average.</summary>
    Average = 1,

    /// <summary>The smallest value.</summary>
    Minimum = 2,

    /// <summary>The largest value.</summary>
    Maximum = 3,
}
