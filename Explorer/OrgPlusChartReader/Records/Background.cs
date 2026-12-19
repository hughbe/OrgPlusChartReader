using System.Drawing;
using System.Text;

namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 4: a background a box, drawing shape or the chart can be filled with: a solid colour, a gradient, a texture
/// or a picture. The canvas's backgrounds section (0x4016) stores each one used, in a section (0x4020) of its own, and
/// <see cref="BackgroundKeyRecord"/>s refer to it by <see cref="Key"/> (docs/format/records/0x4016-backgrounds.md).
/// </summary>
public class Background
{
    private static readonly Encoding s_encoding = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    /// <summary>The background's key, which <see cref="BackgroundKeyRecord"/>s use. OrgPlus 4 writes its address in memory.</summary>
    public uint Key { get; set; }

    /// <summary>The version of the layout. Always 0.</summary>
    public uint Version { get; set; }

    public BackgroundStyle Style { get; set; }

    /// <summary>
    /// Named the box alignment by the program: 1 when a gradient or picture spans each box it fills, 0 when it spans
    /// the whole chart and each box shows its part. A texture's tiles always run across the whole chart.
    /// </summary>
    public uint BoxAlign { get; set; }

    /// <summary>The colour of a solid background.</summary>
    public Color SolidColor { get; set; }

    /// <summary>
    /// Whether a solid background is transparent, drawing nothing so that what is behind shows: its colour's fourth
    /// byte is 0xFF.
    /// </summary>
    public bool IsTransparent { get; set; }

    public Color GradientColor1 { get; set; }

    public Color GradientColor2 { get; set; }

    /// <summary>The gradient's type, 0 or 1 in the samples. OrgPlus 4 draws every type alike.</summary>
    public uint GradientType { get; set; }

    /// <summary>
    /// The gradient's style: 0 changes from top to bottom, 1 from left to right, 2 and 3 diagonally, 4 from a corner
    /// and 5 from the centre.
    /// </summary>
    public uint GradientStyle { get; set; }

    /// <summary>
    /// The gradient's variant: which way round the colours run, whether they run out and back (from 2 for styles 0
    /// and 1), and for style 4 which corner.
    /// </summary>
    public uint GradientVariant { get; set; }

    /// <summary>The texture's file, as it was on the machine that saved the chart.</summary>
    public string TextureFile { get; set; } = "";

    /// <summary>The picture's file, as it was on the machine that saved the chart.</summary>
    public string PictureFile { get; set; } = "";

    /// <summary>
    /// Named the aspect ratio by the program: 0 when a picture is stretched to fill its frame; any other value when it
    /// keeps its proportions, centred in the frame. 0 or 0x2FE00000 in the samples.
    /// </summary>
    public uint AspectRatio { get; set; }

    /// <summary>
    /// Named the pattern colour by the program: what fills a picture's frame around a picture that keeps its
    /// proportions, and the whole frame when there is no picture.
    /// </summary>
    public Color PatternColor { get; set; }

    /// <summary>The picture, as a JPEG file, or null.</summary>
    public byte[]? Picture { get; set; }

    /// <summary>The texture, as a JPEG file, or null.</summary>
    public byte[]? Texture { get; set; }

    /// <summary>
    /// Decodes a background from the data of its section's <see cref="BackgroundDataRecord"/> chunks, in order.
    /// </summary>
    /// <exception cref="InvalidDataException">The data is too short or holds an image of an unknown format.</exception>
    public static Background Read(IEnumerable<BackgroundDataRecord> chunks)
    {
        if (chunks == null)
        {
            throw new ArgumentNullException(nameof(chunks));
        }

        return Read(chunks.SelectMany(chunk => chunk.Data.ToArray()).ToArray());
    }

