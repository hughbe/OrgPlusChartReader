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
        Assert.Equal(0x000101F2u, header.Unknown8);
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
        var fonts = FontCatalog.Mac();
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
            Assert.Equal(0x000101F2u, header.Unknown8);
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

            if (note != null)
            {
                Assert.StartsWith(" Preview.", note.Text);
                Assert.False(note.IsProtected);
            }
        }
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
