using System.Diagnostics.CodeAnalysis;
using System.Buffers.Binary;

namespace OrgPlusChartReader.Rendering.Layout;

/// <summary>A box's template as the program compiles it to measure the box: its insets, its fields and its rows
/// (docs/format/records/0x0023-box-template.md). <see cref="Compile(ReadOnlySpan{byte})"/> makes it from a template
/// record as the program does when it opens a chart.</summary>
[Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
public sealed class TemplateLayout(TemplateField[] fields, TemplateRow[] rows)
{
    /// <summary>The space between the box's edge and its text.</summary>
    public int Left, Top, Right, Bottom;

    /// <summary>The first row in the box's frame, and the first after it (between the markers).</summary>
    public int FrameFirstRow, FrameEndRow;

    public TemplateField[] Fields = fields;

    public TemplateRow[] Rows = rows;

    /// <summary>The document object class of a compiled template, and of its copy without picture fields.</summary>
    public const int Class = 0x67, PictureClass = 0x68;

    /// <summary>The longest program a compiled template is written back as: 30 rows with two markers and an end of
    /// line each, 30 fields of 7 bytes, and the end.</summary>
    internal const int MaxProgram = MaxRows * 3 + MaxFields * 7 + 1;

    /// <summary>
    /// The 32-bit value at <paramref name="offset"/> in the template's block as the program keeps it: the header, the
    /// fields from <c>0x3C</c>, then the rows with what measuring a box last left in them; 0 elsewhere. The save reads
    /// template 0's first four fields from it whether it has them or not (<c>0x49BC3A</c>), so past the fields it finds
    /// the rows (docs/format/records/0x0023-box-template.md#saving).
    /// </summary>
    public int ValueAt(int offset)
    {
        int fieldsAt = Fields.Length == 0 ? 0 : HeaderSize;
        int rowsAt = Rows.Length == 0 ? 0 : HeaderSize + Fields.Length * FieldSize;
        if ((offset & 3) != 0 || offset < 0)
            return 0;
        switch (offset)
        {
            case Insets: return Left;
            case Insets + 4: return Top;
            case Insets + 8: return Right;
            case Insets + 12: return Bottom;
            case FrameFirst: return FrameFirstRow;
            case FrameEnd: return FrameEndRow;
            case FieldCount: return Fields.Length;
            case RowCount: return Rows.Length;
            case FieldsAt: return fieldsAt;
            case RowsAt: return rowsAt;
        }

        if (offset < HeaderSize)
            return 0;
        if (fieldsAt != 0 && offset < fieldsAt + Fields.Length * FieldSize)
        {
            ref readonly var field = ref Fields[(offset - fieldsAt) / FieldSize];
            return ((offset - fieldsAt) % FieldSize) switch
            {
                Gap => field.Gap, LineUnder => field.LineUnder, LineAfter => field.LineAfter, Text => field.Text, _ => (int)field.Flags,
            };
        }

        if (rowsAt != 0 && offset >= rowsAt && offset < rowsAt + Rows.Length * RowSize)
        {
            ref readonly var row = ref Rows[(offset - rowsAt) / RowSize];
            return ((offset - rowsAt) % RowSize) switch
            {
                Room => row.Room, First => row.First, Count => row.Count, 12 => row.Height, 16 => row.Ascent, _ => row.Gaps,
            };
        }

        return 0;
    }

    /// <summary>Compiles a template record (<c>0x0023</c>, from its id on) as the program does (<c>0x49424E</c>).</summary>
    public static TemplateLayout Compile(ReadOnlySpan<byte> record) => Compile(record, record.Length, 0, default, out _);

    /// <summary>Compiles a template record (<c>0x0023</c>, from its id on) as the program does (<c>0x49424E</c>), and,
    /// when it places a field that is a picture (bit n of <paramref name="pictures"/> for field n), the copy without
    /// the picture fields that a box which doesn't show its picture is measured with (<c>0x42B674</c>), or null. A
    /// field numbered 31 or more is taken as no picture; the program decides it from what lies past the field
    /// definitions' slots, which the overload that takes them follows.</summary>
    /// <exception cref="InvalidDataException">The copy without picture fields keeps no line while its frame starts
    /// below the first: the program writes far outside the copy and crashes opening the chart.</exception>
    public static TemplateLayout Compile(ReadOnlySpan<byte> record, uint pictures, out TemplateLayout? withoutPictures) =>
        Compile(record, record.Length, pictures, default, out withoutPictures);

    /// <summary>Compiles a template record as <see cref="Compile(ReadOnlySpan{byte}, uint, out TemplateLayout?)"/> does,
    /// reading what lies past the record and past the field definitions' slots as the program does.</summary>
    /// <param name="buffer">The record, and after it what the program's record buffer holds there: it reads opcodes
    /// up to the record's length from after its 10-byte header, so a program with no end runs on into the bytes an
    /// earlier, longer record left (docs/format/reading.md). Bytes past the span read as 0.</param>
    /// <param name="length">The record's length.</param>
    /// <exception cref="InvalidDataException">The program crashes opening the chart: the template places a field
    /// whose definition it reads far outside the definitions' block, or its copy without picture fields keeps no line
    /// while its frame starts below the first, and the program writes far outside the copy.</exception>
    /// <param name="definitions">The document's field definitions as the program keeps them (object 100,
    /// <c>0x67</c>): each field's offset from <c>+0x30</c>, -1 for none, to its object from <c>+0xAC</c>, whose first
    /// value is its type, 1 for a picture.</param>
    public static TemplateLayout Compile(ReadOnlySpan<byte> buffer, int length, ReadOnlySpan<byte> definitions, out TemplateLayout? withoutPictures) =>
        Compile(buffer, length, 0, definitions, out withoutPictures);

    private static TemplateLayout Compile(ReadOnlySpan<byte> buffer, int length, uint pictures, ReadOnlySpan<byte> definitions, out TemplateLayout? withoutPictures)
    {
        Span<int> ints = stackalloc int[MaxInts];
        var block = new Block(ints);
        Parse(buffer, length, ref block);
        var result = block.ToLayout();

        withoutPictures = null;
        if ((pictures != 0 || !definitions.IsEmpty) && DropPictures(ref block, pictures, definitions, test: true))
        {
            DropPictures(ref block, pictures, definitions, test: false);
            WithoutHiddenRows(ref block);
            withoutPictures = block.ToLayout();
        }

        return result;
    }

    // The block's header, and the offsets in its fields (20 bytes each) and rows (24 bytes each).
    private const int HeaderSize = 0x3C, FieldSize = 0x14, RowSize = 0x18, MaxFields = 30, MaxRows = 30;
    private const int MaxInts = (HeaderSize + MaxFields * FieldSize + MaxRows * RowSize) / 4;
    private const int Insets = 0x14, FrameFirst = 0x24, FrameEnd = 0x28, FieldCount = 0x2C, RowCount = 0x30,
        FieldsAt = 0x34, RowsAt = 0x38;
    private const int Gap = 0, LineUnder = 4, LineAfter = 8, Text = 12, Flags = 16;
    private const int Room = 0, First = 4, Count = 8;
    private const int HeapSize = 0x4000000;

    /// <summary>Reads the template's instructions into fields and rows and stores them (<c>0x49424E</c>).</summary>
    private static void Parse(ReadOnlySpan<byte> record, int length, ref Block block)
    {
        Span<int> fields = stackalloc int[MaxFields * 5];
        Span<int> rows = stackalloc int[MaxRows * 6];
        for (int k = 0; k < MaxFields; k++)
            fields[k * 5 + 3] = -1;

        int placed = 0, row = 0, frameFirst = 0, frameEnd = -1;
        bool joined = false;
        for (int i = 0; i < length; i++)
        {
            byte operand = Byte(record, 11 + i);
            switch (Byte(record, 10 + i))
            {
                case 0:
                    i = length;
                    break;
                case 1:
                    fields[placed * 5 + 3] = (sbyte)operand;
                    if (joined)
                        fields[(placed - 1) * 5] = 1;
                    joined = true;
                    placed++;
                    i++;
                    break;
                case 2:
                    i++;
                    if (operand <= 1 && placed > 0)
                    {
                        fields[(placed - 1) * 5 + 2] = operand == 0 ? 2 : 1;
                        fields[(placed - 1) * 5] = 4;
                        joined = false;
                    }
                    break;
                case 3:
                    i++;
                    if (operand <= 1 && placed > 0)
                    {
                        fields[(placed - 1) * 5 + 1] = operand == 0 ? 2 : 1;
                        // The room goes under the row the field is on: the line before when no field is on this one.
                        rows[(row < 1 || rows[row * 6 + 1] <= placed - 1 ? row : row - 1) * 6] = 4;
                    }
                    break;
                case 4:
                    frameFirst = row;
                    break;
                case 5:
                    frameEnd = row;
                    break;
                case 6:
                    rows[row * 6 + 2] = placed - rows[row * 6 + 1];
                    row++;
                    if (row < MaxRows)
                    {
                        rows[row * 6 + 1] = placed;
                        rows[row * 6] = 0;
                        rows[row * 6 + 2] = 0;
                    }
                    else
                    {
                        i = length;
                    }

                    joined = false;
                    break;
                case 9:
                    if (placed > 0)
                        fields[(placed - 1) * 5 + 4] |= 1;
                    break;
            }

            if (placed == MaxFields)
                i = length;
        }

        if (frameEnd < 0)
            frameEnd = row;

        block.Resize(0, HeaderSize);
        block[Insets] = Short(record, 4);
        block[Insets + 4] = Short(record, 2);
        block[Insets + 8] = Short(record, 8);
        block[Insets + 12] = Short(record, 6);
        block[FrameFirst] = frameFirst;
        block[FrameEnd] = frameEnd;
        StoreFields(ref block, fields, placed);
        StoreRows(ref block, rows, row);
        Gaps(ref block);
    }

    /// <summary>Whether the template places a picture field, or (<paramref name="test"/> false) takes the picture fields
    /// out of it, leaving their places (<c>0x42B57D</c>).</summary>
    private static bool DropPictures(ref Block block, uint pictures, ReadOnlySpan<byte> definitions, bool test)
    {
        bool found = false;
        int at = block[FieldsAt];
        for (int k = 0; k < block[FieldCount]; k++)
        {
            int text = block[at + k * FieldSize + Text];
            bool picture = definitions.IsEmpty ? text is >= 0 and < 31 && (pictures >> text & 1) != 0 : IsPicture(definitions, text);
            if (picture)
            {
                found = true;
                if (test)
                    break;
                block[at + k * FieldSize + Text] = -1;
            }
        }

        return found;
    }

    /// <summary>Takes out the template's places with no field, and so the rows left with none, and stores the rest
    /// (<c>0x42AA07</c>).</summary>
    private static void WithoutHiddenRows(ref Block block)
    {
        Span<int> fields = stackalloc int[MaxFields * 5];
        Span<int> rows = stackalloc int[MaxRows * 6];
        int at = block[FieldsAt], rowsAt = block[RowsAt];
        int frameFirst = block[FrameFirst];
        int frameEnd = Math.Min(block[FrameEnd], block[RowCount]);
        // The field the frame ends at: the first of the frame's last line, which isn't a row when it is the last.
        int frameEndField = block[FrameEnd] < block[RowCount] ? block[rowsAt + block[FrameEnd] * RowSize + First] : block[FieldCount];

        // Whether every field in the frame is empty or hidden: then the first empty one is kept.
        bool emptyFrame = true;
        for (int k = block[rowsAt + frameFirst * RowSize + First]; k < frameEndField; k++)
        {
            if (block[at + k * FieldSize + Text] >= 0 && (block[at + k * FieldSize + Flags] & 1) == 0)
            {
                emptyFrame = false;
                break;
            }
        }

        int firstBefore = frameFirst, placed = 0, row = 0;
        for (int r = 0; r < block[RowCount]; r++)
        {
            int kept = 0;
            Set(rows, row * 6 + 1, placed);
            for (int k = block[rowsAt + r * RowSize + First]; k < block[rowsAt + r * RowSize + First] + block[rowsAt + r * RowSize + Count]; k++)
            {
                int skip = 0;
                if (block[at + k * FieldSize + Text] < 0)
                {
                    bool lineStartsEmpty = block[rowsAt + r * RowSize + First] == k && block[at + (k + 1) * FieldSize + Text] == -1;
                    if (r < block[FrameFirst])
                    {
                        if (lineStartsEmpty)
                        {
                            skip = 2;
                            frameFirst--;
                        }
                    }
                    else if (r < block[FrameEnd])
                    {
                        // The program compares the row with the field the frame ends at.
                        if (!emptyFrame || r < firstBefore || frameEndField <= r || (block[at + k * FieldSize + Flags] & 1) != 0)
                            skip = 1;
                        else
                            emptyFrame = false;
                    }
                    else if (lineStartsEmpty)
                    {
                        skip = 2;
                    }
                }

                if (skip == 0)
                {
                    for (int m = 0; m < 5; m++)
                        Set(fields, placed * 5 + m, block[at + k * FieldSize + m * 4]);
                    placed++;
                    kept++;
                }
                else
                {
                    k += skip - 1;
                }
            }

            if (kept == 0)
            {
                if (r < block[FrameEnd])
                    frameEnd--;
            }
            else
            {
                int first = Get(rows, row * 6 + 1);
                Set(rows, row * 6 + 2, placed - first);
                Set(rows, row * 6, Get(fields, first * 5 + 1) == 0 ? 0 : 4);
                row++;
            }
        }

        block[FrameFirst] = frameFirst;
        block[FrameEnd] = frameEnd;

        // The lines after fields and under rows, as Gaps decides them but over the frame's rows from its first.
        int end = Math.Min(frameEnd, row);
        bool clearAfter = true;
        for (int r = frameFirst, count = 0; r < end; r++)
        {
            if (count == 0)
            {
                count = Get(rows, r * 6 + 2);
                if (r == frameFirst)
                    clearAfter = count < 2;
            }
            else
            {
                if (count > 1)
                    clearAfter = false;
                if (Get(rows, r * 6 + 2) != count)
                {
                    clearAfter = true;
                    break;
                }
            }
        }

        LinesInFrame(fields, rows, frameFirst, end, frameEnd, clearAfter);

        // With no line left and the frame starting below line 0, the spacing reads line 0 from the block's start,
        // which is the program's own record of the object, takes a field millions of entries on and writes to it.
        if (row == 0 && frameFirst > 0)
            throw new InvalidDataException("The program crashes making this template's copy without picture fields.");

        StoreFields(ref block, fields, placed);
        StoreRows(ref block, rows, row);
    }

    /// <summary>The gap after each field and which lines inside the box are drawn (<c>0x42A5D6</c>): the first field
    /// on each line outside the frame is spaced 1 and the next 0; in the frame, lines after fields stay only when
    /// every line holds the same number of fields, more than one, a field with one (or below one in an earlier row)
    /// is spaced 4 and the others 1, the last on its line 0; a frame of several lines loses the lines under its last
    /// (docs/rendering/drawing.md#lines-inside-boxes).</summary>
    private static void Gaps(ref Block block)
    {
        // The offsets are read once, and the frame's first row and the row count each time: a field past the last,
        // or any field when there are none, lies over the rows or the header.
        int rowsAt = block[RowsAt], at = block[FieldsAt];
        int end = Math.Min(block[FrameEnd], block[RowCount]);
        // These index the fields from each line's first, so past the last field they write into the rows.
        for (int r = 0; r < block[FrameFirst]; r++)
            SpaceOutside(ref block, at, block[rowsAt + r * RowSize + First]);
        for (int r = end; r < block[RowCount]; r++)
            SpaceOutside(ref block, at, block[rowsAt + r * RowSize + First]);

        bool clearAfter = true;
        for (int r = block[FrameFirst], count = 0; r < end; r++)
        {
            if (count == 0)
            {
                count = block[rowsAt + r * RowSize + Count];
                if (count > 1)
                    clearAfter = false;
            }
            else
            {
                if (count > 1)
                    clearAfter = false;
                if (block[rowsAt + r * RowSize + Count] != count)
                {
                    clearAfter = true;
                    break;
                }
            }
        }

        int lines = end - block[FrameFirst];
        Span<int> below = stackalloc int[MaxFields];
        for (int r = block[FrameFirst]; r < end; r++)
        {
            int last = block[rowsAt + r * RowSize + First] + block[rowsAt + r * RowSize + Count];
            for (int k = block[rowsAt + r * RowSize + First]; k < last; k++)
            {
                int field = at + k * FieldSize;
                if (clearAfter)
                    block[field + LineAfter] = 0;
                int column = k - block[rowsAt + r * RowSize + First];
                if (block[field + LineAfter] == 0 && Get(below, column) == 0)
                {
                    block[field + Gap] = k < last - 1 ? 1 : 0;
                }
                else
                {
                    block[field + Gap] = 4;
                    if (Get(below, column) == 0 && block[FrameFirst] < r)
                    {
                        for (int above = block[FrameFirst]; above < r; above++)
                        {
                            if (column < block[rowsAt + above * RowSize + Count])
                                block[at + (block[rowsAt + above * RowSize + First] + column) * FieldSize + Gap] = 4;
                        }
                    }

                    Set(below, column, 1);
                }

                if (block[field + LineUnder] != 0 && end - 1 == r && lines > 1)
                {
                    block[field + LineUnder] = 0;
                    block[rowsAt + end * RowSize + Room] = 0;
                }
            }
        }
    }

    private static void SpaceOutside(ref Block block, int at, int first)
    {
        block[at + first * FieldSize + Gap] = 1;
        block[at + (first + 1) * FieldSize + Gap] = 0;
    }

    /// <summary><see cref="Gaps"/> over fields and rows not yet stored, as <c>0x42AA07</c> does it before it stores
    /// them; it clears the room under the row <paramref name="roomRow"/>.</summary>
    private static void LinesInFrame(Span<int> fields, Span<int> rows, int frameFirst, int end, int roomRow, bool clearAfter)
    {
        int lines = end - frameFirst;
        Span<int> below = stackalloc int[MaxFields];
        for (int r = frameFirst; r < end; r++)
        {
            int last = Get(rows, r * 6 + 1) + Get(rows, r * 6 + 2);
            for (int k = Get(rows, r * 6 + 1); k < last; k++)
            {
                if (clearAfter)
                    Set(fields, k * 5 + 2, 0);
                int column = k - Get(rows, r * 6 + 1);
                if (Get(fields, k * 5 + 2) == 0 && Get(below, column) == 0)
                {
                    Set(fields, k * 5, k < last - 1 ? 1 : 0);
                }
                else
                {
                    Set(fields, k * 5, 4);
                    if (Get(below, column) == 0 && frameFirst < r)
                    {
                        for (int above = frameFirst; above < r; above++)
                        {
                            if (column < Get(rows, above * 6 + 2))
                                Set(fields, (Get(rows, above * 6 + 1) + column) * 5, 4);
                        }
                    }

                    Set(below, column, 1);
                }

                if (Get(fields, k * 5 + 1) != 0 && end - 1 == r && lines > 1)
                {
                    Set(fields, k * 5 + 1, 0);
                    Set(rows, roomRow * 6, 0);
                }
            }
        }
    }

    /// <summary>Stores the fields in the block, moving its rows (<c>0x42A3A3</c>).</summary>
    private static void StoreFields(ref Block block, scoped ReadOnlySpan<int> fields, int count)
    {
        int at = block[FieldsAt] == 0 ? HeaderSize : block[FieldsAt];
        int delta = (count - block[FieldCount]) * FieldSize;
        int end = block[FieldCount] * FieldSize + at;
        block.Resize(end, delta);
        block.Write(at, fields[..(count * 5)]);
        if (block[RowsAt] != 0)
            block[RowsAt] += delta;
        block[FieldCount] = count;
        block[FieldsAt] = count == 0 ? 0 : at;
    }

    /// <summary>Stores the rows in the block, after its fields, and spaces the fields (<c>0x42B30C</c>).</summary>
    private static void StoreRows(ref Block block, scoped ReadOnlySpan<int> rows, int count)
    {
        int at = block[RowsAt];
        if (at == 0)
            at = block[FieldsAt] == 0 ? HeaderSize : block[FieldCount] * FieldSize + block[FieldsAt];
        int delta = (count - block[RowCount]) * RowSize;
        block.Resize(block[RowCount] * RowSize + at, delta);
        block.Write(at, rows[..(count * 6)]);
        block[RowCount] = count;
        block[RowsAt] = count == 0 ? 0 : at;
        Gaps(ref block);
    }

    private static int Get(Span<int> values, int index) => (uint)index < (uint)values.Length ? values[index] : 0;

    private static void Set(Span<int> values, int index, int value)
    {
        if ((uint)index < (uint)values.Length)
            values[index] = value;
    }

    /// <summary>Whether a field is a picture, as <c>0x42B57D</c> reads it from the field definitions. Past the 31
    /// slots the slot is read from the first field's object. When it points past the block the program reads other
    /// memory: within the 64 MB of heap the harness maps, taken here as no picture, and beyond it memory the program
    /// doesn't own, so it crashes. Where the line falls depends on where the block lies.</summary>
    private static bool IsPicture(ReadOnlySpan<byte> definitions, int text)
    {
        if (text < 0)
            return false;
        int slot = Int(definitions, 0x30 + 4 * text);
        if (slot < 0)
            return false;
        if ((long)0xAC + slot + 4 > definitions.Length)
            return slot < HeapSize ? false : throw new InvalidDataException($"The program reads field {text}'s definition far outside its block and crashes.");
        return Int(definitions, 0xAC + slot) == 1;
    }

    private static int Int(ReadOnlySpan<byte> block, int offset) =>
        offset >= 0 && offset + 4 <= block.Length ? BinaryPrimitives.ReadInt32LittleEndian(block[offset..]) : 0;

    private static byte Byte(ReadOnlySpan<byte> record, int offset) => offset < record.Length ? record[offset] : (byte)0;

    private static short Short(ReadOnlySpan<byte> record, int offset) =>
        offset + 2 <= record.Length ? BinaryPrimitives.ReadInt16LittleEndian(record[offset..]) : (short)0;

    /// <summary>The template's block as the program keeps it, as 32-bit values by byte offset. A block shrinks where
    /// it is and keeps what it held past its new end, which the program reads and writes there; growing it moves it to
    /// a new, cleared block. A read past what it has held is 0 and a write there is lost.</summary>
    private ref struct Block(Span<int> ints)
    {
        private readonly Span<int> _ints = ints;

        /// <summary>Its length in bytes, and the length it had when it was last made or moved.</summary>
        public int Size, Capacity;

        public int this[int offset]
        {
            readonly get => (offset & 3) == 0 && (uint)offset < (uint)Capacity ? _ints[offset >> 2] : 0;
            set
            {
                if ((offset & 3) == 0 && (uint)offset < (uint)Capacity)
                    _ints[offset >> 2] = value;
            }
        }

        /// <summary>Grows or shrinks the block by <paramref name="delta"/> bytes at <paramref name="end"/>, moving what
        /// follows (as <c>GlobalReAlloc</c> and <c>memcpy</c> do in the program).</summary>
        public void Resize(int end, int delta)
        {
            int size = Size, newSize = Math.Clamp(size + delta, 0, _ints.Length * 4);
            if (newSize > size)
            {
                _ints[(size >> 2)..(newSize >> 2)].Clear();
                Capacity = newSize;
            }

            if (size > end && end >= 0 && end + delta >= 0)
            {
                int tail = Math.Min(size - end, newSize - end - delta);
                if (tail > 0)
                    _ints.Slice(end >> 2, tail >> 2).CopyTo(_ints[((end + delta) >> 2)..]);
            }

            Size = newSize;
        }

        public readonly void Write(int offset, scoped ReadOnlySpan<int> values)
        {
            for (int i = 0; i < values.Length; i++)
            {
                int at = offset + i * 4;
                if ((uint)at < (uint)Capacity)
                    _ints[at >> 2] = values[i];
            }
        }

        public readonly TemplateLayout ToLayout()
        {
            var fields = new TemplateField[Math.Max(0, this[FieldCount])];
            var rows = new TemplateRow[Math.Max(0, this[RowCount])];
            for (int k = 0; k < fields.Length; k++)
            {
                int at = this[FieldsAt] + k * FieldSize;
                fields[k] = new TemplateField { Gap = this[at + Gap], LineUnder = this[at + LineUnder], LineAfter = this[at + LineAfter], Text = this[at + Text], Flags = (uint)this[at + Flags] };
            }

            for (int r = 0; r < rows.Length; r++)
            {
                int at = this[RowsAt] + r * RowSize;
                rows[r] = new TemplateRow { Room = this[at + Room], First = this[at + First], Count = this[at + Count] };
            }

            return new TemplateLayout(fields, rows)
            {
                Left = this[Insets], Top = this[Insets + 4], Right = this[Insets + 8], Bottom = this[Insets + 12],
                FrameFirstRow = this[FrameFirst], FrameEndRow = this[FrameEnd],
            };
        }
    }
}

/// <summary>A field in a compiled template.</summary>
[Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
public struct TemplateField
{
    /// <summary>The gap after it across.</summary>
    public int Gap;

    /// <summary>Its lines inside the box: under its row, and after it (opcodes <c>03</c> and <c>02</c>).</summary>
    public int LineUnder, LineAfter;

    /// <summary>Which of the box's texts it shows, or -1.</summary>
    public int Text;

    /// <summary><c>0x01</c>: hidden (opcode <c>09</c>). 🟡 <c>0x1000</c>: its label is to be measured.</summary>
    public uint Flags;
}

/// <summary>A row of a compiled template's fields, and what measuring a box last left in it.</summary>
[Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
public struct TemplateRow
{
    /// <summary>The room under it, when it shows text.</summary>
    public int Room;

    public int First, Count;

    /// <summary>The row's height and ascent: its tallest field's, and its highest first line's.</summary>
    public int Height, Ascent;

    /// <summary>The gaps between its fields.</summary>
    public int Gaps;
}
