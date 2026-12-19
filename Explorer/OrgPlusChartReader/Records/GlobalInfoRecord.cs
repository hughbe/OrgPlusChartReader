namespace OrgPlusChartReader;

/// <summary>
/// The chart's global information (0x0FFD, GLOBALINFO): view and default style settings.
/// </summary>
public partial class GlobalInfoRecord : OrganizationChartRecord
{
    /// <summary>
    /// The record's version: 4 from the 1995 build, Org Plus for Windows 3.0 and OrgPlus 4, 8 from the later build,
    /// 34 in OrgPlus 5's preview. Ignored on read (docs/format/records/0x0ffd-global-info.md).
    /// </summary>
    [U16(0)]
    public partial ushort Version { get; set; }

    /// <summary>
    /// Whether the program draws a small marker in the corner of every box that has boxes below it.
    /// Microsoft Organization Chart always hides the markers and writes false.
    /// </summary>
    [U16(2)]
    public partial bool ShowBranchMarkers { get; set; }

    /// <summary>Whether page-break and guide lines are drawn on screen.</summary>
    [U16(4)]
    public partial bool ShowPageBreaks { get; set; }

    /// <summary>
    /// Document flag 0x00100000, meaning unknown. The only code that reads it is property 0x74 of the program's
    /// internal property interface, which nothing in Microsoft Organization Chart asks for; nothing sets it either.
    /// </summary>
    [U16(6)]
    public partial bool DocumentFlag0x00100000 { get; set; }

    /// <summary>
    /// Whether the chart's title parts are included in a picture of the chart copied to another application.
    /// The program sets this to true whenever it opens a chart.
    /// </summary>
    [U16(8)]
    public partial bool IncludeTitleInExportedPictures { get; set; }

    /// <summary>
    /// Whether drawing shapes are included in a picture of the chart copied to another application.
    /// The program sets this to true whenever it opens a chart.
    /// </summary>
    [U16(10)]
    public partial bool IncludeDrawingObjectsInExportedPictures { get; set; }

    /// <summary>
    /// The zoom in tenths of a percent: 0 is Actual Size, a positive value a fixed zoom, and a negative value
    /// Size to Window at the absolute value.
    /// </summary>
    [I16(12)]
    public partial short Magnification { get; set; }

    /// <summary>The default layout style for new groups, as a file style code.</summary>
    [U16(14)]
    public partial GlobalGroupsStyle GroupsStyle { get; set; }

    /// <summary>A parameter stored with <see cref="GroupsStyle"/> (0).</summary>
    [U16(16)]
    public partial ushort GroupStyleParameter { get; set; }

    /// <summary>
    /// The default style for assistant groups, using the same codes as <see cref="GroupsStyle"/> (25 in the samples).
    /// </summary>
    [U16(18)]
    public partial ushort DefaultAssistantStyle { get; set; }

    /// <summary>The group id of the current box, or -1 when there is none.</summary>
    [I16(20)]
    public partial short CurrentBoxGroupId { get; set; }

    /// <summary>The zero-based position of the current box within its group, or -1. Ignored on read.</summary>
    [I16(22)]
    public partial short CurrentBoxPosition { get; set; }

    /// <summary>
    /// The number of selected boxes: those with a <see cref="SelectedRecord"/>. Ignored on read.
    /// </summary>
    [U16(24)]
    public partial ushort SelectedBoxCount { get; set; }

    /// <summary>The chart window's horizontal scroll position.</summary>
    [U16(30)]
    public partial ushort HorizontalScrollPosition { get; set; }

    /// <summary>The chart window's vertical scroll position.</summary>
    [U16(32)]
    public partial ushort VerticalScrollPosition { get; set; }

    internal GlobalInfoRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        // Bytes 26-29 are never written by the program and contain leftover data.
    }

    public enum GlobalGroupsStyle : ushort
    {
        Style1 = 0x00,
        Style2 = 0x02,
        Style3 = 0x03,
        Style4 = 0x04,
        Style5 = 0x05,
        Style6 = 0x06,
        CoManager = 0x22,
    }
}
