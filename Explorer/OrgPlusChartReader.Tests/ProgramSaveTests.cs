using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using OrgPlusChartReader.Rendering;
using Xunit;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// <see cref="ProgramSave.Apply"/> against the program: for each sample, the SHA-256 of the file the 1995 build saves
/// after opening it, or null when it refuses the chart, as Harness/orgharness/saves.py records them in
/// Data/saves.json.gz (docs/writing.md#what-the-program-changes). The entries under "corpus/" are charts of the corpus,
/// listed in Data/saves-corpus.txt; set ORGPLUS_CORPUS to the corpus folder (Harness/.cache/corpus) to check them too.
/// </summary>
public class ProgramSaveTests
{
    private static readonly Lazy<Dictionary<string, string?>> Saves = new(() =>
    {
        using var stream = new GZipStream(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "saves.json.gz")),
            CompressionMode.Decompress);
        return JsonSerializer.Deserialize<Dictionary<string, string?>>(stream)!;
    });

    private static readonly FontCatalog Fonts = FontCatalog.Installed;

    public static IEnumerable<object[]> Samples() =>
        Saves.Value.Keys.Where(k => !k.StartsWith("corpus/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal).Select(k => new object[] { k });

    [Theory]
    [MemberData(nameof(Samples))]
    public void Apply_WritesWhatTheProgramSaves(string name)
    {
        string path = Path.Combine(AppContext.BaseDirectory, name);
        Assert.Null(Check(File.ReadAllBytes(path), Saves.Value[name]));
    }

    [Fact]
    public void Corpus_WritesWhatTheProgramSaves()
    {
        string? folder = Environment.GetEnvironmentVariable("ORGPLUS_CORPUS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        var failures = new List<string>();
        foreach (var (key, expected) in Saves.Value)
        {
            if (key.StartsWith("corpus/", StringComparison.Ordinal)
                && Check(File.ReadAllBytes(Path.Combine(folder, key["corpus/".Length..])), expected) is { } failure)
            {
                failures.Add($"{key}: {failure}");
            }
        }

        Assert.True(failures.Count == 0, string.Join("\n", failures.Take(20)));
    }

    // Programs given to template 0 of Layout/Text.opx and what the 1995 build saved for each (docs/format/records/
    // 0x0023-box-template.md#saving; test_the_save_writes_each_template_again_from_its_compiled_lines).
    [Theory]
    [InlineData("01 00 02 05 03 07 06 00", "04 01 00 06 00")]
    [InlineData("04 01 00 07 08 06 01 01 06 00", "04 01 00 06 01 01 06 00")]
    [InlineData("01 07 06 01 00 06 00 00", "04 01 ff 06 01 00 06 00")]
    [InlineData("01 00 06 05 04 00", "01 00 06 00")]
    [InlineData("01 00 02 00 03 01 09 06 00", "04 01 00 09 03 01 06 00")]
    public void Apply_WritesEachTemplateAgainFromItsCompiledLines(string program, string saved)
    {
        var chart = new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Layout", "Text.opx")));
        var templates = chart.EnumerateRecords().OfType<OrganizationChartSubstream>()
            .First(s => s.Id == OrganizationChartRecordId.BoxTemplateSection).Records;
        int at = templates.FindIndex(r => r is BoxTemplateRecord);
        byte[] payload = [.. templates[at].Payload.Span[..10], .. Convert.FromHexString(program.Replace(" ", ""))];
        templates[at] = OrganizationChartRecord.Create(OrganizationChartRecordId.BoxTemplate, payload);

        ProgramSave.Apply(chart, Fonts);

        var written = chart.EnumerateRecords().OfType<BoxTemplateRecord>().First();
        Assert.Equal(saved, Convert.ToHexStringLower(written.Payload.Span[10..]).Chunk(2).Select(c => new string(c))
            .Aggregate((a, b) => a + " " + b));
    }

    // A text box stored above the page: read unsigned far below it, its bottom taken to 32700 less 6 by its sizing,
    // then moved up 6 inside the page, as the 1995 build saves it (docs/rendering/shapes.md#where-a-shape-starts;
    // test_a_text_box_stored_above_the_page_is_read_far_below_it_and_clipped_to_the_page).
    [Fact]
    public void Apply_ReadsATextBoxStoredAboveThePageFarBelowIt()
    {
        var chart = new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Layout", "Text.opx")));
        var shape = chart.EnumerateRecords().OfType<ShapeRecord>().First();
        (shape.Top, shape.Bottom) = (unchecked((uint)-150), unchecked((uint)-109));

        ProgramSave.Apply(chart, Fonts);

        shape = chart.EnumerateRecords().OfType<ShapeRecord>().First();
        Assert.Equal((29826011u - (32694 - 1578), 865u, 928u, 1578u), (shape.Top, shape.Left, shape.Right, shape.Bottom));
    }

    // Null when the save matches the program's: the same bytes, or the chart refused when the program refuses it.
    private static string? Check(byte[] data, string? expected)
    {
        var chart = new OrganizationChart(data);
        try
        {
            ProgramSave.Apply(chart, Fonts);
        }
        catch (InvalidDataException e)
        {
            return expected is null ? null : $"refused ({e.Message}), but the program saves it";
        }

        if (expected is null)
        {
            return "saved, but the program refuses it";
        }

        string actual = Convert.ToHexStringLower(SHA256.HashData(chart.ToBytes()));
        return actual == expected ? null : $"saved {actual}, the program {expected}";
    }
}
