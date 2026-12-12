using System.Text;

namespace OrgPlusChartReader;

/// <summary>
/// A chart in Org Plus's older <c>.ORG</c> format, which Microsoft Organization Chart imports (docs/format/org.md).
/// </summary>
/// <remarks>
/// The file is a list of NUL-terminated strings: <c>ORG</c>, the version, the header items 3 to 0xBF, any further strings
/// up to an empty one, then the records, 39 strings each. Strings are kept as bytes and decoded (code page 437) when asked
/// for, so reading a file allocates little beyond the file itself.
/// </remarks>
public sealed class OrgPlusChart
{
    /// <summary>The first header item: items 1 and 2 are <c>ORG</c> and the version.</summary>
    public const int FirstItem = 3;

    /// <summary>The last header item.</summary>
    public const int LastItem = 0xBF;

    /// <summary>The number of strings in a record.</summary>
    public const int FieldsPerRecord = 39;

    private static readonly Encoding s_oem = CodePagesEncodingProvider.Instance.GetEncoding(437)!;

    private readonly byte[] _data;

    // _items[n] is the offset of item n's string, or -1 if the file has no such item (version 300 lacks some).
    private readonly int[] _items = new int[LastItem + 1];

    // The offset of every string from the first record's first field on, then the end of the data.
    private readonly int[] _recordStrings;

    /// <summary>
    /// The version, as the file gives it: "300", "400" or "499". Version 300 has no items 0x6A–0x7A or 0xAE–0xBF.
    /// </summary>
    public string Version { get; }

    /// <summary>The records, one per box, in file order.</summary>
    public IReadOnlyList<OrgPlusRecord> Records { get; }

    /// <summary>Reads a chart from a stream, from its current position to its end.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="InvalidDataException">The data is not a <c>.ORG</c> chart.</exception>
    public OrgPlusChart(Stream stream) : this(ReadAll(stream))
    {
    }

