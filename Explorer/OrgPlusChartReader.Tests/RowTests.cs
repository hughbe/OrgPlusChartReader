using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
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

        var layout = new RecordedLayout(groups, handed, laidOut)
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
            if (result != LayoutResult.Done && result != (LayoutResult)want)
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
    private sealed class RecordedLayout(Group?[] groups, Dictionary<int, byte[]> handed,
        Dictionary<int, (bool Dispatched, byte[] Block)> laidOut) : GroupLayout(groups)
    {
        private readonly Group?[] _groups = groups;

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

            return LayoutResult.Done;
        }
    }
}

/// <summary>A group block as the program keeps it in memory (Harness/ghidra/layout.h).</summary>
internal static class Blocks
{
    private const int EntrySize = 0x208;

    private static int I(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadInt32LittleEndian(b[at..]);

    private static void W(Span<byte> b, int at, int v) => BinaryPrimitives.WriteInt32LittleEndian(b[at..], v);

    private static Bounds R(ReadOnlySpan<byte> b, int at) => new(I(b, at), I(b, at + 4), I(b, at + 8), I(b, at + 12));

    private static void W(Span<byte> b, int at, Bounds r)
    {
        W(b, at, r.Left);
        W(b, at + 4, r.Top);
        W(b, at + 8, r.Right);
        W(b, at + 12, r.Bottom);
    }

    public static Group Read(byte[] block)
    {
        ReadOnlySpan<byte> b = block;
        int count = I(b, 0x8C), depth = I(b, 0x94), room = I(b, 0x9C);
        var g = new Group(I(b, 0) & 0xFFFF, count, depth, room)
        {
            Flags = (GroupFlags)I(b, 0x10),
            StemX = I(b, 0x14),
            LineY = I(b, 0x18),
            Rect = R(b, 0x1C),
            Parent = I(b, 0x2C),
            ParentEntry = I(b, 0x30),
            Style = I(b, 0x34),
            ErrorObject = I(b, 0x38),
            CentreOnOutline = I(b, 0x3C),
            RowHeight = I(b, 0x4C),
            RowRight = I(b, 0x50),
            LevelTop = I(b, 0x54),
            FirstLineX = I(b, 0x58),
            LastLineX = I(b, 0x5C),
            ChainLineLeft = I(b, 0x60),
            ChainLineRight = I(b, 0x64),
            ParentOver = I(b, 0x68),
            StemAbove = I(b, 0x70),
            ParentToLine = I(b, 0x78),
            HorizontalGap = I(b, 0x7C),
            VerticalGap = I(b, 0x80),
            LineToBox = I(b, 0x84),
            Field88 = I(b, 0x88),
            Extra = I(b, 0x90),
            LineCount = I(b, 0x98),
        };
        for (int i = 0; i < count; i++)
        {
            int e = I(b, 0xC4 + 4 * i);
            ref var x = ref g.Entries[i];
            x.Below = I(b, e);
            x.Box = I(b, e + 0x10);
            x.ReachRight = I(b, e + 0x14);
            x.ReachLeft = I(b, e + 0x18);
            x.SlideMin = I(b, e + 0x1C);
            x.SlideMax = I(b, e + 0x20);
            x.SlideStem = I(b, e + 0x24);
            x.Slide = I(b, e + 0x28);
            x.Kind = (EntryKind)I(b, e + 0x2C);
            x.Rect = R(b, e + 0x30);
            x.GapBefore = I(b, e + 0x58);
            x.LineX = I(b, e + 0x60);
            x.Middle = I(b, e + 0x64);
            x.Field68 = I(b, e + 0x68);
            x.BorderOuter = I(b, e + 0x70);
            x.BorderGap = I(b, e + 0x74);
            x.BorderInner = I(b, e + 0x78);
            x.Shadow = R(b, e + 0x80);
            x.Placed = I(b, e + 0x90);
            x.Frame = R(b, e + 0xE4);
            x.Flags = (EntryFlags)I(b, e + 0xF4);
            x.EnclosedHeight = I(b, e + 0xF8);
            x.WantedWidth = I(b, e + 0xFC);
            x.Field100 = I(b, e + 0x100);
            x.TextLineCount = I(b, e + 0x114);
            x.Shape = I(b, e + 0x120);
            x.ShapeRatio = BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(b[(e + 0x124)..]));
            for (int t = 0; t < 4; t++)
            {
                x.TextLines[t] = new TextLine { Top = I(b, e + 0x158 + 0x2C * t + 4), Empty = I(b, e + 0x158 + 0x2C * t + 0x20) };
            }
        }

        int lines = I(b, 0xA0);
        for (int s = 0; s < room && lines != 0; s++)
        {
            int at = lines + 0x14 * s;
            g.Segments[s] = new Segment { Y1 = I(b, at), X1 = I(b, at + 4), Y2 = I(b, at + 8), X2 = I(b, at + 12), Flags = (uint)I(b, at + 16) };
        }

        int contour = I(b, 0xA4);
        for (int s = 0; s < g.ContourSteps.Length; s++)
        {
            g.ContourSteps[s] = new Step(I(b, contour + 8 * s), I(b, contour + 8 * s + 4));
        }

        return g;
    }

