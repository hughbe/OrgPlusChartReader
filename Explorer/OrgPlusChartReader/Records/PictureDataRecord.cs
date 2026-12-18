namespace OrgPlusChartReader;

/// <summary>
/// A chunk of a picture that isn't stored as a bitmap (0x0085). A picture is one or more chunks in a row;
/// <see cref="Combine"/> joins their data.
/// </summary>
public class PictureDataRecord : OrganizationChartRecord
{
    /// <summary>The picture's id plus 1. Ignored on read.</summary>
    public ushort PictureIdPlusOne { get; set; }

    /// <summary>In the first chunk, the number of chunks (including this one); otherwise 0.</summary>
    public ushort ChunkCount { get; set; }

    public PictureKind Kind { get; set; }

    /// <summary>
    /// A rectangle: left, top, right, bottom. For <see cref="PictureKind.Metafile"/> the picture's size is its width and
    /// height; for <see cref="PictureKind.PackedBitmap"/> it is zero and the size comes from the bitmap header.
    /// </summary>
    public (short Left, short Top, short Right, short Bottom) Bounds { get; set; }

    /// <summary>The chunk's data.</summary>
    public byte[] Data { get; set; }

    internal PictureDataRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        PictureIdPlusOne = ReadUInt16(0);

        // The length is unsigned here. Microsoft Organization Chart reads it as signed, so it refuses to open a
        // chunk of 32768 bytes or more, though it writes chunks of up to 65000 bytes itself.
        int length = ReadUInt16(2);
        ChunkCount = ReadUInt16(4);
        Kind = (PictureKind)ReadUInt16(6);
        Bounds = (ReadInt16(8), ReadInt16(10), ReadInt16(12), ReadInt16(14));
        Data = ReadBytes(16, length);
    }

    /// <summary>
    /// Joins the data of a picture's chunks, in order. For <see cref="PictureKind.PackedBitmap"/> the result is a
    /// packed device-independent bitmap: a <c>BITMAPINFOHEADER</c>, the colour table and the pixel rows.
    /// </summary>
    public static byte[] Combine(IEnumerable<PictureDataRecord> chunks)
    {
        if (chunks == null)
        {
            throw new ArgumentNullException(nameof(chunks));
        }

        return chunks.SelectMany(chunk => chunk.Data).ToArray();
    }

    public enum PictureKind : ushort
    {
        /// <summary>A packed device-independent bitmap (picture class 0x6E), as pasted from the clipboard.</summary>
        PackedBitmap = 0,

        /// <summary>
        /// A Windows metafile (picture class 0x6D), as <c>GetMetaFileBitsEx</c> gives it: a <c>METAHEADER</c>, then the
        /// records. The program makes one when a metafile is pasted over a picture in a box, with <see cref="Bounds"/> the
        /// clipboard's <c>METAFILEPICT</c> extents in view units (docs/format/pictures.md).
        /// </summary>
        Metafile = 1,
    }
}
