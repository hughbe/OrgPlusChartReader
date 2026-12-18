using System.Drawing;

namespace OrgPlusChartReader;

/// <summary>
/// The header of a picture stored as a bitmap (0x0081). It is followed by <see cref="ChunkCount"/>
/// <see cref="BitmapDataRecord"/>s holding the pixel rows.
/// </summary>
public class BitmapHeaderRecord : OrganizationChartRecord
{
    public ushort PictureId { get; set; }

    /// <summary>The number of <see cref="BitmapDataRecord"/>s that follow.</summary>
    public ushort ChunkCount { get; set; }

    /// <summary>The height in pixels.</summary>
    public ushort PixelHeight { get; set; }

    /// <summary>The width in pixels.</summary>
    public ushort PixelWidth { get; set; }

    /// <summary>
    /// Rows per chunk, so a chunk holds about 20 000 bytes. A pasted bitmap has ceil(height / chunks) rows per chunk,
    /// with ceil(pixel data size / 20000) chunks (docs/format/records/0x0081-0x0082-bitmap.md).
    /// </summary>
    public ushort RowsPerChunk { get; set; }

    /// <summary>The colour count: 2, 16 or 256 for 1-, 4- and 8-bit images, 0 for 24-bit.</summary>
    public ushort ColorCount { get; set; }

    /// <summary>The total size of the pixel data, in bytes.</summary>
    public uint PixelDataSize { get; set; }

    /// <summary>The picture's palette (a Windows <c>LOGPALETTE</c>), converted from the bitmap's colour table.</summary>
    public IReadOnlyList<Color> Palette { get; set; }

    /// <summary>
    /// The <c>BITMAPINFOHEADER</c> and the colour table, then more bytes: the first 14 bytes of pixel data for a
    /// bitmap imported from a file, 3 zero bytes for a pasted one.
    /// </summary>
    public byte[] BitmapStart { get; set; }

    internal BitmapHeaderRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        PictureId = ReadUInt16(0);
        int length = ReadUInt16(2);
        ChunkCount = ReadUInt16(4);
        PixelHeight = ReadUInt16(8);
        PixelWidth = ReadUInt16(10);
        RowsPerChunk = ReadUInt16(12);
        ColorCount = ReadUInt16(14);
        PixelDataSize = ReadUInt32(16);

        // A LOGPALETTE: palVersion, the entry count, then red, green, blue, flags entries. The area is 1032 bytes long.
        int entries = Math.Min((int)ReadUInt16(22), 256);
        var palette = new List<Color>(entries);
        for (int i = 0; i < entries; i++)
        {
            palette.Add(ReadRgbColor(24 + i * 4));
        }

        Palette = palette;
        BitmapStart = ReadBytes(0x41C, length);
    }
}
