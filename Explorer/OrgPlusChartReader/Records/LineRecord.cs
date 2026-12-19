using System.ComponentModel;
using System.Drawing;

namespace OrgPlusChartReader;

/// <summary>
/// A line (0x0056): the default line in the canvas section, a group's connecting line in a lines section,
/// a connector's line, or a drawing shape's line.
/// </summary>
public class LineRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    public LineStyle Style { get => (LineStyle)ReadUInt16(2); set => WriteUInt16(2, (ushort)value); }

    /// <summary>
    /// The pen width: 1 for a hairline, otherwise twice the thickness chosen in the UI (2, 4, … 12).
    /// </summary>
    public ushort Thickness { get => ReadUInt16(4); set => WriteUInt16(4, value); }

    /// <summary>
    /// In a group's lines section, the zero-based number of the connecting-line segment this line styles
    /// (see <see cref="GroupLayoutRecord.LineSegmentCount"/>); elsewhere it is 0.
    /// </summary>
    public ushort ItemIndex { get => ReadUInt16(6); set => WriteUInt16(6, value); }

    public Color Color { get => ReadColor(8); set => WriteColor(8, value); }

    /// <summary>
    /// The high byte of the program's internal colour value. 0xFF means the default colour.
    /// </summary>
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort ColorHighByte { get => ReadUInt16(12); set => WriteUInt16(12, value); }

    internal LineRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(14);
    }
}
