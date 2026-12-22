using System.Buffers.Binary;
using System.Text.Json;
using OrgPlusChartReader.Rendering;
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
            Depth = I(b, 0x38),
            Level = I(b, 0x3C),
            Field40 = I(b, 0x40),
            RowHeight = I(b, 0x4C),
            RowRight = I(b, 0x50),
            LevelTop = I(b, 0x54),
            FirstLineX = I(b, 0x58),
            LastLineX = I(b, 0x5C),
            ChainLineLeft = I(b, 0x60),
            ChainLineRight = I(b, 0x64),
            ParentOver = I(b, 0x68),
            StemAbove = I(b, 0x70),
            StemOffset = I(b, 0x6C),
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
            x.DepthBelow = I(b, e + 4);
            x.Order = I(b, e + 0x6C);
            x.LevelBelow = I(b, e + 0x108);
            x.Box = I(b, e + 0x10);
            x.ReachRight = I(b, e + 0x14);
            x.ReachLeft = I(b, e + 0x18);
            x.SlideMin = I(b, e + 0x1C);
            x.SlideMax = I(b, e + 0x20);
            x.SlideStem = I(b, e + 0x24);
            x.Slide = I(b, e + 0x28);
            x.Kind = (EntryKind)I(b, e + 0x2C);
            x.Rect = R(b, e + 0x30);
            x.OwnHeight = I(b, e + 0x40);
            x.OwnWidth = I(b, e + 0x44);
            x.StoredWidth = I(b, e + 0x48);
            x.StoredHeight = I(b, e + 0x4C);
            x.SharedWidth = I(b, e + 0x50);
            x.SharedHeight = I(b, e + 0x54);
            x.GapBefore = I(b, e + 0x58);
            x.LineX = I(b, e + 0x60);
            x.Middle = I(b, e + 0x64);
            x.FirstRowMiddle = I(b, e + 0x68);
            x.BorderOuter = I(b, e + 0x70);
            x.BorderGap = I(b, e + 0x74);
            x.BorderInner = I(b, e + 0x78);
            x.BorderStyle = I(b, e + 0x7C);
            x.Shadow = R(b, e + 0x80);
            x.BorderPattern = I(b, e + 0x94);
            x.BorderColour = I(b, e + 0xB0);
            x.FillColour = I(b, e + 0xB4);
            x.ShadowType = I(b, e + 0x130);
            x.ShadowColour = I(b, e + 0x134);
            x.ShadowHighlight = I(b, e + 0x138);
            x.ShadowX = I(b, e + 0x13C);
            x.ShadowY = I(b, e + 0x140);
            x.Anchored = I(b, e + 0x90);
            x.TextFace = I(b, e + 0x98);
            x.TextSize = I(b, e + 0x9C);
            x.TextStyle = I(b, e + 0xA0);
            x.NameFormat = I(b, e + 0xA4);
            x.Alignment = I(b, e + 0xA8);
            x.TextColour = I(b, e + 0xAC);
            x.Labelled = I(b, e + 0xB8);
            x.Template = I(b, e + 0xBC);
            x.TemplateKind = I(b, e + 0xC0);
            x.Frame = R(b, e + 0xE4);
            x.Flags = (EntryFlags)I(b, e + 0xF4);
            x.EnclosedHeight = I(b, e + 0xF8);
            x.WantedWidth = I(b, e + 0xFC);
            x.Field100 = I(b, e + 0x100);
            x.LevelWidth = I(b, e + 0x104);
            x.FrameFirstField = I(b, e + 0x10C);
            x.FrameEndField = I(b, e + 0x110);
            x.Field118 = I(b, e + 0x118);
            x.Shape = I(b, e + 0x120);
            x.ShapeRatio = BitConverter.Int64BitsToDouble(BinaryPrimitives.ReadInt64LittleEndian(b[(e + 0x124)..]));
            x.ShapeInset = I(b, e + 0x12C);
            // The entry is 0x158 bytes and then its fields' places, 0x2C bytes each: none before it is first measured.
            x.Places = new FieldPlace[I(b, e + 0x114)];
            for (int t = 0; t < x.Places.Length; t++)
            {
                int at = e + 0x158 + 0x2C * t;
                x.Places[t] = new FieldPlace
                {
                    X = I(b, at), Y = I(b, at + 4), Ascent = I(b, at + 8), Width = I(b, at + 12), Height = I(b, at + 16),
                    Room = I(b, at + 20), RowHeight = I(b, at + 24), NameFormat = I(b, at + 28), Empty = I(b, at + 32),
                    Labelled = I(b, at + 36), LabelWidth = I(b, at + 40),
                };
            }
        }

        int lines = I(b, 0xA0);
        for (int s = 0; s < room && lines != 0; s++)
        {
            int at = lines + 0x14 * s;
            g.Segments[s] = new Segment { Y1 = I(b, at), X1 = I(b, at + 4), Y2 = I(b, at + 8), X2 = I(b, at + 12), Flags = (uint)I(b, at + 16) };
        }

        int contour = I(b, 0xA4);
        for (int s = 0; s < g.ContourSlots; s++)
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
        to.Depth = from.Depth;
        to.Level = from.Level;
        to.RowHeight = from.RowHeight;
        to.RowRight = from.RowRight;
        to.LevelTop = from.LevelTop;
        to.FirstLineX = from.FirstLineX;
        to.LastLineX = from.LastLineX;
        to.ChainLineLeft = from.ChainLineLeft;
        to.ChainLineRight = from.ChainLineRight;
        to.ParentOver = from.ParentOver;
        to.StemAbove = from.StemAbove;
        to.StemOffset = from.StemOffset;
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
        if (to.ContourSteps.Length >= from.ContourSlots)
            from.ContourSteps.AsSpan(0, from.ContourSlots).CopyTo(to.ContourSteps);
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
        W(b, 0x38, g.Depth);
        W(b, 0x3C, g.Level);
        W(b, 0x40, g.Field40);
        W(b, 0x4C, g.RowHeight);
        W(b, 0x50, g.RowRight);
        W(b, 0x54, g.LevelTop);
        W(b, 0x58, g.FirstLineX);
        W(b, 0x5C, g.LastLineX);
        W(b, 0x60, g.ChainLineLeft);
        W(b, 0x64, g.ChainLineRight);
        W(b, 0x68, g.ParentOver);
        W(b, 0x70, g.StemAbove);
        W(b, 0x6C, g.StemOffset);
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
            W(b, e + 4, x.DepthBelow);
            W(b, e + 0x6C, x.Order);
            W(b, e + 0x108, x.LevelBelow);
            W(b, e + 0x10, x.Box);
            W(b, e + 0x14, x.ReachRight);
            W(b, e + 0x18, x.ReachLeft);
            W(b, e + 0x1C, x.SlideMin);
            W(b, e + 0x20, x.SlideMax);
            W(b, e + 0x24, x.SlideStem);
            W(b, e + 0x28, x.Slide);
            W(b, e + 0x2C, (int)x.Kind);
            W(b, e + 0x30, x.Rect);
            W(b, e + 0x40, x.OwnHeight);
            W(b, e + 0x44, x.OwnWidth);
            W(b, e + 0x48, x.StoredWidth);
            W(b, e + 0x4C, x.StoredHeight);
            W(b, e + 0x50, x.SharedWidth);
            W(b, e + 0x54, x.SharedHeight);
            W(b, e + 0x58, x.GapBefore);
            W(b, e + 0x60, x.LineX);
            W(b, e + 0x64, x.Middle);
            W(b, e + 0x68, x.FirstRowMiddle);
            W(b, e + 0x70, x.BorderOuter);
            W(b, e + 0x74, x.BorderGap);
            W(b, e + 0x78, x.BorderInner);
            W(b, e + 0x7C, x.BorderStyle);
            W(b, e + 0x80, x.Shadow);
            W(b, e + 0x94, x.BorderPattern);
            W(b, e + 0xB0, x.BorderColour);
            W(b, e + 0xB4, x.FillColour);
            W(b, e + 0x130, x.ShadowType);
            W(b, e + 0x134, x.ShadowColour);
            W(b, e + 0x138, x.ShadowHighlight);
            W(b, e + 0x13C, x.ShadowX);
            W(b, e + 0x140, x.ShadowY);
            W(b, e + 0x90, x.Anchored);
            W(b, e + 0xE4, x.Frame);
            W(b, e + 0xF4, (int)x.Flags);
            W(b, e + 0xF8, x.EnclosedHeight);
            W(b, e + 0xFC, x.WantedWidth);
            W(b, e + 0x100, x.Field100);
            W(b, e + 0x104, x.LevelWidth);
            W(b, e + 0x98, x.TextFace);
            W(b, e + 0x9C, x.TextSize);
            W(b, e + 0xA0, x.TextStyle);
            W(b, e + 0xA4, x.NameFormat);
            W(b, e + 0xA8, x.Alignment);
            W(b, e + 0xAC, x.TextColour);
            W(b, e + 0xB8, x.Labelled);
            W(b, e + 0xBC, x.Template);
            W(b, e + 0xC0, x.TemplateKind);
            W(b, e + 0x10C, x.FrameFirstField);
            W(b, e + 0x110, x.FrameEndField);
            W(b, e + 0x114, x.FieldCount);
            W(b, e + 0x118, x.Field118);
            W(b, e + 0x11C, 0x2C * x.FieldCount);
            W(b, e + 0x12C, x.ShapeInset);
            for (int t = 0; t < x.FieldCount && e + 0x158 + 0x2C * (t + 1) <= b.Length; t++)
            {
                int at = e + 0x158 + 0x2C * t;
                ref readonly var place = ref x.Places[t];
                W(b, at, place.X);
                W(b, at + 4, place.Y);
                W(b, at + 8, place.Ascent);
                W(b, at + 12, place.Width);
                W(b, at + 16, place.Height);
                W(b, at + 20, place.Room);
                W(b, at + 24, place.RowHeight);
                W(b, at + 28, place.NameFormat);
                W(b, at + 32, place.Empty);
                W(b, at + 36, place.Labelled);
                W(b, at + 40, place.LabelWidth);
            }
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
        for (int s = 0; s < g.ContourSlots; s++)
        {
            W(b, contour + 8 * s, g.ContourSteps[s].Height);
            W(b, contour + 8 * s + 4, g.ContourSteps[s].Reach);
        }
    }

    /// <summary>Where two blocks first differ, named, or null.</summary>
    /// <summary>The table of levels (the document's object 100, <c>0x68</c>): a count at <c>+0x10</c>, then for each level
    /// its width and its height, each the boxes, group, entry, value and flags.</summary>
    public static Levels ReadLevels(byte[] block)
    {
        ReadOnlySpan<byte> b = block;
        var levels = new Levels(I(b, 0x10), (b.Length - 0x14) / 0x28);
        for (int level = 0; level < levels.Width.Length; level++)
        {
            for (int side = 0; side < 2; side++)
            {
                int at = 0x14 + 0x28 * level + 0x14 * side;
                levels.Size(level, side) = new LevelSize
                {
                    Boxes = I(b, at), Group = I(b, at + 4), Entry = I(b, at + 8), Value = I(b, at + 12),
                    Flags = (LevelFlags)I(b, at + 16),
                };
            }
        }

        return levels;
    }

    public static void WriteLevels(Levels levels, Span<byte> b)
    {
        for (int level = 0; level < levels.Width.Length && 0x14 + 0x28 * (level + 1) <= b.Length; level++)
        {
            for (int side = 0; side < 2; side++)
            {
                int at = 0x14 + 0x28 * level + 0x14 * side;
                ref readonly var size = ref levels.Size(level, side);
                W(b, at, size.Boxes);
                W(b, at + 4, size.Group);
                W(b, at + 8, size.Entry);
                W(b, at + 12, size.Value);
                W(b, at + 16, (int)size.Flags);
            }
        }
    }

    /// <summary>Copies a table of levels' state into another of the same size.</summary>
    public static void LoadLevels(Levels from, Levels to)
    {
        from.Width.CopyTo(to.Width, 0);
        from.Height.CopyTo(to.Height, 0);
    }

    /// <summary>Where a table of levels differs from the program's, or null.</summary>
    public static string? DiffLevels(Levels mine, byte[] program)
    {
        var bytes = (byte[])program.Clone();
        WriteLevels(mine, bytes);
        var diffs = new List<string>();
        for (int at = 0x14; at + 4 <= bytes.Length && diffs.Count < 4; at += 4)
        {
            int a = I(bytes, at), p = I(program, at);
            if (a != p)
            {
                int level = (at - 0x14) / 0x28, side = (at - 0x14) % 0x28 / 0x14;
                string field = new[] { "boxes", "group", "entry", "value", "flags" }[(at - 0x14) % 0x14 / 4];
                diffs.Add($"level {level} {(side == 0 ? "width" : "height")} {field} {a}, the program {p}");
            }
        }

        return diffs.Count == 0 ? null : string.Join("; ", diffs);
    }

    /// <summary>A compiled template (Harness/orgharness/measures.py): its insets at <c>+0x14</c>, its frame's rows, its
    /// fields (0x14 bytes each) and rows (0x18 bytes each) at the offsets <c>+0x34</c> and <c>+0x38</c> give.</summary>
    public static TemplateLayout ReadTemplate(byte[] block)
    {
        ReadOnlySpan<byte> b = block;
        var fields = new TemplateField[I(b, 0x2C)];
        var rows = new TemplateRow[I(b, 0x30)];
        for (int k = 0; k < fields.Length; k++)
        {
            int at = I(b, 0x34) + 0x14 * k;
            fields[k] = new TemplateField { Gap = I(b, at), LineUnder = I(b, at + 4), LineAfter = I(b, at + 8), Text = I(b, at + 12), Flags = (uint)I(b, at + 16) };
        }

        for (int r = 0; r < rows.Length; r++)
        {
            int at = I(b, 0x38) + 0x18 * r;
            rows[r] = new TemplateRow { Room = I(b, at), First = I(b, at + 4), Count = I(b, at + 8), Height = I(b, at + 12), Ascent = I(b, at + 16), Gaps = I(b, at + 20) };
        }

        return new TemplateLayout(fields, rows)
        {
            Left = I(b, 0x14), Top = I(b, 0x18), Right = I(b, 0x1C), Bottom = I(b, 0x20),
            FrameFirstRow = I(b, 0x24), FrameEndRow = I(b, 0x28),
        };
    }

    /// <summary>Where a template differs from the program's, or null.</summary>
    public static string? DiffTemplate(TemplateLayout mine, byte[] program)
    {
        var diffs = new List<string>();
        for (int k = 0; k < mine.Fields.Length; k++)
        {
            int at = I(program, 0x34) + 0x14 * k;
            if ((uint)I(program, at + 16) != mine.Fields[k].Flags)
                diffs.Add($"field {k} flags {mine.Fields[k].Flags:X}, the program {I(program, at + 16):X}");
        }

        for (int r = 0; r < mine.Rows.Length; r++)
        {
            int at = I(program, 0x38) + 0x18 * r;
            ref readonly var row = ref mine.Rows[r];
            if (row.Height != I(program, at + 12) || row.Ascent != I(program, at + 16) || row.Gaps != I(program, at + 20))
                diffs.Add($"row {r} {row.Height}/{row.Ascent}/{row.Gaps}, the program {I(program, at + 12)}/{I(program, at + 16)}/{I(program, at + 20)}");
        }

        return diffs.Count == 0 ? null : string.Join("; ", diffs.Take(4));
    }

    /// <summary>A collection of text objects (a box's texts, or the document's fields): each slot's offset at
    /// <c>+0x30</c>, -1 for none, from <c>+0xAC</c>; each object as long as its <c>+0xC</c> says.</summary>
    public static TextCollection ReadTexts(byte[] block)
    {
        var texts = new TextCollection();
        for (int i = 0; i < TextCollection.Slots; i++)
        {
            int offset = I(block, 0x30 + 4 * i);
            if (offset < 0)
                continue;
            int at = 0xAC + offset;
            texts.Store(i, block.AsSpan(at, I(block, at + 12)));
        }

        return texts;
    }

    /// <summary>A collection holding one text object, at index 0, as the program keeps a collection.</summary>
    public static byte[] TextBlock(byte[] text)
    {
        int size = BitConverter.ToInt32(text, 12);
        var block = new byte[0xAC + size];
        for (int i = 0; i < 31; i++)
            BitConverter.TryWriteBytes(block.AsSpan(0x30 + 4 * i), i == 0 ? 0 : -1);
        text.AsSpan(0, size).CopyTo(block.AsSpan(0xAC));
        return block;
    }

    /// <summary>Where a collection of text objects differs from the program's, or null.</summary>
    public static string? DiffTexts(TextCollection mine, byte[] program)
    {
        var theirs = ReadTexts(program);
        for (int i = 0; i < TextCollection.Slots; i++)
        {
            if (mine.Has(i) != theirs.Has(i))
                return $"text {i} {(mine.Has(i) ? "there" : "missing")}, the program's {(theirs.Has(i) ? "there" : "missing")}";
            if (theirs[i] is not { } t)
                continue;
            var m = mine[i]!.Value.Bytes.ToArray();
            var p = t.Bytes.ToArray();
            for (int at = 0; at < p.Length; at++)
            {
                if (at >= m.Length || m[at] != p[at])
                {
                    int word = at & ~3;
                    return word + 4 <= m.Length && word + 4 <= p.Length
                        ? $"text {i} +0x{word:X} {I(m, word)}, the program {I(p, word)}"
                        : $"text {i} byte +0x{at:X}, {m.Length} bytes, the program's {p.Length}";
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Copies from the program's block the places of a stacked or listed box's fields outside its frame, which the
    /// measure never sets: the program leaves there what its stack held (GroupLayout.MeasureBox). Their name format
    /// and label, which it keeps from the box's last measure when it had as many fields, are left to be compared.
    /// </summary>
    public static void CopyUnplaced(in BoxEntry entry, int index, int fieldsBefore, byte[] program, byte[] mine)
    {
        if ((entry.Kind & EntryKind.Listed) == 0)
            return;
        int e = I(program, 0xC4 + 4 * index);
        for (int k = 0; k < entry.FieldCount; k++)
        {
            if (k >= entry.FrameFirstField && k < entry.FrameEndField)
                continue;
            int at = e + 0x158 + 0x2C * k;
            if (fieldsBefore < entry.FieldCount)
            {
                program.AsSpan(at, 0x2C).CopyTo(mine.AsSpan(at));
                continue;
            }
            program.AsSpan(at, 0x1C).CopyTo(mine.AsSpan(at));
            program.AsSpan(at + 0x20, 4).CopyTo(mine.AsSpan(at + 0x20));
        }
    }

    /// <summary>
    /// Copies the frame's top from the program's block when the measure never set it: its frame's first row shows no
    /// fields, or a stacked or listed box's frame starts after its end. The program stores what its stack held there.
    /// </summary>
    public static void CopyUnsetFrameTop(in BoxEntry entry, int index, TemplateLayout template, byte[] program, byte[] mine)
    {
        var rows = template.Rows;
        int end = (entry.Kind & EntryKind.Listed) != 0 ? Math.Min(template.FrameEndRow, rows.Length) : rows.Length;
        if (template.FrameFirstRow < end && rows[template.FrameFirstRow].Count != 0)
            return;
        int at = I(program, 0xC4 + 4 * index) + 0xE8;
        program.AsSpan(at, 4).CopyTo(mine.AsSpan(at));
    }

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

        if (at >= contour && at < contour + 8 * g.ContourSlots)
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
