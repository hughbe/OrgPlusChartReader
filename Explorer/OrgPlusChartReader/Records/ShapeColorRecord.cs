using System.ComponentModel;
using System.Drawing;

namespace OrgPlusChartReader;

public class ShapeColorRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    public Color Color { get => ReadColor(4); set => WriteColor(4, value); }

    /// <summary>Whether the shape has the default fill (the colour's flag byte is 1).</summary>
    public bool IsDefault { get => ReadByte(7) == 1; set { if (value != IsDefault) WriteByte(7, value ? (byte)1 : (byte)0); } }

    /// <summary>
    /// The high byte of the program's internal colour value. 0xFF means the default colour,
    /// in which case the colour's fourth byte is also 1.
    /// </summary>
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort ColorHighByte { get => ReadUInt16(8); set => WriteUInt16(8, value); }

    internal ShapeColorRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        // Offset 2 is always 0 and ignored on read.
        Require(10);
    }
}
