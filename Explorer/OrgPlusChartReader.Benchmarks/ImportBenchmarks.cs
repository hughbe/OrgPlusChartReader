using System.Text;
using BenchmarkDotNet.Attributes;

namespace OrgPlusChartReader.Benchmarks;

/// <summary>
/// Reading a text file (<c>new OrgPlusText</c>) and making the chart the program would (<c>OrgPlusTextImport.ToOpx</c>),
/// docs/format/text.md. Named2000 is 2,000 records, each naming one of the records before it as its manager, ten
/// subordinates a manager, in four columns; Unnamed2000 the same records imported without names; Samples the files in
/// Samples/Generated/TextImport, each once.
/// </summary>
[MemoryDiagnoser]
public class TextImportBenchmarks
{
    private (byte[] Data, OrgPlusTextSeparator Separator, int[]? Employee, int[]? Manager)[] _files = [];
    private OrgPlusText[] _texts = [];

    [Params("Named2000", "Unnamed2000", "Samples")]
    public string Text { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        _files = Text switch
        {
            "Named2000" => [(Records(2000), OrgPlusTextSeparator.Comma, [0], [3])],
            "Unnamed2000" => [(Records(2000), OrgPlusTextSeparator.Comma, null, null)],
            _ => Samples(),
        };
        _texts = _files.Select(f => new OrgPlusText(f.Data, f.Separator)).ToArray();
    }

    // Record i is "Person i,Title,Room i,Person (i - 1) / 10", the first with no manager.
    private static byte[] Records(int count)
    {
        var text = new StringBuilder();
        for (int i = 0; i < count; i++)
        {
            text.Append("Person ").Append(i).Append(",Title,\"Room ").Append(i).Append("\",");
            if (i > 0)
            {
                text.Append("Person ").Append((i - 1) / 10);
            }

            text.Append("\r\n");
        }

        return Encoding.ASCII.GetBytes(text.ToString());
    }

    private static (byte[], OrgPlusTextSeparator, int[]?, int[]?)[] Samples()
    {
        string folder = Path.Combine(Inputs.Repo, "Samples", "Generated", "TextImport");
        var files = new List<(byte[], OrgPlusTextSeparator, int[]?, int[]?)>();
        foreach (string json in Directory.EnumerateFiles(folder, "*.json").Where(p => !p.Contains(" 2.")).OrderBy(p => p, StringComparer.Ordinal))
        {
            string stem = Path.ChangeExtension(json, null);
            if (!File.Exists(stem + ".opx"))
            {
                continue; // a file the program refuses
            }

            string path = File.Exists(stem + ".tab") ? stem + ".tab" : stem + ".txt";
            using var match = System.Text.Json.JsonDocument.Parse(File.ReadAllText(json));
            int[]? Columns(string name) => match.RootElement.GetProperty(name) is { ValueKind: System.Text.Json.JsonValueKind.Array } list
                ? list.EnumerateArray().Select(e => e.GetInt32()).ToArray()
                : null;
            files.Add((File.ReadAllBytes(path), OrgPlusText.SeparatorOf(path), Columns("employee"), Columns("manager")));
        }

        return files.ToArray();
    }

    /// <summary>The bytes into records and fields.</summary>
    [Benchmark]
    public OrgPlusText? Read()
    {
        OrgPlusText? last = null;
        foreach (var file in _files)
        {
            last = new OrgPlusText(file.Data, file.Separator);
        }

        return last;
    }

    /// <summary>The records into the chart, written as the OPX file.</summary>
    [Benchmark]
    public byte[]? Import()
    {
        byte[]? last = null;
        for (int i = 0; i < _texts.Length; i++)
        {
            last = OrgPlusTextImport.ToOpx(_texts[i], _files[i].Employee, _files[i].Manager);
        }

        return last;
    }
}

/// <summary>
/// Comparing names as lstrcmpiA does (WindowsCollation, docs/format/text.md#with-names): the sort keys of 4,000 names
/// such as a 2,000-record import makes, half of them with letters beyond ASCII.
/// </summary>
[MemoryDiagnoser]
public class CollationBenchmarks
{
    private byte[][] _names = [];
    private readonly byte[] _key = new byte[WindowsCollation.MaxKeyLength(30)];

    [GlobalSetup]
    public void Setup()
    {
        var latin = Encoding.Latin1;
        _names = Enumerable.Range(0, 4000)
            .Select(i => latin.GetBytes(i % 2 == 0 ? $"Person {i}" : $"Ægir Straße-Émile {i}"))
            .ToArray();
    }

    /// <summary>Each name's sort key.</summary>
    [Benchmark]
    public int SortKeys()
    {
        int total = 0;
        foreach (byte[] name in _names)
        {
            total += WindowsCollation.SortKey(name, ignoreCase: true, _key);
        }

        return total;
    }
}
