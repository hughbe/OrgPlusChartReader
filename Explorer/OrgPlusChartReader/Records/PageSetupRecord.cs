using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// Page and layout setup (0x0022). Measurements are in view units (see <see cref="ViewUnitsRecord"/>).
/// </summary>
public partial class PageSetupRecord : OrganizationChartRecord
{
    /// <summary>The size of the fixed part of the record (44).</summary>
    [U16(0)]
    public partial ushort Size { get; set; }

    /// <summary>
    /// The layout direction. The program only supports 0 (top to bottom) and refuses other values.
    /// </summary>
    [U16(2)]
    public partial ushort LayoutDirection { get; set; }

    [U16(4)]
    public partial PageOrientation Orientation { get; set; }

    /// <summary>Whether the chart is centred vertically between the top and bottom margins of its pages.</summary>
    [U16(8)]
    public partial bool CenterVertically { get; set; }

    /// <summary>Whether the chart is centred horizontally between the left and right margins of its pages.</summary>
    [U16(10)]
    public partial bool CenterHorizontally { get; set; }

    /// <summary>The left margin.</summary>
    [U32(12)]
    public partial uint LeftMargin { get; set; }

    /// <summary>The right margin.</summary>
    [U32(16)]
    public partial uint RightMargin { get; set; }

    /// <summary>The top margin.</summary>
    [U32(20)]
    public partial uint TopMargin { get; set; }

    /// <summary>The bottom margin.</summary>
    [U32(24)]
    public partial uint BottomMargin { get; set; }

    /// <summary>
    /// An allowance, in view units, added to the page margins: 14 when the printer reports an
    /// unprintable strip on both axes, otherwise 0.
    /// </summary>
    [U32(28)]
    public partial uint PrinterEdgeAllowance { get; set; }

    /// <summary>The paper size, as a Windows <c>DEVMODE</c> <c>dmPaperSize</c> value (1 = Letter).</summary>
    [U16(32)]
    public partial ushort PaperSize { get; set; }

    /// <summary>
    /// Whether the chart prints to the default Windows printer rather than the printer saved in <see cref="Printer"/>.
    /// </summary>
    [U16(34)]
    public partial bool UseDefaultPrinter { get; set; }

    /// <summary>The horizontal centre line of the chart's top box.</summary>
    [U32(36)]
    public partial uint AnchorX { get; set; }

    /// <summary>The top of the chart.</summary>
    [U32(40)]
    public partial uint AnchorY { get; set; }

    /// <summary>The printer as <c>device,driver,port</c>, or empty.</summary>
    [CText(44)]
    public partial string Printer { get; set; }

    internal PageSetupRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        // Offset 6 is unused: never read, and always written as 0.
    }

    public enum PageOrientation : ushort
    {
        Portrait = 0,
        Landscape = 1,
    }
}
