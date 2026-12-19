using System.Text;

namespace OrgPlusChartReader;

/// <summary>
/// A parsed Microsoft Organization Chart (.opx / .ops) file.
/// </summary>
public partial class OrganizationChart
{
    private const int FooterLength = 2 + 2 + 10; // ID + length + payload.

    /// <summary>
    /// The top-level records and sections of the file, in order. The last item is the footer as it was read. Change
    /// the list, its sections' lists and their records' properties to change what <see cref="ToBytes"/> writes.
    /// </summary>
    public List<OrganizationChartRecord> Records { get; }

    /// <summary>
    /// The footer record at the end of the file, as it was read. <see cref="ToBytes"/> writes a new one.
    /// </summary>
    public FooterRecord Footer { get; }

    /// <summary>
    /// Bytes between the end of the root section and the footer that are not part of the chart.
    /// Charts that have been saved over a longer earlier version can contain stale data here.
    /// This is empty for most files. <see cref="ToBytes"/> writes them back; set it empty to leave them out, as the
    /// program's save does.
    /// </summary>
    public byte[] SlackBytes { get; set; }

    /// <summary>
    /// Whether both checksums in the footer match the contents of the file.
    /// A mismatch does not stop the file being read; it usually means the file was modified after it was saved.
    /// </summary>
    public bool IsChecksumValid { get; }

    /// <summary>
    /// Reads a chart from a stream, from its current position to its end.
    /// The stream is not closed and does not need to be seekable.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is null.</exception>
    /// <exception cref="InvalidDataException">The data is not a well-formed organization chart.</exception>
    public OrganizationChart(Stream stream) : this(ReadAll(stream), owned: true)
    {
    }

    /// <summary>
    /// Reads a chart from a byte array.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="InvalidDataException">The data is not a well-formed organization chart.</exception>
    public OrganizationChart(byte[] data) : this(data, owned: false)
    {
    }

    /// <summary>
    /// Opens the chart in a file of any kind the library reads: an <c>.opx</c> or <c>.ops</c> chart, an Org Plus
    /// <c>.ORG</c> chart (imported as the program imports it, docs/format/org.md#importing), or a Word, Excel or
    /// PowerPoint document or OLE storage holding a chart (its first, docs/format/embedding.md). Use
    /// <see cref="Embedding.EmbeddedChart.Find"/> to choose among a document's charts.
    /// </summary>
    /// <exception cref="InvalidDataException">The file holds no chart the library reads, or a malformed one.</exception>
    public static OrganizationChart Open(string path) => Open(File.ReadAllBytes(path), owned: true);

    /// <summary>Opens a chart held in <paramref name="data"/>, of any kind <see cref="Open(string)"/> reads.</summary>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="InvalidDataException">The data holds no chart the library reads, or a malformed one.</exception>
    public static OrganizationChart Open(byte[] data) => Open(data, owned: false);

