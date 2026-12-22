using System.Buffers.Binary;
using System.Text;

namespace OrgPlusChartReader;

public class OrganizationChartRecord
{
    // Text in .opx files was written by a Windows application, so it is assumed to be in the
    // Windows-1252 ANSI code page. (All of the sample files only contain ASCII.)
    private static readonly Encoding s_encoding = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    public OrganizationChartRecordId Id { get; }

    // The payload: a range of the file the record was read from, shared with the file's other records, until a change
    // of length gives the record an array of its own.
    private byte[] _buffer;
    private int _start;

    public int RecordSize { get; private set; }

    /// <summary>
    /// The record's payload, without its id and length. A record's properties read and write it, so it is always what
    /// the record would be written as.
    /// </summary>
    public Memory<byte> Payload => new(_buffer, _start, RecordSize);

    /// <summary>The payload as a span, for the record's properties.</summary>
    protected Span<byte> PayloadSpan => new(_buffer, _start, RecordSize);

    internal OrganizationChartRecord(OrganizationChartRecordId id, ArraySegment<byte> payload)
    {
        Id = id;
        _buffer = payload.Array ?? [];
        _start = payload.Offset;
        RecordSize = payload.Count;

        // A short record is refused as the file is read. FieldsEnd is a constant in each record class.
        Require(FieldsEnd);
    }

    /// <summary>
    /// The end of the last fixed field the record's properties read: the shortest payload the record can have. The
    /// generator writes it from the record's field attributes (RecordFields.cs).
    /// </summary>
    protected virtual int FieldsEnd => 0;

    /// <summary>
    /// Every public property of the record's class with its value, in the order they are declared: for tools that list or
    /// change a record's fields without knowing its class. The generator writes it for each record class.
    /// </summary>
    public virtual IReadOnlyList<RecordProperty> Properties => [];

    /// <summary>
    /// Creates the most specific record type for the given ID from the record's raw data
    /// (excluding the 2-byte ID and 2-byte length).
    /// </summary>
    /// <exception cref="InvalidDataException">The ID is a section marker, is unknown, or the data is too short for the record type.</exception>
    public static OrganizationChartRecord Create(OrganizationChartRecordId id, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return Create(id, new ArraySegment<byte>(bytes));
    }

