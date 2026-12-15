using System.Buffers.Binary;
using System.Text.Json;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader.Tests;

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
            LineThickness = I(b, 0xA8),
            LineColour = I(b, 0xAC),
            LineShadow = I(b, 0xB0),
            LineShadowColour = I(b, 0xB4),
            LineShadowHighlight = I(b, 0xB8),
            LineShadowX = I(b, 0xBC),
            LineShadowY = I(b, 0xC0),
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
            x.Alignment = I(b, e + 0xA8);
            x.Frame = R(b, e + 0xE4);
            x.Flags = (EntryFlags)I(b, e + 0xF4);
            x.EnclosedHeight = I(b, e + 0xF8);
            x.WantedWidth = I(b, e + 0xFC);
            x.Field100 = I(b, e + 0x100);
            x.Field104 = I(b, e + 0x104);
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
    /// <summary>Writes a group over its block, changes runs of its bytes ([offset, base64] each), and reads the
    /// group back from the result, which it returns.</summary>
    public static byte[] Patch(Group g, byte[] block, JsonElement runs)
    {
        var bytes = (byte[])block.Clone();
        Write(g, bytes);
        foreach (var run in runs.EnumerateArray())
        {
            Convert.FromBase64String(run[1].GetString()!).CopyTo(bytes, run[0].GetInt32());
        }

        Load(Read(bytes), g);
        return bytes;
    }

    /// <summary>Copies one group's state into another, in place where the arrays are the same size, so a routine
    /// holding a reference to an entry sees the change.</summary>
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
        to.LineThickness = from.LineThickness;
        to.LineColour = from.LineColour;
        to.LineShadow = from.LineShadow;
        to.LineShadowColour = from.LineShadowColour;
        to.LineShadowHighlight = from.LineShadowHighlight;
        to.LineShadowX = from.LineShadowX;
        to.LineShadowY = from.LineShadowY;
        to.LineCount = from.LineCount;
        if (to.Entries.Length == from.Entries.Length)
            from.Entries.CopyTo(to.Entries, 0);
        else
            to.Entries = from.Entries;
        if (to.Segments.Length == from.Segments.Length)
            from.Segments.CopyTo(to.Segments, 0);
        else
            to.Segments = from.Segments;
        to.SegmentRoom = from.SegmentRoom;
        to.ContourDepth = from.ContourDepth;
        if (to.ContourSteps.Length == from.ContourSteps.Length)
            from.ContourSteps.CopyTo(to.ContourSteps, 0);
        else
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
        W(b, 0xA8, g.LineThickness);
        W(b, 0xAC, g.LineColour);
        W(b, 0xB0, g.LineShadow);
        W(b, 0xB4, g.LineShadowColour);
        W(b, 0xB8, g.LineShadowHighlight);
        W(b, 0xBC, g.LineShadowX);
        W(b, 0xC0, g.LineShadowY);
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
            W(b, e + 0x104, x.Field104);
            W(b, e + 0xA8, x.Alignment);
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
