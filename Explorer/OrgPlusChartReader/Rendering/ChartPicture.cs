using System.Buffers.Binary;

namespace OrgPlusChartReader.Rendering;

/// <summary>How a picture is stored (docs/format/pictures.md#the-records).</summary>
public enum PictureFormat
{
    /// <summary>A bitmap with a palette, in bands: <c>0x0081</c> and its <c>0x0082</c>s (picture class <c>0x6C</c>).</summary>
    Bitmap,

    /// <summary>A packed device-independent bitmap in <c>0x0085</c> chunks of kind 0 (class <c>0x6E</c>).</summary>
    PackedBitmap,

    /// <summary>A Windows metafile in <c>0x0085</c> chunks of kind 1 (class <c>0x6D</c>).</summary>
    Metafile,
}

/// <summary>One band of a <see cref="PictureFormat.Bitmap"/> picture: a <c>0x0082</c>'s rows, bottom row first.</summary>
/// <param name="Rows">How many rows it holds (offset 2).</param>
/// <param name="Width">Its width in pixels (offset 4).</param>
/// <param name="Pixels">Its pixel rows.</param>
public readonly record struct PictureBand(int Rows, int Width, ReadOnlyMemory<byte> Pixels);

/// <summary>
/// A picture, a drawing shape's or a picture field's, as its records hold it (docs/format/pictures.md).
/// </summary>
public sealed class ChartPicture
{
    private ChartPicture(PictureFormat format, ReadOnlyMemory<byte> data, PictureBand[] bands, int width, int height)
    {
        Format = format;
        Data = data;
        Bands = bands;
        Width = width;
        Height = height;
    }

    public PictureFormat Format { get; }

    /// <summary>
    /// For a <see cref="PictureFormat.PackedBitmap"/>, the packed bitmap: a <c>BITMAPINFOHEADER</c>, its colour table
    /// and its pixels. For a <see cref="PictureFormat.Bitmap"/>, the <c>BITMAPINFOHEADER</c> and colour table its
    /// bands share (<c>0x0081</c> offset <c>0x41C</c>). For a <see cref="PictureFormat.Metafile"/>, the metafile.
    /// </summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>A <see cref="PictureFormat.Bitmap"/>'s bands, from the picture's top; empty for the others.</summary>
    public IReadOnlyList<PictureBand> Bands { get; }

    /// <summary>Its width and height: in pixels for a bitmap, in view units for a metafile (its rectangle's).</summary>
    public int Width { get; }

    /// <inheritdoc cref="Width"/>
    public int Height { get; }

    /// <summary>A bitmap from a <c>0x0081</c> and its <c>0x0082</c>s, its height from offset 8.</summary>
    internal static ChartPicture FromBitmap(BitmapHeaderRecord header, IReadOnlyList<BitmapDataRecord> chunks)
    {
        var bands = new PictureBand[chunks.Count];
        for (int i = 0; i < bands.Length; i++)
            bands[i] = new PictureBand(chunks[i].RowCount, chunks[i].PixelWidth, chunks[i].Data);
        return new ChartPicture(PictureFormat.Bitmap, header.BitmapStart, bands, header.PixelWidth, header.PixelHeight);
    }

    /// <summary>A picture from its <c>0x0085</c> chunks, joined only when there is more than one.</summary>
    internal static ChartPicture FromChunks(IReadOnlyList<PictureDataRecord> chunks)
    {
        var first = chunks[0];
        ReadOnlyMemory<byte> data = chunks.Count == 1 ? first.Data : PictureDataRecord.Combine(chunks);
        if (first.Kind == PictureDataRecord.PictureKind.Metafile)
        {
            return new ChartPicture(PictureFormat.Metafile, data, [], first.Bounds.Right - first.Bounds.Left,
                first.Bounds.Bottom - first.Bounds.Top);
        }

        var span = data.Span;
        int width = span.Length >= 8 ? BinaryPrimitives.ReadInt32LittleEndian(span[4..]) : 0;
        int height = span.Length >= 12 ? BinaryPrimitives.ReadInt32LittleEndian(span[8..]) : 0;
        return new ChartPicture(PictureFormat.PackedBitmap, data, [], width, height);
    }
}

