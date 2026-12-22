using System.IO.Compression;
using System.Text.Json;
using OrgPlusChartReader.Rendering;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Checks the top of the layout against the program's own (<c>0x4375BE</c>): Data/passes.json.gz holds calls of it,
/// recorded as the program opened the generated samples and a coverage-chosen set of charts (made by
/// Harness/orgharness/passes.py). Each pass keeps the group blocks it read as they were before, the table of levels
/// before and after, each box it measured (<c>0x440DAD</c>) with the block handed to it and the block and table it
/// left, and every block as the pass left it. Here the whole layout runs, the style routines, the row and column
/// routines and the sizing, with only each box's measure taken from the recording, and the groups and table are
/// compared byte for byte.
/// </summary>
public class PassTests
{
    private static readonly Lazy<JsonElement[]> s_cases = new(() =>
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "passes.json.gz"));
        using var stream = new GZipStream(file, CompressionMode.Decompress);
        return JsonDocument.Parse(stream).RootElement.EnumerateArray().Select(c => c.Clone()).ToArray();
    });

    [Fact]
    public void MatchesTheProgram()
    {
        var failures = new List<string>();
        foreach (var c in s_cases.Value)
        {
            string? failure;
            try
            {
                failure = Run(c);
            }
            catch (Exception e) when (e is not Xunit.Sdk.XunitException)
            {
                failure = e.GetType().Name + ": " + e.Message + e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("GroupLayout"));
            }

            if (failure is not null)
                failures.Add($"group {c.GetProperty("group")} force {c.GetProperty("force")}: {failure}");
        }

        Assert.True(failures.Count == 0, $"{failures.Count} of {s_cases.Value.Length} passes differ:\n"
            + string.Join("\n", failures.Take(25)));
    }

    private static string? Run(JsonElement c)
    {
        int most = 0;
        foreach (var p in c.GetProperty("after").EnumerateObject())
            most = Math.Max(most, int.Parse(p.Name));
        var groups = new Group?[most + 1];
        var latest = new Dictionary<int, byte[]>();
        foreach (var p in c.GetProperty("before").EnumerateObject())
        {
            var block = Convert.FromBase64String(p.Value.GetString()!);
            latest[int.Parse(p.Name)] = block;
            groups[int.Parse(p.Name)] = Blocks.Read(block);
        }

        var layout = new RecordedLayout(groups, latest, c.GetProperty("measures").EnumerateArray().ToArray())
        {
            Levels = Blocks.ReadLevels(Convert.FromBase64String(c.GetProperty("levelsBefore").GetString()!)),
        };
        int groupId = c.GetProperty("group").GetInt32();
        var result = layout.LayOut(groups[groupId]!, c.GetProperty("subtreeGap").GetInt32(), c.GetProperty("force").GetInt32() != 0);

        if (layout.Failure is not null)
            return layout.Failure;
        if (layout.Next != layout.Measures.Length)
            return $"{layout.Next} of the program's {layout.Measures.Length} boxes measured";
        int want = c.GetProperty("result").GetInt32();
        if ((int)result != want)
            return $"result {result}, the program {want:X}";
        string? levels = Blocks.DiffLevels(layout.Levels!, Convert.FromBase64String(c.GetProperty("levelsAfter").GetString()!));
        if (levels is not null)
            return "levels: " + levels;

        foreach (var p in c.GetProperty("after").EnumerateObject())
        {
            int id = int.Parse(p.Name);
            var after = Convert.FromBase64String(p.Value.GetString()!);
            var mine = (byte[])latest[id].Clone();
            Blocks.Write(groups[id]!, mine);
            string? diff = Blocks.Diff(mine, after, groups[id]!);
            if (diff is not null)
                return $"group {id}: {diff}";
        }

        return null;
    }

    /// <summary>Lays out the groups, each box's measure taken from the recording.</summary>
    private sealed class RecordedLayout(Group?[] groups, Dictionary<int, byte[]> latest, JsonElement[] measures) : GroupLayout(groups)
    {
        public JsonElement[] Measures { get; } = measures;

        public int Next { get; private set; }

        public string? Failure { get; private set; }

        protected override LayoutResult MeasureBox(Group group, int index)
        {
            if (Failure is not null)
                return LayoutResult.TooBig;
            if (Next >= Measures.Length)
            {
                Failure = $"a box (group {group.Id} entry {index}) the program didn't measure";
                return LayoutResult.TooBig;
            }

            var call = Measures[Next++];
            if (call.GetProperty("group").GetInt32() != group.Id || call.GetProperty("index").GetInt32() != index)
            {
                Failure = $"measure {Next}: group {group.Id} entry {index}, the program group {call.GetProperty("group")} entry {call.GetProperty("index")}";
                return LayoutResult.TooBig;
            }

            var handed = Convert.FromBase64String(call.GetProperty("handed").GetString()!);
            var mine = (byte[])handed.Clone();
            Blocks.Write(group, mine);
            string? diff = Blocks.Diff(mine, handed, group)
                ?? Blocks.DiffLevels(Levels!, Convert.FromBase64String(call.GetProperty("levelsHanded").GetString()!));
            if (diff is not null)
            {
                Failure = $"group {group.Id} entry {index} handed to measure {Next}: {diff}";
                return LayoutResult.TooBig;
            }

            var left = Convert.FromBase64String(call.GetProperty("left").GetString()!);
            latest[group.Id] = left;
            Blocks.Load(Blocks.Read(left), group);
            Blocks.LoadLevels(Blocks.ReadLevels(Convert.FromBase64String(call.GetProperty("levelsLeft").GetString()!)), Levels!);
            return (LayoutResult)call.GetProperty("result").GetInt32();
        }
    }
}
