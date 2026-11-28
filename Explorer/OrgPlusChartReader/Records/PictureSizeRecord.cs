namespace OrgPlusChartReader;

/// <summary>
/// How a picture is sized (0x0080), written after its data: the settings of the Picture Sizing dialog.
/// Sizes are in view units. For a picture shape, each size is the picture's own size plus 20.
/// </summary>
public class PictureSizeRecord : OrganizationChartRecord
{
    public ushort Size { get; set; }

    /// <summary>
    /// The displayed width. A picture in box text is drawn at exactly this size; for a picture shape the program draws
    /// from the shape's rectangle instead and rewrites this record from it on save.
    /// </summary>
    public uint Width { get; set; }

    /// <summary>The displayed height.</summary>
    public uint Height { get; set; }

    /// <summary>A second width; the program writes it equal to <see cref="Width"/> and ignores it on read.</summary>
    public uint Width2 { get; set; }

    /// <summary>A second height; equal to <see cref="Height"/>.</summary>
    public uint Height2 { get; set; }

    /// <summary>Probably a crop offset. Always 0: ignored on read, and written back as 0.</summary>
    public uint CropX { get; set; }

    /// <summary>See <see cref="CropX"/>.</summary>
    public uint CropY { get; set; }

    /// <summary>A third width; equal to <see cref="Width"/>.</summary>
    public uint Width3 { get; set; }

    /// <summary>A third height; equal to <see cref="Height"/>.</summary>
    public uint Height3 { get; set; }

    /// <summary>
    /// True when the picture is scaled to <see cref="Width"/> × <see cref="Height"/>, false when it is shown at
    /// full size. Always true for a picture shape.
    /// </summary>
    public bool ScaleToFitArea { get; set; }

    /// <summary>When false, scaling keeps the picture's proportions.</summary>
    public bool AllowDistortion { get; set; }

    /// <summary>The picture's alignment in box text: 0 left, 1 centre, 2 right. 0 for a picture shape.</summary>
    public ushort Alignment { get; set; }

    internal PictureSizeRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Size = ReadUInt16(0);
        Width = ReadUInt32(2);
        Height = ReadUInt32(6);
        Width2 = ReadUInt32(10);
        Height2 = ReadUInt32(14);
        CropX = ReadUInt32(18);
        CropY = ReadUInt32(22);
        Width3 = ReadUInt32(26);
        Height3 = ReadUInt32(30);
        ScaleToFitArea = ReadUInt16(34) != 0;
        AllowDistortion = ReadUInt16(36) != 0;
        Alignment = ReadUInt16(38);
    }
}
