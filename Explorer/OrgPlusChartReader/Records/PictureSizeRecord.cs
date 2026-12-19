namespace OrgPlusChartReader;

/// <summary>
/// How a picture is sized (0x0080), written after its data: the settings of the Picture Sizing dialog.
/// Sizes are in view units. For a picture shape, each size is the picture's own size plus 20.
/// </summary>
public partial class PictureSizeRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Size { get; set; }

    /// <summary>
    /// The displayed width. A picture in box text is drawn at exactly this size; for a picture shape the program draws
    /// from the shape's rectangle instead and rewrites this record from it on save.
    /// </summary>
    [U32(2)]
    public partial uint Width { get; set; }

    /// <summary>The displayed height.</summary>
    [U32(6)]
    public partial uint Height { get; set; }

    /// <summary>A second width; the program writes it equal to <see cref="Width"/> and ignores it on read.</summary>
    [U32(10)]
    public partial uint Width2 { get; set; }

    /// <summary>A second height; equal to <see cref="Height"/>.</summary>
    [U32(14)]
    public partial uint Height2 { get; set; }

    /// <summary>Probably a crop offset. Always 0: ignored on read, and written back as 0.</summary>
    [U32(18)]
    public partial uint CropX { get; set; }

    /// <summary>See <see cref="CropX"/>.</summary>
    [U32(22)]
    public partial uint CropY { get; set; }

    /// <summary>A third width; equal to <see cref="Width"/>.</summary>
    [U32(26)]
    public partial uint Width3 { get; set; }

    /// <summary>A third height; equal to <see cref="Height"/>.</summary>
    [U32(30)]
    public partial uint Height3 { get; set; }

    /// <summary>
    /// True when the picture is scaled to <see cref="Width"/> × <see cref="Height"/>, false when it is shown at
    /// full size. Always true for a picture shape.
    /// </summary>
    [U16(34)]
    public partial bool ScaleToFitArea { get; set; }

    /// <summary>When false, scaling keeps the picture's proportions.</summary>
    [U16(36)]
    public partial bool AllowDistortion { get; set; }

    /// <summary>The picture's alignment in box text: 0 left, 1 centre, 2 right. 0 for a picture shape.</summary>
    [U16(38)]
    public partial ushort Alignment { get; set; }

    internal PictureSizeRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
