using System.ComponentModel;
using System.Drawing;

namespace OrgPlusChartReader;

public partial class BodyInfoRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Size { get; set; }

    /// <summary>
    /// The number of boxes the program numbers: the boxes written, and a co-manager group's silent position, which isn't
    /// (docs/format/records/0x0020-page-info.md). The program ignores it when reading.
    /// </summary>
    [U16(2)]
    public partial ushort BoxCount { get; set; }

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
            var symbol = PayloadSpan.Slice(4, 4);
            symbol[..Math.Min(value.Length + 1, 4)].Clear();
            for (int i = 0; i < value.Length; i++)
            {
                symbol[i] = checked((byte)value[i]);
            }
        }
    }

    /// <summary>The default decimal separator ('.').</summary>
    [U8(8)]
    public partial char DecimalSeparator { get; set; }

    /// <summary>The default thousands separator (',').</summary>
    [U8(9)]
    public partial char ThousandsSeparator { get; set; }

    /// <summary>Whether the currency symbol goes before the amount by default (always true).</summary>
    [U16(10)]
    public partial bool CurrencySymbolFirst { get; set; }

    /// <summary>The default number of decimal digits (always 2).</summary>
    [U16(12)]
    public partial ushort DecimalDigits { get; set; }

    /// <summary>
    /// The character set of the file's text. Other values make the program refuse the file.
    /// </summary>
    [U16(14)]
    public partial TextCharacterSet CharacterSet { get; set; }

    [Rbg(16)]
    public partial Color BackgroundColor { get; set; }

    /// <summary>
    /// The gap the layout keeps between neighbouring subtrees beyond what their contours need, in view units (22 in
    /// every sample): every group's, whatever its own spacing (docs/rendering/groups.md#the-order-of-the-layout).
    /// </summary>
    [U32(20)]
    public partial uint SubtreeGap { get; set; }

    /// <summary>
    /// How wide the left and right parts of the title's top row may be, in view units: the title layout narrows them
    /// to leave the centre title its text's width and 10, and at least 72 (docs/rendering/drawing.md#the-title).
    /// </summary>
    [U32(24)]
    public partial uint TitleSideWidth { get; set; }

    /// <summary>How wide the left and right parts of the title's bottom row, the footers, may be. See
    /// <see cref="TitleSideWidth"/>.</summary>
    [U32(28)]
    public partial uint FooterSideWidth { get; set; }

    /// <summary>
    /// The high byte of the program's internal colour value. 0xFF means the default colour,
    /// in which case the colour's fourth byte is also 1.
    /// </summary>
    [TypeConverter(typeof(HexTypeConverter))]
    [U16(32)]
    public partial ushort ColorHighByte { get; set; }

    internal BodyInfoRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }

    public enum TextCharacterSet : ushort
    {
        /// <summary>Text is in the OEM (DOS) code page.</summary>
        Oem = 0,

        /// <summary>Text is in the ANSI (Windows-1252) code page.</summary>
        Ansi = 1,
    }
}