    /// <summary>Reads a chart from a byte array, which it keeps.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="InvalidDataException">The data is not a <c>.ORG</c> chart.</exception>
    public OrgPlusChart(byte[] data)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));

        // docs/format/org.md#the-header: "ORG", matched in any case, then 300, 400 or 499.
        int position = 0;
        int signature = NextString(ref position);
        if (signature < 0 || !IsSignature(signature, position - 1))
        {
            throw new InvalidDataException("Not a .ORG chart: it does not start with ORG.");
        }

        int version = NextString(ref position);
        Version = version < 0 ? "" : Decode(version, position - 1);
        if (Version != "300" && Version != "400" && Version != "499")
        {
            throw new InvalidDataException($"Unsupported .ORG version '{Version}': the program reads 300, 400 and 499.");
        }

        for (int n = 0; n < _items.Length; n++)
        {
            _items[n] = -1;
        }

        bool is300 = Version == "300";
        for (int n = FirstItem; n <= LastItem; n++)
        {
            if (is300 && n is >= 0x6A and <= 0x7A)
            {
                continue;
            }

            if (is300 && n >= 0xAE)
            {
                break;
            }

            int start = NextString(ref position);
            if (start < 0)
            {
                break;
            }

            _items[n] = start;
        }

        // Strings after the last item are skipped up to an empty one; the records start after it.
        while (true)
        {
            int start = NextString(ref position);
            if (start < 0 || position - 1 == start)
            {
                break;
            }
        }

        var strings = new List<int>();
        while (position < _data.Length)
        {
            strings.Add(NextString(ref position));
        }

        strings.Add(_data.Length);
        _recordStrings = strings.ToArray();

        // A record starts at every 39th string that is not at the end of the file; a short last record reads as empty fields.
        int count = (_recordStrings.Length - 1 + FieldsPerRecord - 1) / FieldsPerRecord;
        var records = new OrgPlusRecord[count];
        for (int i = 0; i < count; i++)
        {
            records[i] = new OrgPlusRecord(this, i * FieldsPerRecord);
        }

        Records = records;
    }

    /// <summary>Whether the file holds header item <paramref name="number"/>. Version 300 lacks items 0x6A–0x7A and 0xAE–0xBF.</summary>
    public bool HasItem(int number) => number is >= FirstItem and <= LastItem && _items[number] >= 0;

    /// <summary>Header item <paramref name="number"/> (3 to 0xBF), or "" if the file has no such item.</summary>
    public string GetItem(int number)
    {
        if (!HasItem(number))
        {
            return "";
        }

        int start = _items[number];
        return Decode(start, End(start));
    }

    /// <summary>Header item <paramref name="number"/> read as a number, as the program reads it (C <c>atoi</c>); 0 if absent.</summary>
    public int GetItemNumber(int number) => HasItem(number) ? ParseInt(_items[number]) : 0;

    /// <summary>
    /// The 18 field names: fields 0–11 from items 0xB4–0xBF and fields 12–17 from items 0xA1–0xA6, with the program's
    /// angle brackets taken off. The program calls a nameless field that has text "Untitled" and a character
    /// (docs/format/org.md#field-names).
    /// </summary>
    public string GetFieldName(int field)
    {
        if (field is < 0 or > 17)
        {
            throw new ArgumentOutOfRangeException(nameof(field));
        }

        int number = field < 12 ? 0xB4 + field : 0xA1 + field - 12;
        string name = GetItem(number);
        // docs/format/org.md#field-names: the program skips '<' and '>' and keeps 10 characters.
        var builder = new StringBuilder(name.Length);
        foreach (char c in name)
        {
            if (c != '<' && c != '>' && builder.Length < 10)
            {
                builder.Append(c);
            }
        }

        return builder.ToString();
    }

    /// <summary>The chart title's three lines, items 0x7B–0x7D. Version 300 has none.</summary>
    public string GetTitleLine(int line) => line is >= 0 and <= 2
        ? GetItem(0x7B + line)
        : throw new ArgumentOutOfRangeException(nameof(line));

    /// <summary>
    /// Item 0x22: the box style of every box whose record does not give its own (field 8).
    /// </summary>
    public OrgPlusBoxStyle DefaultBoxStyle => (OrgPlusBoxStyle)GetItemNumber(0x22);

    /// <summary>
    /// The style code of the lowest levels of boxes: item 0x74 if it is not 0, else item 0xF. Codes 1–6 set the lowest
    /// level's style; codes 7–13 the two lowest levels' (<see cref="GetLowestLevelStyles"/>).
    /// </summary>
    public int LowestLevelStyle
    {
        get
        {
            int overriding = GetItemNumber(0x74);
            return overriding != 0 ? overriding : GetItemNumber(0x0F);
        }
    }

    /// <summary>
    /// The group styles <see cref="LowestLevelStyle"/> gives the level above the lowest and the lowest level itself.
    /// <see cref="OrgPlusGroupStyle.Unset"/> leaves a level as it is.
    /// </summary>
    public void GetLowestLevelStyles(out OrgPlusGroupStyle above, out OrgPlusGroupStyle lowest)
    {
        // docs/format/org.md#group-styles
        int code = LowestLevelStyle;
        above = OrgPlusGroupStyle.Unset;
        lowest = OrgPlusGroupStyle.Unset;
        if (code is >= 1 and <= 6)
        {
            lowest = (OrgPlusGroupStyle)code;
        }
        else if (code is >= 7 and <= 13)
        {
            above = (OrgPlusGroupStyle)(4 + (code - 7) / 3);
            int second = (code - 7) % 3;
            lowest = second == 0 ? OrgPlusGroupStyle.Column : (OrgPlusGroupStyle)(second + 1);
        }
    }

    /// <summary>Item 0xC: whether the gaps between boxes are halved.</summary>
    public bool HalvesGaps => GetItemNumber(0x0C) != 0;

    /// <summary>Item 0xE: whether the chart keeps a printer edge allowance (36 view units, a quarter inch).</summary>
    public bool HasPrinterEdgeAllowance => GetItemNumber(0x0E) != 0;

    /// <summary>Item 0x2E: 0 means the chart's consolidated amounts need recalculating, which the program can't do.</summary>
    public bool AmountsNeedRecalculating => GetItemNumber(0x2E) == 0;

    /// <summary>Item 0x70, hundreds digit: the font style of every box's first field, the name.</summary>
    public TextStyleRecord.FontStyleFlags NameFontStyle => FontStyleDigit(0);

    /// <summary>Item 0x70, tens digit: the font style of every box's second field, the title.</summary>
    public TextStyleRecord.FontStyleFlags TitleFontStyle => FontStyleDigit(1);

    /// <summary>Item 0x70, units digit: the font style of every other field.</summary>
    public TextStyleRecord.FontStyleFlags OtherFontStyle => FontStyleDigit(2);

    /// <summary>Item 0x6C: the paper size, 0 to 8.</summary>
    public OrgPlusPaperSize PaperSize => (OrgPlusPaperSize)GetItemNumber(0x6C);

    /// <summary>
    /// The decimal places item 0x3B + <paramref name="amount"/> gives amount <paramref name="amount"/> (0–5).
    /// </summary>
    public int GetDecimalPlaces(int amount) => GetItemNumber(0x3B + CheckAmount(amount));

    /// <summary>Item 0x28: how the text lines are aligned: 0 left, 2 right and any other value centred.</summary>
    public TextStyleRecord.TextAlignment TextAlignment => GetItemNumber(0x28) switch
    {
        0 => TextStyleRecord.TextAlignment.Left,
        2 => TextStyleRecord.TextAlignment.Right,
        _ => TextStyleRecord.TextAlignment.Center,
    };

    /// <summary>Item 0x48: when not 0 the amounts are right-aligned; otherwise they are aligned as the text is.</summary>
    public TextStyleRecord.TextAlignment AmountAlignment =>
        GetItemNumber(0x48) != 0 ? TextStyleRecord.TextAlignment.Right : TextAlignment;

    /// <summary>Item 0x49: whether every text line shows its field's label before the text.</summary>
    public bool ShowsTextLabels => GetItemNumber(0x49) != 0;

    /// <summary>Item 0x47: whether every amount shows its field's label before the amount.</summary>
    public bool ShowsAmountLabels => GetItemNumber(0x47) != 0;

    /// <summary>Item 0x4C: the title's font: 1 bold, 2 bold at 18 points, any other value plain.</summary>
    public OrgPlusTitleStyle TitleStyle => GetItemNumber(0x4C) switch
    {
        1 => OrgPlusTitleStyle.Bold,
        2 => OrgPlusTitleStyle.Large,
        _ => OrgPlusTitleStyle.Plain,
    };

    /// <summary>Items 0x41–0x46: whether amount <paramref name="amount"/> (0–5) is shown, which any value but 0 and 2 makes it.</summary>
    public bool ShowsAmount(int amount)
    {
        int value = GetItemNumber(0x41 + CheckAmount(amount));
        return value != 0 && value != 2;
    }

    /// <summary>
    /// Items 0x41–0x46: whether amount <paramref name="amount"/> (0–5) is consolidated (2 hidden, 3 shown), which the program
    /// can't import: it says it "will not import the consolidated amounts".
    /// </summary>
    public bool IsAmountConsolidated(int amount) => GetItemNumber(0x41 + CheckAmount(amount)) is 2 or 3;

    /// <summary>Items 0x35–0x3A: whether amount <paramref name="amount"/> (0–5) is shown with a currency sign.</summary>
    public bool HasCurrencySign(int amount) => GetItemNumber(0x35 + CheckAmount(amount)) != 0;

    /// <summary>Item 0x4B: whether every amount is shown with thousands separators.</summary>
    public bool UsesThousandsSeparators => GetItemNumber(0x4B) != 0;

    private static int CheckAmount(int amount) => amount is >= 0 and <= 5 ? amount : throw new ArgumentOutOfRangeException(nameof(amount));

    private TextStyleRecord.FontStyleFlags FontStyleDigit(int digit)
    {
        // docs/format/org.md#font-styles: the program splits the number into hundreds, tens and units
        // and maps 2 to underline and 3 to italic; 1 is bold and other values are kept.
        int value = GetItemNumber(0x70);
        int d = digit switch
        {
            0 => value / 100,
            1 => (value - value / 100 * 100) / 10,
            _ => value - value / 100 * 100 - (value - value / 100 * 100) / 10 * 10,
        };
        return d switch
        {
            2 => TextStyleRecord.FontStyleFlags.Underline,
            3 => TextStyleRecord.FontStyleFlags.Italic,
            _ => (TextStyleRecord.FontStyleFlags)d,
        };
    }

    internal string RecordString(int index)
    {
        if (index >= _recordStrings.Length - 1)
        {
            return "";
        }

        int start = _recordStrings[index];
        return Decode(start, End(start));
    }

    internal int RecordNumber(int index) => index >= _recordStrings.Length - 1 ? 0 : ParseInt(_recordStrings[index]);

    internal bool RecordStringIsEmpty(int index) =>
        index >= _recordStrings.Length - 1 || _recordStrings[index] >= _data.Length || _data[_recordStrings[index]] == 0;

    // The start of the next string, moving position past its NUL; -1 at the end of the data.
    // The last string may lack its NUL.
    private int NextString(ref int position)
    {
        if (position >= _data.Length)
        {
            return -1;
        }

        int start = position;
        int nul = Array.IndexOf(_data, (byte)0, position);
        position = nul < 0 ? _data.Length + 1 : nul + 1;
        return start;
    }

    private int End(int start)
    {
        int nul = Array.IndexOf(_data, (byte)0, start);
        return nul < 0 ? _data.Length : nul;
    }

    private bool IsSignature(int start, int end) =>
        end - start == 3 && (_data[start] | 0x20) == 'o' && (_data[start + 1] | 0x20) == 'r' && (_data[start + 2] | 0x20) == 'g';

    private string Decode(int start, int end) => end <= start ? "" : s_oem.GetString(_data, start, end - start);

    // C atoi, as the program reads every number: leading white space, a sign, then digits up to the first other character.
    private int ParseInt(int start)
    {
        int i = start;
        while (i < _data.Length && (_data[i] == ' ' || _data[i] is >= 0x09 and <= 0x0D))
        {
            i++;
        }

        bool negative = false;
        if (i < _data.Length && (_data[i] == '-' || _data[i] == '+'))
        {
            negative = _data[i] == '-';
            i++;
        }

        int value = 0;
        while (i < _data.Length && _data[i] is >= (byte)'0' and <= (byte)'9')
        {
            value = unchecked(value * 10 + (_data[i] - '0'));
            i++;
        }

        return negative ? unchecked(-value) : value;
    }

    private static byte[] ReadAll(Stream stream)
    {
        if (stream == null)
        {
            throw new ArgumentNullException(nameof(stream));
        }

        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    /// <summary>Whether <paramref name="data"/> starts as a <c>.ORG</c> chart does: <c>ORG</c> (in any case) and a NUL.</summary>
    public static bool IsOrgPlusChart(byte[] data) =>
        data != null && data.Length >= 4 && (data[0] | 0x20) == 'o' && (data[1] | 0x20) == 'r' && (data[2] | 0x20) == 'g' && data[3] == 0;
}