    private static OrganizationChart Open(byte[] data, bool owned)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.AsSpan().StartsWith("UOCF"u8))
        {
            return new OrganizationChart(data, owned);
        }

        if (OrgPlusChart.IsOrgPlusChart(data))
        {
            return OrgPlusImport.ToChart(new OrgPlusChart(data));
        }

        foreach (var embedded in Embedding.EmbeddedChart.Find(data))
        {
            if (embedded.IsOpx)
            {
                return embedded.Open();
            }
        }

        throw new InvalidDataException("The data holds no organization chart.");
    }

    // The records are views of one array: the file itself when the chart made it, else a copy, so that changing a
    // record never changes the caller's array.
    private OrganizationChart(byte[] data, bool owned)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (!owned)
        {
            data = data.AsSpan().ToArray();
        }

        // The header is 4 bytes: "UOCF"
        if (data.Length < 4 || Encoding.ASCII.GetString(data, 0, 4) != "UOCF")
        {
            throw new InvalidDataException("Invalid file signature");
        }

        // The rest of the file consists of records.
        // Each record starts with a 2-byte ID and a 2-byte length, followed by the data.
        // Sections are different: they have an ID >= 0x4000 and neither length nor data,
        // and are closed by a marker whose ID is the start ID + 0x2000.
        var records = new List<OrganizationChartRecord>();
        var substreamStack = new Stack<OrganizationChartSubstream>();
        bool rootClosed = false;
        int position = 4;
        while (position < data.Length && !rootClosed)
        {
            ushort rawId = ReadUInt16(data, ref position);
            var id = (OrganizationChartRecordId)rawId;
            if (rawId >= 0x6000)
            {
                // This is the end of the current section, which must be the innermost open one.
                if (substreamStack.Count == 0 || rawId != (ushort)substreamStack.Peek().Id + 0x2000)
                {
                    throw new InvalidDataException(
                        $"Unexpected section end marker 0x{rawId:X4} at offset {position - 2}.");
                }

                substreamStack.Pop();
                rootClosed = substreamStack.Count == 0;
            }
            else if (rawId >= 0x4000)
            {
                // This is the start of a new section.
                var substream = new OrganizationChartSubstream(id);
                AddRecord(records, substreamStack, substream);
                substreamStack.Push(substream);
            }
            else
            {
                int recordOffset = position - 2;
                long length = ReadUInt16(data, ref position);
                if (length == 0xFFFF)
                {
                    // A length of 0xFFFF is an escape: the real length follows as a 32-bit value.
                    length = ReadUInt16(data, ref position) | ((long)ReadUInt16(data, ref position) << 16);
                }

                if (length > data.Length - position)
                {
                    throw new InvalidDataException(
                        $"Record 0x{rawId:X4} at offset {recordOffset} declares {length} byte(s) but only {data.Length - position} remain.");
                }

                var recordData = new ArraySegment<byte>(data, position, (int)length);
                position += (int)length;

                AddRecord(records, substreamStack, OrganizationChartRecord.Create(id, recordData));
            }
        }

        if (substreamStack.Count != 0)
        {
            throw new InvalidDataException(
                $"The file ended inside section 0x{(ushort)substreamStack.Peek().Id:X4}: the file is truncated.");
        }

        if (!rootClosed)
        {
            throw new InvalidDataException("The file does not contain a root section.");
        }

        // The footer is the final record of the file. It is usually immediately after the root section,
        // but stale bytes from an earlier save can sit in between.
        int footerOffset = data.Length - FooterLength;
        if (footerOffset < position
            || BitConverter.ToUInt16(data, footerOffset) != (ushort)OrganizationChartRecordId.Footer
            || BitConverter.ToUInt16(data, footerOffset + 2) != FooterLength - 4)
        {
            throw new InvalidDataException("The file does not end with a footer record: the file is truncated.");
        }

        Footer = new FooterRecord(OrganizationChartRecordId.Footer, new ArraySegment<byte>(data, footerOffset + 4, FooterLength - 4));

        // The footer records the length of the file up to (not including) the footer.
        if (Footer.FileSize != footerOffset)
        {
            throw new InvalidDataException(
                $"The footer records a file size of {Footer.FileSize} but the footer starts at offset {footerOffset}.");
        }

        // The checksums are not enforced: files that were edited by hand after saving are otherwise readable.
        var (byteSum, rotateXorChecksum) = FooterRecord.ComputeChecksums(data, footerOffset);
        IsChecksumValid = byteSum == Footer.ByteSum && rotateXorChecksum == Footer.RotateXorChecksum;

        // OrgPlus 5 writes a note after the root section (docs/format/records/0x0d0b-writer-note.md). Take it when it
        // fills the space before the footer exactly, so that stale bytes are never read as one.
        if (footerOffset - position >= 4
            && BitConverter.ToUInt16(data, position) == (ushort)OrganizationChartRecordId.WriterNote
            && BitConverter.ToUInt16(data, position + 2) == footerOffset - position - 4)
        {
            var note = new ArraySegment<byte>(data, position + 4, footerOffset - position - 4);
            records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.WriterNote, note));
            position = footerOffset;
        }

        SlackBytes = data.AsSpan(position, footerOffset - position).ToArray();

        records.Add(Footer);
        Records = records;
    }

    /// <summary>
    /// Every record and section in the chart, depth first: each section comes before its children.
    /// </summary>
    public IEnumerable<OrganizationChartRecord> EnumerateRecords()
    {
        var stack = new Stack<(List<OrganizationChartRecord> Records, int Next)>();
        stack.Push((Records, 0));
        while (stack.Count != 0)
        {
            var (records, next) = stack.Pop();
            if (next == records.Count)
            {
                continue;
            }

            var record = records[next];
            stack.Push((records, next + 1));
            yield return record;
            if (record is OrganizationChartSubstream section)
            {
                stack.Push((section.Records, 0));
            }
        }
    }

    /// <summary>
    /// Writes the chart as a file: the signature, its records and sections as they are now, its slack bytes, and a
    /// footer with both checksums worked out again (docs/format/container.md). A chart read and not changed is
    /// written back as the file it was read from.
    /// </summary>
    public byte[] ToBytes()
    {
        var writer = new OpxWriter(Size(Records) + SlackBytes.Length + 4);
        Write(writer, Records);
        writer.Bytes(SlackBytes);
        return writer.Finish();
    }

    /// <summary>Writes the chart as <see cref="ToBytes"/> does to <paramref name="stream"/>.</summary>
    public void Save(Stream stream) => stream.Write(ToBytes());

    /// <summary>Writes the chart as <see cref="ToBytes"/> does to the file at <paramref name="path"/>, replacing it.</summary>
    public void Save(string path) => File.WriteAllBytes(path, ToBytes());

    private static void Write(OpxWriter writer, List<OrganizationChartRecord> records)
    {
        foreach (var record in records.AsSpan())
        {
            switch (record)
            {
                case FooterRecord:
                    break;
                case OrganizationChartSubstream section:
                    writer.Begin(section.Id);
                    Write(writer, section.Records);
                    writer.End(section.Id);
                    break;
                default:
                    writer.Record(record.Id, record.Payload.Span);
                    break;
            }
        }
    }

    // How many bytes the records take, so the writer's buffer needn't grow.
    private static int Size(List<OrganizationChartRecord> records)
    {
        int size = 0;
        foreach (var record in records.AsSpan())
        {
            size += record is OrganizationChartSubstream section ? 4 + Size(section.Records)
                : record.RecordSize + (record.RecordSize >= 0xFFFF ? 8 : 4);
        }

        return size;
    }

    private static void AddRecord(
        List<OrganizationChartRecord> records,
        Stack<OrganizationChartSubstream> substreamStack,
        OrganizationChartRecord record)
    {
        if (substreamStack.Count != 0)
        {
            substreamStack.Peek().Add(record);
        }
        else
        {
            records.Add(record);
        }
    }

    private static ushort ReadUInt16(byte[] data, ref int position)
    {
        if (data.Length - position < 2)
        {
            throw new InvalidDataException("The file ended unexpectedly: the file is truncated.");
        }

        ushort value = BitConverter.ToUInt16(data, position);
        position += 2;
        return value;
    }

    private static byte[] ReadAll(Stream stream)
    {
        if (stream == null)
        {
            throw new ArgumentNullException(nameof(stream));
        }

        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }
}
