using System.Buffers.Binary;
using System.IO.Compression;

namespace OrgPlusChartReader.Embedding;

/// <summary>Where an embedded chart's bytes were kept (docs/format/embedding.md).</summary>
public enum EmbeddedChartStream
{
    /// <summary>
    /// The object's <c>CONTENTS</c> stream: a <c>u32</c> length, then the chart, as Microsoft Organization Chart writes
    /// it, or the chart alone, as OrgPlus 5 writes it.
    /// </summary>
    Contents,

    /// <summary>An OLE 1 object's <c>\x01Ole10Native</c> stream: its size, then the same length and chart.</summary>
    Ole10Native,

    /// <summary>The block the program puts on the clipboard as <c>ORGPLUS.4</c>, given on its own.</summary>
    Block,

    /// <summary>A chart file given on its own.</summary>
    File,
}

/// <summary>
/// A Microsoft Organization Chart object found inside another document: a Word, Excel or PowerPoint file, an Office
/// Open XML package, or an object's own storage (docs/format/embedding.md).
/// </summary>
public sealed class EmbeddedChart
{
    /// <summary>The class id Microsoft Organization Chart 2.0 registers, <c>OrgPlusWOPX.4</c>.</summary>
    public static readonly Guid ClassId = new("E4C18D40-1CD5-101C-B325-00AA001F3168");

    /// <summary>The class id of Microsoft Organization Chart 1.0, <c>MSOrgChart.1</c>, which 2.0 converts.</summary>
    public static readonly Guid Version1ClassId = new("00041943-0000-0000-C000-000000000046");

    /// <summary>The class id of HumanConcepts' OrgPlus 5, <c>OrgPlus5.Chart</c>.</summary>
    public static readonly Guid OrgPlus5ClassId = new("F1846B8F-7D4B-4451-A35A-23800C29D2E0");

    private const int MinimumLength = 12; // what the program's load accepts (0x51C746)
    private static readonly byte[] Signature = { (byte)'U', (byte)'O', (byte)'C', (byte)'F' };

    private EmbeddedChart(string path, EmbeddedChartStream stream, Guid storageClass, byte[] data)
    {
        Path = path;
        Stream = stream;
        StorageClass = storageClass;
        Data = data;
    }

    /// <summary>
    /// Where the chart is in the document: the storages and streams leading to it, separated by <c>/</c>. A package
    /// part (<c>ppt/embeddings/oleObject1.bin!</c>) or a PowerPoint record (<c>PowerPoint Document@0x38!</c>) holding
    /// a storage comes before a <c>!</c>.
    /// </summary>
    public string Path { get; }

    /// <summary>Which stream held it.</summary>
    public EmbeddedChartStream Stream { get; }

    /// <summary>The class id of the storage that held it, or <see cref="Guid.Empty"/> when there was none.</summary>
    public Guid StorageClass { get; }

    /// <summary>The chart's bytes, as a file of it would hold them.</summary>
    public byte[] Data { get; }

    /// <summary>
    /// Whether <see cref="Data"/> starts as a chart in this format does. OrgPlus 5's charts do too, but have records
    /// <see cref="Open"/> can't read yet.
    /// </summary>
    public bool IsOpx => Data.Length >= 4 && Data.AsSpan(0, 4).SequenceEqual(Signature);

    /// <summary>Reads the chart.</summary>
    /// <exception cref="InvalidDataException">The data isn't a well-formed chart, or is one of OrgPlus 5's.</exception>
    public OrganizationChart Open() => new(Data);

    /// <summary>
    /// Finds every Organization Chart object in a document. It reads a compound file (<c>.doc</c>, <c>.xls</c>,
    /// <c>.ppt</c>, or an object's own storage, such as an Office Open XML package's <c>oleObject*.bin</c>), an Office
    /// Open XML package (<c>.docx</c>, <c>.xlsx</c>, <c>.pptx</c>), the <c>ORGPLUS.4</c> clipboard block, or a chart
    /// file. A storage counts when it holds a <c>CONTENTS</c> or <c>\x01Ole10Native</c> stream laid out as the
    /// program writes them, whatever its class, and also when its class is either program's and the stream is
    /// some other chart format.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="InvalidDataException">A compound file or package in the data is malformed.</exception>
    public static IReadOnlyList<EmbeddedChart> Find(byte[] data)
    {
        if (data is null)
        {
            throw new ArgumentNullException(nameof(data));
        }

        var found = new List<EmbeddedChart>();
        Search(data, "", found, depth: 0);
        return found;
    }

    private static void Search(byte[] data, string path, List<EmbeddedChart> found, int depth)
    {
        if (depth > 8)
        {
            return; // documents in documents in documents: give up rather than recurse without end
        }

        if (data.AsSpan().StartsWith(Signature))
        {
            found.Add(new EmbeddedChart(path, EmbeddedChartStream.File, Guid.Empty, data));
        }
        else if (Block(data, 0) is { } block)
        {
            found.Add(new EmbeddedChart(path, EmbeddedChartStream.Block, Guid.Empty, block));
        }
        else if (CompoundFile.IsCompoundFile(data))
        {
            var file = CompoundFile.Open(data);
            SearchStorage(file, CompoundFile.Root, path, found, depth);
        }
        else if (data.Length >= 4 && data[0] == (byte)'P' && data[1] == (byte)'K' && data[2] == 3 && data[3] == 4)
        {
            SearchPackage(data, path, found, depth);
        }
    }

