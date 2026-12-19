using OrgPlusChartReader.Rendering;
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
    /// Sets the text of one of the box's fields as typing over it in the box does: the text takes the styles of the
    /// field's first character, the box is measured again and the chart laid out, and no box is selected after
    /// (docs/editing.md#typing-a-boxs-text).
    /// </summary>
    public void SetText(int field, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var record = TextRecord(field) ?? throw new ArgumentOutOfRangeException(nameof(field), field, "The box has no such field.");
        ChartEdit.SetText(this, field, record, text);
    }

    /// <summary>
    /// The box's border. Setting it is Boxes &gt; Border Style with the box selected: the box is measured again and the
    /// chart laid out, and the box is left selected (docs/editing.md#box-styles).
    /// </summary>
    public BorderRecord.BorderStyle Border
    {
        get => ChartEdit.BorderOf(this);
        set => ChartEdit.Command(this, ChartEdit.Border(value));
    }

    /// <summary>
    /// The box's shadow, as one of the Boxes &gt; Shadow menu's, or null for one the menu doesn't make. Setting it is
    /// that command with the box selected.
    /// </summary>
    public BoxShadow? Shadow
    {
        get => ChartEdit.ShadowOf(this);
        set => ChartEdit.Command(this, ChartEdit.Shadow(value ?? throw new ArgumentNullException(nameof(value))));
    }

    /// <summary>The pattern of the box's border lines. Setting it is Boxes &gt; Border Line Style with the box
    /// selected.</summary>
    public LinePattern BorderLine
    {
        get => ChartEdit.BorderLineOf(this);
        set => ChartEdit.Command(this, ChartEdit.BorderLine(value));
    }

    /// <summary>The box's fill, or null for the default fill, which isn't painted. Setting it is Boxes &gt; Box Color
    /// with the box selected.</summary>
    public System.Drawing.Color? Fill
    {
        get => ChartEdit.FillOf(this);
        set => ChartEdit.Command(this, ChartEdit.Fill(value));
    }

    /// <summary>
    /// The alignment of the box's text, as its first field has it. Setting it is Text &gt; Left, Right or Center with
    /// the box selected, which aligns every field (docs/editing.md#text).
    /// </summary>
    public TextStyleRecord.TextAlignment TextAlignment
    {
        get => (TextStyleRecord.TextAlignment)(TextStyle(TextStyleRecord.TextStyleProperty.Alignment) ?? 1) switch
        {
            TextStyleRecord.TextAlignment.Center => TextStyleRecord.TextAlignment.Center,
            TextStyleRecord.TextAlignment.Right => TextStyleRecord.TextAlignment.Right,
            _ => TextStyleRecord.TextAlignment.Left,
        };
        set => ChartEdit.Command(this, ChartEdit.Alignment(value));
    }

    /// <summary>
    /// The colour of the box's text, as its first field starts. Setting it is Text &gt; Color with the box selected,
    /// which colours all the text of every field.
    /// </summary>
    public System.Drawing.Color TextColor
    {
        get
        {
            uint value = TextStyle(TextStyleRecord.TextStyleProperty.TextColor) ?? 0;
            return System.Drawing.Color.FromArgb((int)(value & 0xFF), (int)(value >> 8 & 0xFF), (int)(value >> 16 & 0xFF));
        }
        set => ChartEdit.Command(this, ChartEdit.TextColour(value));
    }

    /// <summary>
    /// Sets the font of all the text of every field, as Text &gt; Font does with the box selected: an installed face,
    /// a size from 4 to 144 points, and a style of bold, italic, both or neither. A part left null keeps each run's
    /// own, as the dialog does for a part the user doesn't pick. Underline, which the dialog doesn't offer, is kept.
    /// </summary>
    public void SetFont(string? face = null, int? points = null, TextStyleRecord.FontStyleFlags? style = null) =>
        ChartEdit.Command(this, ChartEdit.Font(face, points, style));

    // The value of a text property as the first field's style section gives it at its start, or null.
    private uint? TextStyle(TextStyleRecord.TextStyleProperty property)
    {
        if (Texts() is not { } texts)
            return null;
        foreach (var record in texts.Records)
        {
            if (record is not OrganizationChartSubstream { Id: OrganizationChartRecordId.TextStyleSection } styles)
                continue;
            foreach (var style in styles.Records)
            {
                if (style is TextStyleRecord s && s.Property == property && s.CharacterPosition == 0)
                    return s.Value;
            }

            return null;
        }

        return null;
    }

    /// <summary>The colour of the box's border. Setting it is Boxes &gt; Border Color with the box selected.</summary>
    public System.Drawing.Color BorderColor
    {
        get => ChartEdit.BorderColourOf(this);
        set => ChartEdit.Command(this, ChartEdit.BorderColour(value));
    }

    /// <summary>
    /// Sets the style of the box's group, as the Styles menu does with the group selected (Select &gt; Group): the
    /// chart is laid out again and the group's boxes are left selected (docs/editing.md#group-styles).
    /// </summary>
    public void SetGroupStyle(GroupStyle style) => ChartEdit.SetGroupStyle(this, style);

    /// <summary>
    /// Sets the style of the box alone, as the Styles menu does with only this box selected: its group is split round
    /// it, the boxes before and after it each going into a group of their own, and the box's new group takes the style.
    /// </summary>
    public void SetStyle(GroupStyle style) => ChartEdit.SetBoxStyle(this, style);

    /// <summary>Sets the thickness of the connecting lines of the box's group, as Select &gt; Group and then
    /// Lines &gt; Thickness do. <see cref="LineThickness.None"/> hides them.</summary>
    public void SetGroupLineThickness(LineThickness thickness) => ChartEdit.GroupLines(this, ChartEdit.Thickness(thickness));

    /// <summary>Sets the pattern of the connecting lines of the box's group, as Select &gt; Group and then
    /// Lines &gt; Style do. A hidden line is shown again.</summary>
    public void SetGroupLinePattern(LinePattern pattern) => ChartEdit.GroupLines(this, ChartEdit.Pattern(pattern));

    /// <summary>Sets the colour of the connecting lines of the box's group, as Select &gt; Group and then
    /// Lines &gt; Color do.</summary>
    public void SetGroupLineColor(System.Drawing.Color color) => ChartEdit.GroupLines(this, ChartEdit.LineColour(color));

    /// <summary>Sets the border of every box of the box's group, as Select &gt; Group and then Boxes &gt; Border Style
    /// do. A stack's boxes share one frame, which takes the border, and a text list's boxes have none
    /// (docs/editing.md#box-styles).</summary>
    public void SetGroupBorder(BorderRecord.BorderStyle border) => ChartEdit.GroupBoxes(this, ChartEdit.Border(border));

    /// <summary>Sets the shadow of every box of the box's group, as Select &gt; Group and then Boxes &gt; Shadow
    /// do.</summary>
    public void SetGroupShadow(BoxShadow shadow) => ChartEdit.GroupBoxes(this, ChartEdit.Shadow(shadow));

    /// <summary>Sets the pattern of the border lines of every box of the box's group, as Select &gt; Group and then
    /// Boxes &gt; Border Line Style do.</summary>
    public void SetGroupBorderLine(LinePattern pattern) => ChartEdit.GroupBoxes(this, ChartEdit.BorderLine(pattern));

    /// <summary>Sets the fill of every box of the box's group, or the default fill for null, as Select &gt; Group and
    /// then Boxes &gt; Box Color do.</summary>
    public void SetGroupFill(System.Drawing.Color? color) => ChartEdit.GroupBoxes(this, ChartEdit.Fill(color));

    /// <summary>Sets the border colour of every box of the box's group, as Select &gt; Group and then
    /// Boxes &gt; Border Color do.</summary>
    public void SetGroupBorderColor(System.Drawing.Color color) => ChartEdit.GroupBoxes(this, ChartEdit.BorderColour(color));

    // Typing over a field's text, as the text control does with the field's text selected: the new text takes the
    // format of the field's first character, so the styles from any later character are dropped.
    internal void ReplaceText(int field, string text)
    {
        var record = TextRecord(field) ?? throw new ArgumentOutOfRangeException(nameof(field), field, "The box has no such field.");
        record.Value = text;
        var records = Texts()!.Records;
        for (int i = records.IndexOf(record) + 1; i < records.Count && records[i] is not BoxTextPartIndexRecord; i++)
        {
            if (records[i] is OrganizationChartSubstream { Id: OrganizationChartRecordId.TextStyleSection } styles)
                styles.Records.RemoveAll(r => r is TextStyleRecord { CharacterPosition: > 0 });
        }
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

    /// <summary>
    /// Edit &gt; Copy with the box selected: the box alone, its branch (Select &gt; Branch first) or its group
    /// (Select &gt; Group first). The chart doesn't change (docs/editing.md#copy-cut-and-paste).
    /// </summary>
    public CopiedBoxes Copy(CopyScope scope = CopyScope.Box) => ChartEdit.Copy(this, scope);

    /// <summary>A click on the box with the selection tool: the box is selected alone and becomes the current box.</summary>
    public void Select() => ChartEdit.Select(this);

    /// <summary>Edit &gt; Cut with the box selected alone: copies it, then takes it out as Edit &gt; Clear does.</summary>
    public CopiedBoxes Cut()
    {
        var copied = ChartEdit.Copy(this, CopyScope.Box, cut: true);
        Delete();
        return copied;
    }

    /// <summary>
    /// Edit &gt; Paste with the box selected alone: the copied boxes go last in the group below the box, or into a new
    /// group below it, with their text, look and template. Returns the new boxes, the boxes of copied branches included.
    /// The chart is laid out with <paramref name="fonts"/>, which should be the ones it is saved with: a paste that would
    /// make it larger than 22 by 17 inches is refused, as the program refuses it, and leaves the chart as it was.
    /// </summary>
    /// <exception cref="InvalidOperationException">The paste would make the chart too large.</exception>
    public IReadOnlyList<Box> Paste(CopiedBoxes copied, FontCatalog fonts)
    {
        ArgumentNullException.ThrowIfNull(copied);
        ArgumentNullException.ThrowIfNull(fonts);
        return ChartEdit.Paste(this, copied, fonts);
    }

    /// <summary>
    /// Moves the box, with the boxes below it, as dragging it with the selection tool and dropping it on
    /// <paramref name="target"/> does: before or after the target in its group, or below it as its subordinate
    /// (docs/editing.md#moving-a-box).
    /// </summary>
    /// <exception cref="InvalidOperationException">The target is the box or a box below it.</exception>
    public void MoveTo(Box target, Placement placement) => ChartEdit.Move(this, target, placement);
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

/// <summary>The shadows of the Boxes &gt; Shadow menu, in its order.</summary>
public enum BoxShadow
{
    None,
    /// <summary>A drop shadow down and to the left.</summary>
    DropLeft,
    /// <summary>A block shadow down and to the left.</summary>
    BlockLeft,
    /// <summary>A tapered shadow down and to the right.</summary>
    TaperedDown,
    /// <summary>A flared shadow down and to both sides.</summary>
    Flared,
    /// <summary>A drop shadow down and to the right.</summary>
    DropRight,
    /// <summary>A block shadow down and to the right.</summary>
    BlockRight,
    /// <summary>A tapered shadow up and to the right.</summary>
    TaperedUp,
}

/// <summary>The patterns of a line, as Boxes &gt; Border Line Style sets them for a box's border and Lines &gt; Style
/// for connecting lines.</summary>
public enum LinePattern
{
    Solid,
    Dotted,
    Dashed,
}

/// <summary>The thicknesses of Lines &gt; Thickness, in view units (1/144 inch). None hides the lines and keeps their
/// thickness.</summary>
public enum LineThickness
{
    None = 0,
    Hairline = 1,
    OnePoint = 2,
    TwoPoints = 4,
    ThreePoints = 6,
    FourPoints = 8,
    FivePoints = 10,
    SixPoints = 12,
}

/// <summary>The group styles of the Styles menu, by the code a file stores (docs/format/layout-styles.md).</summary>
public enum GroupStyle
{
    /// <summary>The boxes side by side under a joining line.</summary>
    Row = 0,
    /// <summary>One box per row to the right of a vertical line.</summary>
    Column = 2,
    /// <summary>Two boxes per row, one each side of a vertical line.</summary>
    Pairs = 3,
    /// <summary>Four boxes per row round two vertical lines.</summary>
    Fours = 4,
    /// <summary>A column drawn as text, without outlines.</summary>
    TextList = 5,
    /// <summary>One box per row inside a shared frame.</summary>
    Stack = 6,
    /// <summary>Assistants: two per row either side of the line down from the manager.</summary>
    Assistants = 25,
    /// <summary>Co-managers: a row, with the groups below hung from a second line under it.</summary>
    CoManagers = 34,
}
