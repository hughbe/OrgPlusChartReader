using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using OrgPlusChartReader.Rendering;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Checks the row routine against the program's own (<c>0x421E72</c>): Data/rows.json.gz holds calls of it,
/// recorded as the program laid out the generated samples (made by Harness/orgharness/rows.py). Each call keeps the
/// group blocks it read, whole, as they were before; each subtree as the program handed it to be laid out and as it
/// came back; and every block as the routine left it. Here the blocks are read into <see cref="Group"/>s, the row
/// is laid out with each subtree's layout taken from the recording, and the groups are written back over the
/// recorded blocks, to be compared byte for byte with what the program left.
/// </summary>
public class RowTests
{
    private static readonly Lazy<JsonElement[]> s_cases = new(() =>
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "rows.json.gz"));
        using var stream = new GZipStream(file, CompressionMode.Decompress);
        return JsonDocument.Parse(stream).RootElement.EnumerateArray().Select(c => c.Clone()).ToArray();
    });

    [Fact]
    public void MatchesTheProgram()
    {
        var failures = new List<string>();
        int count = 0;
        foreach (var c in s_cases.Value)
        {
            count++;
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
                failures.Add($"group {c.GetProperty("group")} style {StyleOf(c)}: {failure}");
            }
        }

        var byStyle = failures.GroupBy(f => f.Split(':')[0].Split(' ')[^1]).Select(g => $"style {g.Key}: {g.Count()}");
        Assert.True(failures.Count == 0, $"{failures.Count} of {count} rows differ ({string.Join(", ", byStyle)}):\n"
            + string.Join("\n", failures.Take(25)));
    }

    private static int StyleOf(JsonElement c) =>
        BinaryPrimitives.ReadInt32LittleEndian(Block(c.GetProperty("before"), c.GetProperty("group").GetInt32()).AsSpan(0x34));

    private static byte[] Block(JsonElement blocks, int id) => Convert.FromBase64String(blocks.GetProperty(id.ToString()).GetString()!);

    private static string? Run(JsonElement c)
    {
        var before = new Dictionary<int, byte[]>();
        foreach (var p in c.GetProperty("before").EnumerateObject())
        {
            before[int.Parse(p.Name)] = Convert.FromBase64String(p.Value.GetString()!);
        }

        // The latest state the program kept of each block: what is written back over.
        var latest = new Dictionary<int, byte[]>(before);
        var laidOut = new Dictionary<int, (bool Dispatched, byte[] Block)>();
        foreach (var l in c.GetProperty("laidOut").EnumerateArray())
        {
            int id = l.GetProperty("id").GetInt32();
            var block = Convert.FromBase64String(l.GetProperty("block").GetString()!);
            laidOut[id] = (l.GetProperty("dispatched").GetBoolean(), block);
            latest[id] = block;
        }

        var handed = new Dictionary<int, byte[]>();
        foreach (var p in c.GetProperty("handed").EnumerateObject())
        {
            handed[int.Parse(p.Name)] = Convert.FromBase64String(p.Value.GetString()!);
        }

        var groups = new Group?[before.Keys.Max() + 1];
        foreach (var (id, block) in before)
        {
            groups[id] = Blocks.Read(block);
        }

        var results = new Dictionary<int, int>();
        if (c.TryGetProperty("results", out var r))
        {
            foreach (var p in r.EnumerateObject())
            {
                results[int.Parse(p.Name)] = p.Value.GetInt32();
            }
        }

        var changes = new Dictionary<int, JsonElement>();
        if (c.TryGetProperty("changes", out var ch))
        {
            foreach (var p in ch.EnumerateObject())
            {
                changes[int.Parse(p.Name)] = p.Value;
            }
        }

        var layout = new RecordedLayout(groups, latest, handed, laidOut, results, changes)
        {
            SubtreeGap = c.GetProperty("subtreeGap").GetInt32(),
            Relaying = c.GetProperty("relaying").GetInt32() != 0,
            Error = c.GetProperty("errorBefore").GetInt32(),
        };
        int groupId = c.GetProperty("group").GetInt32();
        var result = layout.Row(groups[groupId]!, c.GetProperty("first").GetInt32(), c.GetProperty("last").GetInt32(),
            c.GetProperty("arg6").GetInt32(), c.GetProperty("arg7").GetInt32() != 0);

        if (layout.Failure is not null)
        {
            return layout.Failure;
        }

        int want = c.GetProperty("result").GetInt32();
        if ((int)result != want)
        {
            return $"result {result}, the program {want:X}";
        }

        if (layout.Error != c.GetProperty("error").GetInt32())
        {
            return $"error {layout.Error}, the program {c.GetProperty("error").GetInt32()}";
        }

        foreach (var p in c.GetProperty("after").EnumerateObject())
        {
            int id = int.Parse(p.Name);
            var after = Convert.FromBase64String(p.Value.GetString()!);
            // A group below whose layout failed is as that layout left it: the row stops there.
            if (results.TryGetValue(id, out int failed) && failed != 0)
            {
                continue;
            }

            var mine = (byte[])latest[id].Clone();
            Blocks.Write(groups[id]!, mine);
            string? diff = Blocks.Diff(mine, after, groups[id]!);
            if (diff is not null)
            {
                return $"group {id}{(id == groupId ? "" : " (below)")}: {diff}";
            }
        }

        foreach (var (id, (dispatched, _)) in laidOut)
        {
            if (dispatched != layout.LaidOut.Contains(id))
            {
                return $"group {id} below {(dispatched ? "laid out by the program, not here" : "laid out here, not by the program")}";
            }
        }

        return null;
    }

    /// <summary>Lays out the row, each subtree's layout taken from the recording.</summary>
    private sealed class RecordedLayout(Group?[] groups, Dictionary<int, byte[]> latest, Dictionary<int, byte[]> handed,
        Dictionary<int, (bool Dispatched, byte[] Block)> laidOut, Dictionary<int, int> results,
        Dictionary<int, JsonElement> changes) : GroupLayout(groups)
    {

        public HashSet<int> LaidOut { get; } = [];

        public string? Failure { get; private set; }

        protected override LayoutResult LayOutBelow(Group below, bool force)
        {
            LaidOut.Add(below.Id);
            if (handed.TryGetValue(below.Id, out var want))
            {
                var mine = (byte[])want.Clone();
                Blocks.Write(below, mine);
                string? diff = Blocks.Diff(mine, want, below);
                if (diff is not null && Failure is null)
                {
                    Failure = $"group {below.Id} handed to be laid out: {diff}";
                }
            }

            if (laidOut.TryGetValue(below.Id, out var after))
            {
                Blocks.Load(Blocks.Read(after.Block), below);
            }

            // What the layout below changed in the other blocks: a column's layout can change its parent's entry.
            if (changes.TryGetValue(below.Id, out var changed))
            {
                foreach (var p in changed.EnumerateObject())
                {
                    int id = int.Parse(p.Name);
                    latest[id] = Blocks.Patch(groups[id]!, latest[id], p.Value);
                }
            }

            return results.TryGetValue(below.Id, out int result) ? (LayoutResult)result : LayoutResult.Done;
        }
    }
}
