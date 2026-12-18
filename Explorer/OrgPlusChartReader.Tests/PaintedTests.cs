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
                PairEmptyFrames(missing, extra);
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

    /// <summary>
    /// Drops the frames of picture fields that differ only across. A box with no records for a picture field has a copy
    /// of the field's own text, which ends before the word the program aligns its frame by, so the program reads what
    /// follows the text in its memory (docs/rendering/drawing.md#pictures-in-boxes). Such a field has no picture, so
    /// its frame is drawn empty; a field with a picture has its own records and is compared whole.
    /// </summary>
    private static void PairEmptyFrames(List<string> missing, List<string> extra)
    {
        static string? Key(string s)
        {
            if (!s.StartsWith("rectangle ", StringComparison.Ordinal))
                return null;
            var parts = s.Split(' ');
            var r = parts[1].Split(',').Select(int.Parse).ToArray();
            return $"{r[1]},{r[2] - r[0]},{r[3]} {string.Join(' ', parts.Skip(2))}";
        }

        foreach (var m in missing.ToList())
        {
            if (Key(m) is not { } key)
                continue;
            int i = extra.FindIndex(e => Key(e) == key);
            if (i < 0)
                continue;
            extra.RemoveAt(i);
            missing.Remove(m);
        }
    }
}
