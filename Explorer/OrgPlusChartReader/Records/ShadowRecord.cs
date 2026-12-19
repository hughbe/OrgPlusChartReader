using System.Drawing;

namespace OrgPlusChartReader;

/// <summary>
/// The shadow of a box or shape (0x0092). The line shadow (0x0093) and record 0x0096 in the canvas
/// section have the same layout.
/// </summary>
public class ShadowRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    public ShadowType Type { get => (ShadowType)ReadUInt16(2); set => WriteUInt16(2, (ushort)value); }

    /// <summary>
    /// The vertical offset of the shadow: positive is down, negative is up.
    /// </summary>
    public short OffsetY { get => ReadInt16(4); set => WriteInt16(4, value); }

    /// <summary>
    /// The horizontal offset of the shadow: positive is right, negative is left.
    /// </summary>
    public short OffsetX { get => ReadInt16(6); set => WriteInt16(6, value); }

    public Color Color { get => ReadColor(8); set => WriteColor(8, value); }

    /// <summary>
    /// The highlight colour, white in every sample. Shadow types 5 and 7 draw the outline towards the shadow in
    /// <see cref="Color"/> and the other way in this colour; types 6 and 8 swap them; type 9 uses it for the inner line.
    /// Types 1 to 4 don't use it.
    /// </summary>
    public Color HighlightColor { get => ReadColor(12); set => WriteColor(12, value); }

    internal ShadowRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(16);
    }

    /// <summary>
    /// Shadow types of a box or shape shadow (0 to 9). A line shadow (0x0093) uses different codes:
    /// 0, 1, 2, 7 and 8 for the program's line shadow types 0 to 4.
    /// </summary>
    public enum ShadowType : ushort
    {
        None = 0x00,

        /// <summary>A drop shadow: one filled copy of the shape, moved by the offsets.</summary>
        Drop = 0x01,

        /// <summary>A block: outlines of the shape stepped towards the offsets, so the box looks extruded.</summary>
        Block = 0x02,

        /// <summary>Tapered: outlines stepped up or down, each narrower than the last.</summary>
        Tapered = 0x03,

        /// <summary>Flared: outlines stepped up or down, each wider than the last.</summary>
        Flared = 0x04,

        /// <summary>Raised: stepped outlines in the shadow colour on one side and the secondary colour on the other.</summary>
        Raised = 0x05,

        /// <summary>Sunken: as <see cref="Raised"/> with the two colours swapped.</summary>
        Sunken = 0x06,

        /// <summary>A raised bevelled frame around the box (the "3D" style).</summary>
        RaisedFrame = 0x07,

        /// <summary>A sunken bevelled frame: as <see cref="RaisedFrame"/> with the two colours swapped.</summary>
        SunkenFrame = 0x08,

        /// <summary>A copy of the border moved by the offsets, in the shadow colours.</summary>
        Outline = 0x09
    }
}
