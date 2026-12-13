using System.Text;

namespace OrgPlusChartReader;

/// <summary>How a text file's fields are separated. The program picks it by the file's extension (docs/format/text.md).</summary>
public enum OrgPlusTextSeparator
{
    /// <summary>A <c>.TXT</c> file: fields end at a comma, and a double quote quotes.</summary>
    Comma,

    /// <summary>A <c>.TAB</c> file: fields end at a tab, and quotes are ordinary characters.</summary>
    Tab,
}

/// <summary>
/// A text file as Microsoft Organization Chart's text importer reads it: records, one a line, of fields (docs/format/text.md).
/// </summary>
/// <remarks>
/// A record ends at a carriage return; line feeds are dropped, and a last line with no carriage return is not a record.
/// The first record sets the number of fields, and the records from the first with another number on are not read. A
/// record keeps its fields while their text, a byte each and one more at each field's end, fits in 3000 bytes. Fields are
/// kept as bytes in code page 1252, quotes taken out, and decoded when asked for.
/// </remarks>
public sealed class OrgPlusText
{
    /// <summary>The most columns the importer reads: a record's later fields are not read.</summary>
    public const int MaxColumns = 30;

    /// <summary>The bytes a record's fields may fill, counting one at each field's end.</summary>
    public const int RecordSize = 3000;

    private static readonly Encoding s_ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    // The fields' text, one after another, quotes and line feeds taken out.
    private readonly byte[] _text;

    // For record r and column c, at 2 * (r * ColumnCount + c): the start and length of its text in _text, or -1 and 0
    // for a field the record lost to the 3000-byte limit.
    private readonly int[] _fields;

    /// <summary>How the fields are separated.</summary>
    public OrgPlusTextSeparator Separator { get; }

    /// <summary>The number of fields of the first record, which every record read has.</summary>
    public int FieldCount { get; }

    /// <summary>The columns the importer reads: the fields of a record up to <see cref="MaxColumns"/>.</summary>
    public int ColumnCount => Math.Min(FieldCount, MaxColumns);

    /// <summary>The records read: those before <see cref="DifferentRecord"/>, or all.</summary>
    public int RecordCount { get; }

    /// <summary>The index of the first record with a number of fields other than the first's, or -1.</summary>
    public int DifferentRecord { get; }

    /// <summary>
    /// Whether a record after <see cref="DifferentRecord"/> has the first's number of fields again. The program then asks
    /// whether to import the records before <see cref="DifferentRecord"/>, and imports nothing if told no; otherwise it
    /// imports them without asking.
    /// </summary>
    public bool AsksBeforeImporting { get; }

