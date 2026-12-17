using System.IO.Compression;
using System.Text.Json;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Checks <see cref="GroupReader"/> against the program's open: Data/opened.json.gz holds, for each sample chart, every
/// group block and the table of levels as they were when the open first sized the boxes (made by
/// Harness/orgharness/opened.py). Each group read here is written over a copy of the program's block, and the two are
/// compared byte for byte, with the number of entries, the contour's depth and the room for line segments. With
/// <c>ORGPLUS_OPENED</c> set to another recording (of the corpus, say), the test reads that instead, each chart's path
/// taken from the repository's root.
/// </summary>
public class OpenedTests
{
    private static readonly Lazy<JsonElement[]> s_cases = new(() =>
    {
        using var file = File.OpenRead(Environment.GetEnvironmentVariable("ORGPLUS_OPENED")
            ?? Path.Combine(AppContext.BaseDirectory, "Data", "opened.json.gz"));
        using var stream = new GZipStream(file, CompressionMode.Decompress);
        return JsonDocument.Parse(stream).RootElement.EnumerateArray().Select(c => c.Clone()).ToArray();
    });

    [Fact]
    public void MatchesTheProgram()
    {
        var failures = new List<string>();
        foreach (var c in s_cases.Value)
        {
            string chart = c.GetProperty("chart").GetString()!;
            string? failure;
            try
            {
                failure = Run(c, chart);
            }
            catch (Exception e) when (e is not Xunit.Sdk.XunitException)
            {
                failure = e.GetType().Name + ": " + e.Message;
            }

            if (failure is not null)
                failures.Add($"{chart}: {failure}");
        }

        Assert.True(failures.Count == 0, $"{failures.Count} of {s_cases.Value.Length} charts differ:\n"
            + string.Join("\n", failures.Take(40)));
    }

    private static string RepositoryRoot
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Harness")))
                dir = dir.Parent;
            return dir?.FullName ?? throw new DirectoryNotFoundException("The repository's root isn't above the tests.");
        }
    }

    private static string? Run(JsonElement c, string chart)
    {
        string path = chart.StartsWith("Samples/", StringComparison.Ordinal)
            ? Path.Combine(AppContext.BaseDirectory, chart["Samples/".Length..])
            : Path.Combine(RepositoryRoot, chart);
        var read = GroupReader.Read(new OrganizationChart(File.ReadAllBytes(path)));
        var recorded = c.GetProperty("groups");
        var diffs = new List<string>();
        int count = 0;
        foreach (var p in recorded.EnumerateObject())
        {
            count++;
            int id = int.Parse(p.Name);
            var program = Convert.FromBase64String(p.Value.GetString()!);
            var mine = id < read.Groups.Length ? read.Groups[id] : null;
            if (mine is null)
            {
                diffs.Add($"group {id} missing");
                continue;
            }

            int programCount = BitConverter.ToInt32(program, 0x8C), depth = BitConverter.ToInt32(program, 0x94),
                room = BitConverter.ToInt32(program, 0x9C);
            if (mine.Count != programCount || mine.ContourDepth != depth || mine.SegmentRoom != room)
            {
                diffs.Add($"group {id}: {mine.Count} entries, depth {mine.ContourDepth}, room {mine.SegmentRoom}; the program {programCount}, {depth}, {room}");
                continue;
            }

            var bytes = (byte[])program.Clone();
            Blocks.Write(mine, bytes);
            if (Blocks.Diff(bytes, program, mine) is { } diff)
                diffs.Add($"group {id}: {diff}");
        }

        int made = read.Groups.Count(g => g is not null);
        if (made != count)
            diffs.Add($"{made} groups, the program {count}");
        var levels = Convert.FromBase64String(c.GetProperty("levels").GetString()!);
        if (read.Levels.Count != BitConverter.ToInt32(levels, 0x10))
            diffs.Add($"{read.Levels.Count} levels, the program {BitConverter.ToInt32(levels, 0x10)}");
        else if (Blocks.DiffLevels(read.Levels, levels) is { } levelDiff)
            diffs.Add("levels: " + levelDiff);

        // Each box's texts, the fields and the title, where the recording has them.
        if (c.TryGetProperty("texts", out var texts) && texts.ValueKind == JsonValueKind.Object)
        {
            int boxes = 0;
            foreach (var p in texts.EnumerateObject())
            {
                boxes++;
                int box = int.Parse(p.Name);
                if (box >= read.Texts.Length)
                    diffs.Add($"box {box}'s texts missing");
                else if (Blocks.DiffTexts(read.Texts[box], Convert.FromBase64String(p.Value.GetString()!)) is { } diff)
                    diffs.Add($"box {box}: {diff}");
            }

            if (boxes != read.Texts.Length)
                diffs.Add($"{read.Texts.Length} boxes' texts, the program {boxes}");
        }

        foreach (var (name, mine) in new[] { ("fields", read.Fields), ("title", read.Title) })
        {
            if (c.TryGetProperty(name, out var block) && block.ValueKind == JsonValueKind.String
                && Blocks.DiffTexts(mine, Convert.FromBase64String(block.GetString()!)) is { } diff)
                diffs.Add($"{name}: {diff}");
        }
        return diffs.Count == 0 ? null : string.Join("; ", diffs.Take(3));
    }
}
