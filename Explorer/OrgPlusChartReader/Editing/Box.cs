using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader;

/// <summary>
/// A box of a chart (<see cref="OrganizationChart.TopBox"/>, <see cref="OrganizationChart.Boxes"/>), to read and
/// change. Each change is made as the program makes it, and leaves the chart's records as the program would hold them,
/// so <see cref="ProgramSave.Apply"/> then gives the file the program would save (docs/editing.md). A box stays the same
/// object through every edit of its chart until it is deleted.
/// </summary>
public sealed class Box
{
    internal Box(OrganizationChart chart, BoxRecord record)
    {
        Chart = chart;
        Record = record;
    }

    /// <summary>The chart the box is in.</summary>
    public OrganizationChart Chart { get; }

    /// <summary>The box's record (<c>0x0051</c>), or null once the box is deleted.</summary>
    internal BoxRecord? Record { get; set; }

    /// <summary>Whether the box has been deleted from its chart.</summary>
    public bool IsDeleted => Record is null;

    /// <summary>The box's first field, which the chart names Name unless it renamed it.</summary>
    public string Name { get => GetText(0); set => SetText(0, value); }

    /// <summary>The box's second field, Title unless the chart renamed it.</summary>
    public string Title { get => GetText(1); set => SetText(1, value); }

    /// <summary>The box's third field, Comment 1 unless the chart renamed it.</summary>
    public string Comment1 { get => GetText(2); set => SetText(2, value); }

    /// <summary>The box's fourth field, Comment 2 unless the chart renamed it.</summary>
    public string Comment2 { get => GetText(3); set => SetText(3, value); }

    /// <summary>The text of one of the box's fields (<c>0x0060</c>), by its place among the chart's fields; empty
    /// when the box has none.</summary>
    public string GetText(int field) => TextRecord(field)?.Value ?? "";

    /// <summary>
    /// Sets the text of one of the box's fields, keeping its styles, as typing it into the box does: the box is
    /// measured again and the chart laid out, and no box is selected after (docs/editing.md#typing-a-boxs-text).
    /// </summary>
    public void SetText(int field, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var record = TextRecord(field) ?? throw new ArgumentOutOfRangeException(nameof(field), field, "The box has no such field.");
        ChartEdit.SetText(this, field, record, text);
    }

    internal TextRecord? TextRecord(int field)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(field);
        if (Texts() is not { } texts)
            return null;
        var records = texts.Records;
        for (int i = 0; i < records.Count; i++)
        {
            if (records[i] is BoxTextPartIndexRecord index && (int)index.Index == field)
            {
                for (int j = i + 1; j < records.Count && records[j] is not BoxTextPartIndexRecord; j++)
                {
                    if (records[j] is TextRecord text)
                        return text;
                }

                return null;
            }
        }

        return null;
    }

    // The box's texts section (0x4008), which follows its box record.
    internal OrganizationChartSubstream? Texts()
    {
        var record = Record ?? throw new InvalidOperationException("The box has been deleted.");
        return Find(Chart.Records, record);

        static OrganizationChartSubstream? Find(List<OrganizationChartRecord> records, BoxRecord box)
        {
            for (int i = 0; i < records.Count; i++)
            {
                if (ReferenceEquals(records[i], box))
                {
                    for (int j = i + 1; j < records.Count && records[j].Id is not (OrganizationChartRecordId.BoxIndex or OrganizationChartRecordId.Box); j++)
                    {
                        if (records[j] is OrganizationChartSubstream { Id: OrganizationChartRecordId.BoxTextPartsSection } texts)
                            return texts;
                    }

                    return null;
                }

                if (records[i] is OrganizationChartSubstream { Id: not OrganizationChartRecordId.BoxTextPartsSection } section
                    && Find(section.Records, box) is { } found)
                {
                    return found;
                }
            }

            return null;
        }
    }

    /// <summary>The box above this one: the box its group hangs from, past an assistants' silent position; null for a
    /// top box.</summary>
    public Box? Manager
    {
        get
        {
            var edit = ChartEdit.Begin(Chart);
            var (group, _) = edit.Locate(this);
            while (edit.Group(group.Parent) is { } parent)
            {
                if (edit.BoxOf(parent.Entries[group.ParentEntry]) is { } box)
                    return box;
                group = parent;
            }

            return null;
        }
    }

    /// <summary>The boxes in the group below this box, past its assistants, in order.</summary>
    public IReadOnlyList<Box> Subordinates => Below(assistants: false);

    /// <summary>The box's assistants, in order.</summary>
    public IReadOnlyList<Box> Assistants => Below(assistants: true);

    private List<Box> Below(bool assistants)
    {
        var edit = ChartEdit.Begin(Chart);
        var (group, index) = edit.Locate(this);
        var boxes = new List<Box>();
        var below = edit.Group(group.Entries[index].Below);
        if (below is not null && ProgramSave.EndsSilent(below.Style))
        {
            if (assistants)
                Add(edit, below, boxes);
            below = edit.Group(below.Entries[^1].Below);
        }
        else if (assistants)
        {
            return boxes;
        }

        if (below is not null && !assistants)
            Add(edit, below, boxes);
        return boxes;

        static void Add(ChartEdit edit, Group group, List<Box> boxes)
        {
            foreach (ref readonly var entry in group.Entries.AsSpan())
            {
                if (edit.BoxOf(entry) is { } box)
                    boxes.Add(box);
            }
        }
    }

    /// <summary>Adds a box below this one, last in the group below it, as the Subordinate tool does. Returns the new
    /// box, which is selected alone.</summary>
    public Box AddSubordinate() => ChartEdit.AddBox(this, BoxTool.Subordinate);

    /// <summary>Adds a box beside this one in its group, as the Co-worker tools do. Returns the new box, which is
    /// selected alone.</summary>
    public Box AddCoWorker(Side side) =>
        ChartEdit.AddBox(this, side == Side.Left ? BoxTool.CoWorkerLeft : BoxTool.CoWorkerRight);

    /// <summary>Adds an assistant to this box, as the Assistant tool does. Returns the new box, which is selected
    /// alone.</summary>
    public Box AddAssistant() => ChartEdit.AddBox(this, BoxTool.Assistant);

    /// <summary>Adds a box in this one's place, with this box below it, as the Manager tool does. Returns the new box,
    /// which is selected alone.</summary>
    public Box AddManager() => ChartEdit.AddBox(this, BoxTool.Manager);

    /// <summary>Takes the box out of the chart, as Edit &gt; Clear does with the box selected.</summary>
    public void Delete() => ChartEdit.Delete(this);
}

/// <summary>Which side of a box a co-worker goes.</summary>
public enum Side
{
    Left,
    Right,
}

// The box tools, by their command ids (0x4140DD), and the two the program turns a tool into for more than one box.
internal enum BoxTool
{
    Subordinate = 0xBBC,
    CoWorkerLeft = 0xBBD,
    CoWorkerRight = 0xBBE,
    Manager = 0xBBF,
    Assistant = 0xBC0,
    ManagerOfSome = 0xBCC,
    ManagerOfGroup = 0xBCD,
}
