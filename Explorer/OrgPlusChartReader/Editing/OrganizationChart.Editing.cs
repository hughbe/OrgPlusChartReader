using System.Runtime.CompilerServices;

namespace OrgPlusChartReader;

public partial class OrganizationChart
{
    // Each box once asked for, by its box record (0x0051), so that a box stays the same object through every edit.
    private readonly ConditionalWeakTable<BoxRecord, Box> _boxes = [];

    // An edit set the current box (Edit > Clear leaves the place of the box it took out), so the save writes it as
    // it is, not as the open reads it (ProgramSave.SetGlobalInfo).
    internal bool CurrentBoxIsSet { get; set; }

    // How many boxes the window counts as selected, when the last edit selected boxes without counting them (Paste of a
    // copy of the whole chart); otherwise the save counts the selected boxes.
    internal int? SelectedBoxCount { get; set; }

    // The edits made through the chart's boxes, which the save plays again to lay the chart out as the program would
    // hold it (ChartEdit.Replay).
    internal EditLog? Edits { get; set; }

    internal Box BoxFor(BoxRecord record) => _boxes.GetValue(record, r => new Box(this, r));

    // An edit wrote a box's record again: the box now has the new one.
    internal void MoveBox(BoxRecord old, BoxRecord written)
    {
        if (ReferenceEquals(old, written) || !_boxes.TryGetValue(old, out var box))
            return;
        _boxes.Remove(old);
        box.Record = written;
        _boxes.AddOrUpdate(written, box);
    }

    // The boxes the caller may hold, one for each box record in the order the canvas has them.
    internal List<Box?> HeldBoxes()
    {
        var held = new List<Box?>();
        foreach (var (list, index) in ProgramSave.FindBoxes(Canvas()))
            held.Add(list[index] is BoxRecord record && _boxes.TryGetValue(record, out var box) ? box : null);
        return held;
    }

    // Puts back the records the chart had as <paramref name="before"/>, and gives each box held then its record again.
    internal void Restore(byte[] before, List<Box?> held)
    {
        Records.Clear();
        Records.AddRange(new OrganizationChart(before).Records);
        var boxes = ProgramSave.FindBoxes(Canvas());
        for (int i = 0; i < held.Count && i < boxes.Count; i++)
        {
            if (held[i] is { } box && boxes[i].List[boxes[i].Index] is BoxRecord record)
            {
                box.Record = record;
                _boxes.AddOrUpdate(record, box);
            }
        }
    }

    internal void Forget(BoxRecord record)
    {
        if (_boxes.TryGetValue(record, out var box))
        {
            box.Record = null;
            _boxes.Remove(record);
        }
    }

    /// <summary>
    /// The chart's top box: the first box of its top group, or null when the chart has none. Changing the chart
    /// through its boxes keeps its records as the program would hold them (docs/editing.md).
    /// </summary>
    public Box? TopBox
    {
        get
        {
            var edit = ChartEdit.Begin(this);
            if (edit.Group(edit.RootId) is not { } top)
                return null;
            foreach (ref readonly var entry in top.Entries.AsSpan())
            {
                if (edit.BoxOf(entry) is { } box)
                    return box;
            }

            return null;
        }
    }

    /// <summary>Every box of the chart, a group's boxes in order and then the groups below them, as the file holds
    /// them. Silent positions aren't boxes.</summary>
    public IReadOnlyList<Box> Boxes
    {
        get
        {
            var edit = ChartEdit.Begin(this);
            var boxes = new List<Box>();
            if (edit.Group(edit.RootId) is { } top)
                Walk(edit, top, boxes);
            return boxes;

            static void Walk(ChartEdit edit, Rendering.Layout.Group group, List<Box> boxes)
            {
                foreach (ref readonly var entry in group.Entries.AsSpan())
                {
                    if (edit.BoxOf(entry) is { } box)
                        boxes.Add(box);
                }

                foreach (ref readonly var entry in group.Entries.AsSpan())
                {
                    if (edit.Group(entry.Below) is { } below)
                        Walk(edit, below, boxes);
                }
            }
        }
    }

    /// <summary>Edit &gt; Copy with every box selected (Select &gt; All), which leaves every box selected
    /// (docs/editing.md#copy-cut-and-paste).</summary>
    public CopiedBoxes CopyAll() => ChartEdit.CopyAll(this);

    /// <summary>
    /// Deselects every box and drawing object, as a click with the selection tool on an empty part of the page does.
    /// The current box stays (docs/editing.md#selecting).
    /// </summary>
    public void Deselect()
    {
        ChartEdit.DeselectBoxes(this);
        DeselectDrawings();
    }

    /// <summary>Sets the thickness of every connecting line, as Select &gt; Connecting Lines and then
    /// Lines &gt; Thickness do. <see cref="LineThickness.None"/> hides them.</summary>
    public void SetLineThickness(LineThickness thickness) => ChartEdit.AllLines(this, ChartEdit.Thickness(thickness));

    /// <summary>Sets the pattern of every connecting line, as Select &gt; Connecting Lines and then Lines &gt; Style
    /// do. A hidden line is shown again.</summary>
    public void SetLinePattern(LinePattern pattern) => ChartEdit.AllLines(this, ChartEdit.Pattern(pattern));

    /// <summary>Sets the colour of every connecting line, as Select &gt; Connecting Lines and then Lines &gt; Color
    /// do.</summary>
    public void SetLineColor(System.Drawing.Color color) => ChartEdit.AllLines(this, ChartEdit.LineColour(color));

    /// <summary>
    /// The chart's background colour, as Chart &gt; Background Color sets it, or null for the default, which is the
    /// window's colour (docs/format/records/0x0020-page-info.md).
    /// </summary>
    public System.Drawing.Color? BackgroundColor
    {
        get => EnumerateRecords().OfType<BodyInfoRecord>().FirstOrDefault() is { } info && info.Payload.Span[19] != 1
            ? info.BackgroundColor : null;
        set
        {
            var info = EnumerateRecords().OfType<BodyInfoRecord>().FirstOrDefault()
                ?? throw new InvalidDataException("The chart has no page info.");
            // The default is stored as the window's colour, white in the program's usual scheme, with the flag byte 1
            // and the high byte 0xFF; a colour as it is, with both 0.
            info.BackgroundColor = value ?? System.Drawing.Color.White;
            info.Payload.Span[19] = value is null ? (byte)1 : (byte)0;
            info.ColorHighByte = value is null ? (ushort)0xFF : (ushort)0;
            Edits ??= new EditLog(this);
        }
    }
}