    /// <summary>Copies one group's state into another of the same shape.</summary>
    public static void Load(Group from, Group to)
    {
        to.Flags = from.Flags;
        to.StemX = from.StemX;
        to.LineY = from.LineY;
        to.Rect = from.Rect;
        to.Parent = from.Parent;
        to.ParentEntry = from.ParentEntry;
        to.Style = from.Style;
        to.ErrorObject = from.ErrorObject;
        to.CentreOnOutline = from.CentreOnOutline;
        to.RowHeight = from.RowHeight;
        to.RowRight = from.RowRight;
        to.LevelTop = from.LevelTop;
        to.FirstLineX = from.FirstLineX;
        to.LastLineX = from.LastLineX;
        to.ChainLineLeft = from.ChainLineLeft;
        to.ChainLineRight = from.ChainLineRight;
        to.ParentOver = from.ParentOver;
        to.StemAbove = from.StemAbove;
        to.ParentToLine = from.ParentToLine;
        to.HorizontalGap = from.HorizontalGap;
        to.VerticalGap = from.VerticalGap;
        to.LineToBox = from.LineToBox;
        to.Field88 = from.Field88;
        to.Extra = from.Extra;
        to.LineCount = from.LineCount;
        to.Entries = from.Entries;
        to.Segments = from.Segments;
        to.SegmentRoom = from.SegmentRoom;
        to.ContourDepth = from.ContourDepth;
        to.ContourSteps = from.ContourSteps;
    }