    /// <summary>
    /// Decodes a background from its joined data: the key, then the background as OrgPlus 4's <c>BGSCache_PersistMem</c>
    /// writes it to an MFC archive.
    /// </summary>
    /// <exception cref="InvalidDataException">The data is too short or holds an image of an unknown format.</exception>
    public static Background Read(byte[] data)
    {
        if (data == null)
        {
            throw new ArgumentNullException(nameof(data));
        }

        int position = 0;
        var background = new Background
        {
            Key = ReadUInt32(data, ref position),
            Version = ReadUInt32(data, ref position),
            Style = (BackgroundStyle)ReadUInt32(data, ref position),
            BoxAlign = ReadUInt32(data, ref position),
        };
        background.IsTransparent = data.Length > position + 3 && data[position + 3] == 0xFF;
        background.SolidColor = ReadColorRef(data, ref position);
        background.GradientColor1 = ReadColorRef(data, ref position);
        background.GradientColor2 = ReadColorRef(data, ref position);
        background.GradientType = ReadUInt32(data, ref position);
        background.GradientStyle = ReadUInt32(data, ref position);
        background.GradientVariant = ReadUInt32(data, ref position);
        background.TextureFile = ReadArchiveString(data, ref position);
        background.PictureFile = ReadArchiveString(data, ref position);
        background.AspectRatio = ReadUInt32(data, ref position);
        background.PatternColor = ReadColorRef(data, ref position);
        background.Picture = ReadImage(data, ref position);
        background.Texture = ReadImage(data, ref position);
        if (position != data.Length)
        {
            throw new InvalidDataException($"A background has {data.Length - position} byte(s) after its texture.");
        }

        return background;
    }

    private static void Need(byte[] data, int position, int count)
    {
        if (count < 0 || position > data.Length - count)
        {
            throw new InvalidDataException($"A background ends at {data.Length} bytes, before {count} byte(s) at {position}.");
        }
    }

    private static uint ReadUInt32(byte[] data, ref int position)
    {
        Need(data, position, 4);
        uint value = BitConverter.ToUInt32(data, position);
        position += 4;
        return value;
    }

    private static ushort ReadUInt16(byte[] data, ref int position)
    {
        Need(data, position, 2);
        ushort value = BitConverter.ToUInt16(data, position);
        position += 2;
        return value;
    }

    // A Windows COLORREF: red, green, blue and a fourth byte.
    private static Color ReadColorRef(byte[] data, ref int position)
    {
        Need(data, position, 4);
        var color = Color.FromArgb(data[position], data[position + 1], data[position + 2]);
        position += 4;
        return color;
    }

    // An MFC CString as CArchive writes it: a byte length, escaped to a u16 by 0xFF and to a u32 by 0xFFFF. A u16
    // of 0xFFFE instead marks a UTF-16 string, whose length follows the same way.
    private static string ReadArchiveString(byte[] data, ref int position)
    {
        bool unicode = false;
        long length = ReadLength(data, ref position);
        if (length == 0xFFFE)
        {
            unicode = true;
            length = ReadLength(data, ref position);
        }

        int bytes = checked((int)length * (unicode ? 2 : 1));
        Need(data, position, bytes);
        string value = unicode ? Encoding.Unicode.GetString(data, position, bytes) : s_encoding.GetString(data, position, bytes);
        position += bytes;
        return value;
    }

    private static long ReadLength(byte[] data, ref int position)
    {
        Need(data, position, 1);
        long length = data[position++];
        if (length == 0xFF)
        {
            length = ReadUInt16(data, ref position);
            if (length == 0xFFFF)
            {
                length = ReadUInt32(data, ref position);
            }
        }

        return length;
    }

    // An image: the handle it had in memory (0 for none), then a format, which is always 1 (JPEG), a length and the
    // file.
    private static byte[]? ReadImage(byte[] data, ref int position)
    {
        if (ReadUInt32(data, ref position) == 0)
        {
            return null;
        }

        uint format = ReadUInt32(data, ref position);
        if (format != 1)
        {
            throw new InvalidDataException($"A background holds an image of format {format}; only 1, JPEG, is known.");
        }

        int length = checked((int)ReadUInt32(data, ref position));
        Need(data, position, length);
        byte[] image = data.AsSpan(position, length).ToArray();
        position += length;
        return image;
    }

    public override string ToString() => $"{Style} background 0x{Key:X8}";
}

public enum BackgroundStyle : uint
{
    /// <summary>A solid colour, <see cref="Background.SolidColor"/>, or nothing when <see cref="Background.IsTransparent"/>.</summary>
    Solid = 0,

    /// <summary>A gradient between <see cref="Background.GradientColor1"/> and <see cref="Background.GradientColor2"/>.</summary>
    Gradient = 1,

    /// <summary>A texture, <see cref="Background.Texture"/>.</summary>
    Texture = 2,

    /// <summary>A picture, <see cref="Background.Picture"/>.</summary>
    Picture = 3,
}
