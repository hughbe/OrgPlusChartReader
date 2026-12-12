namespace OrgPlusChartReader;

/// <summary>
/// One box of a <c>.ORG</c> chart: 39 strings, numbered from 1 (docs/format/org.md#records).
/// </summary>
/// <remarks>
/// The record reads its fields from the chart's bytes when asked, so it holds nothing but its place in the file.
/// Fields the program doesn't use are still there to read with <see cref="GetField"/>.
/// </remarks>
public readonly struct OrgPlusRecord
{
    /// <summary>The first text line's field; the 12 lines are fields 22–33.</summary>
    public const int FirstLineField = 22;

    /// <summary>The number of text lines.</summary>
    public const int LineCount = 12;

    /// <summary>The first amount's field; the 6 amounts are fields 34–39.</summary>
    public const int FirstAmountField = 34;

    /// <summary>The number of amounts.</summary>
    public const int AmountCount = 6;

    private readonly OrgPlusChart _chart;
    private readonly int _first;

    internal OrgPlusRecord(OrgPlusChart chart, int first)
    {
        _chart = chart;
        _first = first;
    }

    /// <summary>Field <paramref name="number"/> (1–39) as stored.</summary>
    public string GetField(int number) => _chart.RecordString(Index(number));

    /// <summary>Field <paramref name="number"/> (1–39) read as a number, as the program reads it (C <c>atoi</c>).</summary>
    public int GetFieldNumber(int number) => _chart.RecordNumber(Index(number));

    /// <summary>Field 1: the box's id, which other records name as their manager.</summary>
    public int Id => GetFieldNumber(1);

    /// <summary>Field 2: the id of the box's manager. A box whose manager no record has is at the top.</summary>
    public int ManagerId => GetFieldNumber(2);

    /// <summary>Field 5: an ordinary box, a hidden one or an assistant.</summary>
    public OrgPlusBoxKind Kind => (OrgPlusBoxKind)GetFieldNumber(5);

    /// <summary>Field 6: the line down to the box from its group's joining line. Only 1 and 2 draw one.</summary>
    public OrgPlusLineStyle LineStyle => GetFieldNumber(6) switch
    {
        1 => OrgPlusLineStyle.Solid,
        2 => OrgPlusLineStyle.Dotted,
        _ => OrgPlusLineStyle.None,
    };

    /// <summary>Field 8: whether the box has its own style, field 7, instead of the chart's (item 0x22).</summary>
    public bool HasOwnBoxStyle => GetFieldNumber(8) != 0;

    /// <summary>Field 7: the box's own style, which counts only when <see cref="HasOwnBoxStyle"/>.</summary>
    public OrgPlusBoxStyle BoxStyle => (OrgPlusBoxStyle)GetFieldNumber(7);

    /// <summary>Field 9: when not 0, the box shows its amounts and none of its text lines.</summary>
    public bool ShowsOnlyAmounts => GetFieldNumber(9) != 0;

    /// <summary>
    /// Field 17: when not 0, the box shows none of its amounts, unless it is the top box or at the chart's lowest level.
    /// With <see cref="ShowsOnlyAmounts"/> it shows nothing.
    /// </summary>
    public bool HidesAmounts => GetFieldNumber(17) != 0;

    /// <summary>
    /// Fields 12 and 13: the style of the group of the box's subordinates, field 12, when field 13 is not 0;
    /// otherwise <see cref="OrgPlusGroupStyle.Unset"/>. Codes above 6 set nothing.
    /// </summary>
    public OrgPlusGroupStyle SubordinateStyle
    {
        get
        {
            if (GetFieldNumber(13) == 0)
            {
                return OrgPlusGroupStyle.Unset;
            }

            int code = GetFieldNumber(12);
            return code is >= 1 and <= 6 ? (OrgPlusGroupStyle)code : OrgPlusGroupStyle.Unset;
        }
    }

    /// <summary>Text line <paramref name="line"/> (0–11), field 22 + <paramref name="line"/>, as stored.</summary>
    public string GetLine(int line) => line is >= 0 and < LineCount
        ? GetField(FirstLineField + line)
        : throw new ArgumentOutOfRangeException(nameof(line));

    /// <summary>Amount <paramref name="amount"/> (0–5), field 34 + <paramref name="amount"/>, as stored.</summary>
    public string GetAmount(int amount) => amount is >= 0 and < AmountCount
        ? GetField(FirstAmountField + amount)
        : throw new ArgumentOutOfRangeException(nameof(amount));

    /// <summary>
    /// The chart field text line <paramref name="line"/> fills when the program imports the record: line 2i fills field i
    /// and line 2i + 1 fills field 6 + i. Amount i fills field 12 + i.
    /// </summary>
    public static int FieldOfLine(int line) => line is >= 0 and < LineCount
        ? (line % 2 == 0 ? line / 2 : 6 + line / 2)
        : throw new ArgumentOutOfRangeException(nameof(line));

    private int Index(int number) => number is >= 1 and <= OrgPlusChart.FieldsPerRecord
        ? _first + number - 1
        : throw new ArgumentOutOfRangeException(nameof(number));
}
