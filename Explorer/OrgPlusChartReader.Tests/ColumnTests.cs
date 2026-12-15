using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Checks the column routine against the program's own (<c>0x41D011</c>): Data/columns.json.gz holds calls of it,
/// recorded as the program laid out the generated samples and a coverage-chosen set of charts (made by
/// Harness/orgharness/columns.py). Each call keeps the group blocks it read, whole, as they were before; each call it
/// made of the group layout (a row of boxes) or the style table (a chain's next group), with the block handed to it,
/// what it returned, the blocks it left and the bytes it changed in others; and every block as the routine left it.
/// Here the column is laid out with those calls taken from the recording, each checked against the block the program
/// handed it, and the groups are written back over the recorded blocks to be compared byte for byte.
/// </summary>
public class ColumnTests
{
    private static readonly Lazy<JsonElement[]> s_cases = new(() =>
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "columns.json.gz"));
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
            {
                failures.Add($"group {c.GetProperty("group")} style {StyleOf(c)} across {c.GetProperty("across")}: {failure}");
            }
        }

        var byStyle = failures.GroupBy(f => f.Split(' ')[3]).Select(g => $"style {g.Key}: {g.Count()}");
        Assert.True(failures.Count == 0, $"{failures.Count} of {s_cases.Value.Length} columns differ ({string.Join(", ", byStyle)}):\n"
            + string.Join("\n", failures.Take(25)));
    }

    private static int StyleOf(JsonElement c) => BinaryPrimitives.ReadInt32LittleEndian(
        Convert.FromBase64String(c.GetProperty("before").GetProperty(c.GetProperty("group").ToString()).GetString()!).AsSpan(0x34));

    private static string? Run(JsonElement c)
    {
        // Every block the case names, so the groups can be kept by id.
        int most = 0;
        void See(JsonElement blocks)
        {
            foreach (var p in blocks.EnumerateObject())
                most = Math.Max(most, int.Parse(p.Name));
        }
        See(c.GetProperty("before"));
        See(c.GetProperty("after"));
        foreach (var call in c.GetProperty("calls").EnumerateArray())
        {
            See(call.GetProperty("laidOut"));
            See(call.GetProperty("changes"));
        }

        var groups = new Group?[most + 1];
        var latest = new Dictionary<int, byte[]>();
        foreach (var p in c.GetProperty("before").EnumerateObject())
        {
            var block = Convert.FromBase64String(p.Value.GetString()!);
            latest[int.Parse(p.Name)] = block;
            groups[int.Parse(p.Name)] = Blocks.Read(block);
        }

        var layout = new RecordedLayout(groups, latest, c.GetProperty("calls").EnumerateArray().ToArray())
        {
            SubtreeGap = c.GetProperty("subtreeGap").GetInt32(),
            Relaying = c.GetProperty("relaying").GetInt32() != 0,
            Error = c.GetProperty("errorBefore").GetInt32(),
        };
        int groupId = c.GetProperty("group").GetInt32();
        var result = layout.Column(groups[groupId]!, c.GetProperty("across").GetInt32(), c.GetProperty("force").GetInt32() != 0);

        if (layout.Failure is not null)
            return layout.Failure;
        if (layout.Next != layout.Calls.Length)
            return $"{layout.Next} of the program's {layout.Calls.Length} calls made";
        int want = c.GetProperty("result").GetInt32();
        if ((int)result != want)
            return $"result {result}, the program {want:X}";
        if (layout.Error != c.GetProperty("error").GetInt32())
            return $"error {layout.Error}, the program {c.GetProperty("error").GetInt32()}";

        // A refused chart: the program has written where a missing entry led (GroupLayout.Column, a style 33 group
        // with no link), which the port doesn't copy.
        if (want == (int)LayoutResult.NotFound)
            return null;

        foreach (var p in c.GetProperty("after").EnumerateObject())
        {
            int id = int.Parse(p.Name);
            var after = Convert.FromBase64String(p.Value.GetString()!);
            var mine = (byte[])latest[id].Clone();
            Blocks.Write(groups[id]!, mine);
            string? diff = Blocks.Diff(mine, after, groups[id]!);
            if (diff is not null)
                return $"group {id}{(id == groupId ? "" : " (another)")}: {diff}";
        }

        return null;
    }

    /// <summary>Lays out the column, each row of boxes and each chain's next group taken from the recording.</summary>
    private sealed class RecordedLayout(Group?[] groups, Dictionary<int, byte[]> latest, JsonElement[] calls) : GroupLayout(groups)
    {
        public JsonElement[] Calls { get; } = calls;

        public int Next { get; private set; }

        public string? Failure { get; private set; }

        protected override LayoutResult LayOutRows(Group group, int first, int last, int levelTop, bool force) =>
            Replay("rows", group, $"{first}..{last} at {levelTop}", call =>
                call.GetProperty("first").GetInt32() == first && call.GetProperty("last").GetInt32() == last
                && call.GetProperty("levelTop").GetInt32() == levelTop && call.GetProperty("force").GetInt32() != 0 == force);

        protected override LayoutResult LayOutBelow(Group below, bool force) =>
            Replay("below", below, "", call => call.GetProperty("force").GetInt32() != 0 == force);

        private LayoutResult Replay(string kind, Group group, string args, Func<JsonElement, bool> same)
        {
            if (Failure is not null)
                return LayoutResult.TooBig;
            if (Next >= Calls.Length)
            {
                Failure = $"a call ({kind} group {group.Id} {args}) the program didn't make";
                return LayoutResult.TooBig;
            }

            var call = Calls[Next++];
            if (call.GetProperty("kind").GetString() != kind || call.GetProperty("group").GetInt32() != group.Id || !same(call))
            {
                string theirs = call.ToString();
                Failure = $"call {Next}: {kind} group {group.Id} {args}, the program {theirs[..Math.Min(theirs.Length, 200)]}";
                return LayoutResult.TooBig;
            }

            var handed = Convert.FromBase64String(call.GetProperty("handed").GetString()!);
            var mine = (byte[])handed.Clone();
            Blocks.Write(group, mine);
            string? diff = Blocks.Diff(mine, handed, group);
            if (diff is not null)
            {
                Failure = $"group {group.Id} handed to call {Next} ({kind} {args}): {diff}";
                return LayoutResult.TooBig;
            }

            var all = Groups;
            foreach (var p in call.GetProperty("laidOut").EnumerateObject())
            {
                int id = int.Parse(p.Name);
                var block = Convert.FromBase64String(p.Value.GetString()!);
                latest[id] = block;
                if (all[id] is { } known)
                    Blocks.Load(Blocks.Read(block), known);
                else
                    all[id] = Blocks.Read(block);
            }

            foreach (var p in call.GetProperty("changes").EnumerateObject())
            {
                int id = int.Parse(p.Name);
                latest[id] = Blocks.Patch(all[id]!, latest[id], p.Value);
            }

            Error = call.GetProperty("error").GetInt32();
            return (LayoutResult)call.GetProperty("result").GetInt32();
        }

        private Group?[] Groups { get; } = groups;
    }
}
