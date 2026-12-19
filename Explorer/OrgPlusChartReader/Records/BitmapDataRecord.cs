using System.Buffers.Binary;
namespace OrgPlusChartReader;

/// <summary>
/// A chunk of whole pixel rows of a bitmap picture (0x0082), following its <see cref="BitmapHeaderRecord"/>. The
/// chunks hold the picture's bands from the top down, each with its rows bottom first, and the program draws them
/// stacked from the top in file order (docs/format/records/0x0081-0x0082-bitmap.md).
/// </summary>
public partial class BitmapDataRecord : OrganizationChartRecord
{
    /// <summary>The number of rows still to come after this chunk.</summary>
    [U16(0)]
    public partial ushort RowsRemaining { get; set; }

    /// <summary>The number of rows in this chunk.</summary>
    [U16(2)]
    public partial ushort RowCount { get; set; }

    /// <summary>The width in pixels.</summary>
    [U16(4)]
    public partial ushort PixelWidth { get; set; }

    /// <summary>The number of bytes of pixel data in this chunk.</summary>
    [U32(6)]
    public partial uint ByteCount { get; set; }

    /// <summary>The pixel rows. Setting them also sets their length at offset 10.</summary>
    public Memory<byte> Data
    {
        get => Payload.Slice(12, ReadUInt16(10));
        set
        {
            Splice(12, ReadUInt16(10), value.Span);
            WriteUInt16(10, checked((ushort)value.Length));
        }
    }

    internal BitmapDataRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(12 + ReadUInt16(10));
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

        var start = header.BitmapStart.Span;
        if (start.Length < 40)
        {
            throw new InvalidDataException("The bitmap header holds no BITMAPINFOHEADER.");
        }

        int width = BinaryPrimitives.ReadInt32LittleEndian(start[4..]);
        int bitsPerPixel = BinaryPrimitives.ReadUInt16LittleEndian(start[14..]);
        int stride = (width * bitsPerPixel + 31) / 32 * 4;
        int prefix = Math.Min(start.Length, 40 + header.ColorCount * 4);
        var list = chunks as IReadOnlyList<BitmapDataRecord> ?? chunks.ToArray();
        int size = prefix;
        foreach (var chunk in list)
        {
            size += Math.Min(chunk.Data.Length, chunk.RowCount * stride);
        }

        var result = new byte[size];
        start[..prefix].CopyTo(result);
        BinaryPrimitives.WriteInt32LittleEndian(result.AsSpan(8), header.PixelHeight);
        int at = prefix;
        for (int i = list.Count - 1; i >= 0; i--)
        {
            var data = list[i].Data.Span;
            data = data[..Math.Min(data.Length, list[i].RowCount * stride)];
            data.CopyTo(result.AsSpan(at));
            at += data.Length;
        }

        return result;
    }
}
