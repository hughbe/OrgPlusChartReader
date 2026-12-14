namespace OrgPlusChartReader;

/// <summary>
/// The chart's global information (0x0FFD, GLOBALINFO): view and default style settings.
/// </summary>
public class GlobalInfoRecord : OrganizationChartRecord
{
    /// <summary>
    /// The record's version: 4 from the 1995 build, Org Plus for Windows 3.0 and OrgPlus 4, 8 from the later build,
    /// 34 in OrgPlus 5's preview. Ignored on read (docs/format/records/0x0ffd-global-info.md).
    /// </summary>
    public ushort Version { get; set; }

    /// <summary>
    /// Whether the program draws a small marker in the corner of every box that has boxes below it.
    /// Microsoft Organization Chart always hides the markers and writes false.
    /// </summary>
    public bool ShowBranchMarkers { get; set; }

    /// <summary>Whether page-break and guide lines are drawn on screen.</summary>
    public bool ShowPageBreaks { get; set; }

    /// <summary>
    /// Document flag 0x00100000, meaning unknown. The only code that reads it is property 0x74 of the program's
    /// internal property interface, which nothing in Microsoft Organization Chart asks for; nothing sets it either.
    /// </summary>
    public bool DocumentFlag0x00100000 { get; set; }

    /// <summary>
    /// Whether the chart's title parts are included in a picture of the chart copied to another application.
    /// The program sets this to true whenever it opens a chart.
    /// </summary>
    public bool IncludeTitleInExportedPictures { get; set; }

    /// <summary>
    /// Whether drawing shapes are included in a picture of the chart copied to another application.
    /// The program sets this to true whenever it opens a chart.
    /// </summary>
    public bool IncludeDrawingObjectsInExportedPictures { get; set; }

    /// <summary>
    /// The zoom in tenths of a percent: 0 is Actual Size, a positive value a fixed zoom, and a negative value
    /// Size to Window at the absolute value.
    /// </summary>
    public short Magnification { get; set; }

    /// <summary>The default layout style for new groups, as a file style code.</summary>
    public GlobalGroupsStyle GroupsStyle { get; set; }

    /// <summary>A parameter stored with <see cref="GroupsStyle"/> (0).</summary>
    public ushort GroupStyleParameter { get; set; }

    /// <summary>
    /// The default style for assistant groups, using the same codes as <see cref="GroupsStyle"/> (25 in the samples).
    /// </summary>
    public ushort DefaultAssistantStyle { get; set; }

    /// <summary>The group id of the current box, or -1 when there is none.</summary>
    public short CurrentBoxGroupId { get; set; }

    /// <summary>The zero-based position of the current box within its group, or -1. Ignored on read.</summary>
    public short CurrentBoxPosition { get; set; }

    /// <summary>
    /// The number of selected boxes: those with a <see cref="SelectedRecord"/>. Ignored on read.
    /// </summary>
    public ushort SelectedBoxCount { get; set; }

    /// <summary>The chart window's horizontal scroll position.</summary>
    public ushort HorizontalScrollPosition { get; set; }

    /// <summary>The chart window's vertical scroll position.</summary>
    public ushort VerticalScrollPosition { get; set; }

    internal GlobalInfoRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Version = ReadUInt16(0);
        ShowBranchMarkers = ReadUInt16(2) != 0;
        ShowPageBreaks = ReadUInt16(4) != 0;
        DocumentFlag0x00100000 = ReadUInt16(6) != 0;
        IncludeTitleInExportedPictures = ReadUInt16(8) != 0;
        IncludeDrawingObjectsInExportedPictures = ReadUInt16(10) != 0;
        Magnification = ReadInt16(12);
        GroupsStyle = (GlobalGroupsStyle)ReadUInt16(14);
        GroupStyleParameter = ReadUInt16(16);
        DefaultAssistantStyle = ReadUInt16(18);
        CurrentBoxGroupId = ReadInt16(20);
        CurrentBoxPosition = ReadInt16(22);
        SelectedBoxCount = ReadUInt16(24);

        // Bytes 26-29 are never written by the program and contain leftover data.
        HorizontalScrollPosition = ReadUInt16(30);
        VerticalScrollPosition = ReadUInt16(32);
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
