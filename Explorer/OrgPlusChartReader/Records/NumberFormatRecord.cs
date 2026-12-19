using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// The number format of a numeric or currency field (0x0071). The separators and symbol are copied from
/// Windows' [Intl] settings when the chart is saved.
/// </summary>
public class NumberFormatRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>The text's flag 0x1000, the same flag as text-style property 5.</summary>
    public ushort TextFlag { get => ReadUInt16(2); set => WriteUInt16(2, value); }

    /// <summary>
    /// The currency symbol, for currency formats; otherwise empty. The bytes after its zero are whatever the
    /// program's buffer held, so it ends at the first zero (docs/format/records/0x0071-number-format.md).
    /// </summary>
    public string CurrencySymbol
    {
        get
        {
            var field = PayloadSpan.Slice(4, 4);
            int length = field.IndexOf((byte)0);
            return ReadString(4, length < 0 ? 4 : length);
        }

        set => WriteString(4, 4, value);
    }

    public char DecimalSeparator { get => (char)ReadByte(8); set => WriteByte(8, (byte)value); }

    public char ThousandsSeparator { get => (char)ReadByte(9); set => WriteByte(9, (byte)value); }

    /// <summary>Whether the currency symbol goes before the amount.</summary>
    public bool CurrencySymbolFirst { get => ReadUInt16(10) != 0; set { if (value != CurrencySymbolFirst) WriteUInt16(10, value ? (ushort)1 : (ushort)0); } }

    /// <summary>The number of decimal digits.</summary>
    public ushort Digits { get => ReadUInt16(12); set => WriteUInt16(12, value); }

    /// <summary>A value derived from the text's alignment.</summary>
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort Alignment { get => ReadUInt16(14); set => WriteUInt16(14, value); }

    /// <summary>The format's flags: bit 0 = currency, bit 4 = explicit digit count.</summary>
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort Flags { get => ReadUInt16(16); set => WriteUInt16(16, value); }

    public bool IsCurrency => (Flags & 0x01) != 0;

    internal NumberFormatRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(18);
    }
}
