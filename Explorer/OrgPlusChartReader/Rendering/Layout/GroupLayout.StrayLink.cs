using System.Buffers.Binary;

namespace OrgPlusChartReader.Rendering.Layout;

public partial class GroupLayout
{
    /// <summary>
    /// The link the column routine sets up after the boxes of a group in a chained style that has none: an ordinary
    /// group given style 23, 25, 28, 29 or 33 (docs/rendering/groups.md#slips-the-program-makes). The program takes the
    /// entry past the last, at the offset in the dword after the entry offsets, which is the first entry's group below;
    /// clears that entry's rectangle, frame, line and middle and places its rectangle and frame by the group's style,
    /// wherever they land in the block; clears the group's stale flag; and hangs the group the entry's first dword names
    /// below the group. Landing in the block's header, the writes clear the group's style and what follows it, and
    /// the name is no group's.
    /// </summary>
    private LayoutResult StrayLink(Group group, int rows, int rowBase, in Bounds room, bool force)
    {
        var block = Image(group);
        Span<byte> b = block;
        int at = Get(b, HeaderSize + 4 * group.Count);

        Zero(b, at + 0x30, 16); // the entry's rectangle
        Zero(b, at + 0xE4, 16); // its frame
        Zero(b, at + 0x60, 8); // its line and middle
        int next = at >= 0 && at + 4 <= b.Length ? BinaryPrimitives.ReadInt32LittleEndian(b[at..]) : -1;
        switch (Get(b, 0x34))
        {
            case 23:
            case 25:
            case 29:
                ref readonly var end = ref group.Segments[rows == 1 ? 0 : rows + rowBase - 1];
                Offset(b, at + 0x30, end.X1, end.Y2);
                break;
            case 28:
            case 33:
                int left = Get(b, 0x1C), right = Get(b, 0x24);
                Offset(b, at + 0x30, left + (right - left) / 2, Get(b, 0x28));
                Put(b, at + 0xE4, left + room.Left);
                Put(b, at + 0xEC, right - room.Right);
                break;
        }

        Transfer(group, b, write: false);
        group.Flags &= ~GroupFlags.Stale;

        // The dword the entry starts with is the group's id, its class and part of the next dword (whose top byte is
        // left from the heap, never 0 in the recordings): a group's id only as the 0x200 at offset 3 of a chart of
        // 513 groups or more. -1 marks an offset outside the block, before it.
        return next != -1 && (uint)next < (uint)_groups.Length && _groups[next] is not null
            ? HangBelow(group, next, force)
            : LayoutResult.NotFound;
    }

    private static void Zero(Span<byte> b, int at, int length)
    {
        int from = Math.Max(at, 0), to = Math.Min(at + length, b.Length);
        if (from < to)
            b[from..to].Clear();
    }

    private static void Put(Span<byte> b, int at, int value)
    {
        for (int i = 0; i < 4; i++)
        {
            if ((uint)(at + i) < (uint)b.Length)
                b[at + i] = (byte)(value >> (8 * i));
        }
    }

    private static int Get(ReadOnlySpan<byte> b, int at)
    {
        int value = 0;
        for (int i = 0; i < 4; i++)
        {
            if ((uint)(at + i) < (uint)b.Length)
                value |= b[at + i] << (8 * i);
        }
        return value;
    }

    /// <summary><c>OffsetRect</c> on a rectangle in the block.</summary>
    private static void Offset(Span<byte> b, int at, int dx, int dy)
    {
        Put(b, at, Get(b, at) + dx);
        Put(b, at + 4, Get(b, at + 4) + dy);
        Put(b, at + 8, Get(b, at + 8) + dx);
        Put(b, at + 12, Get(b, at + 12) + dy);
    }
}