    public static void Write(Group g, Span<byte> b)
    {
        W(b, 0x10, (int)g.Flags);
        W(b, 0x14, g.StemX);
        W(b, 0x18, g.LineY);
        W(b, 0x1C, g.Rect);
        W(b, 0x2C, g.Parent);
        W(b, 0x30, g.ParentEntry);
        W(b, 0x34, g.Style);
        W(b, 0x38, g.ErrorObject);
        W(b, 0x3C, g.CentreOnOutline);
        W(b, 0x4C, g.RowHeight);
        W(b, 0x50, g.RowRight);
        W(b, 0x54, g.LevelTop);
        W(b, 0x58, g.FirstLineX);
        W(b, 0x5C, g.LastLineX);
        W(b, 0x60, g.ChainLineLeft);
        W(b, 0x64, g.ChainLineRight);
        W(b, 0x68, g.ParentOver);
        W(b, 0x70, g.StemAbove);
        W(b, 0x78, g.ParentToLine);
        W(b, 0x7C, g.HorizontalGap);
        W(b, 0x80, g.VerticalGap);
        W(b, 0x84, g.LineToBox);
        W(b, 0x88, g.Field88);
        W(b, 0x90, g.Extra);
        W(b, 0x98, g.LineCount);
        for (int i = 0; i < g.Count; i++)
        {
            int e = I(b, 0xC4 + 4 * i);
            ref readonly var x = ref g.Entries[i];
            W(b, e, x.Below);
            W(b, e + 0x10, x.Box);
            W(b, e + 0x14, x.ReachRight);
            W(b, e + 0x18, x.ReachLeft);
            W(b, e + 0x1C, x.SlideMin);
            W(b, e + 0x20, x.SlideMax);
            W(b, e + 0x24, x.SlideStem);
            W(b, e + 0x28, x.Slide);
            W(b, e + 0x2C, (int)x.Kind);
            W(b, e + 0x30, x.Rect);
            W(b, e + 0x58, x.GapBefore);
            W(b, e + 0x60, x.LineX);
            W(b, e + 0x64, x.Middle);
            W(b, e + 0x68, x.Field68);
            W(b, e + 0x70, x.BorderOuter);
            W(b, e + 0x74, x.BorderGap);
            W(b, e + 0x78, x.BorderInner);
            W(b, e + 0x80, x.Shadow);
            W(b, e + 0x90, x.Placed);
            W(b, e + 0xE4, x.Frame);
            W(b, e + 0xF4, (int)x.Flags);
            W(b, e + 0xF8, x.EnclosedHeight);
            W(b, e + 0xFC, x.WantedWidth);
            W(b, e + 0x100, x.Field100);
        }

        int lines = I(b, 0xA0);
        for (int s = 0; s < g.SegmentRoom && lines != 0; s++)
        {
            int at = lines + 0x14 * s;
            ref readonly var seg = ref g.Segments[s];
            W(b, at, seg.Y1);
            W(b, at + 4, seg.X1);
            W(b, at + 8, seg.Y2);
            W(b, at + 12, seg.X2);
            W(b, at + 16, (int)seg.Flags);
        }

        int contour = I(b, 0xA4);
        for (int s = 0; s < g.ContourSteps.Length; s++)
        {
            W(b, contour + 8 * s, g.ContourSteps[s].Height);
            W(b, contour + 8 * s + 4, g.ContourSteps[s].Reach);
        }
    }

    /// <summary>Where two blocks first differ, named, or null.</summary>
    public static string? Diff(byte[] mine, byte[] program, Group g)
    {
        if (mine.Length != program.Length)
        {
            return $"{mine.Length} bytes, the program's {program.Length}";
        }

        var diffs = new List<string>();
        for (int at = 0; at + 4 <= mine.Length && diffs.Count < 4; at += 4)
        {
            if (at is >= 4 and < 0x10)
            {
                continue; // the document's bookkeeping: its id, and how often the block is in use
            }

            int a = I(mine, at), p = I(program, at);
            if (a != p)
            {
                diffs.Add($"{Name(program, at, g)} {a}, the program {p}");
            }
        }

        return diffs.Count == 0 ? null : string.Join("; ", diffs);
    }

    private static string Name(byte[] b, int at, Group g)
    {
        int lines = I(b, 0xA0), contour = I(b, 0xA4);
        if (lines != 0 && at >= lines && at < lines + 0x14 * g.SegmentRoom)
        {
            int s = (at - lines) / 0x14;
            return $"segment {s} {new[] { "y1", "x1", "y2", "x2", "flags" }[(at - lines) % 0x14 / 4]}";
        }

        if (at >= contour && at < contour + 8 * g.ContourSteps.Length)
        {
            int slot = (at - contour) / 8, side = g.ContourDepth + 8;
            string which = slot < side ? "left" : "right";
            int step = slot % side - 1;
            return $"contour {which} {(step < 0 ? "header" : "step " + step)} {((at - contour) % 8 == 0 ? (step < 0 ? "height" : "height") : (step < 0 ? "last" : "reach"))}";
        }

        for (int i = 0; i < g.Count; i++)
        {
            int e = I(b, 0xC4 + 4 * i);
            if (at >= e && at < e + EntrySize)
            {
                return $"entry {i} +0x{at - e:X}";
            }
        }

        return $"+0x{at:X}";
    }
}
