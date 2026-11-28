namespace OrgPlusChartReader;

/// <summary>
/// A chunk of whole pixel rows of a bitmap picture (0x0082), following its <see cref="BitmapHeaderRecord"/>.
/// The pixel data of all the chunks, in order, is the bitmap file's pixel data.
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
}