    private static void SearchStorage(CompoundFile file, int storage, string path, List<EmbeddedChart> found, int depth)
    {
        var children = file.ChildrenOf(storage);
        Guid storageClass = file.ClassOf(storage);
        bool ours = storageClass == ClassId || storageClass == Version1ClassId || storageClass == OrgPlus5ClassId;
        foreach (int child in children)
        {
            string name = file.NameOf(child), at = Join(path, name);
            switch (file.TypeOf(child))
            {
                case CompoundFile.EntryType.Storage:
                    SearchStorage(file, child, at, found, depth);
                    break;
                case CompoundFile.EntryType.Stream when string.Equals(name, "CONTENTS", StringComparison.OrdinalIgnoreCase):
                    Add(file.Read(child), 0, at, EmbeddedChartStream.Contents, storageClass, ours, found);
                    break;
                case CompoundFile.EntryType.Stream when name == "\u0001Ole10Native":
                    Add(file.Read(child), 4, at, EmbeddedChartStream.Ole10Native, storageClass, ours, found);
                    break;
                case CompoundFile.EntryType.Stream when name == "PowerPoint Document":
                    SearchPowerPoint(file.Read(child), at, found, depth);
                    break;
            }
        }
    }

    // The program's block, after `skip` bytes: a u32 length, at least 12, then that many bytes of chart (0x51C6D4); or,
    // as OrgPlus 5 writes it, the chart alone.
    private static void Add(byte[] stream, int skip, string path, EmbeddedChartStream kind, Guid storageClass, bool ours,
        List<EmbeddedChart> found)
    {
        if (Block(stream, skip) is { } chart)
        {
            found.Add(new EmbeddedChart(path, kind, storageClass, chart));
        }
        else if (stream.AsSpan(skip).StartsWith(Signature))
        {
            found.Add(new EmbeddedChart(path, kind, storageClass, stream.AsSpan(skip).ToArray()));
        }
        else if (ours && stream.Length > skip)
        {
            // Our class, but not a chart of this format: Organization Chart 1.0's native data, kept whole.
            found.Add(new EmbeddedChart(path, kind, storageClass, stream.AsSpan(skip).ToArray()));
        }
    }

    private static byte[]? Block(byte[] stream, int skip)
    {
        if (stream.Length < skip + 4 + MinimumLength)
        {
            return null;
        }

        uint length = BinaryPrimitives.ReadUInt32LittleEndian(stream.AsSpan(skip));
        if (length < MinimumLength || length > stream.Length - skip - 4 || !stream.AsSpan(skip + 4).StartsWith(Signature))
        {
            return null;
        }

        return stream.AsSpan(skip + 4, (int)length).ToArray();
    }

    // A PowerPoint 97 document keeps each embedded object's storage in an ExOleObjStg record (0x1011) of its main stream,
    // zlib-compressed when the record's instance is 1 ([MS-PPT] 2.10.34).
    private static void SearchPowerPoint(byte[] stream, string path, List<EmbeddedChart> found, int depth)
    {
        int at = 0;
        while (at + 8 <= stream.Length)
        {
            ushort versionAndInstance = BinaryPrimitives.ReadUInt16LittleEndian(stream.AsSpan(at));
            ushort type = BinaryPrimitives.ReadUInt16LittleEndian(stream.AsSpan(at + 2));
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(stream.AsSpan(at + 4));
            if (length > stream.Length - at - 8)
            {
                return; // a record running past the stream: stop
            }

            if ((versionAndInstance & 0xF) == 0xF)
            {
                at += 8; // a container: its records follow, in turn
                continue;
            }

            if (type == 0x1011)
            {
                var body = stream.AsSpan(at + 8, (int)length);
                byte[]? storage = (versionAndInstance >> 4) == 1 ? Inflate(body) : body.ToArray();
                if (storage != null)
                {
                    Search(storage, $"{path}@0x{at:X}!", found, depth + 1);
                }
            }

            at += 8 + (int)length;
        }
    }

    private static byte[]? Inflate(ReadOnlySpan<byte> body)
    {
        if (body.Length < 6)
        {
            return null;
        }

        uint size = BinaryPrimitives.ReadUInt32LittleEndian(body);
        try
        {
            // A zlib stream: its two-byte header, then deflate.
            using var input = new MemoryStream(body.Slice(6).ToArray());
            using var deflate = new DeflateStream(input, CompressionMode.Decompress);
            var output = new byte[size];
            int done = 0;
            for (int n; done < output.Length && (n = deflate.Read(output, done, output.Length - done)) > 0;)
            {
                done += n;
            }

            return done == output.Length ? output : null;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    // An Office Open XML package keeps each embedded object as a part, usually a compound file of the object's storage.
    private static void SearchPackage(byte[] data, string path, List<EmbeddedChart> found, int depth)
    {
        using var zip = new ZipArchive(new MemoryStream(data, writable: false), ZipArchiveMode.Read);
        foreach (var entry in zip.Entries)
        {
            if (entry.Length < 16 || entry.FullName.EndsWith("/", StringComparison.Ordinal) || !entry.FullName.Contains("embeddings/"))
            {
                continue;
            }

            var part = new byte[entry.Length];
            using (var stream = entry.Open())
            {
                int done = 0;
                for (int n; done < part.Length && (n = stream.Read(part, done, part.Length - done)) > 0;)
                {
                    done += n;
                }
            }

            Search(part, path.Length == 0 ? entry.FullName + "!" : $"{path}/{entry.FullName}!", found, depth + 1);
        }
    }

    private static string Join(string path, string name) => path.Length == 0 || path.EndsWith("!", StringComparison.Ordinal) ? path + name : $"{path}/{name}";
}
