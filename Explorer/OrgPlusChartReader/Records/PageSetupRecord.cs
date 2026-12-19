using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// Page and layout setup (0x0022). Measurements are in view units (see <see cref="ViewUnitsRecord"/>).
/// </summary>
public class PageSetupRecord : OrganizationChartRecord
{
    /// <summary>The size of the fixed part of the record (44).</summary>
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>
    /// The layout direction. The program only supports 0 (top to bottom) and refuses other values.
    /// </summary>
    public ushort LayoutDirection { get => ReadUInt16(2); set => WriteUInt16(2, value); }

    public PageOrientation Orientation { get => (PageOrientation)ReadUInt16(4); set => WriteUInt16(4, (ushort)value); }

    /// <summary>Whether the chart is centred vertically between the top and bottom margins of its pages.</summary>
    public bool CenterVertically { get => ReadUInt16(8) != 0; set { if (value != CenterVertically) WriteUInt16(8, value ? (ushort)1 : (ushort)0); } }

    /// <summary>Whether the chart is centred horizontally between the left and right margins of its pages.</summary>
    public bool CenterHorizontally { get => ReadUInt16(10) != 0; set { if (value != CenterHorizontally) WriteUInt16(10, value ? (ushort)1 : (ushort)0); } }

    /// <summary>The left margin.</summary>
    public uint LeftMargin { get => ReadUInt32(12); set => WriteUInt32(12, value); }

    /// <summary>The right margin.</summary>
    public uint RightMargin { get => ReadUInt32(16); set => WriteUInt32(16, value); }

    /// <summary>The top margin.</summary>
    public uint TopMargin { get => ReadUInt32(20); set => WriteUInt32(20, value); }

    /// <summary>The bottom margin.</summary>
    public uint BottomMargin { get => ReadUInt32(24); set => WriteUInt32(24, value); }

    /// <summary>
    /// An allowance, in view units, added to the page margins: 14 when the printer reports an
    /// unprintable strip on both axes, otherwise 0.
    /// </summary>
    public uint PrinterEdgeAllowance { get => ReadUInt32(28); set => WriteUInt32(28, value); }

    /// <summary>The paper size, as a Windows <c>DEVMODE</c> <c>dmPaperSize</c> value (1 = Letter).</summary>
    public ushort PaperSize { get => ReadUInt16(32); set => WriteUInt16(32, value); }

    /// <summary>
    /// Whether the chart prints to the default Windows printer rather than the printer saved in <see cref="Printer"/>.
    /// </summary>
    public bool UseDefaultPrinter { get => ReadUInt16(34) != 0; set { if (value != UseDefaultPrinter) WriteUInt16(34, value ? (ushort)1 : (ushort)0); } }

    /// <summary>The horizontal centre line of the chart's top box.</summary>
    public uint AnchorX { get => ReadUInt32(36); set => WriteUInt32(36, value); }

    /// <summary>The top of the chart.</summary>
    public uint AnchorY { get => ReadUInt32(40); set => WriteUInt32(40, value); }

    /// <summary>The printer as <c>device,driver,port</c>, or empty.</summary>
    public string Printer { get => ReadNullTerminatedString(44, out _); set => WriteNullTerminatedString(44, value); }

    internal PageSetupRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        // Offset 6 is unused: never read, and always written as 0.
        Require(44);
    }

    public enum PageOrientation : ushort
    {
        Portrait = 0,
        Landscape = 1,
    }
}
