using System.ComponentModel;
using System.Drawing;

namespace OrgPlusChartReader;

/// <summary>
/// A line (0x0056): the default line in the canvas section, a group's connecting line in a lines section,
/// a connector's line, or a drawing shape's line.
/// </summary>
public partial class LineRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Size { get; set; }

    [U16(2)]
    public partial LineStyle Style { get; set; }

    /// <summary>
    /// The pen width: 1 for a hairline, otherwise twice the thickness chosen in the UI (2, 4, … 12).
    /// </summary>
    [U16(4)]
    public partial ushort Thickness { get; set; }

    /// <summary>
    /// In a group's lines section, the zero-based number of the connecting-line segment this line styles
    /// (see <see cref="GroupLayoutRecord.LineSegmentCount"/>); elsewhere it is 0.
    /// </summary>
    [U16(6)]
    public partial ushort ItemIndex { get; set; }

    [Rbg(8)]
    public partial Color Color { get; set; }

    /// <summary>
    /// The high byte of the program's internal colour value. 0xFF means the default colour.
    /// </summary>
    [TypeConverter(typeof(HexTypeConverter))]
    [U16(12)]
    public partial ushort ColorHighByte { get; set; }

    internal LineRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
