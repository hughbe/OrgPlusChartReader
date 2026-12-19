using System.ComponentModel;
using System.Drawing;

namespace OrgPlusChartReader;

public partial class ShapeColorRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Size { get; set; }

    [Rbg(4)]
    public partial Color Color { get; set; }

    /// <summary>Whether the shape has the default fill (the colour's flag byte is 1).</summary>
    [U8(7, TrueWhen = 1)]
    public partial bool IsDefault { get; set; }

    /// <summary>
    /// The high byte of the program's internal colour value. 0xFF means the default colour,
    /// in which case the colour's fourth byte is also 1.
    /// </summary>
    [TypeConverter(typeof(HexTypeConverter))]
    [U16(8)]
    public partial ushort ColorHighByte { get; set; }

    internal ShapeColorRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        // Offset 2 is always 0 and ignored on read.
    }
}
