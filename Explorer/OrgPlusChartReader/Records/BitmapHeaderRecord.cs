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

    /// <summary>Rows per chunk: 20000 divided by the size of a row.</summary>
    public ushort RowsPerChunk { get; set; }

    /// <summary>The colour count: 2, 16 or 256 for 1-, 4- and 8-bit images, 0 for 24-bit.</summary>
    public ushort ColorCount { get; set; }

    /// <summary>The total size of the pixel data, in bytes.</summary>
    public uint PixelDataSize { get; set; }

    /// <summary>The picture's palette (a Windows <c>LOGPALETTE</c>), converted from the bitmap's colour table.</summary>
    public IReadOnlyList<Color> Palette { get; set; }

    /// <summary>
    /// The start of the bitmap file after its 14-byte file header: the <c>BITMAPINFOHEADER</c>, the colour table
    /// and the first 14 bytes of pixel data.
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
