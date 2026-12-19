using System.Buffers.Binary;
using System.IO.Compression;
using OrgPlusChartReader.Embedding;
using Xunit;
using static OrgPlusChartReader.Tests.CompoundFileBuilder;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Charts embedded in other documents (docs/format/embedding.md). The storages are built by
/// <see cref="CompoundFileBuilder"/>; the charts in them are program-written samples, kept as the program keeps them: a
/// <c>u32</c> length, then the file.
/// </summary>
public class EmbeddingTests
{
    private static byte[] Sample(string path) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", path));

    private static readonly byte[] Small = Sample("Structure/CoManagers.opx"); // under 4096 bytes: in the mini stream

    private static readonly byte[] Large = Sample("Picture/PasteScaled.opx"); // over 4096 bytes: in ordinary sectors

    private static byte[] Block(byte[] chart)
    {
        var block = new byte[4 + chart.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(block, (uint)chart.Length);
        chart.CopyTo(block, 4);
        return block;
    }

    private static Node Object(string name, byte[] chart) =>
        Storage(name, EmbeddedChart.ClassId, Stream("\u0001CompObj", new byte[20]), Stream("CONTENTS", Block(chart)));

    [Fact]
    public void AWordDocument_GivesEveryChartInItsObjectPool()
    {
        byte[] doc = Build(Guid.Empty, Stream("WordDocument", new byte[9000]),
            Storage("ObjectPool", Guid.Empty, Object("_1001", Small), Object("_1002", Large),
                Storage("_1003", Guid.Empty, Stream("CONTENTS", "not a chart"u8.ToArray()))));

        var charts = EmbeddedChart.Find(doc);

        Assert.Equal(new[] { "ObjectPool/_1001/CONTENTS", "ObjectPool/_1002/CONTENTS" }, charts.Select(c => c.Path));
        Assert.All(charts, c => Assert.Equal((EmbeddedChartStream.Contents, EmbeddedChart.ClassId, true), (c.Stream, c.StorageClass, c.IsOpx)));
        Assert.Equal(Small, charts[0].Data);
        Assert.Equal(Large, charts[1].Data);
        Assert.True(charts[1].Open().IsChecksumValid);
    }

    [Fact]
    public void Open_ReadsAChartFileAnOrgFileOrADocumentsFirstChart()
    {
        // A chart file is read as it is, and a caller's array is never changed through the chart.
        var file = OrganizationChart.Open(Small);
        Assert.Equal(Small, file.ToBytes());

        // An Org Plus .ORG chart is imported as the program imports it.
        string org = Path.Combine(AppContext.BaseDirectory, "Generated", "Org", "AmountLevels.org");
        Assert.Equal(OrgPlusImport.ToOpx(new OrgPlusChart(File.ReadAllBytes(org))), OrganizationChart.Open(org).ToBytes());

        // A document gives its first chart, past anything else in it that isn't one.
        byte[] doc = Build(Guid.Empty, Stream("WordDocument", new byte[9000]),
            Storage("ObjectPool", Guid.Empty, Storage("_1000", Guid.Empty, Stream("CONTENTS", "not a chart"u8.ToArray())),
                Object("_1001", Large), Object("_1002", Small)));
        Assert.Equal(Large, OrganizationChart.Open(doc).ToBytes());

        Assert.Throws<InvalidDataException>(() => OrganizationChart.Open(Build(Guid.Empty, Stream("WordDocument", new byte[600]))));
        Assert.Throws<InvalidDataException>(() => OrganizationChart.Open("not a chart"u8.ToArray()));
    }

    [Fact]
    public void AnOrgPlus5Object_KeepsTheChartAloneInContents()
    {
        // As in OrgPlus 5's Acme_Computers.doc: Contents holds the chart file with no length before it, beside a PRINT
        // picture, ObjInfo and Ole.
        byte[] doc = Build(Guid.Empty, Stream("WordDocument", new byte[600]),
            Storage("ObjectPool", Guid.Empty, Storage("_1151754419", EmbeddedChart.OrgPlus5ClassId,
                Stream("PRINT", new byte[5000]), Stream("ObjInfo", new byte[6]), Stream("Contents", Small), Stream("Ole", new byte[20]))));

        var chart = Assert.Single(EmbeddedChart.Find(doc));

        Assert.Equal(("ObjectPool/_1151754419/Contents", EmbeddedChartStream.Contents, EmbeddedChart.OrgPlus5ClassId),
            (chart.Path, chart.Stream, chart.StorageClass));
        Assert.Equal(Small, chart.Data);
        Assert.True(chart.IsOpx);
    }

    [Fact]
    public void AnOle1Object_IsReadFromItsNativeStream()
    {
        byte[] block = Block(Small);
        var native = new byte[4 + block.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(native, (uint)block.Length);
        block.CopyTo(native, 4);

        var chart = Assert.Single(EmbeddedChart.Find(Build(EmbeddedChart.ClassId, Stream("\u0001Ole10Native", native))));

        Assert.Equal(("\u0001Ole10Native", EmbeddedChartStream.Ole10Native), (chart.Path, chart.Stream));
        Assert.Equal(Small, chart.Data);
    }

    [Fact]
    public void AVersion1Object_IsGivenWhole_WhenItsDataIsNotThisFormat()
    {
        byte[] native = [7, 0, 0, 0, .. "OPW 1.0"u8];

        var chart = Assert.Single(EmbeddedChart.Find(Build(EmbeddedChart.Version1ClassId, Stream("\u0001Ole10Native", native))));

        Assert.False(chart.IsOpx);
        Assert.Equal("OPW 1.0"u8.ToArray(), chart.Data);
        Assert.Equal(EmbeddedChart.Version1ClassId, chart.StorageClass);
    }

    [Fact]
    public void AnOfficeOpenXmlPackage_GivesTheChartsInItsEmbeddings()
    {
        var package = new MemoryStream();
        using (var zip = new ZipArchive(package, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(zip, "[Content_Types].xml", "<Types/>"u8.ToArray());
            Write(zip, "ppt/slides/slide1.xml", "<sld/>"u8.ToArray());
            Write(zip, "ppt/embeddings/oleObject1.bin", Build(EmbeddedChart.ClassId, Stream("CONTENTS", Block(Large))));
        }

        var chart = Assert.Single(EmbeddedChart.Find(package.ToArray()));

        Assert.Equal("ppt/embeddings/oleObject1.bin!CONTENTS", chart.Path);
        Assert.Equal(Large, chart.Data);
    }

    [Fact]
    public void APowerPointDocument_GivesTheChartsInItsObjectRecords_CompressedOrNot()
    {
        byte[] storage = Build(EmbeddedChart.ClassId, Stream("CONTENTS", Block(Large)));
        var compressed = new MemoryStream();
        compressed.Write(BitConverter.GetBytes((uint)storage.Length));
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(storage);
        }

        byte[] slide = Record(0x000F, 0x03EE, Record(0x0000, 0x03EF, new byte[24])); // a container, and a record in it
        byte[] main = [.. slide, .. Record(0x0010, 0x1011, compressed.ToArray()), .. Record(0x0000, 0x1011, storage)];

        var charts = EmbeddedChart.Find(Build(Guid.Empty, Stream("Current User", new byte[20]), Stream("PowerPoint Document", main)));

        Assert.Equal(2, charts.Count);
        Assert.Equal($"PowerPoint Document@0x{slide.Length:X}!CONTENTS", charts[0].Path);
        Assert.All(charts, c => Assert.Equal(Large, c.Data));
    }

    [Fact]
    public void TheClipboardBlockOrAFile_IsTheChartItself()
    {
        Assert.Equal(EmbeddedChartStream.Block, Assert.Single(EmbeddedChart.Find(Block(Small))).Stream);
        var file = Assert.Single(EmbeddedChart.Find(Small));
        Assert.Equal((EmbeddedChartStream.File, ""), (file.Stream, file.Path));
    }

    [Fact]
    public void ABlockShorterThan12_IsNotAChart()
    {
        // The program refuses a length under 12 (0x51C746).
        byte[] stream = [11, 0, 0, 0, .. "UOCF"u8, .. new byte[7]];
        Assert.Empty(EmbeddedChart.Find(Build(Guid.Empty, Stream("CONTENTS", stream))));
    }

    [Fact]
    public void AMalformedCompoundFile_Throws()
    {
        byte[] doc = Build(Guid.Empty, Object("_1", Small));
        Assert.Throws<InvalidDataException>(() => EmbeddedChart.Find(doc.AsSpan(0, 600).ToArray()));
    }

    private static void Write(ZipArchive zip, string name, byte[] data)
    {
        using var stream = zip.CreateEntry(name).Open();
        stream.Write(data);
    }

    private static byte[] Record(ushort versionAndInstance, ushort type, byte[] body)
    {
        var record = new byte[8 + body.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(record, versionAndInstance);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(2), type);
        BinaryPrimitives.WriteUInt32LittleEndian(record.AsSpan(4), (uint)body.Length);
        body.CopyTo(record, 8);
        return record;
    }
}
