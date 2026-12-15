using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace OrgPlusChartReader.Rendering.Layout;

/// <summary>A text object's flags (<c>+0x20</c>).</summary>
[Flags]
public enum TextFlags : uint
{
    None = 0,

    /// <summary>The field wraps.</summary>
    Wraps = 0x2,

    /// <summary>🟡 The field shows its label before its text (<c>0x44092D</c> measures it).</summary>
    Labelled = 0x1000,

    /// <summary>The field is shown in a name format (<see cref="TextObject.NameFormat"/>).</summary>
    Named = 0x4000,
}

/// <summary>
/// A field's text as the program keeps it in memory once its text control has measured it: a header of 0x50 bytes,
/// each line's place (0x30 bytes), each run of one format (0x50 bytes), then the characters, or a picture's size
/// after the first run. Kept as the program lays it out, so it can be stored, copied and compared whole.
/// </summary>
public sealed class TextObject(byte[] bytes)
{
    private const int LineSize = 0x30, RunSize = 0x50, Header = 0x50;

    public byte[] Bytes { get; } = bytes;

    public TextObject Clone() => new((byte[])Bytes.Clone());

    private int I(int at) => BinaryPrimitives.ReadInt32LittleEndian(Bytes.AsSpan(at));

    private void W(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(Bytes.AsSpan(at), value);

    /// <summary>0 text, 1 a picture, 2 ❓.</summary>
    public int Kind { get => I(0); set => W(0, value); }

    /// <summary>❓ <c>+4</c>: 0x28 for a picture, 0x20 for kind 2, else 0.</summary>
    public int Field04 { get => I(4); set => W(4, value); }

    /// <summary>Where its own data starts after the header: past its lines, runs and text, the text's length rounded
    /// up to even.</summary>
    public int DataAt => I(8);

    /// <summary>The whole object's size in bytes.</summary>
    public int Size => I(12);

    public int RunCount => I(0x10);

    public int LineCount => I(0x14);

    /// <summary>How many characters the field has.</summary>
    public int Length => I(0x18);

    /// <summary>0 left, 2 right, 6 centred.</summary>
    public int Alignment { get => I(0x1C); set => W(0x1C, value); }

    public TextFlags Flags { get => (TextFlags)I(0x20); set => W(0x20, (int)value); }

    /// <summary>The text's width and height as last measured.</summary>
    public int Width { get => I(0x24); set => W(0x24, value); }

    public int Height { get => I(0x28); set => W(0x28, value); }

    /// <summary>Where its lines are placed from.</summary>
    public int Left => I(0x2C);

    /// <summary>The width it was measured at, or -1 when it is to be measured again.</summary>
    public int MeasuredAt { get => I(0x3C); set => W(0x3C, value); }

    /// <summary>Its widest word: the least width it wraps to.</summary>
    public int WidestWord => I(0x40);

    /// <summary>The field it is shown through in a name format, or -1.</summary>
    public int Formatted { get => I(0x48); set => W(0x48, value); }

    /// <summary>Its name format, 1 to 28, or 0.</summary>
    public int NameFormat { get => I(0x4C); set => W(0x4C, value); }

    /// <summary>A line's ascent and height.</summary>
    public int LineAscent(int line) => I(Header + LineSize * line);

    public int LineHeight(int line) => I(Header + LineSize * line + 4);

    /// <summary>A line's width.</summary>
    public int LineWidth(int line) => I(Header + LineSize * line + 0x18);

    /// <summary>Places a line across.</summary>
    public void SetLineX(int line, int x)
    {
        W(Header + LineSize * line + 8, x);
        W(Header + LineSize * line + 0x10, x);
    }

    /// <summary>Its lines, as the text control placed them.</summary>
    public Span<TextLine> Lines => MemoryMarshal.Cast<byte, TextLine>(Bytes.AsSpan(Header, LineSize * LineCount));

    /// <summary>Its runs of one format.</summary>
    public Span<TextRun> Runs => MemoryMarshal.Cast<byte, TextRun>(Bytes.AsSpan(Header + LineSize * LineCount, RunSize * RunCount));

    /// <summary>Its characters, in Windows-1252.</summary>
    public Span<byte> Text => Bytes.AsSpan(Header + LineSize * LineCount + RunSize * RunCount, Length);

    /// <summary>A run's face, size, style and colour.</summary>
    public (int Face, int Size, int Style, int Colour) Run(int run)
    {
        ref readonly var r = ref Runs[run];
        return (r.Face, r.Size, r.Style, r.Colour);
    }

    /// <summary>A picture's or kind 2's own data, after its lines, runs and text.</summary>
    public Span<int> Data => MemoryMarshal.Cast<byte, int>(Bytes.AsSpan(Header + DataAt));

    /// <summary>The object with room for <paramref name="ints"/> of data: the program writes a picture's size past
    /// the end of a text made from the blank one.</summary>
    public TextObject WithData(int ints)
    {
        int need = Header + DataAt + 4 * ints;
        if (Bytes.Length >= need)
            return this;
        var bytes = new byte[need];
        Bytes.CopyTo(bytes, 0);
        return new TextObject(bytes);
    }
}

/// <summary>
/// A line of a text object (<c>0x30</c> bytes), as the text control's wrapping (<c>0x4E7BE0</c>) writes it.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct TextLine
{
    /// <summary>Its tallest run's ascent and height.</summary>
    public int Ascent, Height;

    /// <summary>Where it starts across, after its alignment, and down from the text's top. <see cref="Left"/> is
    /// <see cref="X"/> again.</summary>
    public int X, Y, Left;

    /// <summary>Its width with the spaces after its last word.</summary>
    public int Extent;

    /// <summary>Its width without them: what it is aligned by, and (<see cref="TextWidth"/>) what the text's width is
    /// taken from. The two differ only by fonts' overhangs.</summary>
    public int Width, TextWidth;

    /// <summary>The run it starts in, and its first character.</summary>
    public int FirstRun, Start;

    /// <summary>How many characters it has before its last break, and in all.</summary>
    public int Break, Length;
}

/// <summary>
/// A run of one format in a text object (<c>0x50</c> bytes): its face, size and style, the metrics of its fonts
/// (<c>0x4E794D</c>), where it is in the text, and its shadow.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct TextRun
{
    /// <summary>Its face (an index into the document's fonts), its size in points and its style (1 bold, 2 italic,
    /// 4 underlined).</summary>
    public int Face, Size, Style;

    public int Colour;

    /// <summary>The ascent of its second font, with its shadow's: the font at its first font's cell height in points,
    /// or at its size when that is less than 2 above it (docs/rendering/text-control.md#taking-a-text).</summary>
    public int SecondAscent;

    /// <summary>Its font's ascent, height (2 more than the cell's, with its shadow's) and average width, in view
    /// units: the font is twice its size in points.</summary>
    public int Ascent, Height, AverageWidth;

    /// <summary>Its fonts' overhang, both taken from its first font: none for a TrueType face.</summary>
    public int SecondOverhang, Overhang;

    public int Field28;

    /// <summary>Its first character, and how many it has.</summary>
    public int Start, Length;

    /// <summary>The program's handles of its second font and its font: 0 until it has them.</summary>
    public int SecondFont, Font;

    /// <summary>Its shadow: its kind (1 and 2 beside, 3 and 4 around), and the rest of its format, which runs must
    /// share to be merged.</summary>
    public int Shadow, Field40, Field44, ShadowAcross, ShadowDown;
}

/// <summary>A box's template as the program compiles it to measure the box (<c>0x494380</c>, without hidden rows by
/// <c>0x42AA07</c>): its insets, its fields and its rows (docs/format/records/0x0023-box-template.md).</summary>
public sealed class TemplateLayout(TemplateField[] fields, TemplateRow[] rows)
{
    /// <summary>The space between the box's edge and its text.</summary>
    public int Left, Top, Right, Bottom;

    /// <summary>The first row in the box's frame, and the first after it (between the markers).</summary>
    public int FrameFirstRow, FrameEndRow;

    public TemplateField[] Fields = fields;

    public TemplateRow[] Rows = rows;
}

/// <summary>A field in a compiled template.</summary>
public struct TemplateField
{
    /// <summary>The gap after it across.</summary>
    public int Gap;

    /// <summary>Its lines inside the box: under its row, and after it (opcodes <c>03</c> and <c>02</c>).</summary>
    public int LineUnder, LineAfter;

    /// <summary>Which of the box's texts it shows, or -1.</summary>
    public int Text;

    /// <summary>🟡 <c>0x1000</c>: its label is to be measured.</summary>
    public uint Flags;
}

/// <summary>A row of a compiled template's fields, and what measuring a box last left in it.</summary>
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