    /// <summary>Reads a text file.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="InvalidDataException">The file has no record: no carriage return.</exception>
    public OrgPlusText(byte[] data, OrgPlusTextSeparator separator)
    {
        if (data == null)
        {
            throw new ArgumentNullException(nameof(data));
        }

        Separator = separator;
        bool comma = separator == OrgPlusTextSeparator.Comma;
        byte split = comma ? (byte)',' : (byte)'\t';
        _text = new byte[data.Length];
        int textLength = 0;

        // The table of fields is made once the first record gives its width, for as many records as there are lines.
        int lines = 0;
        for (int at = Array.IndexOf(data, (byte)'\r'); at >= 0; at = Array.IndexOf(data, (byte)'\r', at + 1))
        {
            lines++;
        }

        int[] fields = [];
        Span<int> record = stackalloc int[2 * MaxColumns];
        int records = 0, different = -1, fieldCount = 0;
        bool asks = false;
        int position = 0;
        while (true)
        {
            int end = Array.IndexOf(data, (byte)'\r', position);
            if (end < 0)
            {
                break;
            }

            // docs/format/text.md#records: a quote toggles quoting in a comma file; a field ends at the separator outside
            // quotes. The fields' bytes count against the record's 3000, one more at each field's end; when a byte of
            // text makes 3000 its field is lost, and when a field's end does, the fields after it.
            bool read = different < 0;
            int recordStart = textLength;
            bool quoted = false, stopped = !read, ended = false;
            int separators = 0, used = 0, columns = 0, start = textLength;
            for (int i = position; i < end; i++)
            {
                byte c = data[i];
                if (comma && c == (byte)'"')
                {
                    quoted = !quoted;
                }
                else if (c == split && !quoted)
                {
                    separators++;
                    if (!stopped)
                    {
                        used++;
                        if (columns < MaxColumns)
                        {
                            record[2 * columns] = start;
                            record[2 * columns + 1] = textLength - start;
                        }

                        columns++;
                        stopped = used == RecordSize;
                    }

                    start = textLength;
                    ended = false;
                }
                else if (c != (byte)'\n' && !stopped)
                {
                    used++;
                    if (c == 0)
                    {
                        ended = true; // the field's text ends at a NUL
                    }
                    else if (!ended)
                    {
                        _text[textLength++] = c;
                    }

                    stopped = used == RecordSize;
                }
            }

            if (!stopped)
            {
                if (columns < MaxColumns)
                {
                    record[2 * columns] = start;
                    record[2 * columns + 1] = textLength - start;
                }

                columns++;
            }

            int count = separators + 1;
            if (records == 0)
            {
                fieldCount = count;
            }
            else if (count != fieldCount)
            {
                different = different < 0 ? records : different;
            }
            else if (different >= 0)
            {
                asks = true;
            }

            if (read && different < 0)
            {
                int width = Math.Min(fieldCount, MaxColumns);
                if (records == 0)
                {
                    fields = new int[2 * lines * width];
                }

                int at = 2 * records * width;
                for (int column = 0; column < width; column++)
                {
                    fields[at + 2 * column] = column < columns ? record[2 * column] : -1;
                    fields[at + 2 * column + 1] = column < columns ? record[2 * column + 1] : 0;
                }
            }
            else
            {
                textLength = recordStart; // a record not read keeps nothing
            }

            records++;
            position = end + 1;
        }

        if (records == 0)
        {
            throw new InvalidDataException("Unable to open file. It has no data records.");
        }

        FieldCount = fieldCount;
        DifferentRecord = different;
        RecordCount = different < 0 ? records : different;
        AsksBeforeImporting = asks;
        _fields = fields;
    }

    /// <summary>The separator the program uses for a file: tabs for a <c>.TAB</c> file, commas for any other.</summary>
    public static OrgPlusTextSeparator SeparatorOf(string path) =>
        string.Equals(Path.GetExtension(path), ".tab", StringComparison.OrdinalIgnoreCase)
            ? OrgPlusTextSeparator.Tab
            : OrgPlusTextSeparator.Comma;

    /// <summary>Reads a text file, its separator picked by its extension.</summary>
    public static OrgPlusText Load(string path) => new(File.ReadAllBytes(path), SeparatorOf(path));

    /// <summary>Whether a record has a column: false when the 3000-byte limit lost it.</summary>
    public bool HasField(int record, int column) => _fields[Index(record, column)] >= 0;

    /// <summary>A field's text as bytes in code page 1252: empty for a field the record lost.</summary>
    public ReadOnlySpan<byte> GetFieldBytes(int record, int column)
    {
        int i = Index(record, column);
        return _fields[i] < 0 ? default : _text.AsSpan(_fields[i], _fields[i + 1]);
    }

    /// <summary>A field's text: empty for a field the record lost.</summary>
    public string GetField(int record, int column)
    {
        int i = Index(record, column);
        return _fields[i] < 0 ? "" : s_ansi.GetString(_text, _fields[i], _fields[i + 1]);
    }

    private int Index(int record, int column)
    {
        if ((uint)record >= (uint)RecordCount)
        {
            throw new ArgumentOutOfRangeException(nameof(record));
        }

        if ((uint)column >= (uint)ColumnCount)
        {
            throw new ArgumentOutOfRangeException(nameof(column));
        }

        return 2 * (record * ColumnCount + column);
    }
}
