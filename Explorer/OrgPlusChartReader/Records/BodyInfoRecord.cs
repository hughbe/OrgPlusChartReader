using System.ComponentModel;
using System.Drawing;

namespace OrgPlusChartReader;

public class BodyInfoRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>
    /// The number of boxes the program numbers: the boxes written, and a co-manager group's silent position, which isn't
    /// (docs/format/records/0x0020-page-info.md). The program ignores it when reading.
    /// </summary>
    public ushort BoxCount { get => ReadUInt16(2); set => WriteUInt16(2, value); }

    /// <summary>
    /// The default currency symbol: up to 4 bytes, NUL-terminated. The program writes "$" and leaves the
    /// bytes after the NUL unset. Offsets 4 to 13 are the chart's default number format, laid out like part
    /// of <see cref="NumberFormatRecord"/>; the program ignores them when reading.
    /// </summary>
    public string CurrencySymbol
    {
        get
        {
            var symbol = ReadNullTerminatedString(4, out _);
            return symbol.Length > 4 ? symbol[..4] : symbol;
        }

        set
        {
            if (value.Length > 4)
            {
                throw new ArgumentException("A currency symbol is at most 4 characters.", nameof(value));
            }

            // Only the symbol and its NUL are written: the bytes after it are left, as the program leaves them.
            var field = PayloadSpan.Slice(4, 4);
            field[..Math.Min(value.Length + 1, 4)].Clear();
            for (int i = 0; i < value.Length; i++)
            {
                field[i] = checked((byte)value[i]);
            }
        }
    }

    /// <summary>The default decimal separator ('.').</summary>
    public char DecimalSeparator { get => (char)ReadByte(8); set => WriteByte(8, checked((byte)value)); }

    /// <summary>The default thousands separator (',').</summary>
    public char ThousandsSeparator { get => (char)ReadByte(9); set => WriteByte(9, checked((byte)value)); }

    /// <summary>Whether the currency symbol goes before the amount by default (always true).</summary>
    public bool CurrencySymbolFirst { get => ReadUInt16(10) != 0; set { if (value != CurrencySymbolFirst) WriteUInt16(10, value ? (ushort)1 : (ushort)0); } }

    /// <summary>The default number of decimal digits (always 2).</summary>
    public ushort DecimalDigits { get => ReadUInt16(12); set => WriteUInt16(12, value); }

    /// <summary>
    /// The character set of the file's text. Other values make the program refuse the file.
    /// </summary>
    public TextCharacterSet CharacterSet { get => (TextCharacterSet)ReadUInt16(14); set => WriteUInt16(14, (ushort)value); }

    public Color BackgroundColor { get => ReadColor(16); set => WriteColor(16, value); }

    /// <summary>
    /// The gap the layout keeps between neighbouring subtrees beyond what their contours need, in view units (22 in
    /// every sample): every group's, whatever its own spacing (docs/rendering/groups.md#the-order-of-the-layout).
    /// </summary>
    public uint SubtreeGap { get => ReadUInt32(20); set => WriteUInt32(20, value); }

    /// <summary>
    /// How wide the left and right parts of the title's top row may be, in view units: the title layout narrows them
    /// to leave the centre title its text's width and 10, and at least 72 (docs/rendering/drawing.md#the-title).
    /// </summary>
    public uint TitleSideWidth { get => ReadUInt32(24); set => WriteUInt32(24, value); }

    /// <summary>How wide the left and right parts of the title's bottom row, the footers, may be. See
    /// <see cref="TitleSideWidth"/>.</summary>
    public uint FooterSideWidth { get => ReadUInt32(28); set => WriteUInt32(28, value); }

    /// <summary>
    /// The high byte of the program's internal colour value. 0xFF means the default colour,
    /// in which case the colour's fourth byte is also 1.
    /// </summary>
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort ColorHighByte { get => ReadUInt16(32); set => WriteUInt16(32, value); }

    internal BodyInfoRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(34);
    }

    public enum TextCharacterSet : ushort
    {
        /// <summary>Text is in the OEM (DOS) code page.</summary>
        Oem = 0,

        /// <summary>Text is in the ANSI (Windows-1252) code page.</summary>
        Ansi = 1,
    }
}
