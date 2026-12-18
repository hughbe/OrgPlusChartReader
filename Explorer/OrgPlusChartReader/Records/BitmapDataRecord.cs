namespace OrgPlusChartReader;

/// <summary>
/// A chunk of whole pixel rows of a bitmap picture (0x0082), following its <see cref="BitmapHeaderRecord"/>. The
/// chunks hold the picture's bands from the top down, each with its rows bottom first, and the program draws them
/// stacked from the top in file order (docs/format/records/0x0081-0x0082-bitmap.md).
/// </summary>
public class BitmapDataRecord : OrganizationChartRecord
{
    /// <summary>The number of rows still to come after this chunk.</summary>
    public ushort RowsRemaining { get; set; }

    /// <summary>The number of rows in this chunk.</summary>
    public ushort RowCount { get; set; }

    /// <summary>The width in pixels.</summary>
    public ushort PixelWidth { get; set; }

    /// <summary>The number of bytes of pixel data in this chunk.</summary>
    public uint ByteCount { get; set; }

    /// <summary>The pixel rows.</summary>
    public byte[] Data { get; set; }

    internal BitmapDataRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        RowsRemaining = ReadUInt16(0);
        RowCount = ReadUInt16(2);
        PixelWidth = ReadUInt16(4);
        ByteCount = ReadUInt32(6);
        Data = ReadBytes(12, ReadUInt16(10));
    }

    /// <summary>
    /// The picture as the program draws it, as a packed device-independent bitmap: the header's
    /// <c>BITMAPINFOHEADER</c> and colour table, then the rows of every chunk, bottom row first. The chunks are taken
    /// as bands from the top in file order, each <see cref="RowCount"/> rows, so a last chunk's padding is dropped.
    /// The height is <see cref="BitmapHeaderRecord.PixelHeight"/>: the stored header's own is the row count of the
    /// last chunk the program drew before it saved (docs/format/records/0x0081-0x0082-bitmap.md).
    /// </summary>
    public static byte[] Combine(BitmapHeaderRecord header, IEnumerable<BitmapDataRecord> chunks)
    {
        if (header == null)
        {
            throw new ArgumentNullException(nameof(header));
        }

        if (chunks == null)
        {
            throw new ArgumentNullException(nameof(chunks));
        }

        byte[] start = header.BitmapStart;
        if (start.Length < 40)
        {
            throw new InvalidDataException("The bitmap header holds no BITMAPINFOHEADER.");
        }

        int width = BitConverter.ToInt32(start, 4);
        int bitsPerPixel = BitConverter.ToUInt16(start, 14);
        int stride = (width * bitsPerPixel + 31) / 32 * 4;
        int prefix = Math.Min(start.Length, 40 + header.ColorCount * 4);

        var result = new List<byte>(prefix + stride * header.PixelHeight);
        result.AddRange(start.Take(prefix));
        byte[] height = BitConverter.GetBytes((int)header.PixelHeight);
        for (int i = 0; i < 4; i++)
        {
            result[8 + i] = height[i];
        }

        foreach (BitmapDataRecord chunk in chunks.Reverse())
        {
            result.AddRange(chunk.Data.Take(Math.Min(chunk.Data.Length, chunk.RowCount * stride)));
        }

        return result.ToArray();
    }
}
