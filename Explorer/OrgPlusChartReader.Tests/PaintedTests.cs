using System.IO.Compression;
using System.Text.Json;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Checks the line and box painters (ChartDrawing.Groups.cs) against charts the program printed after the harness changed
/// their groups' drawing at random as the print's first walk started (Data/painted.json.gz, made by
/// Harness/orgharness/painted.py): line shadows, arrowheads, dotted and dashed segments, borders, fills, shapes and box
/// shadows the samples don't have; and charts of random texts (Data/opened-fuzz.json.gz's) for the fields' text, labels and
/// text shadows. Each chart is laid out here, its group blocks are loaded from what the walk found,
/// and the drawing is compared with the program's picture. <c>ORGPLUS_PAINTED</c> names another recording.
/// </summary>
public class PaintedTests
{
    private static readonly Lazy<JsonElement[]> s_cases = new(() =>
    {
        using var file = File.OpenRead(Environment.GetEnvironmentVariable("ORGPLUS_PAINTED")
            ?? Path.Combine(AppContext.BaseDirectory, "Data", "painted.json.gz"));
        using var stream = new GZipStream(file, CompressionMode.Decompress);
        return JsonDocument.Parse(stream).RootElement.EnumerateArray().Select(c => c.Clone()).ToArray();
    });

    // How many differences to list for each chart (ORGPLUS_SHOW). ORGPLUS_PAINTED_ONLY runs one case, named as the
    // report names it: "Samples/Lots.opx (1000)".
    private static readonly int Show = int.TryParse(Environment.GetEnvironmentVariable("ORGPLUS_SHOW"), out int n) ? n : 3;

    [Fact]
    public void ChangedDrawing_MatchesTheProgram()
    {
        var differ = new System.Collections.Concurrent.ConcurrentBag<string>();
        string? only = Environment.GetEnvironmentVariable("ORGPLUS_PAINTED_ONLY");
        Parallel.ForEach(s_cases.Value, c =>
        {
            string chart = c.GetProperty("chart").GetString()!;
            string name = $"{chart} ({c.GetProperty("seed").GetInt32()})";
            if (only != null && name != only)
                return;
            try
            {
                // A chart from outside the repository is kept in its case.
                byte[] data = c.TryGetProperty("file", out var file) ? Convert.FromBase64String(file.GetString()!)
                    : File.ReadAllBytes(chart.StartsWith("Samples/", StringComparison.Ordinal)
                        ? Path.Combine(AppContext.BaseDirectory, chart["Samples/".Length..])
                        : Path.Combine(OpenedTests.RepositoryRoot, chart));
                var anchor = c.GetProperty("anchor");
                var painted = c.GetProperty("painted");
                DateTime? today = c.TryGetProperty("today", out var day) ? DateTime.Parse(day.GetString()!) : null;
                var (missing, extra) = LayoutTests.GroupPictures(data, c.GetProperty("picture"), anchor[0].GetInt32(),
                    anchor[1].GetInt32(), today, groups =>
                    {
                        foreach (var block in painted.EnumerateObject())
                        {
                            int id = int.Parse(block.Name);
                            if (id < groups.Length && groups[id] is { } group)
                                Blocks.Load(Blocks.Read(Convert.FromBase64String(block.Value.GetString()!)), group);
                        }
                    });
                if (missing.Count != 0 || extra.Count != 0)
                {
                    differ.Add($"{name}: {string.Join("\n  ", missing.Take(Show).Select(s => "only program: " + s).Concat(extra.Take(Show).Select(s => "only ours: " + s)))}");
                }
            }
            catch (Exception e)
            {
                differ.Add($"{name}: {e.GetType().Name} {e.Message}");
            }
        });

        var report = differ.OrderBy(s => s, StringComparer.Ordinal).ToList();
        Assert.True(report.Count == 0, $"{report.Count} of {s_cases.Value.Length} charts differ:\n" + string.Join("\n", report.Take(40)));
    }
}
