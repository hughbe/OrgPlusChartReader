namespace OrgPlusChartReader;

/// <summary>
/// A chunk of a picture that isn't stored as a bitmap (0x0085). A picture is one or more chunks in a row;
/// <see cref="Combine"/> joins their data.
/// </summary>
public class PictureDataRecord : OrganizationChartRecord
{
    /// <summary>The picture's id plus 1. Ignored on read.</summary>
    public ushort PictureIdPlusOne { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>In the first chunk, the number of chunks (including this one); otherwise 0.</summary>
    public ushort ChunkCount { get => ReadUInt16(4); set => WriteUInt16(4, value); }

    public PictureKind Kind { get => (PictureKind)ReadUInt16(6); set => WriteUInt16(6, (ushort)value); }

    /// <summary>
    /// A rectangle: left, top, right, bottom. For <see cref="PictureKind.Metafile"/> the picture's size is its width and
    /// height; for <see cref="PictureKind.PackedBitmap"/> it is zero and the size comes from the bitmap header.
    /// </summary>
    public (short Left, short Top, short Right, short Bottom) Bounds
    {
        get => (ReadInt16(8), ReadInt16(10), ReadInt16(12), ReadInt16(14));
        set
        {
            WriteInt16(8, value.Left);
            WriteInt16(10, value.Top);
            WriteInt16(12, value.Right);
            WriteInt16(14, value.Bottom);
        }
    }

    /// <summary>The chunk's data.</summary>
    public Memory<byte> Data
    {
        get => Payload.Slice(16, ReadUInt16(2));
        set
        {
            Splice(16, ReadUInt16(2), value.Span);
            WriteUInt16(2, checked((ushort)value.Length));
        }
    }

    internal PictureDataRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        // The length at offset 2 is unsigned here. Microsoft Organization Chart reads it as signed, so it refuses to open
        // a chunk of 32768 bytes or more, though it writes chunks of up to 65000 bytes itself.
        Require(16 + ReadUInt16(2));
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

        var list = chunks as IReadOnlyList<PictureDataRecord> ?? chunks.ToArray();
        int size = 0;
        foreach (var chunk in list)
        {
            size += chunk.Data.Length;
        }

        var result = new byte[size];
        int at = 0;
        foreach (var chunk in list)
        {
            chunk.Data.Span.CopyTo(result.AsSpan(at));
            at += chunk.Data.Length;
        }

        return result;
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
