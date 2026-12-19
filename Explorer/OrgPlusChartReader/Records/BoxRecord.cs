using System.ComponentModel;
using System.Drawing;

namespace OrgPlusChartReader;

/// <summary>
/// A box (0x0051) in a boxes section. It follows the box's <see cref="BoxIndexRecord"/>.
/// </summary>
public class BoxRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    public BoxType Type { get => (BoxType)ReadUInt16(2); set => WriteUInt16(2, (ushort)value); }

    /// <summary>
    /// Whether the box is hidden (box flag 0x04, set by the Hide Box command). A box of type
    /// <see cref="BoxType.Hidden"/> is hidden too.
    /// </summary>
    public bool IsHidden
    {
        get => ReadUInt16(6) != 0 || Type == BoxType.Hidden;
        set
        {
            if (value != (ReadUInt16(6) != 0))
            {
                WriteUInt16(6, value ? (ushort)1 : (ushort)0);
            }
        }
    }

    /// <summary>Whether the branch below the box is hidden (box flag 0x10, set by the Hide Branch command).</summary>
    public bool IsBranchHidden { get => ReadUInt16(8) != 0; set { if (value != IsBranchHidden) WriteUInt16(8, value ? (ushort)1 : (ushort)0); } }

    /// <summary>
    /// Box flag 0x01: the box takes and contributes to the shared width (the widest at its level or any level below).
    /// When clear it keeps its own width. With both sizing flags clear, the stored size in
    /// <see cref="BoxLayoutRecord"/> becomes the box's minimum. Microsoft Organization Chart sets both on every ordinary
    /// box ("Change the size of some boxes" on charts from other editions); both are clear on a silent position.
    /// </summary>
    public bool SharesWidth { get => ReadUInt16(10) != 0; set { if (value != SharesWidth) WriteUInt16(10, value ? (ushort)1 : (ushort)0); } }

    /// <summary>Box flag 0x02: the box takes and contributes to the height shared across its level. See <see cref="SharesWidth"/>.</summary>
    public bool SharesHeight { get => ReadUInt16(12) != 0; set { if (value != SharesHeight) WriteUInt16(12, value ? (ushort)1 : (ushort)0); } }

    /// <summary>
    /// Box flag 0x800 (offset 14): when the chart is opened, the box's amount fields stop counting in
    /// calculations. Written as 0 by Microsoft Organization Chart.
    /// </summary>
    public bool AmountsNotCounted { get => ReadUInt16(14) != 0; set { if (value != AmountsNotCounted) WriteUInt16(14, value ? (ushort)1 : (ushort)0); } }

    /// <summary>
    /// Box flag 0x200 (offset 18): the box is excluded from calculations, as with
    /// <see cref="OrganizationChartRecordId.ExcludeFromCalculations"/>. Written as 0 by Microsoft Organization Chart.
    /// </summary>
    public bool ExcludedFromCalculations { get => ReadUInt16(18) != 0; set { if (value != ExcludedFromCalculations) WriteUInt16(18, value ? (ushort)1 : (ushort)0); } }

    /// <summary>Extra horizontal space before the box, in view units. Reset to 0 when the group's style changes.</summary>
    public uint SpaceBefore { get => ReadUInt32(20); set => WriteUInt32(20, value); }

    /// <summary>
    /// A value kept with the box, in view units (0 in the samples). Reset with <see cref="SpaceBefore"/>, but neither
    /// layout routine uses it.
    /// </summary>
    public uint UnusedLayoutValue { get => ReadUInt32(24); set => WriteUInt32(24, value); }

    public Color FillColor { get => ReadColor(28); set => WriteColor(28, value); }

    /// <summary>
    /// Whether the box has the default fill (the colour's flag byte is 1). The program doesn't paint such a box's
    /// fill at all: only its border is drawn (docs/rendering/drawing.md). <see cref="FillColor"/> then holds the program's
    /// default fill colour.
    /// </summary>
    public bool IsDefaultFill { get => ReadByte(31) == 1; set { if (value != IsDefaultFill) WriteByte(31, value ? (byte)1 : (byte)0); } }

    /// <summary>
    /// The id of the box template (<see cref="BoxTemplateRecord.TemplateId"/>) that says which text fields
    /// the box shows, or 0xFFFF for a box with no text.
    /// </summary>
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort TemplateId { get => ReadUInt16(32); set => WriteUInt16(32, value); }

    /// <summary>
    /// The high byte of the program's internal fill colour value. 0xFF means the default colour.
    /// </summary>
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort ColorHighByte { get => ReadUInt16(34); set => WriteUInt16(34, value); }

    internal BoxRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(36);
    }

    public enum BoxType : ushort
    {
        Normal = 0x00,
        CoManager = 0x01,
        Assistant = 0x02,

        /// <summary>A hidden box. Never written by Microsoft Organization Chart, which reads it as a normal box with <see cref="IsHidden"/> set.</summary>
        Hidden = 0x03,


        /// <summary>
        /// A silent position: an invisible box with no text and no template. It ends a group of assistants.
        /// (A co-manager group has one too, but that one is not written to the file.)
        /// </summary>
        SilentPosition = 0x04,
    }
}