/// <summary>
/// A bitmap as the program hands it to <c>StretchDIBits</c>: a <c>BITMAPINFO</c>, its pixels, and the size of the
/// source rectangle, which is the whole bitmap.
/// </summary>
/// <param name="Info">The <c>BITMAPINFOHEADER</c> and the colour table after it.</param>
/// <param name="Pixels">The pixels, from where the program points <c>StretchDIBits</c>.</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels, as the header's <c>biHeight</c> takes it: negative for a bitmap stored
/// top row first. A band's is its row count, which the program writes into the shared header before drawing it.</param>
public readonly record struct DrawnImage(ReadOnlyMemory<byte> Info, ReadOnlyMemory<byte> Pixels, int Width, int Height)
{
    private const int RgbCompression = 0, Rle8 = 1, Rle4 = 2;

    /// <summary>
    /// The pixels as Windows reads them, top row first, three bytes (red, green, blue) a pixel: uncompressed bitmaps
    /// of 1, 4, 8, 16, 24 and 32 bits and run-length encoded ones of 4 and 8. The colour table has
    /// <c>biClrUsed</c> entries, or 2, 16 or 256 when that is 0. A pixel the data doesn't reach, or an index past the
    /// table, is black; a compression Windows can't draw here leaves the picture black.
    /// </summary>
    public byte[] ToRgb()
    {
        int rows = Math.Abs(Height);
        var rgb = new byte[3 * Width * rows];
        DecodeInto(rgb);
        return rgb;
    }

    /// <summary>Decodes into <paramref name="rgb"/>, which holds 3 × <see cref="Width"/> × |<see cref="Height"/>| bytes.</summary>
    public void DecodeInto(Span<byte> rgb)
    {
        var info = Info.Span;
        if (info.Length < 40 || Width <= 0 || Height == 0)
            return;
        int headerSize = BinaryPrimitives.ReadInt32LittleEndian(info);
        int bits = BinaryPrimitives.ReadUInt16LittleEndian(info[14..]);
        int compression = BinaryPrimitives.ReadInt32LittleEndian(info[16..]);
        int used = BinaryPrimitives.ReadInt32LittleEndian(info[32..]);
        int count = used != 0 ? used : bits <= 8 ? 1 << bits : 0;
        var table = headerSize >= 0 && headerSize < info.Length ? info[headerSize..] : default;
        table = table[..Math.Min(table.Length, 4 * Math.Max(count, 0))];
        int rows = Math.Abs(Height);
        bool topDown = Height < 0;
        var pixels = Pixels.Span;

        int width = Width;
        switch (compression)
        {
            case RgbCompression:
            {
                int stride = (width * bits + 31) / 32 * 4;
                for (int y = 0; y < rows; y++)
                {
                    int start = y * stride;
                    if (start >= pixels.Length)
                        break;
                    var line = pixels.Slice(start, Math.Min(stride, pixels.Length - start));
                    for (int x = 0; x < width; x++)
                    {
                        switch (bits)
                        {
                            case 1 or 4 or 8:
                            {
                                int bit = x * bits;
                                if (bit / 8 >= line.Length)
                                    break;
                                int v = (line[bit / 8] >> (8 - bits - bit % 8)) & ((1 << bits) - 1);
                                Index(rgb, table, x, y, v, width, rows, topDown);
                                break;
                            }

                            case 16 when 2 * x + 1 < line.Length:
                            {
                                int v = BinaryPrimitives.ReadUInt16LittleEndian(line[(2 * x)..]);
                                Put(rgb, x, y, (byte)(((v >> 10) & 31) * 255 / 31), (byte)(((v >> 5) & 31) * 255 / 31),
                                    (byte)((v & 31) * 255 / 31), width, rows, topDown);
                                break;
                            }

                            case 24 or 32:
                            {
                                int n = bits / 8, at = n * x;
                                if (at + 2 < line.Length)
                                    Put(rgb, x, y, line[at + 2], line[at + 1], line[at], width, rows, topDown);
                                break;
                            }
                        }
                    }
                }

                break;
            }

            case Rle8 or Rle4:
            {
                bool eight = compression == Rle8;
                int x = 0, y = 0, at = 0;
                while (at + 1 < pixels.Length)
                {
                    int n = pixels[at], v = pixels[at + 1];
                    at += 2;
                    if (n != 0)
                    {
                        for (int k = 0; k < n; k++, x++)
                            Index(rgb, table, x, y, eight ? v : k % 2 == 0 ? v >> 4 : v & 15, width, rows, topDown);
                    }
                    else if (v == 0)
                    {
                        x = 0;
                        y++;
                    }
                    else if (v == 1)
                    {
                        break;
                    }
                    else if (v == 2)
                    {
                        if (at + 1 >= pixels.Length)
                            break;
                        x += pixels[at];
                        y += pixels[at + 1];
                        at += 2;
                    }
                    else
                    {
                        for (int k = 0; k < v; k++, x++)
                        {
                            int i = eight ? at + k : at + k / 2;
                            if (i >= pixels.Length)
                                break;
                            Index(rgb, table, x, y, eight ? pixels[i] : k % 2 == 0 ? pixels[i] >> 4 : pixels[i] & 15, width, rows,
                                topDown);
                        }

                        int bytes = eight ? v : (v + 1) / 2;
                        at += bytes + (bytes & 1);
                    }
                }

                break;
            }
        }
    }

    private static void Put(Span<byte> output, int x, int y, byte r, byte g, byte b, int width, int rows, bool topDown)
    {
        if ((uint)x >= (uint)width || (uint)y >= (uint)rows)
            return;
        int at = 3 * ((topDown ? y : rows - 1 - y) * width + x);
        output[at] = r;
        output[at + 1] = g;
        output[at + 2] = b;
    }

    // A colour-table entry is blue, green, red, 0; an index past the table is black.
    private static void Index(Span<byte> output, ReadOnlySpan<byte> table, int x, int y, int i, int width, int rows,
        bool topDown)
    {
        if (4 * i + 3 < table.Length)
            Put(output, x, y, table[4 * i + 2], table[4 * i + 1], table[4 * i], width, rows, topDown);
        else
            Put(output, x, y, 0, 0, 0, width, rows, topDown);
    }
}
