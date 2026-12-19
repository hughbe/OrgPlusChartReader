using System.Drawing;

namespace OrgPlusChartReader;

/// <summary>
/// The header of a picture stored as a bitmap (0x0081). It is followed by <see cref="ChunkCount"/>
/// <see cref="BitmapDataRecord"/>s holding the pixel rows.
/// </summary>
public class BitmapHeaderRecord : OrganizationChartRecord
{
    public ushort PictureId { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>The number of <see cref="BitmapDataRecord"/>s that follow.</summary>
    public ushort ChunkCount { get => ReadUInt16(4); set => WriteUInt16(4, value); }

    /// <summary>The height in pixels.</summary>
    public ushort PixelHeight { get => ReadUInt16(8); set => WriteUInt16(8, value); }

    /// <summary>The width in pixels.</summary>
    public ushort PixelWidth { get => ReadUInt16(10); set => WriteUInt16(10, value); }

    /// <summary>
    /// Rows per chunk, so a chunk holds about 20 000 bytes. A pasted bitmap has ceil(height / chunks) rows per chunk,
    /// with ceil(pixel data size / 20000) chunks (docs/format/records/0x0081-0x0082-bitmap.md).
    /// </summary>
    public ushort RowsPerChunk { get => ReadUInt16(12); set => WriteUInt16(12, value); }

    /// <summary>The colour count: 2, 16 or 256 for 1-, 4- and 8-bit images, 0 for 24-bit.</summary>
    public ushort ColorCount { get => ReadUInt16(14); set => WriteUInt16(14, value); }

    /// <summary>The total size of the pixel data, in bytes.</summary>
    public uint PixelDataSize { get => ReadUInt32(16); set => WriteUInt32(16, value); }

    /// <summary>The picture's palette (a Windows <c>LOGPALETTE</c>), converted from the bitmap's colour table.</summary>
    public IReadOnlyList<Color> Palette
    {
        get
        {
            // A LOGPALETTE: palVersion, the entry count, then red, green, blue, flags entries. The area is 1032 bytes long.
            var palette = new Color[Math.Min((int)ReadUInt16(22), 256)];
            for (int i = 0; i < palette.Length; i++)
            {
                palette[i] = ReadRgbColor(24 + i * 4);
            }

            return palette;
        }
    }

    /// <summary>
    /// The <c>BITMAPINFOHEADER</c> and the colour table, then more bytes: the first 14 bytes of pixel data for a
    /// bitmap imported from a file, 3 zero bytes for a pasted one.
    /// </summary>
    public Memory<byte> BitmapStart
    {
        get => Payload.Slice(0x41C, ReadUInt16(2));
        set
        {
            Splice(0x41C, ReadUInt16(2), value.Span);
            WriteUInt16(2, checked((ushort)value.Length));
        }
    }

    internal BitmapHeaderRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(0x41C + ReadUInt16(2));
        // The palette's entries, at most 256, are read from the area.
        Require(24 + 4 * Math.Min((int)ReadUInt16(22), 256));
    }
}