    /// <summary>
    /// Creates the record for <paramref name="id"/> as a view of <paramref name="payload"/>: its properties read and write
    /// those bytes.
    /// </summary>
    /// <exception cref="InvalidDataException">The ID is a section marker, is unknown, or the data is too short for the record type.</exception>
    public static OrganizationChartRecord Create(OrganizationChartRecordId id, ArraySegment<byte> payload)
    {
        return id switch
        {
            OrganizationChartRecordId.Copyright => new CopyrightRecord(id, payload),
            OrganizationChartRecordId.Password => new PasswordRecord(id, payload),
            OrganizationChartRecordId.ViewUnits => new ViewUnitsRecord(id, payload),
            OrganizationChartRecordId.PageSetup => new PageSetupRecord(id, payload),
            OrganizationChartRecordId.NumberFormat => new NumberFormatRecord(id, payload),
            OrganizationChartRecordId.Formula => new FormulaRecord(id, payload),
            OrganizationChartRecordId.NumericValue => new NumericValueRecord(id, payload),
            OrganizationChartRecordId.ColorPalette => new ColorPaletteRecord(id, payload),
            OrganizationChartRecordId.VersionB => new VersionBRecord(id, payload),
            OrganizationChartRecordId.VersionA => new VersionARecord(id, payload),
            OrganizationChartRecordId.BoxTextPartCount => new BoxTextPartCountRecord(id, payload),
            OrganizationChartRecordId.BoxTextPartIndex => new BoxTextPartIndexRecord(id, payload),
            OrganizationChartRecordId.BoxTextPartType => new BoxTextPartTypeRecord(id, payload),
            OrganizationChartRecordId.BodyInfo => new BodyInfoRecord(id, payload),
            OrganizationChartRecordId.FontName => new FontNameRecord(id, payload),
            OrganizationChartRecordId.TitlePartIndex => new TitlePartIndexRecord(id, payload),
            OrganizationChartRecordId.Group => new GroupRecord(id, payload),
            OrganizationChartRecordId.Box => new BoxRecord(id, payload),
            OrganizationChartRecordId.BoxTemplate => new BoxTemplateRecord(id, payload),
            OrganizationChartRecordId.TextStyle => new TextStyleRecord(id, payload),
            OrganizationChartRecordId.BoxIndex => new BoxIndexRecord(id, payload),
            OrganizationChartRecordId.Border => new BorderRecord(id, payload),
            OrganizationChartRecordId.Connector => new ConnectorRecord(id, payload),
            OrganizationChartRecordId.Line => new LineRecord(id, payload),
            OrganizationChartRecordId.Shape => new ShapeRecord(id, payload),
            OrganizationChartRecordId.ShapeColor => new ShapeColorRecord(id, payload),
            OrganizationChartRecordId.Selected => new SelectedRecord(id, payload),
            OrganizationChartRecordId.Shadow => new ShadowRecord(id, payload),
            OrganizationChartRecordId.LineShadow => new ShadowRecord(id, payload),
            // The border and shadow of the chart frame, drawn around the chart at the page margins.
            OrganizationChartRecordId.ChartFrameBorder => new BorderRecord(id, payload),
            OrganizationChartRecordId.ChartFrameShadow => new ShadowRecord(id, payload),
            OrganizationChartRecordId.GroupLayout => new GroupLayoutRecord(id, payload),
            OrganizationChartRecordId.BoxLayout => new BoxLayoutRecord(id, payload),
            OrganizationChartRecordId.RootGroup => new RootGroupRecord(id, payload),
            OrganizationChartRecordId.PrintTimeCode => new PrintTimeCodeRecord(id, payload),
            OrganizationChartRecordId.Arrow => new ArrowRecord(id, payload),
            OrganizationChartRecordId.Anchor => new AnchorRecord(id, payload),
            OrganizationChartRecordId.FontIndex => new FontIndexRecord(id, payload),
            OrganizationChartRecordId.Text => new TextRecord(id, payload),
            OrganizationChartRecordId.GlobalInfo => new GlobalInfoRecord(id, payload),
            OrganizationChartRecordId.Footer => new FooterRecord(id, payload),
            OrganizationChartRecordId.StartGroupStyle => new StartGroupStyleRecord(id, payload),
            OrganizationChartRecordId.PictureSize => new PictureSizeRecord(id, payload),
            OrganizationChartRecordId.BitmapHeader => new BitmapHeaderRecord(id, payload),
            OrganizationChartRecordId.BitmapData => new BitmapDataRecord(id, payload),
            OrganizationChartRecordId.PictureData => new PictureDataRecord(id, payload),
            OrganizationChartRecordId.PictureBox => new PictureBoxRecord(id, payload),
            OrganizationChartRecordId.DevMode => new DevModeRecord(id, payload),
            OrganizationChartRecordId.EmbeddedSize => new EmbeddedSizeRecord(id, payload),
            OrganizationChartRecordId.Recalculation => new RecalculationRecord(id, payload),
            OrganizationChartRecordId.FieldFlags => new FieldFlagsRecord(id, payload),
            OrganizationChartRecordId.ExcludeFromCalculations => new ExcludeFromCalculationsRecord(id, payload),
            OrganizationChartRecordId.FitToPages => new FitToPagesRecord(id, payload),
            OrganizationChartRecordId.DocumentHeader => new DocumentHeaderRecord(id, payload),
            OrganizationChartRecordId.WriterNote => new WriterNoteRecord(id, payload),
            OrganizationChartRecordId.EmbeddedDocumentData => new EmbeddedDocumentDataRecord(id, payload),
            OrganizationChartRecordId.Link => new LinkRecord(id, payload),
            OrganizationChartRecordId.LinkLength => new LinkLengthRecord(id, payload),
            OrganizationChartRecordId.BackgroundKey => new BackgroundKeyRecord(id, payload),
            OrganizationChartRecordId.ChartBackgroundKey => new BackgroundKeyRecord(id, payload),
            OrganizationChartRecordId.BackgroundData => new BackgroundDataRecord(id, payload),
            OrganizationChartRecordId.BackgroundLength => new BackgroundLengthRecord(id, payload),
            OrganizationChartRecordId.ReportsLength => new ReportsLengthRecord(id, payload),
            OrganizationChartRecordId.ReportsData => new ReportsDataRecord(id, payload),
            _ when (ushort)id >= 0x4000 =>
                throw new InvalidDataException($"0x{(ushort)id:X4} is a section marker, not a record."),
            OrganizationChartRecordId.CalculationOrder or OrganizationChartRecordId.CalculationOrder32
                when CalculationOrderRecord.Fits(payload.Count) => new CalculationOrderRecord(id, payload),
            // Any other known ID uses the base record.
            _ when Enum.IsDefined(typeof(OrganizationChartRecordId), id) => new OrganizationChartRecord(id, payload),
            // Preserved records: Org Plus writes its object n (0 to 999) back as record 0x1000 + n, and OrgPlus 4 as
            // 0x2000 + n (docs/format/records/0x1000-preserved.md).
            _ when (ushort)id is >= 0x1000 and <= 0x13E7 or >= 0x2000 and <= 0x23E7 => new OrganizationChartRecord(id, payload),
            _ => throw new InvalidDataException($"Unknown record ID: 0x{(ushort)id:X4}"),
        };
    }

