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
    public ushort Version { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>
    /// Whether the program draws a small marker in the corner of every box that has boxes below it.
    /// Microsoft Organization Chart always hides the markers and writes false.
    /// </summary>
    public bool ShowBranchMarkers { get => ReadUInt16(2) != 0; set { if (value != ShowBranchMarkers) WriteUInt16(2, value ? (ushort)1 : (ushort)0); } }

    /// <summary>Whether page-break and guide lines are drawn on screen.</summary>
    public bool ShowPageBreaks { get => ReadUInt16(4) != 0; set { if (value != ShowPageBreaks) WriteUInt16(4, value ? (ushort)1 : (ushort)0); } }

    /// <summary>
    /// Document flag 0x00100000, meaning unknown. The only code that reads it is property 0x74 of the program's
    /// internal property interface, which nothing in Microsoft Organization Chart asks for; nothing sets it either.
    /// </summary>
    public bool DocumentFlag0x00100000 { get => ReadUInt16(6) != 0; set { if (value != DocumentFlag0x00100000) WriteUInt16(6, value ? (ushort)1 : (ushort)0); } }

    /// <summary>
    /// Whether the chart's title parts are included in a picture of the chart copied to another application.
    /// The program sets this to true whenever it opens a chart.
    /// </summary>
    public bool IncludeTitleInExportedPictures { get => ReadUInt16(8) != 0; set { if (value != IncludeTitleInExportedPictures) WriteUInt16(8, value ? (ushort)1 : (ushort)0); } }

    /// <summary>
    /// Whether drawing shapes are included in a picture of the chart copied to another application.
    /// The program sets this to true whenever it opens a chart.
    /// </summary>
    public bool IncludeDrawingObjectsInExportedPictures { get => ReadUInt16(10) != 0; set { if (value != IncludeDrawingObjectsInExportedPictures) WriteUInt16(10, value ? (ushort)1 : (ushort)0); } }

    /// <summary>
    /// The zoom in tenths of a percent: 0 is Actual Size, a positive value a fixed zoom, and a negative value
    /// Size to Window at the absolute value.
    /// </summary>
    public short Magnification { get => ReadInt16(12); set => WriteInt16(12, value); }

    /// <summary>The default layout style for new groups, as a file style code.</summary>
    public GlobalGroupsStyle GroupsStyle { get => (GlobalGroupsStyle)ReadUInt16(14); set => WriteUInt16(14, (ushort)value); }

    /// <summary>A parameter stored with <see cref="GroupsStyle"/> (0).</summary>
    public ushort GroupStyleParameter { get => ReadUInt16(16); set => WriteUInt16(16, value); }

    /// <summary>
    /// The default style for assistant groups, using the same codes as <see cref="GroupsStyle"/> (25 in the samples).
    /// </summary>
    public ushort DefaultAssistantStyle { get => ReadUInt16(18); set => WriteUInt16(18, value); }

    /// <summary>The group id of the current box, or -1 when there is none.</summary>
    public short CurrentBoxGroupId { get => ReadInt16(20); set => WriteInt16(20, value); }

    /// <summary>The zero-based position of the current box within its group, or -1. Ignored on read.</summary>
    public short CurrentBoxPosition { get => ReadInt16(22); set => WriteInt16(22, value); }

    /// <summary>
    /// The number of selected boxes: those with a <see cref="SelectedRecord"/>. Ignored on read.
    /// </summary>
    public ushort SelectedBoxCount { get => ReadUInt16(24); set => WriteUInt16(24, value); }

    /// <summary>The chart window's horizontal scroll position.</summary>
    public ushort HorizontalScrollPosition { get => ReadUInt16(30); set => WriteUInt16(30, value); }

    /// <summary>The chart window's vertical scroll position.</summary>
    public ushort VerticalScrollPosition { get => ReadUInt16(32); set => WriteUInt16(32, value); }

    internal GlobalInfoRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        // Bytes 26-29 are never written by the program and contain leftover data.
        Require(34);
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
