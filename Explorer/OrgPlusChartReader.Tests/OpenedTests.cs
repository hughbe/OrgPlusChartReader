using System.IO.Compression;
using System.Text.Json;
using OrgPlusChartReader.Rendering;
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
    private static JsonElement[] Load(string name)
    {
        using var file = File.OpenRead(Environment.GetEnvironmentVariable("ORGPLUS_OPENED")
            ?? Path.Combine(AppContext.BaseDirectory, "Data", name));
        using var stream = new GZipStream(file, CompressionMode.Decompress);
        return JsonDocument.Parse(stream).RootElement.EnumerateArray().Select(c => c.Clone()).ToArray();
    }

    private static readonly Lazy<JsonElement[]> s_cases = new(() => Load("opened.json.gz"));

    // Charts of random font tables, texts, run properties, date codes and picture fields
    // (python -m orgharness.opened fuzz), with their bytes.
    private static readonly Lazy<JsonElement[]> s_fuzzed = new(() => Load("opened-fuzz.json.gz"));

    [Fact]
    public void MatchesTheProgram() => Check(s_cases.Value);

    [Fact]
    public void MatchesTheProgramOnFuzzedCharts() => Check(s_fuzzed.Value);

    private static void Check(JsonElement[] cases)
    {
        var failures = new List<string>();
        foreach (var c in cases)
        {
            string chart = c.GetProperty("chart").GetString()!;
            string? failure;
            try
            {
                failure = Run(c, chart);
            }
            catch (Exception e) when (e is not Xunit.Sdk.XunitException)
            {
                failure = e.GetType().Name + ": " + e.Message + e.StackTrace?.Split("\n")[0];
            }

            if (failure is not null)
                failures.Add($"{chart}: {failure}");
        }

        Assert.True(failures.Count == 0, $"{failures.Count} of {cases.Length} charts differ:\n"
            + string.Join("\n", failures.Take(int.TryParse(Environment.GetEnvironmentVariable("ORGPLUS_SHOW"), out int show) ? show : 40)));
    }

    /// <summary>Where every group and the table of levels differ from the program's, or null. The places the measure
    /// leaves as its stack held them are taken from the program's blocks (Blocks.CopyUnplaced).</summary>
    private static string? DiffAll(GroupLayout layout, ChartGroups read, JsonElement groups, JsonElement levels,
        Dictionary<(int, int), int> fieldsBefore)
    {
        if (Blocks.DiffLevels(layout.Levels!, Convert.FromBase64String(levels.GetString()!)) is { } diff)
            return "levels: " + diff;
        foreach (var p in groups.EnumerateObject())
        {
            int id = int.Parse(p.Name);
            var program = Convert.FromBase64String(p.Value.GetString()!);
            var group = read.Groups[id]!;
            var mine = (byte[])program.Clone();
            Blocks.Write(group, mine);
            for (int i = 0; i < group.Count; i++)
            {
                ref var entry = ref group.Entries[i];
                Blocks.CopyUnplaced(entry, i, fieldsBefore.GetValueOrDefault((id, i)), program, mine);
                if (read.Templates.GetValueOrDefault((entry.TemplateKind, entry.Template)) is { } template)
                    Blocks.CopyUnsetFrameTop(entry, i, template, program, mine);
            }

            if (Blocks.Diff(mine, program, group) is { } groupDiff)
                return $"group {id}: {groupDiff}";
        }

        return null;
    }

    private static readonly Lazy<FontCatalog> s_fonts = new(() => FontCatalog.Installed);

    /// <summary>The program's text with each run's font handles replaced by the C# text's, where both have one: the
    /// handles are the program's own, compared only as there or not.</summary>
    private static byte[] WithHandles(TextObject mine, byte[] program)
    {
        var copy = (byte[])program.Clone();
        int runs = 0x50 + 0x30 * BitConverter.ToInt32(program, 0x14);
        for (int r = 0; r < BitConverter.ToInt32(program, 0x10); r++)
        {
            foreach (int field in (ReadOnlySpan<int>)[0x34, 0x38])
            {
                int at = runs + 0x50 * r + field;
                if (BitConverter.ToInt32(copy, at) != 0 && BitConverter.ToInt32(mine.Bytes[at..]) != 0)
                    mine.Bytes.Slice(at, 4).CopyTo(copy.AsSpan(at));
            }
        }

        return copy;
    }

    internal static string RepositoryRoot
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
        // A chart outside the repository, such as a fuzzed one, comes with its bytes.
        byte[] data = c.TryGetProperty("file", out var embedded) ? Convert.FromBase64String(embedded.GetString()!)
            : File.ReadAllBytes(chart.StartsWith("Samples/", StringComparison.Ordinal)
                ? Path.Combine(AppContext.BaseDirectory, chart["Samples/".Length..])
                : Path.Combine(RepositoryRoot, chart));
        DateTime? today = c.TryGetProperty("today", out var day) ? DateTime.Parse(day.GetString()!) : null;
        if (!c.TryGetProperty("groups", out _))
        {
            // The program refused the chart before it sized the boxes.
            try
            {
                GroupReader.Read(new OrganizationChart(data), today);
                return "read, where the program refused it";
            }
            catch (InvalidDataException)
            {
                return null;
            }
        }

        var read = GroupReader.Read(new OrganizationChart(data), today);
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

        // The sizing driver's setup: the face map, and the blank text its text control gives.
        if (c.TryGetProperty("faces", out var faces) && faces.ValueKind == JsonValueKind.String)
        {
            var program = Convert.FromBase64String(faces.GetString()!);
            var theirs = new int[BitConverter.ToInt32(program, 0)];
            for (int i = 0; i < theirs.Length; i++)
                theirs[i] = BitConverter.ToInt32(program, 4 + 4 * i);
            if (!theirs.AsSpan().SequenceEqual(read.Faces))
                diffs.Add($"faces [{string.Join(", ", read.Faces)}], the program's [{string.Join(", ", theirs)}]");
        }

        if (c.TryGetProperty("blank", out var blank) && blank.ValueKind == JsonValueKind.String)
        {
            var layout = GroupLayout.Open(read, s_fonts.Value);
            layout.MakeControl();
            var program = Convert.FromBase64String(blank.GetString()!);
            var mine = new TextCollection();
            mine.Store(0, layout.Blank!.Value.Bytes);
            if (Blocks.DiffTexts(mine, Blocks.TextBlock(WithHandles(layout.Blank.Value, program))) is { } diff)
                diffs.Add("blank: " + diff);
        }

        foreach (var (name, mine) in new[] { ("fields", read.Fields), ("title", read.Title) })
        {
            if (c.TryGetProperty(name, out var block) && block.ValueKind == JsonValueKind.String
                && Blocks.DiffTexts(mine, Convert.FromBase64String(block.GetString()!)) is { } diff)
                diffs.Add($"{name}: {diff}");
        }
        // The open's sizing from the file: every group and the table of levels as the driver left them.
        if (diffs.Count == 0 && c.TryGetProperty("sized", out var sized))
        {
            var fieldsBefore = new Dictionary<(int, int), int>();
            foreach (var g in read.Groups)
            {
                for (int i = 0; g is not null && i < g.Count; i++)
                    fieldsBefore[(g.Id, i)] = g.Entries[i].FieldCount;
            }

            var layout = GroupLayout.Open(read, s_fonts.Value);
            var result = layout.Size(read.Groups[read.Root]!, force: true);
            if (result != LayoutResult.Done)
                diffs.Add($"sizing: {result}");
            else if (DiffAll(layout, read, sized, c.GetProperty("sizedLevels"), fieldsBefore) is { } diff)
                diffs.Add("sizing: " + diff);
            else if (c.TryGetProperty("laid", out var laid))
            {
                // Then the open lays the chart out from its top (0x4375BE), sizing again where a level changed.
                result = layout.LayOut(read.Groups[read.Root]!, read.SubtreeGap, force: true);
                int want = c.GetProperty("laidResult").GetInt32();
                if ((int)result != want)
                    diffs.Add($"layout: {result}, the program {want:X}");
                else if (DiffAll(layout, read, laid, c.GetProperty("laidLevels"), fieldsBefore) is { } laidDiff)
                    diffs.Add("layout: " + laidDiff);
                else if (c.TryGetProperty("walk", out var walk))
                {
                    if (DiffWalk(layout, read, new Bounds(0, 0, 20 * 1224, 10 * 1584), c.GetProperty("anchor"), walk) is { } walkDiff)
                        diffs.Add("walk: " + walkDiff);
                    foreach (var clip in c.GetProperty("clipped").EnumerateArray())
                    {
                        var a = clip.GetProperty("area");
                        var area = new Bounds(a[0].GetInt32(), a[1].GetInt32(), a[2].GetInt32(), a[3].GetInt32());
                        if (DiffWalk(layout, read, area, clip.GetProperty("anchor"), clip.GetProperty("walk")) is { } clipDiff)
                            diffs.Add($"walk in {area}: " + clipDiff);
                    }
                }
            }
        }

        return diffs.Count == 0 ? null : string.Join("; ", diffs.Take(3));
    }

    // The paint walk over an area (the whole chart is 20 pages across and 10 down, orgharness.app.WHOLE_CHART), from the
    // anchor the program started it at, against the line and box painters' calls in the program's order.
    private static string? DiffWalk(GroupLayout layout, ChartGroups read, Bounds area, JsonElement anchor, JsonElement walk)
    {
        var painter = new WalkRecorder { Calls = [] };
        layout.Walk(read.Groups[read.Root]!, anchor[0].GetInt32(), anchor[1].GetInt32(), area, ref painter);
        var want = walk.EnumerateArray().Select(w => string.Join(" ", w.EnumerateArray().Select(v => v.ToString()))).ToList();
        for (int i = 0; i < Math.Max(want.Count, painter.Calls.Count); i++)
        {
            string? mine = i < painter.Calls.Count ? painter.Calls[i] : null, theirs = i < want.Count ? want[i] : null;
            if (mine != theirs)
                return $"call {i}: {mine ?? "none"}, the program {theirs ?? "none"}";
        }

        return null;
    }

    private struct WalkRecorder : IGroupPainter
    {
        public List<string> Calls;

        public readonly void Lines(Group group, int x, int y, bool whole) => Calls.Add($"L {group.Id} {x} {y}");

        public readonly void Box(Group group, int entry, int x, int y, bool whole) => Calls.Add($"B {group.Id} {entry} {x} {y}");
    }
}
