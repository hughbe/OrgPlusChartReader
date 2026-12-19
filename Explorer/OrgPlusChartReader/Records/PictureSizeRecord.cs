namespace OrgPlusChartReader;

/// <summary>
/// How a picture is sized (0x0080), written after its data: the settings of the Picture Sizing dialog.
/// Sizes are in view units. For a picture shape, each size is the picture's own size plus 20.
/// </summary>
public class PictureSizeRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>
    /// The displayed width. A picture in box text is drawn at exactly this size; for a picture shape the program draws
    /// from the shape's rectangle instead and rewrites this record from it on save.
    /// </summary>
    public uint Width { get => ReadUInt32(2); set => WriteUInt32(2, value); }

    /// <summary>The displayed height.</summary>
    public uint Height { get => ReadUInt32(6); set => WriteUInt32(6, value); }

    /// <summary>A second width; the program writes it equal to <see cref="Width"/> and ignores it on read.</summary>
    public uint Width2 { get => ReadUInt32(10); set => WriteUInt32(10, value); }

    /// <summary>A second height; equal to <see cref="Height"/>.</summary>
    public uint Height2 { get => ReadUInt32(14); set => WriteUInt32(14, value); }

    /// <summary>Probably a crop offset. Always 0: ignored on read, and written back as 0.</summary>
    public uint CropX { get => ReadUInt32(18); set => WriteUInt32(18, value); }

    /// <summary>See <see cref="CropX"/>.</summary>
    public uint CropY { get => ReadUInt32(22); set => WriteUInt32(22, value); }

    /// <summary>A third width; equal to <see cref="Width"/>.</summary>
    public uint Width3 { get => ReadUInt32(26); set => WriteUInt32(26, value); }

    /// <summary>A third height; equal to <see cref="Height"/>.</summary>
    public uint Height3 { get => ReadUInt32(30); set => WriteUInt32(30, value); }

    /// <summary>
    /// True when the picture is scaled to <see cref="Width"/> × <see cref="Height"/>, false when it is shown at
    /// full size. Always true for a picture shape.
    /// </summary>
    public bool ScaleToFitArea { get => ReadUInt16(34) != 0; set { if (value != ScaleToFitArea) WriteUInt16(34, value ? (ushort)1 : (ushort)0); } }

    /// <summary>When false, scaling keeps the picture's proportions.</summary>
    public bool AllowDistortion { get => ReadUInt16(36) != 0; set { if (value != AllowDistortion) WriteUInt16(36, value ? (ushort)1 : (ushort)0); } }

    /// <summary>The picture's alignment in box text: 0 left, 1 centre, 2 right. 0 for a picture shape.</summary>
    public ushort Alignment { get => ReadUInt16(38); set => WriteUInt16(38, value); }

    internal PictureSizeRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(40);
    }
}