    /// <summary>
    /// Checks that the payload holds at least <paramref name="length"/> bytes: a record's constructor calls it with the
    /// end of the last field its properties always read, so a short record is refused as the file is read.
    /// </summary>
    /// <exception cref="InvalidDataException">The payload is shorter.</exception>
    protected void Require(int length) => EnsureAvailable(0, length);

    private void EnsureAvailable(int offset, int count)
    {
        if (offset < 0 || count < 0 || offset > RecordSize - count)
        {
            throw new InvalidDataException(
                $"Record 0x{(ushort)Id:X4} is too short: needs {count} byte(s) at offset {offset} but has {RecordSize} byte(s).");
        }
    }

    protected byte ReadByte(int offset)
    {
        EnsureAvailable(offset, 1);
        return _buffer[_start + offset];
    }

    protected void WriteByte(int offset, byte value)
    {
        EnsureAvailable(offset, 1);
        _buffer[_start + offset] = value;
    }

    protected ushort ReadUInt16(int offset)
    {
        EnsureAvailable(offset, 2);
        return BinaryPrimitives.ReadUInt16LittleEndian(PayloadSpan[offset..]);
    }

    protected void WriteUInt16(int offset, ushort value)
    {
        EnsureAvailable(offset, 2);
        BinaryPrimitives.WriteUInt16LittleEndian(PayloadSpan[offset..], value);
    }

    protected short ReadInt16(int offset)
    {
        EnsureAvailable(offset, 2);
        return BinaryPrimitives.ReadInt16LittleEndian(PayloadSpan[offset..]);
    }

    protected void WriteInt16(int offset, short value)
    {
        EnsureAvailable(offset, 2);
        BinaryPrimitives.WriteInt16LittleEndian(PayloadSpan[offset..], value);
    }

    protected uint ReadUInt32(int offset)
    {
        EnsureAvailable(offset, 4);
        return BinaryPrimitives.ReadUInt32LittleEndian(PayloadSpan[offset..]);
    }

    protected void WriteUInt32(int offset, uint value)
    {
        EnsureAvailable(offset, 4);
        BinaryPrimitives.WriteUInt32LittleEndian(PayloadSpan[offset..], value);
    }

    protected int ReadInt32(int offset)
    {
        EnsureAvailable(offset, 4);
        return BinaryPrimitives.ReadInt32LittleEndian(PayloadSpan[offset..]);
    }

    protected void WriteInt32(int offset, int value)
    {
        EnsureAvailable(offset, 4);
        BinaryPrimitives.WriteInt32LittleEndian(PayloadSpan[offset..], value);
    }

    /// <summary>Copies <paramref name="count"/> bytes from <paramref name="offset"/>.</summary>
    protected byte[] ReadBytes(int offset, int count)
    {
        EnsureAvailable(offset, count);
        return PayloadSpan.Slice(offset, count).ToArray();
    }

    protected long ReadInt64(int offset)
    {
        EnsureAvailable(offset, 8);
        return BinaryPrimitives.ReadInt64LittleEndian(PayloadSpan[offset..]);
    }

    protected void WriteInt64(int offset, long value)
    {
        EnsureAvailable(offset, 8);
        BinaryPrimitives.WriteInt64LittleEndian(PayloadSpan[offset..], value);
    }

    protected double ReadDouble(int offset)
    {
        EnsureAvailable(offset, 8);
        return BinaryPrimitives.ReadDoubleLittleEndian(PayloadSpan[offset..]);
    }

    protected void WriteDouble(int offset, double value)
    {
        EnsureAvailable(offset, 8);
        BinaryPrimitives.WriteDoubleLittleEndian(PayloadSpan[offset..], value);
    }

    /// <summary>
    /// Reads a 4-byte colour. The bytes are stored in the order red, blue, green, flag.
    /// The flag byte is 1 for the application's default colour and 0 for a colour the user picked.
    /// </summary>
    protected System.Drawing.Color ReadColor(int offset)
    {
        EnsureAvailable(offset, 4);
        var b = PayloadSpan[offset..];
        return System.Drawing.Color.FromArgb(b[0], b[2], b[1]);
    }

