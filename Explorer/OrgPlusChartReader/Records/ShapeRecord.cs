using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// A drawing shape (0x0083) in the drawing shapes section. The position is stored as the four edges
/// of the shape's bounding box, in page coordinates. The program needs a shape to be at least 10 each way it is
/// measured: it refuses a smaller rectangle or straight line, and makes a free line under 10 one way 10 that way
/// (docs/format/records/0x0083-shape.md); these are the stored edges, as read.
/// </summary>
public partial class ShapeRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Size { get; set; }

    [U16(2)]
    public partial ShapeType Type { get; set; }

    [U32(4)]
    public partial uint Top { get; set; }

    [U32(8)]
    public partial uint Left { get; set; }

    [U32(12)]
    public partial uint Right { get; set; }

    [U32(16)]
    public partial uint Bottom { get; set; }

    /// <summary>
    /// For free lines, which diagonal of the bounding box is drawn (1 in every sample); otherwise 0.
    /// </summary>
    [TypeConverter(typeof(HexTypeConverter))]
    [U16(20)]
    public partial ushort DiagonalDirection { get; set; }

    internal ShapeRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }

    public enum ShapeType : ushort
    {
        Rectangle = 0x01,
        Text = 0x02,
        HorizontalLine = 0x03,
        VerticalLine = 0x04,
        FreeLine = 0x05,

        /// <summary>
        /// A picture stored as a bitmap with a palette (<see cref="BitmapHeaderRecord"/> and
        /// <see cref="BitmapDataRecord"/>): what pasting a device bitmap (<c>CF_BITMAP</c>) makes.
        /// </summary>
        BitmapPicture = 0x06,

        /// <summary>A connector. Never written as a shape: connectors are <see cref="ConnectorRecord"/>s.</summary>
        Connector = 0x07,

        /// <summary>
        /// A picture stored as data chunks (<see cref="PictureDataRecord"/>): what pasting a packed bitmap
        /// (<c>CF_DIB</c>) makes.
        /// </summary>
        DataPicture = 0x08,
    }
}
