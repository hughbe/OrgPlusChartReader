using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// The number format of a numeric or currency field (0x0071). The separators and symbol are copied from
/// Windows' [Intl] settings when the chart is saved.
/// </summary>
public partial class NumberFormatRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Size { get; set; }

    /// <summary>The text's flag 0x1000, the same flag as text-style property 5.</summary>
    [U16(2)]
    public partial ushort TextFlag { get; set; }

    /// <summary>
    /// The currency symbol, for currency formats; otherwise empty. The bytes after its zero are whatever the
    /// program's buffer held, so it ends at the first zero (docs/format/records/0x0071-number-format.md).
    /// </summary>
    public string CurrencySymbol
    {
        get
        {
            var symbol = PayloadSpan.Slice(4, 4);
            int length = symbol.IndexOf((byte)0);
            return ReadString(4, length < 0 ? 4 : length);
        }

        set => WriteString(4, 4, value);
    }

    [U8(8)]
    public partial char DecimalSeparator { get; set; }

    [U8(9)]
    public partial char ThousandsSeparator { get; set; }

    /// <summary>Whether the currency symbol goes before the amount.</summary>
    [U16(10)]
    public partial bool CurrencySymbolFirst { get; set; }

    /// <summary>The number of decimal digits.</summary>
    [U16(12)]
    public partial ushort Digits { get; set; }

    /// <summary>A value derived from the text's alignment.</summary>
    [TypeConverter(typeof(HexTypeConverter))]
    [U16(14)]
    public partial ushort Alignment { get; set; }

    /// <summary>The format's flags: bit 0 = currency, bit 4 = explicit digit count.</summary>
    [TypeConverter(typeof(HexTypeConverter))]
    [U16(16)]
    public partial ushort Flags { get; set; }

    public bool IsCurrency => (Flags & 0x01) != 0;

    internal NumberFormatRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
