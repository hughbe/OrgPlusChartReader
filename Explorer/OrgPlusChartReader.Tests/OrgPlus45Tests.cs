using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using OrgPlusChartReader.Embedding;
using OrgPlusChartReader.Rendering;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Files written by HumanConcepts' OrgPlus 4 (2002) and OrgPlus 5 (2004) (docs/format/versions.md). The byte-level
/// tests build files record by record; the sample tests read the charts in the programs' installers, which
/// <c>python -m orgharness.orgplus45</c> unpacks into Harness/.cache/orgplus4 and orgplus5, and do nothing when they
/// aren't there.
/// </summary>
public class OrgPlus45Tests
{
    // ---- Building files ----

    private static byte[] Record(ushort id, byte[] payload)
    {
        var bytes = new byte[4 + payload.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, id);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), (ushort)payload.Length);
        payload.CopyTo(bytes, 4);
        return bytes;
    }

    private static byte[] Section(ushort id, params byte[][] records)
    {
        var bytes = new List<byte>();
        bytes.AddRange(BitConverter.GetBytes(id));
        foreach (var record in records)
        {
            bytes.AddRange(record);
        }

        bytes.AddRange(BitConverter.GetBytes((ushort)(id + 0x2000)));
        return bytes.ToArray();
    }

    /// <summary>A file: the signature, the items, then a footer with the right checksums.</summary>
    private static byte[] File(params byte[][] items)
    {
        var bytes = new List<byte>(Encoding.ASCII.GetBytes("UOCF"));
        foreach (var item in items)
        {
            bytes.AddRange(item);
        }

        var body = bytes.ToArray();
        var (sum, xor) = FooterRecord.ComputeChecksums(body, body.Length);
        var footer = new byte[14];
        BinaryPrimitives.WriteUInt16LittleEndian(footer, 0x0FFF);
        BinaryPrimitives.WriteUInt16LittleEndian(footer.AsSpan(2), 10);
        BinaryPrimitives.WriteUInt16LittleEndian(footer.AsSpan(4), 10);
        BinaryPrimitives.WriteUInt16LittleEndian(footer.AsSpan(6), sum);
        BinaryPrimitives.WriteUInt16LittleEndian(footer.AsSpan(8), xor);
        BinaryPrimitives.WriteUInt32LittleEndian(footer.AsSpan(10), (uint)body.Length);
        return body.Concat(footer).ToArray();
    }

    private static IEnumerable<OrganizationChartRecord> Flatten(IEnumerable<OrganizationChartRecord> records)
    {
        foreach (var record in records)
        {
            yield return record;
            if (record is OrganizationChartSubstream substream)
            {
                foreach (var child in Flatten(substream.Records))
                {
                    yield return child;
                }
            }
        }
    }

    private static byte[] U32(uint value) => BitConverter.GetBytes(value);

    private static byte[] Gzip(byte[] data)
    {
        using var output = new MemoryStream();
        using (var gzip = new GZipStream(output, CompressionLevel.Optimal))
        {
            gzip.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>A background as BGSCache_PersistMem writes it, after its key (docs/format/records/0x4016-backgrounds.md).</summary>
    private static byte[] BackgroundData(uint key, uint style, byte[] solid, string texture = "", string picture = "",
        byte[]? jpeg = null)
    {
        var bytes = new List<byte>();
        bytes.AddRange(U32(key));
        bytes.AddRange(U32(0)); // version
        bytes.AddRange(U32(style));
        bytes.AddRange(U32(1)); // box alignment
        bytes.AddRange(solid);
        bytes.AddRange(new byte[] { 0xFF, 0x00, 0x00, 0x00 }); // gradient colour 1: red, as a COLORREF
        bytes.AddRange(new byte[] { 0x00, 0x00, 0xFF, 0x00 }); // gradient colour 2: blue
        bytes.AddRange(U32(1)); // gradient type
        bytes.AddRange(U32(5)); // gradient style
        bytes.AddRange(U32(2)); // gradient variant
        foreach (var text in new[] { texture, picture })
        {
            bytes.Add((byte)text.Length); // a CArchive string under 255 bytes
            bytes.AddRange(Encoding.ASCII.GetBytes(text));
        }

        bytes.AddRange(U32(0x2FE00000)); // aspect ratio
        bytes.AddRange(new byte[] { 0x00, 0xFF, 0x00, 0x00 }); // pattern colour: green
        if (jpeg == null)
        {
            bytes.AddRange(U32(0)); // no picture
        }
        else
        {
            bytes.AddRange(U32(1)); // a handle
            bytes.AddRange(U32(1)); // JPEG
            bytes.AddRange(U32((uint)jpeg.Length));
            bytes.AddRange(jpeg);
        }

        bytes.AddRange(U32(0)); // no texture
        return bytes.ToArray();
    }

    // ---- Byte-level ----

    [Fact]
    public void Background_IsReadFromItsChunks()
    {
        // docs/format/records/0x4016-backgrounds.md: a section per background, with the total length (0x00A4), then
        // the data in chunks (0x00A3) that are joined before reading.
        var jpeg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 0xFF, 0xD9 };
        byte[] data = BackgroundData(0x04BE31D0, 3, new byte[] { 0x10, 0x20, 0x30, 0x00 }, picture: @"C:\saw.bmp", jpeg: jpeg);
        var chart = new OrganizationChart(File(Section(0x4001, Section(0x4002, Section(0x4003,
            Section(0x4016, Section(0x4020,
                Record(0x00A4, U32((uint)data.Length)),
                Record(0x00A3, data[..10]),
                Record(0x00A3, data[10..]))),
            Record(0x00A2, U32(0x04BE31D0)))))));

        Assert.True(chart.IsChecksumValid);
        var records = Flatten(chart.Records).ToList();
        Assert.Equal((uint)data.Length, records.OfType<BackgroundLengthRecord>().Single().Length);
        var key = records.OfType<BackgroundKeyRecord>().Single();
        Assert.Equal(OrganizationChartRecordId.ChartBackgroundKey, key.Id);
        Assert.Equal(0x04BE31D0u, key.Key);

        var background = Background.Read(records.OfType<BackgroundDataRecord>());
        Assert.Equal(0x04BE31D0u, background.Key);
        Assert.Equal(BackgroundStyle.Picture, background.Style);
        Assert.Equal(1u, background.BoxAlign);
        Assert.Equal((0x10, 0x20, 0x30), (background.SolidColor.R, background.SolidColor.G, background.SolidColor.B));
        Assert.False(background.IsTransparent);
        Assert.Equal((255, 0, 0), (background.GradientColor1.R, background.GradientColor1.G, background.GradientColor1.B));
        Assert.Equal((0, 0, 255), (background.GradientColor2.R, background.GradientColor2.G, background.GradientColor2.B));
        Assert.Equal((1u, 5u, 2u), (background.GradientType, background.GradientStyle, background.GradientVariant));
        Assert.Equal(("", @"C:\saw.bmp"), (background.TextureFile, background.PictureFile));
        Assert.Equal(0x2FE00000u, background.AspectRatio);
        Assert.Equal((0, 255, 0), (background.PatternColor.R, background.PatternColor.G, background.PatternColor.B));
        Assert.Equal(jpeg, background.Picture);
        Assert.Null(background.Texture);
    }

    [Fact]
    public void Background_FourthByteFF_IsTransparent()
    {
        var background = Background.Read(BackgroundData(1, 0, new byte[] { 0xFF, 0xFF, 0xFF, 0xFF }));
        Assert.Equal(BackgroundStyle.Solid, background.Style);
        Assert.True(background.IsTransparent);
    }

    [Fact]
    public void Background_TrailingOrMissingBytes_Throw()
    {
        byte[] data = BackgroundData(1, 0, new byte[4]);
        Assert.Throws<InvalidDataException>(() => Background.Read(data.Concat(new byte[] { 0 }).ToArray()));
        Assert.Throws<InvalidDataException>(() => Background.Read(data[..^1]));
    }

    [Fact]
    public void Link_FollowsItsLength()
    {
        // docs/format/records/0x009d-0x009e-link.md: a u32 length, then the link and a NUL; field kind 6 is a link.
        var chart = new OrganizationChart(File(Section(0x4001,
            Record(0x0012, BitConverter.GetBytes((ushort)6)),
            Record(0x009E, U32(15)),
            Record(0x009D, Encoding.ASCII.GetBytes("mailto:a@b.com.\0")))));
        var records = Flatten(chart.Records).ToList();
        Assert.Equal(BoxTextPartTypeRecord.BoxTextPartType.Link, records.OfType<BoxTextPartTypeRecord>().Single().Type);
        Assert.Equal(15u, records.OfType<LinkLengthRecord>().Single().Length);
        Assert.Equal("mailto:a@b.com.", records.OfType<LinkRecord>().Single().Value);
    }

    [Fact]
    public void PreservedObject_32BitRange_IsPreserved()
    {
        // docs/format/records/0x1000-preserved.md: OrgPlus 4 numbers its preserved objects from 0x2000.
        var chart = new OrganizationChart(File(Section(0x4001, Record(0x2000, new byte[] { 1, 2, 3, 4 }), Record(0x23E7, new byte[1]))));
        var records = Flatten(chart.Records).Where(r => r.Id is OrganizationChartRecordId.CalculationOrder32 or (OrganizationChartRecordId)0x23E7).ToList();
        Assert.Equal(2, records.Count);
        Assert.Equal(new byte[] { 1, 2, 3, 4 }, records[0].Payload.ToArray());
    }

    [Fact]
    public void CalculationOrder32_ReadsTheOrderAndTheDependants()
    {
        // docs/format/records/0x1000-preserved.md: a handle, 30 field numbers, 30 × 30 dependants, then the "no order" flag.
        var values = Enumerable.Repeat(-1, 932).ToArray();
        values[0] = 0x02230000;
        values[1] = 4; // field 4 is calculated first
        values[2] = 6;
        values[1 + 30 + 3 * 30] = 4; // field 3's value is used by field 4's formula, and so by 6's
        values[1 + 30 + 3 * 30 + 1] = 6;
        values[931] = 0;
        var bytes = values.SelectMany(BitConverter.GetBytes).ToArray();
        var chart = new OrganizationChart(File(Section(0x4001, Record(0x2000, bytes))));
        var order = Flatten(chart.Records).OfType<CalculationOrderRecord>().Single();
        Assert.True(order.Is32Bit);
        Assert.Equal(0x02230000u, order.Handle);
        Assert.Equal(new ushort[] { 4, 6 }, order.Order);
        Assert.Equal(new ushort[] { 4, 6 }, order.Dependants[3]);
        Assert.Empty(order.Dependants[2]);
        Assert.True(order.HasOrder);
    }

    private static byte[] Header(ushort kind, int positions, double created, string text)
    {
        var bytes = new byte[58 + text.Length * 2];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 0x0000C000);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(4), kind);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(6), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(8), 498);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(10), 1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(12), -1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(16), -1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(20), positions);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(24), -1);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(28), -1);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(32), BitConverter.DoubleToInt64Bits(created));
        for (int i = 0; i < 4; i++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(48 + i * 2), 1);
        }

        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(56), (ushort)(text.Length + 1));
        Encoding.Unicode.GetBytes(text).CopyTo(bytes, 58);
        return bytes;
    }

    [Fact]
    public void DocumentHeader_IsDecoded()
    {
        // docs/format/records/0x0004-document-header.md
        var chart = new OrganizationChart(File(Record(0x0004, Header(5, 47, 38151.5, "Example")), Section(0x4001)));
        var header = Flatten(chart.Records).OfType<DocumentHeaderRecord>().Single();
        Assert.Equal(DocumentFlags.Compressed | DocumentFlags.HasPreview, header.Flags);
        Assert.Equal(OrgPlus5DocumentKind.Chart, header.Kind);
        Assert.Equal(TemplateType.Branch, header.TemplateType);
        Assert.Equal(0x000101F2u, header.FormatVersion);
        Assert.Equal(-1, header.RefreshableHierarchyId);
        Assert.Equal(-1, header.ImportId);
        Assert.Equal(-1, header.UniqueFieldId);
        Assert.Equal(47, header.OfficeCount);
        Assert.Equal(new DateTime(2004, 6, 13, 12, 0, 0), header.Imported);
        Assert.Null(header.Refreshed);
        Assert.Equal(("", "", "", "", "Example"), (header.Title, header.Company, header.Manager, header.ContactInfo, header.Comments));
    }

    [Fact]
    public void DocumentHeader_ReadsEachString()
    {
        var strings = new[] { "Chart", "", "Ann", "555", "Note" }
            .SelectMany(s => BitConverter.GetBytes((ushort)(s.Length + 1)).Concat(Encoding.Unicode.GetBytes(s)));
        var chart = new OrganizationChart(File(Record(0x0004, Header(5, 1, 0, "")[..48].Concat(strings).ToArray()), Section(0x4001)));
        var header = Flatten(chart.Records).OfType<DocumentHeaderRecord>().Single();
        Assert.Equal(("Chart", "", "Ann", "555", "Note"), (header.Title, header.Company, header.Manager, header.ContactInfo, header.Comments));
    }

    [Fact]
    public void Reports_AreRecognised()
    {
        // docs/format/records/0x4022-reports.md
        var chart = new OrganizationChart(File(Section(0x4001, Section(0x4002, Section(0x4003, Section(0x4022,
            Record(0x00A8, U32(5)), Record(0x00A7, new byte[] { 1, 2, 3 }), Record(0x00A7, new byte[] { 4, 5 })))))));
        var records = Flatten(chart.Records).ToList();
        Assert.Contains(records, r => r.Id == OrganizationChartRecordId.ReportsSection);
        Assert.Equal(5u, records.OfType<ReportsLengthRecord>().Single().Length);
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, records.OfType<ReportsDataRecord>().SelectMany(r => r.Data.ToArray()).ToArray());
    }

    [Fact]
    public void Reports_AreDecoded()
    {
        // docs/format/records/0x4022-reports.md: made by hand from the writer's code, as no sample has reports.
        var style = I32(-12, 0, 0, 0, 700).Concat(new byte[] { 1, 0, 0, 0, 0, 0, 0, 0 }).Concat(Padded("Arial", 32))
            .Concat(I32(0x0000FF)).Concat(I32(0xFFFFFF)).ToArray();
        byte[] styled = [0, .. style], plain = [1];
        byte[] report =
        [
            0xFE, 0x06, 0x01, 0xFE, .. I32(5), .. Encoding.ASCII.GetBytes("Costs"),
            .. I32(1), .. I32(3), .. styled, .. I32(2),
            .. I32(2), .. I32(0), .. styled, .. I32(4), .. plain,
            .. I32(1), 1, .. I32(4),
            // A comparison of field 4 with a number, and field 0 with text.
            .. I32(1, 1), .. I32(3, 5), .. I32(4, 4), .. I32(5), 5, 0, .. BitConverter.GetBytes(2.5),
            .. I32(3, 0), .. I32(4, 0), .. I32(5), 8, 0, .. Encoding.Unicode.GetBytes("New\0"),
            .. I32(1), .. I32(-1), .. I32(1, 4), .. styled, .. I32(0), .. plain, .. I32(2, 4, 5), .. plain, .. I32(0), .. plain, .. I32(0), .. plain,
            0, 1, .. styled, .. plain, .. plain, .. plain, 1,
        ];
        byte[] data = [0xFD, 0x00, 0x01, 0xFD, .. I32(1, report.Length), .. report];
        var chart = new OrganizationChart(File(Section(0x4001, Section(0x4002, Section(0x4003, Section(0x4022,
            Record(0x00A8, U32((uint)data.Length)), Record(0x00A7, data[..50]), Record(0x00A7, data[50..])))))));

        var found = Assert.Single(OrgPlus5Report.Read(chart));
        Assert.Equal("Costs", found.Name);
        var group = Assert.Single(found.Groups);
        Assert.Equal((3, 2), (group.Field, group.Option));
        Assert.Equal(new ReportTextStyle("Arial", -12, 700, true, false, false, System.Drawing.Color.FromArgb(255, 0, 0)), group.Style);
        Assert.Equal([0, 4], found.Columns.Select(column => column.Field));
        Assert.Null(found.Columns[1].Style);
        Assert.Equal(new ReportSort(4, true), Assert.Single(found.SortedBy));
        Assert.Equal(ReportConditionKind.Logical, found.Filter!.Kind);
        Assert.Equal(4, found.Filter.Operands[0]!.Operands[0]!.Field);
        Assert.Equal(2.5, found.Filter.Operands[0]!.Operands[1]!.Value);
        Assert.Equal("New", found.Filter.Operands[1]!.Operands[1]!.Value);
        var summary = Assert.Single(found.Summaries);
        Assert.Null(summary.GroupField);
        Assert.Equal([ReportSummaryKind.Total, ReportSummaryKind.Minimum], summary.Lines.Select(line => line.Kind));
        Assert.Equal([4, 5], summary.Lines[1].Fields);
        Assert.Equal([true, false, false, false], found.Styles.Select(part => part != null));

        // Cut anywhere, the data is refused rather than misread.
        for (int length = 0; length < data.Length; length++)
        {
            Assert.Throws<InvalidDataException>(() => OrgPlus5Report.Read(data.AsSpan(0, length)));
        }

        Assert.Empty(OrgPlus5Report.Read(new OrganizationChart(File(Section(0x4001)))));
    }

    private static byte[] I32(params int[] values) => values.SelectMany(BitConverter.GetBytes).ToArray();

    private static byte[] Padded(string text, int length)
    {
        var bytes = new byte[length];
        Encoding.ASCII.GetBytes(text, bytes);
        return bytes;
    }

    [Fact]
    public void PropertyStream_EveryType()
    {
        // docs/format/property-stream.md: a project (-48) holding one object of class 100 with a property of each type.
        byte[] stream =
        [
            0xEF, 0x80, 0x00, Tag(1, 10), 0xBF, 0xFF, 0xFF, // LastUniqueId = 0x3FFF
            0x80, 0x64, 0xC4, // class 100, id -5
            Tag(0, 0), 7, Tag(0, 1), 0xC0 | 61, 1, 2, Tag(0, 2), 0xFE, 0xFF, Tag(0, 3), 0xC0 | 59, 0xAC, 0x20, 0x41, 0,
            Tag(0, 4), 4, 3, 2, 1, Tag(0, 5), 0xC0 | 55, 1, 0, 0, 0, 2, 0, 0, 0, Tag(0, 6), 0x10, 0x27, 0, 0, 0, 0, 0, 0,
            Tag(0, 8), .. BitConverter.GetBytes(1.5), Tag(0, 9), 0xC0 | 47, .. BitConverter.GetBytes(0.25), .. BitConverter.GetBytes(0.5),
            Tag(0, 10), 0x00, 0x00, 0x00, 0x01, Tag(0, 11), 0xC0 | 60, (byte)'a', 0xE9, (byte)'b', Tag(0, 12), 0xFF,
            0xC0, 0xC0, 0xC0, 0xC0, 9, 9, // the ends of both, and two bytes nothing reads
        ];
        var project = new OrgPlus5Project(stream);
        Assert.Equal((2, stream.Length - 2), (project.Count, project.Length));
        Assert.Equal(OrgPlus5Class.Project, project.Root.Class);
        Assert.Equal("LastUniqueId", project.Root.Properties[0].Name);
        Assert.Equal(0x3FFF, project.Root.Integer(1));
        Assert.Null(project.Root.Parent);
        var item = Assert.Single(project.Root.Children);
        Assert.Equal(((OrgPlus5Class)100, -5, project.Root), (item.Class, item.Id, item.Parent!.Value));
        var values = item.Properties;
        Assert.Equal(12, values.Count);
        Assert.Equal(7, values[0].Int32);
        Assert.Equal(new byte[] { 1, 2 }, values[1].Data.ToArray());
        Assert.Equal(-2, values[2].Int32);
        Assert.Equal("€A", values[3].Text);
        Assert.Equal(0x01020304, values[4].Int32);
        Assert.Equal(8, values[5].Data.Length);
        Assert.Equal(1m, values[6].Money);
        Assert.Equal(1.5, values[7].Double);
        Assert.Equal([0.25, 0.5], values[8].Doubles);
        Assert.Equal(0x4001, values[9].Int32);
        Assert.Equal((0x4001, "€A"), (item.UniqueId!.Value, item.Name));
        Assert.Equal("aéb", values[10].Text);

        for (int length = 0; length < stream.Length - 2; length++)
        {
            Assert.Throws<InvalidDataException>(() => new OrgPlus5Project(stream.AsMemory(0, length)));
        }

        Assert.Throws<InvalidDataException>(() => new OrgPlus5Project(new byte[] { 0xC0, 0xC0 }));

        // Tags below 0x3F need a byte of 0xC0 or more, and these are all below it.
        static byte Tag(int key, int type) => (byte)(0xC0 | -1 - ((key << 4 | type) - 63));
    }

    [Fact]
    public void DocumentHeader_Short_HasNoDates()
    {
        var chart = new OrganizationChart(File(Record(0x0004, Header(5, 3, 0, "")[..24]), Section(0x4001)));
        var header = Flatten(chart.Records).OfType<DocumentHeaderRecord>().Single();
        Assert.Equal(3, header.OfficeCount);
        Assert.Equal(-1, header.ImportId);
        Assert.Null(header.Imported);
        Assert.Equal("", header.Comments);
    }

    private static byte[] Ovx(byte[] body)
    {
        var bytes = Header(5, 1, 0, "")[..48].ToList();
        bytes[0] = (byte)'o';
        bytes[1] = (byte)'v';
        bytes[2] = (byte)'x';
        bytes[3] = 0;
        bytes.AddRange(U32((uint)body.Length));
        bytes.AddRange(body);
        return bytes.ToArray();
    }

    [Fact]
    public void Document_IsJoinedAndDecompressed()
    {
        // docs/format/records/0x4023-embedded-document.md: the document, compressed, in chunks of the document section.
        var body = Enumerable.Range(0, 300).Select(i => (byte)i).ToArray();
        byte[] stored = Gzip(Ovx(body));
        var chart = new OrganizationChart(File(Section(0x4001, Section(0x4002,
            Section(0x4023, Record(0x00AA, stored[..20]), Record(0x00AA, stored[20..])))),
            Record(0x0D0B, Encoding.ASCII.GetBytes(" Preview. Version 5.1.0. Embeded ovx. Compressed. Build 5.0.137.0\0"))));

        var document = OrgPlus5Document.Read(chart)!;
        Assert.Equal("ovx", document.Signature);
        Assert.Equal(OrgPlus5DocumentKind.Chart, document.Header!.Kind);
        Assert.Equal(300, document.BodyLength);
        Assert.Equal(body, document.Body);
        Assert.False(Flatten(chart.Records).OfType<WriterNoteRecord>().Single().IsProtected);
    }

    [Fact]
    public void Document_Ov5_HasNoHeader()
    {
        var data = Encoding.ASCII.GetBytes("ov5\0").Concat(new byte[] { 0xEF, 0x80, 0x00 }).ToArray();
        var document = new OrgPlus5Document(Gzip(data));
        Assert.Equal("ov5", document.Signature);
        Assert.Null(document.Header);
        Assert.Equal(new byte[] { 0xEF, 0x80, 0x00 }, document.Body);
    }

    [Fact]
    public void Document_OvxFile_CompressesOnlyTheBody()
    {
        // A .ovx file: the header uncompressed, the length of what follows, then the body compressed.
        var body = Encoding.ASCII.GetBytes("the property stream");
        var compressed = Gzip(body);
        var data = Ovx(compressed);
        var document = new OrgPlus5Document(data);
        Assert.Equal(compressed.Length, document.BodyLength);
        Assert.Equal(body, document.Body);
    }

    [Fact]
    public void Document_Encrypted_Throws()
    {
        Assert.Throws<InvalidDataException>(() => new OrgPlus5Document(new byte[] { 0x12, 0x34, 0x56, 0x78, 0, 0 }));
    }

    [Fact]
    public void Document_ClassicChart_IsNull()
    {
        Assert.Null(OrgPlus5Document.Read(new OrganizationChart(File(Section(0x4001)))));
    }

    /// <summary>The file without the first record of each of <paramref name="ids"/> in the canvas, its footer remade.</summary>
    private static byte[] WithoutCanvasRecords(byte[] file, params ushort[] ids) => WithoutRecords(file, false, ids);

    // The first of each record in the canvas section, or with every, all of them there and in its groups.
    private static byte[] WithoutRecords(byte[] file, bool every, params ushort[] ids)
    {
        var kept = new List<byte>(file[..4]);
        var removed = new HashSet<ushort>();
        int position = 4, depth = 0, footer = file.Length - 14;
        bool inCanvas = false;
        while (position < footer)
        {
            ushort id = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(position));
            int length = id >= 0x4000 ? 2 : 4 + BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(position + 2));
            if (id >= 0x6000)
            {
                depth--;
                inCanvas &= id != 0x6003;
            }
            else if (id >= 0x4000)
            {
                depth++;
                inCanvas |= id == 0x4003;
            }

            bool drop = inCanvas && id < 0x4000 && ids.Contains(id) && (removed.Add(id) || every);
            if (!drop)
            {
                kept.AddRange(file.AsSpan(position, length).ToArray());
            }

            position += length;
        }

        Assert.Equal(ids.Length, removed.Count);
        Assert.Equal(0, depth);
        var body = kept.Skip(4).ToArray();
        return File(body);
    }

    [Fact]
    public void Chart_CanvasWithoutDefaults_UsesThoseOfANewChart()
    {
        // docs/format/structure.md#defaults: OrgPlus 5's preview has none of the canvas defaults. The 1995 build then
        // keeps those of a new chart: without them, a chart of its own lays out unchanged
        // (Harness/tests/test_findings.py::test_missing_canvas_defaults_are_a_new_charts).
        byte[] original = System.IO.File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Structure", "CoManagers.opx"));
        byte[] stripped = WithoutCanvasRecords(original, 0x0053, 0x0054, 0x0056, 0x0092, 0x0093);
        var fonts = FontCatalog.Installed;
        var expected = ChartLayout.Compute(new OrganizationChart(original), fonts);
        var actual = ChartLayout.Compute(new OrganizationChart(stripped), fonts);
        Assert.Equal(expected.Boxes.Select(b => (b.OutlineLeft, b.OutlineTop, b.OutlineRight, b.OutlineBottom)),
            actual.Boxes.Select(b => (b.OutlineLeft, b.OutlineTop, b.OutlineRight, b.OutlineBottom)));
        static int Lines(ChartLayout layout) => layout.Draw().Primitives.Count(p => p.Kind == PrimitiveKind.Line);
        Assert.Equal(Lines(expected), Lines(actual));
    }

    [Fact]
    public void Chart_BoxesWithoutRecordsOnACanvasWithout_AreANewChartsBoxes()
    {
        // docs/format/structure.md#defaults: a single black border and no shadow, and lines of the default pen with
        // no shadow (Harness/tests/test_findings.py::test_missing_canvas_defaults_are_a_new_charts).
        byte[] original = System.IO.File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Structure", "CoManagers.opx"));
        var chart = Chart.From(new OrganizationChart(WithoutRecords(original, true, 0x0053, 0x0056, 0x0092, 0x0093)));
        Assert.Equal(BorderRecord.BorderStyle.Single1, chart.DefaultBorder.Style);
        Assert.Null(chart.DefaultLine);
        Assert.All(chart.Boxes, box => Assert.Equal((BorderRecord.BorderStyle.Single1, (ShadowRecord?)null), (box.Border.Style, box.Shadow)));
        Assert.All(chart.Groups, group => Assert.Null(group.LineShadow));
    }

    // ---- The installers' charts ----

    private static string? Installer(int version)
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
        {
            string path = Path.Combine(directory.FullName, "Harness", ".cache", $"orgplus{version}");
            if (Directory.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    private static List<string> Charts(int version) => Installer(version) is { } folder
        ? Directory.GetFiles(folder)
            .Where(p => Path.GetExtension(p).ToLowerInvariant() is ".opx" or ".ops" or ".opxt")
            .Where(p => !System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileNameWithoutExtension(p), @" \d+$"))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList()
        : new List<string>();

    [Fact]
    public void OrgPlus4_Charts_AreTheClassicFormat()
    {
        // docs/format/versions.md: OrgPlus 4 writes writer id 2, the classic versions, its own banner, 0x0FFD version
        // 4, and keeps its backgrounds in the canvas.
        var paths = Charts(4);
        if (Installer(4) == null)
        {
            return;
        }

        Assert.Equal(46, paths.Count);
        foreach (string path in paths)
        {
            var chart = new OrganizationChart(System.IO.File.ReadAllBytes(path));
            Assert.True(chart.IsChecksumValid, path);
            var records = Flatten(chart.Records).ToList();
            Assert.Equal(VersionBRecord.WriterId.OrgPlusForWindows, records.OfType<VersionBRecord>().Single().Writer);
            Assert.Equal(4, records.OfType<GlobalInfoRecord>().Single().Version);
            Assert.Contains("HumanConcepts", Encoding.ASCII.GetString(records.Single(r => r.Id == OrganizationChartRecordId.Copyright).Payload.ToArray()));
            Assert.DoesNotContain(records, r => r.Id is OrganizationChartRecordId.EmbeddedDocumentSection or OrganizationChartRecordId.DocumentHeader);

            // Every background reads to its end, and every key refers to one of them.
            var backgrounds = records.OfType<OrganizationChartSubstream>()
                .Where(s => s.Id == OrganizationChartRecordId.BackgroundSection)
                .Select(s => (Length: s.Records.OfType<BackgroundLengthRecord>().Single().Length,
                    Data: s.Records.OfType<BackgroundDataRecord>().SelectMany(c => c.Data.ToArray()).ToArray()))
                .ToList();
            Assert.All(backgrounds, b => Assert.Equal(b.Length, (uint)b.Data.Length));
            var keys = backgrounds.Select(b => Background.Read(b.Data).Key).ToHashSet();
            Assert.All(records.OfType<BackgroundKeyRecord>(), k => Assert.Contains(k.Key, keys));

            // A link's length doesn't count its NUL.
            Assert.All(records.OfType<LinkRecord>(), link => Assert.Contains(records.OfType<LinkLengthRecord>(),
                length => length.Length == CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetByteCount(link.Value)));

            // Every chart has a calculation order, empty in all of them, as no sample has a formula field
            // (docs/format/records/0x1000-preserved.md).
            var order = Assert.Single(records.OfType<CalculationOrderRecord>());
            Assert.True(order.Is32Bit && !order.HasOrder);
            Assert.Empty(order.Order);
            Assert.All(order.Dependants, Assert.Empty);
            Assert.DoesNotContain(records, r => (ushort)r.Id is > 0x2000 and <= 0x23E7 or >= 0x1000 and <= 0x13E7);
        }
    }

    [Fact]
    public void OrgPlus5_Charts_HoldTheirDocument()
    {
        // docs/format/records/0x4023-embedded-document.md: a preview chart with 0x0FFD version 34 and the document beside it.
        var paths = Charts(5).Where(p => !p.EndsWith(".opxt0", StringComparison.Ordinal)).ToList();
        if (Installer(5) == null)
        {
            return;
        }

        Assert.Equal(68, paths.Count);
        foreach (string path in paths)
        {
            var chart = new OrganizationChart(System.IO.File.ReadAllBytes(path));
            Assert.True(chart.IsChecksumValid, path);
            var records = Flatten(chart.Records).ToList();
            Assert.Equal(VersionBRecord.WriterId.OrgPlusForWindows, records.OfType<VersionBRecord>().Single().Writer);
            Assert.Equal(34, records.OfType<GlobalInfoRecord>().Single().Version);
            var header = Assert.IsType<DocumentHeaderRecord>(chart.Records[0]);
            Assert.Single(Chart.From(chart).Boxes); // the preview: one box saying the chart needs OrgPlus 5

            var document = OrgPlus5Document.Read(chart)!;
            var note = records.OfType<WriterNoteRecord>().SingleOrDefault();
            // The early documents, "ov5", have no header of their own; files from the earliest builds also have a
            // 24-byte 0x0004 and no note.
            Assert.Equal(note == null, header.Payload.ToArray().Length == 24);
            // Compressed, with a preview; a template's type only in a template; five strings in a long record
            // (docs/format/records/0x0004-document-header.md).
            Assert.Equal(DocumentFlags.Compressed | DocumentFlags.HasPreview, header.Flags);
            Assert.Equal(0x000101F2u, header.FormatVersion);
            Assert.True(header.Kind == OrgPlus5DocumentKind.Template || header.TemplateType == TemplateType.Chart, path);
            Assert.True(header.Comments is "" or "Example", path);
            Assert.Equal(header.RefreshableHierarchyId == -1, header.Imported == null);
            Assert.True(header.Refreshed >= header.Imported || header.Imported == null, path);
            if (document.Signature == "ovx")
            {
                Assert.Equal(header.Kind, document.Header!.Kind);
                Assert.Equal(header.OfficeCount, document.Header.OfficeCount);
                Assert.Equal(document.BodyLength, document.Body.Length);
            }
            else
            {
                Assert.Equal("ov5", document.Signature);
                Assert.Null(document.Header);
            }

            // docs/format/property-stream.md: the whole stream is read; the header counts the offices, and the
            // positions without one are the groups and each sub-chart's own root.
            var project = document.Project;
            Assert.Equal(OrgPlus5Class.Project, project.Root.Class);
            Assert.True(project.Length == document.Body.Length || document.Signature == "ov5", path);
            var offices = project.Objects.Where(o => o.Class == OrgPlus5Class.Office).Select(o => o.Id).ToHashSet();
            Assert.Equal(header.Kind == OrgPlus5DocumentKind.Template ? 0 : offices.Count, header.OfficeCount);
            foreach (var position in project.Objects.Where(o => o.Class == OrgPlus5Class.Position && o.Id != -1))
            {
                Assert.Equal(offices.Contains(position.Id), position.Property(5) != null);
            }

            // What a property refers to exists.
            foreach (var item in project.Objects.Where(o => o.Class is OrgPlus5Class.Office or OrgPlus5Class.Position))
            {
                if (item.Class == OrgPlus5Class.Position)
                {
                    Assert.NotNull(project.Find(OrgPlus5Class.Shadow, item.Integer(7)!.Value));
                    Assert.NotNull(project.Find(OrgPlus5Class.Background, item.Integer(8)!.Value));
                    Assert.NotNull(project.Find(OrgPlus5Class.BoxFormat, item.Integer(9)!.Value));
                    Assert.NotNull(project.Find(OrgPlus5Class.BoxLayout, item.Integer(10)!.Value));
                    Assert.NotNull(project.Find(OrgPlus5Class.Spacing, item.Integer(11)!.Value));
                }
                else if (item.Integer(1) is { } person)
                {
                    Assert.Equal(person, project.PersonOf(item)!.Value.Id);
                }
            }

            if (note != null)
            {
                Assert.StartsWith(" Preview.", note.Text);
                Assert.False(note.IsProtected);
            }
        }
    }

    [Fact]
    public void OrgPlus5_Project_GivesTheChart()
    {
        // docs/format/property-stream.md: the boxes of the first tutorial's chart, with the names in them.
        if (Installer(5) is not { } folder)
        {
            return;
        }

        var project = OrgPlus5Document.Read(OrganizationChart.Open(Path.Combine(folder, "Tutorial1.opx")))!.Project;
        Assert.Equal(611, project.Count);
        Assert.Equal("Name", project.Find(OrgPlus5Class.FieldDefinition, 0)!.Value.Name);
        var root = project.Objects.Single(o => o.Class == OrgPlus5Class.Position && o.Id == -1);
        var top = root.Children.Single(o => o.Class == OrgPlus5Class.Position);
        Assert.Equal(2, top.Id);
        Assert.Equal("(0.625, 0.125)", $"({string.Join(", ", top.Property(2)!.Value.Doubles)})");

        // Below the top box: the assistants' group, which has no office, and four managers.
        var below = top.Children.Where(o => o.Class == OrgPlus5Class.Position).ToList();
        Assert.Equal([3, 5, 22, 9, 16], below.Select(o => o.Id));
        Assert.Null(project.PersonOf(below[0]));
        Assert.Equal(19, project.Objects.Where(o => o.Class == OrgPlus5Class.Position && project.PersonOf(o) is { } p && p.Field(0)?.Text(2) is { Length: > 0 })
            .Select(o => o.Id).Distinct().Count());
    }

    [Fact]
    public void OrgPlus5_EmbeddedInWord_Opens()
    {
        // docs/format/embedding.md: OrgPlus 5 keeps the file alone in the object's CONTENTS stream.
        if (Installer(5) is not { } folder)
        {
            return;
        }

        var embedded = EmbeddedChart.Find(System.IO.File.ReadAllBytes(Path.Combine(folder, "Acme_Computers.doc")));
        Assert.Equal(4, embedded.Count);
        Assert.All(embedded, e =>
        {
            Assert.Equal(EmbeddedChart.OrgPlus5ClassId, e.StorageClass);
            Assert.NotNull(OrgPlus5Document.Read(e.Open()));
        });
    }
}
