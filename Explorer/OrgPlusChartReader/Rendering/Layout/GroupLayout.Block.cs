using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace OrgPlusChartReader.Rendering.Layout;

public partial class GroupLayout
{
    // The group block as the program keeps it (Harness/ghidra/layout.h, docs/rendering/groups.md#a-group): a header
    // of 0xC4 bytes, each entry's offset, then the entries back to back, each 0x158 bytes and its fields' places,
    // 0x2C bytes each; then the line segments, 0x14 bytes each, and the contour.
    private const int HeaderSize = 0xC4, EntrySize = 0x158, PlaceSize = 0x2C, SegmentSize = 0x14;

    /// <summary>Where an entry starts in its group's block.</summary>
    private static int EntryOffset(Group g, int index)
    {
        int at = HeaderSize + 4 * g.Count;
        for (int i = 0; i < index; i++)
            at += EntrySize + PlaceSize * g.Entries[i].FieldCount;
        return at;
    }

    /// <summary>Where the line segments start in a group's block: after its entries.</summary>
    private static int LinesOffset(Group g) => EntryOffset(g, g.Count);

    /// <summary>
    /// The dword at <paramref name="at"/> in a group's block, as the program reads past the entries or segments it
    /// has: an entry before the first takes its offset from the header's last dwords, and a segment before the first
    /// is the last entry's last place. Outside the block it is 0.
    /// </summary>
    private static int Raw(Group g, int at)
    {
        var block = Image(g);
        return at >= 0 && at + 4 <= block.Length ? BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(at)) : 0;
    }

    /// <summary>
    /// An entry as the program reads it: the group's own, or, for an index outside the group, whatever lies at the
    /// offset the dword at that index's place in the offset table gives, read into <paramref name="spare"/>. Past the
    /// last entry that dword is the first entry's group below; before the first, the header's last dword.
    /// </summary>
    private static ref readonly BoxEntry EntryAt(Group g, int index, ref BoxEntry spare)
    {
        if ((uint)index < (uint)g.Count)
            return ref g.Entries[index];
        var block = Image(g);
        spare = default;
        spare.Places = [];
        EntryFields(block, Get(block, HeaderSize + 4 * index), ref spare, write: false);
        return ref spare;
    }

    /// <summary>An entry's rectangle's right, read where the program reads it when the index is outside the group.</summary>
    private static int RectRight(Group g, int index)
    {
        BoxEntry spare = default;
        return EntryAt(g, index, ref spare).Rect.Right;
    }

    /// <summary>A segment's second x, read where the program reads it when the index is outside the segments.</summary>
    private static int SegmentX2(Group g, int index) =>
        (uint)index < (uint)g.SegmentRoom ? g.Segments[index].X2 : Raw(g, LinesOffset(g) + SegmentSize * index + 12);

    /// <summary>The group's block as the program lays it out.</summary>
    private static byte[] Image(Group g)
    {
        int lines = LinesOffset(g);
        int contour = lines + SegmentSize * g.SegmentRoom;
        var block = new byte[contour + 8 * g.ContourSteps.Length + 4];
        Span<byte> b = block;
        // The header: class 0x65 and the id, then a dword whose low half is 2 and whose top byte is left from the
        // heap (never 0 in the recordings).
        BinaryPrimitives.WriteInt32LittleEndian(b, 0x65 << 16 | g.Id & 0xFFFF);
        BinaryPrimitives.WriteInt32LittleEndian(b[4..], unchecked((int)0x80000002));
        BinaryPrimitives.WriteInt32LittleEndian(b[0x8C..], g.Count);
        BinaryPrimitives.WriteInt32LittleEndian(b[0x94..], g.ContourDepth);
        BinaryPrimitives.WriteInt32LittleEndian(b[0x9C..], g.SegmentRoom);
        BinaryPrimitives.WriteInt32LittleEndian(b[0xA0..], lines);
        BinaryPrimitives.WriteInt32LittleEndian(b[0xA4..], contour);
        for (int i = 0, at = HeaderSize + 4 * g.Count; i < g.Count; i++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(b[(HeaderSize + 4 * i)..], at);
            BinaryPrimitives.WriteInt32LittleEndian(b[(at + 0x114)..], g.Entries[i].FieldCount);
            at += EntrySize + PlaceSize * g.Entries[i].FieldCount;
        }

        Transfer(g, b, write: true);
        return block;
    }

    /// <summary>
    /// Writes the group into its block, or reads it back, by the offsets the program keeps. The sizes (the count, the
    /// places, the segments' room and the contour's depth) aren't read back.
    /// </summary>
    private static void Transfer(Group g, Span<byte> b, bool write)
    {
        F(b, 0x10, ref Unsafe.As<GroupFlags, int>(ref g.Flags), write);
        F(b, 0x14, ref g.StemX, write);
        F(b, 0x18, ref g.LineY, write);
        F(b, 0x1C, ref g.Rect, write);
        F(b, 0x2C, ref g.Parent, write);
        F(b, 0x30, ref g.ParentEntry, write);
        F(b, 0x34, ref g.Style, write);
        F(b, 0x38, ref g.Depth, write);
        F(b, 0x3C, ref g.Level, write);
        F(b, 0x40, ref g.Field40, write);
        F(b, 0x4C, ref g.RowHeight, write);
        F(b, 0x50, ref g.RowRight, write);
        F(b, 0x54, ref g.LevelTop, write);
        F(b, 0x58, ref g.FirstLineX, write);
        F(b, 0x5C, ref g.LastLineX, write);
        F(b, 0x60, ref g.ChainLineLeft, write);
        F(b, 0x64, ref g.ChainLineRight, write);
        F(b, 0x68, ref g.ParentOver, write);
        F(b, 0x6C, ref g.StemOffset, write);
        F(b, 0x70, ref g.StemAbove, write);
        F(b, 0x78, ref g.ParentToLine, write);
        F(b, 0x7C, ref g.HorizontalGap, write);
        F(b, 0x80, ref g.VerticalGap, write);
        F(b, 0x84, ref g.LineToBox, write);
        F(b, 0x88, ref g.Field88, write);
        F(b, 0x90, ref g.Extra, write);
        F(b, 0x98, ref g.LineCount, write);
        F(b, 0xA8, ref g.LineThickness, write);
        F(b, 0xAC, ref g.LineColour, write);
        F(b, 0xB0, ref g.LineShadow, write);
        F(b, 0xB4, ref g.LineShadowColour, write);
        F(b, 0xB8, ref g.LineShadowHighlight, write);
        F(b, 0xBC, ref g.LineShadowX, write);
        F(b, 0xC0, ref g.LineShadowY, write);
        int e = HeaderSize + 4 * g.Count;
        for (int i = 0; i < g.Count; i++)
        {
            ref var x = ref g.Entries[i];
            EntryFields(b, e, ref x, write);
            for (int t = 0; t < x.FieldCount; t++)
            {
                int at = e + EntrySize + PlaceSize * t;
                ref var p = ref x.Places[t];
                F(b, at, ref p.X, write);
                F(b, at + 4, ref p.Y, write);
                F(b, at + 8, ref p.Ascent, write);
                F(b, at + 12, ref p.Width, write);
                F(b, at + 16, ref p.Height, write);
                F(b, at + 20, ref p.Room, write);
                F(b, at + 24, ref p.RowHeight, write);
                F(b, at + 28, ref p.NameFormat, write);
                F(b, at + 32, ref p.Empty, write);
                F(b, at + 36, ref p.Labelled, write);
                F(b, at + 40, ref p.LabelWidth, write);
            }

            e += EntrySize + PlaceSize * x.FieldCount;
        }

        for (int s = 0; s < g.SegmentRoom; s++)
        {
            int at = e + SegmentSize * s;
            ref var segment = ref g.Segments[s];
            F(b, at, ref segment.Y1, write);
            F(b, at + 4, ref segment.X1, write);
            F(b, at + 8, ref segment.Y2, write);
            F(b, at + 12, ref segment.X2, write);
            F(b, at + 16, ref Unsafe.As<uint, int>(ref segment.Flags), write);
        }

        int contour = e + SegmentSize * g.SegmentRoom;
        for (int s = 0; s < g.ContourSteps.Length; s++)
        {
            F(b, contour + 8 * s, ref g.ContourSteps[s].Height, write);
            F(b, contour + 8 * s + 4, ref g.ContourSteps[s].Reach, write);
        }
    }

    /// <summary>An entry's fields at <paramref name="e"/> in a block, written or read; outside the block a read gives 0.</summary>
    private static void EntryFields(Span<byte> b, int e, ref BoxEntry x, bool write)
    {
        F(b, e, ref x.Below, write);
        F(b, e + 4, ref x.DepthBelow, write);
        F(b, e + 0x10, ref x.Box, write);
        F(b, e + 0x14, ref x.ReachRight, write);
        F(b, e + 0x18, ref x.ReachLeft, write);
        F(b, e + 0x1C, ref x.SlideMin, write);
        F(b, e + 0x20, ref x.SlideMax, write);
        F(b, e + 0x24, ref x.SlideStem, write);
        F(b, e + 0x28, ref x.Slide, write);
        F(b, e + 0x2C, ref Unsafe.As<EntryKind, int>(ref x.Kind), write);
        F(b, e + 0x30, ref x.Rect, write);
        F(b, e + 0x40, ref x.OwnHeight, write);
        F(b, e + 0x44, ref x.OwnWidth, write);
        F(b, e + 0x48, ref x.StoredWidth, write);
        F(b, e + 0x4C, ref x.StoredHeight, write);
        F(b, e + 0x50, ref x.SharedWidth, write);
        F(b, e + 0x54, ref x.SharedHeight, write);
        F(b, e + 0x58, ref x.GapBefore, write);
        F(b, e + 0x60, ref x.LineX, write);
        F(b, e + 0x64, ref x.Middle, write);
        F(b, e + 0x68, ref x.FirstRowMiddle, write);
        F(b, e + 0x6C, ref x.Order, write);
        F(b, e + 0x70, ref x.BorderOuter, write);
        F(b, e + 0x74, ref x.BorderGap, write);
        F(b, e + 0x78, ref x.BorderInner, write);
        F(b, e + 0x7C, ref x.BorderStyle, write);
        F(b, e + 0x80, ref x.Shadow, write);
        F(b, e + 0x90, ref x.Anchored, write);
        F(b, e + 0x94, ref x.BorderPattern, write);
        F(b, e + 0x98, ref x.TextFace, write);
        F(b, e + 0x9C, ref x.TextSize, write);
        F(b, e + 0xA0, ref x.TextStyle, write);
        F(b, e + 0xA4, ref x.NameFormat, write);
        F(b, e + 0xA8, ref x.Alignment, write);
        F(b, e + 0xAC, ref x.TextColour, write);
        F(b, e + 0xB0, ref x.BorderColour, write);
        F(b, e + 0xB4, ref x.FillColour, write);
        F(b, e + 0xB8, ref x.Labelled, write);
        F(b, e + 0xBC, ref x.Template, write);
        F(b, e + 0xC0, ref x.TemplateKind, write);
        F(b, e + 0xE4, ref x.Frame, write);
        F(b, e + 0xF4, ref Unsafe.As<EntryFlags, int>(ref x.Flags), write);
        F(b, e + 0xF8, ref x.EnclosedHeight, write);
        F(b, e + 0xFC, ref x.WantedWidth, write);
        F(b, e + 0x100, ref x.Field100, write);
        F(b, e + 0x104, ref x.LevelWidth, write);
        F(b, e + 0x108, ref x.LevelBelow, write);
        F(b, e + 0x10C, ref x.FrameFirstField, write);
        F(b, e + 0x110, ref x.FrameEndField, write);
        F(b, e + 0x118, ref x.Field118, write);
        F(b, e + 0x120, ref x.Shape, write);
        F(b, e + 0x12C, ref x.ShapeInset, write);
        F(b, e + 0x130, ref x.ShadowType, write);
        F(b, e + 0x134, ref x.ShadowColour, write);
        F(b, e + 0x138, ref x.ShadowHighlight, write);
        F(b, e + 0x13C, ref x.ShadowX, write);
        F(b, e + 0x140, ref x.ShadowY, write);
    }

    private static void F(Span<byte> b, int at, ref int value, bool write)
    {
        if (write)
            Put(b, at, value);
        else
            value = Get(b, at);
    }

    private static void F(Span<byte> b, int at, ref Bounds value, bool write)
    {
        F(b, at, ref value.Left, write);
        F(b, at + 4, ref value.Top, write);
        F(b, at + 8, ref value.Right, write);
        F(b, at + 12, ref value.Bottom, write);
    }
}