    /// <summary>Writes a colour's red, blue and green at <paramref name="offset"/>, leaving its flag byte.</summary>
    protected void WriteColor(int offset, System.Drawing.Color value)
    {
        EnsureAvailable(offset, 4);
        var b = PayloadSpan[offset..];
        b[0] = value.R;
        b[1] = value.B;
        b[2] = value.G;
    }

    /// <summary>
    /// Reads a 3-byte colour in the order red, green, blue. Only text colours use this order.
    /// </summary>
    protected System.Drawing.Color ReadRgbColor(int offset)
    {
        EnsureAvailable(offset, 3);
        var b = PayloadSpan[offset..];
        return System.Drawing.Color.FromArgb(b[0], b[1], b[2]);
    }

    protected void WriteRgbColor(int offset, System.Drawing.Color value)
    {
        EnsureAvailable(offset, 3);
        var b = PayloadSpan[offset..];
        b[0] = value.R;
        b[1] = value.G;
        b[2] = value.B;
    }

    /// <summary>
    /// Reads a fixed-length string, dropping any trailing NUL terminators.
    /// </summary>
    protected string ReadString(int offset, int length)
    {
        EnsureAvailable(offset, length);
        var field = PayloadSpan.Slice(offset, length);
        return s_encoding.GetString(field[..(field.LastIndexOfAnyExcept((byte)0) + 1)]);
    }

    /// <summary>
    /// Writes a string into a field of <paramref name="length"/> bytes in code page 1252, filling the rest with NULs.
    /// </summary>
    /// <exception cref="ArgumentException">The string doesn't fit.</exception>
    protected void WriteString(int offset, int length, string value)
    {
        EnsureAvailable(offset, length);
        var field = PayloadSpan.Slice(offset, length);
        if (s_encoding.GetByteCount(value) > length)
        {
            throw new ArgumentException($"\"{value}\" is longer than its field of {length} byte(s).", nameof(value));
        }

        field.Clear();
        s_encoding.GetBytes(value, field);
    }

    protected string ReadNullTerminatedString(int offset, out int bytesRead)
    {
        EnsureAvailable(offset, 0);
        var rest = PayloadSpan[offset..];
        int end = rest.IndexOf((byte)0);
        if (end < 0)
        {
            end = rest.Length;
        }

        bytesRead = end + 1; // +1 for null terminator
        return s_encoding.GetString(rest[..end]);
    }

    /// <summary>
    /// Replaces the NUL-terminated string at <paramref name="offset"/>, with its NUL, by <paramref name="value"/> and a
    /// NUL, moving whatever follows it.
    /// </summary>
    protected void WriteNullTerminatedString(int offset, string value)
    {
        ReadNullTerminatedString(offset, out int old);
        Splice(offset, Math.Min(old, RecordSize - offset), Encode(value, terminate: true));
    }

    /// <summary>Replaces the payload from <paramref name="offset"/> to its end with <paramref name="value"/> in code page 1252.</summary>
    protected void WriteStringToEnd(int offset, string value, bool terminate = false) =>
        Splice(offset, RecordSize - offset, Encode(value, terminate));

    /// <summary>Replaces <paramref name="count"/> bytes at <paramref name="offset"/> with <paramref name="value"/>, resizing the payload.</summary>
    protected void Splice(int offset, int count, ReadOnlySpan<byte> value)
    {
        EnsureAvailable(offset, count);
        if (value.Length == count)
        {
            value.CopyTo(PayloadSpan[offset..]);
            return;
        }

        // A record whose length changes leaves the file's shared buffer for an array of its own.
        var bytes = new byte[RecordSize - count + value.Length];
        PayloadSpan[..offset].CopyTo(bytes);
        value.CopyTo(bytes.AsSpan(offset));
        PayloadSpan[(offset + count)..].CopyTo(bytes.AsSpan(offset + value.Length));
        _buffer = bytes;
        _start = 0;
        RecordSize = bytes.Length;
    }

    /// <summary>Replaces the whole payload.</summary>
    protected void SetPayload(ReadOnlySpan<byte> value) => Splice(0, RecordSize, value);

    private static byte[] Encode(string value, bool terminate)
    {
        var bytes = new byte[s_encoding.GetByteCount(value) + (terminate ? 1 : 0)];
        s_encoding.GetBytes(value, bytes);
        return bytes;
    }
}
