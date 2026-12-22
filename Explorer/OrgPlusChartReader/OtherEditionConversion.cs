using System.Linq;
using System.Text;

namespace OrgPlusChartReader;

/// <summary>
/// What Microsoft's edition changes when it opens a chart another Org Plus edition wrote: one flag for each line of the
/// message it shows (docs/format/versions.md#opening-a-chart-from-another-edition).
/// </summary>
[Flags]
public enum OtherEditionChanges
{
    None = 0,

    /// <summary>"Exclude hidden boxes": hidden boxes are taken out and their subordinates moved up.</summary>
    HiddenBoxes = 1 << 0,

    /// <summary>"Change some of the chart styles": group styles outside Microsoft's eight are replaced.</summary>
    ChartStyles = 1 << 1,

    /// <summary>"Change the size of some boxes": box sizes and sharing flags are reset.</summary>
    BoxSizes = 1 << 2,

    /// <summary>"Change the spacing between boxes": the spacing values are reset.</summary>
    Spacing = 1 << 3,

    /// <summary>"Remove field labels".</summary>
    FieldLabels = 1 << 4,

    /// <summary>"Unwrap text in fields".</summary>
    Unwrap = 1 << 5,

    /// <summary>"Remove all text following a &lt;return&gt; from positions": a wrapping field is cut at its first carriage return.</summary>
    TextAfterReturn = 1 << 6,

    /// <summary>"Exclude name-formatting of your fields".</summary>
    NameFormats = 1 << 7,

    /// <summary>"Exclude pictures in boxes": the chart defines a field that isn't a text field.</summary>
    Pictures = 1 << 8,

    /// <summary>"Exclude hidden branches": the groups below a hidden branch are deleted.</summary>
    HiddenBranches = 1 << 9,

    /// <summary>"Exclude some of the fields in your chart": a box has text in a field the conversion doesn't keep.</summary>
    Fields = 1 << 10,

    /// <summary>"Change the arrangement of fields in boxes": a template differs from the new template 0.</summary>
    FieldArrangement = 1 << 11,

    /// <summary>"Remove lines inside boxes".</summary>
    LinesInBoxes = 1 << 12,

    /// <summary>"Exclude some of your titles and footers": a title part other than 1 had text.</summary>
    Titles = 1 << 13,

    /// <summary>"Change the style of some of your text": underline is cleared.</summary>
    TextStyle = 1 << 14,

    /// <summary>"Change your amount fields to text fields". Microsoft's edition does this to every file it opens.</summary>
    AmountFields = 1 << 15,
}

/// <summary>
/// The conversion Microsoft's 1995 build applies when it opens a chart from another Org Plus edition (writer id not 4):
/// the chart as the program then holds it, written as the OPX file it would save
/// (docs/format/versions.md#opening-a-chart-from-another-edition).
/// </summary>
public static class OtherEditionConversion
{
    /// <summary>Whether the program converts the chart when it opens it: its writer id isn't 4.</summary>
    public static bool Applies(OrganizationChart chart)
    {
        if (chart == null)
        {
            throw new ArgumentNullException(nameof(chart));
        }

        foreach (var record in chart.Records)
        {
            if (record is VersionBRecord version)
            {
                return version.Writer != VersionBRecord.WriterId.MicrosoftOrganizationChart;
            }
        }

        return false;
    }

    /// <summary>The chart as the program holds it after the conversion, as an OPX file with writer id 4.</summary>
    public static byte[] ToOpx(OrganizationChart chart) => ToOpx(chart, out _);

    /// <summary>The chart as the program holds it after the conversion, and what the conversion changed.</summary>
    public static byte[] ToOpx(OrganizationChart chart, out OtherEditionChanges changes)
    {
        if (chart == null)
        {
            throw new ArgumentNullException(nameof(chart));
        }

        var conversion = new Conversion(chart);
        changes = conversion.Changes;
        return conversion.Write();
    }

    /// <summary>The chart as the program holds it once open: converted when <see cref="Applies"/>, else itself.</summary>
    public static OrganizationChart Convert(OrganizationChart chart) =>
        Applies(chart) ? new OrganizationChart(ToOpx(chart)) : chart;

    /// <summary>The lines of the program's message for <paramref name="changes"/>, in the order it lists them.</summary>
    public static IReadOnlyList<string> Messages(OtherEditionChanges changes)
    {
        var lines = new List<string>();
        foreach (var (flag, text) in s_messages)
        {
            if ((changes & flag) != 0)
            {
                lines.Add(text);
            }
        }

        return lines;
    }

    // String resources 0x2CF0-0x2CFC, in the order 0x49A311 appends them.
    private static readonly (OtherEditionChanges, string)[] s_messages =
    [
        (OtherEditionChanges.HiddenBoxes, "Exclude hidden boxes"),
        (OtherEditionChanges.ChartStyles, "Change some of the chart styles"),
        (OtherEditionChanges.BoxSizes, "Change the size of some boxes"),
        (OtherEditionChanges.Spacing, "Change the spacing between boxes"),
        (OtherEditionChanges.FieldLabels, "Remove field labels"),
        (OtherEditionChanges.Unwrap, "Unwrap text in fields. This may make your chart too large."),
        (OtherEditionChanges.TextAfterReturn, "Remove all text following a <return> from positions"),
        (OtherEditionChanges.NameFormats, "Exclude name-formatting of your fields"),
        (OtherEditionChanges.Pictures, "Exclude pictures in boxes"),
        (OtherEditionChanges.HiddenBranches, "Exclude hidden branches"),
        (OtherEditionChanges.Fields, "Exclude some of the fields in your chart"),
        (OtherEditionChanges.FieldArrangement, "Change the arrangement of fields in boxes"),
        (OtherEditionChanges.LinesInBoxes, "Remove lines inside boxes"),
        (OtherEditionChanges.Titles, "Exclude some of your titles and footers"),
        (OtherEditionChanges.TextStyle, "Change the style of some of your text"),
        (OtherEditionChanges.AmountFields, "Change your amount fields to text fields"),
    ];

    /// <summary>
    /// The style each file code becomes (docs/format/layout-styles.md#what-microsofts-edition-does-to-another-editions-styles):
    /// Microsoft's eight and the assistant style 25 stay.
    /// </summary>
    internal static int ReplaceStyle(int style) => style switch
    {
        1 => 0,
        8 => 4,
        15 => 3,
        12 or 16 or 22 => 2,
        18 => 5,
        7 or 9 or 19 => 6,
        23 or 24 or 26 or 28 or 29 or 32 or 33 => 25,
        _ => style,
    };

    // The program's defaults, which the conversion puts back (0x52D088-0x52D0A4).
    private const int DefaultWidth = 180, DefaultHeight = 36, DefaultGap = 22, DefaultStackGap = 14;

    private static readonly Encoding s_ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    /// <summary>A box template's program, as opcodes and operands, and where its markers are.</summary>
    private sealed class Template
    {
        public Template(RecordNode node)
        {
            Node = node;
            Id = node.U16(0);
            var p = node.Payload;
            int line = 0;
            for (int i = 10; i < p.Length && p[i] != 0; i++)
            {
                byte op = p[i];
                int operand = op is 1 or 2 or 3 && i + 1 < p.Length ? p[++i] : -1;
                switch (op)
                {
                    case 1:
                        Entries.Add((operand == 0xFF ? -1 : operand, line));
                        if (operand != 0xFF)
                        {
                            Fields.Add((operand, line));
                        }

                        break;
                    case 2 or 3:
                        HasLines = true;
                        break;
                    case 4:
                        FirstMarkerLine = line;
                        break;
                    case 5:
                        SecondMarkerLine = line;
                        break;
                    case 6:
                        line++;
                        break;
                }
            }

            LineCount = line;
        }

        public RecordNode Node { get; }

        public int Id { get; }

        /// <summary>Every field entry (-1 for none), with the line each is on.</summary>
        public List<(int Field, int Line)> Entries { get; } = [];

        /// <summary>The fields placed, with the line each is on.</summary>
        public List<(int Field, int Line)> Fields { get; } = [];

        public int FirstMarkerLine { get; } = 0;

        public int SecondMarkerLine { get; } = -1;

        public int LineCount { get; }

        /// <summary>Whether the template has lines inside boxes (opcodes 02 or 03).</summary>
        public bool HasLines { get; }

        public bool Places(int field) => Fields.Exists(f => f.Field == field);
    }

    /// <summary>A box's records, from its <c>0x0050</c>.</summary>
    private sealed class BoxItem : IHiddenPassBox<BoxItem>
    {
        public List<RecordNode> Nodes { get; } = [];

        public bool IsAssistant => Box.U16(2) == 2;

        public BoxItem? Manager { get; set; }

        public List<BoxItem> Children { get; } = [];

        public RecordNode Box => Nodes.Find(static n => n.Id == OrganizationChartRecordId.Box)!;

        public bool IsSilent => Box.U16(2) == 4;

        public bool IsHidden => Box.U16(6) != 0 || Box.U16(2) == 3;

        public int Number => Nodes[0].U16(0);

        public RecordNode? Layout => Nodes.Find(static n => n.Id == OrganizationChartRecordId.BoxLayout);

        public RecordNode? Text => Nodes.Find(static n => n.Id == OrganizationChartRecordId.BoxTextPartsSection);
    }

    /// <summary>A group's records, from its <c>0x0041</c>.</summary>
    private sealed class GroupItem
    {
        public List<RecordNode> Nodes { get; } = [];

        public RecordNode Record => Nodes[0];

        public int Id => Record.U16(2);

        public int ParentId => Record.I16(6);

        public int ParentBox => Record.U16(8);

        public RecordNode? Layout => Nodes.Find(static n => n.Id == OrganizationChartRecordId.GroupLayout);

        public List<BoxItem> Boxes { get; } = [];

        public RecordNode? BoxesSection => Nodes.Find(static n => n.Id == OrganizationChartRecordId.BoxesSection);
    }

    private sealed class Conversion
    {
        private readonly List<RecordNode> _nodes;
        private readonly RecordNode? _global, _canvas, _groupsSection, _title;
        private readonly List<GroupItem> _groups = [];
        private readonly List<Template> _templates = [];
        private readonly List<int> _picks = [];

        // The final index of each pick, and the pick at each final index.
        private readonly int[] _finalIndex = new int[4];
        private readonly int[] _pickAt = new int[4];

        public OtherEditionChanges Changes { get; private set; }

        public Conversion(OrganizationChart chart)
        {
            _nodes = RecordNode.From(chart.Records);
            _global = RecordNode.Find(_nodes, OrganizationChartRecordId.GlobalInfoSection);
            _canvas = RecordNode.Find(_nodes, OrganizationChartRecordId.CanvasSection);
            _groupsSection = RecordNode.Find(_nodes, OrganizationChartRecordId.GroupsSection);
            _title = RecordNode.Find(_nodes, OrganizationChartRecordId.TitleSection);
            ReadGroups();
            if (_canvas != null && RecordNode.Find(_canvas.Children!, OrganizationChartRecordId.BoxTemplateSection) is { } templates)
            {
                foreach (var node in templates.Children!)
                {
                    if (node.Id == OrganizationChartRecordId.BoxTemplate)
                    {
                        _templates.Add(new Template(node));
                    }
                }
            }

            Convert();
        }

        public byte[] Write()
        {
            var writer = new OpxWriter();
            RecordNode.Write(writer, _nodes);
            return writer.Finish();
        }

        private void ReadGroups()
        {
            if (_groupsSection == null)
            {
                return;
            }

            GroupItem? group = null;
            foreach (var node in _groupsSection.Children!)
            {
                if (node.Id == OrganizationChartRecordId.Group)
                {
                    group = new GroupItem();
                    _groups.Add(group);
                }

                if (group == null)
                {
                    continue;
                }

                group.Nodes.Add(node);
                if (node.Id == OrganizationChartRecordId.BoxesSection)
                {
                    BoxItem? box = null;
                    foreach (var child in node.Children!)
                    {
                        if (child.Id == OrganizationChartRecordId.BoxIndex)
                        {
                            box = new BoxItem();
                            group.Boxes.Add(box);
                        }

                        box?.Nodes.Add(child);
                    }
                }
            }
        }

        private void WriteGroups()
        {
            if (_groupsSection == null)
            {
                return;
            }

            _groupsSection.Children!.Clear();
            foreach (var group in _groups)
            {
                if (group.BoxesSection is { } boxes)
                {
                    boxes.Children!.Clear();
                    foreach (var box in group.Boxes)
                    {
                        boxes.Children.AddRange(box.Nodes);
                    }
                }

                _groupsSection.Children.AddRange(group.Nodes);
            }
        }

        private static RecordNode? First(RecordNode? section, OrganizationChartRecordId id) =>
            section?.Children!.Find(n => n.Id == id);

        private void Convert()
        {
            foreach (var node in _nodes)
            {
                if (node.Id == OrganizationChartRecordId.VersionB)
                {
                    node.SetU16(2, 4);
                }
            }

            ConvertHeader();
            ConvertTitle();
            ConvertShapes();
            ExcludeHiddenBranches();
            var valid = ReadFieldDefinitions();
            PickFields(valid);
            EmptyFieldsNotShown();
            ConvertTexts();
            ConvertGroups();
            // The hidden boxes are gone before the templates are made: they make none of their own.
            ExcludeHiddenBoxes();
            WriteTemplates();
            WriteFieldDefinitions();
            WriteGroups();
            Reopen();
        }

        // What every open of a chart, and its save, sets whatever the file held (docs/format/versions.md#what-the-open-and-save-set):
        // the records the program ignores are lost, and it writes its own banner, recalculation off, the chart frame's
        // shadow summary from its shadow, and its last drawing object selected.
        private void Reopen()
        {
            Drop(_nodes);
            ClearBorderHighBytes(_nodes);
            foreach (var node in _nodes)
            {
                if (node.Id == OrganizationChartRecordId.Copyright)
                {
                    node.Payload = CopyrightRecord.ProgramBanner.ToArray();
                }
            }

            if (First(_canvas, OrganizationChartRecordId.Recalculation) is { } recalculation)
            {
                recalculation.SetU16(2, 1);
            }

            if (First(_canvas, OrganizationChartRecordId.ChartFrameBorder) is { } frame)
            {
                // 0 with no border or no shadow; else 70 with the base of docs/format/records/0x0053-border.md#shadow-summary.
                int type = First(_canvas, OrganizationChartRecordId.ChartFrameShadow)?.U16(2) ?? 0;
                frame.SetU16(6, frame.U16(2) == 0 || type == 0 ? 0 : type is >= 2 and <= 4 ? 71 : 72);
            }

            SelectLastDrawing();
        }

        // A border's colour HH, 9 on a shape the user drew, isn't read, so it is saved as 0 (docs/format/records/0x0053-border.md).
        private static void ClearBorderHighBytes(List<RecordNode> nodes)
        {
            foreach (var node in nodes)
            {
                if (node.Id is OrganizationChartRecordId.Border or OrganizationChartRecordId.ChartFrameBorder)
                {
                    node.SetU16(14, 0);
                }
                else if (node.Children is { } children)
                {
                    ClearBorderHighBytes(children);
                }
            }
        }

        // docs/format/records/README.md#what-each-section-reader-handles: the records no reader takes, which no writer makes again.
        private static void Drop(List<RecordNode> nodes)
        {
            nodes.RemoveAll(static n => n.Id is OrganizationChartRecordId.DocumentHeader or OrganizationChartRecordId.Formula
                or OrganizationChartRecordId.NumericValue or OrganizationChartRecordId.NumberFormat
                or OrganizationChartRecordId.FieldFlags or OrganizationChartRecordId.Link or OrganizationChartRecordId.LinkLength
                or >= OrganizationChartRecordId.BackgroundKey and <= OrganizationChartRecordId.BackgroundLength
                or OrganizationChartRecordId.ReportsData or OrganizationChartRecordId.ReportsLength
                or OrganizationChartRecordId.ReportsSection
                or OrganizationChartRecordId.EmbeddedDocumentData or OrganizationChartRecordId.BackgroundsSection
                or OrganizationChartRecordId.BackgroundSection or OrganizationChartRecordId.EmbeddedDocumentSection
                or >= (OrganizationChartRecordId)0x1000 and <= (OrganizationChartRecordId)0x13E7
                or >= (OrganizationChartRecordId)0x2000 and <= (OrganizationChartRecordId)0x23E7);
            foreach (var node in nodes)
            {
                if (node.Children is { } children)
                {
                    Drop(children);
                }
            }
        }

        // The open selects the drawing object it read last, and no other: the last shape, or with none the last connector.
        // The selection's value is its place among the connectors and shapes together (docs/format/records/0x0088-selected.md).
        private void SelectLastDrawing()
        {
            var shapes = _canvas == null ? null : RecordNode.Find(_canvas.Children!, OrganizationChartRecordId.ShapesSection);
            var connectors = _canvas == null ? null : RecordNode.Find(_canvas.Children!, OrganizationChartRecordId.ConnectorsSection);
            shapes?.Children!.RemoveAll(static n => n.Id == OrganizationChartRecordId.Selected);
            connectors?.Children!.RemoveAll(static n => n.Id == OrganizationChartRecordId.Selected);
            int shapeCount = shapes?.Children!.Count(static n => n.Id == OrganizationChartRecordId.Shape) ?? 0;
            int connectorCount = connectors?.Children!.Count(static n => n.Id == OrganizationChartRecordId.Connector) ?? 0;
            if (shapeCount + connectorCount > 0)
            {
                (shapeCount > 0 ? shapes! : connectors!).Children!.Add(U16Node(OrganizationChartRecordId.Selected, shapeCount + connectorCount - 1));
            }
        }

        // docs/format/versions.md#opening-a-chart-from-another-edition: the chart-wide settings.
        private void ConvertHeader()
        {
            if (First(_global, OrganizationChartRecordId.GlobalInfo) is { } info)
            {
                // Branch markers, page breaks and the flag after them are cleared; the default styles become 0 and 25.
                info.SetU16(2, 0);
                info.SetU16(4, 0);
                info.SetU16(6, 0);
                info.SetU16(14, 0);
                info.SetU16(18, 25);
            }

            if (First(_canvas, OrganizationChartRecordId.BodyInfo) is { } body)
            {
                if (body.U32(20) != DefaultGap)
                {
                    Changes |= OtherEditionChanges.Spacing;
                }

                body.SetU32(20, DefaultGap);
                body.SetU32(24, 0);
                body.SetU32(28, 0);
            }

            if (First(_canvas, OrganizationChartRecordId.PageSetup) is { } setup)
            {
                setup.SetU16(8, 0);
                setup.SetU16(10, 1);
            }

            // Fitting to pages is turned off (the document's +0x2A becomes 3). The open has already fitted the chart, so
            // the program keeps the margins and scale it fitted with: the layout finds them (ChartLayout.Compute).
            if (First(_canvas, OrganizationChartRecordId.FitToPages) is { } fit)
            {
                fit.SetU16(2, 0);
            }

            if (First(_canvas, OrganizationChartRecordId.StartGroupStyle) is { } start)
            {
                start.SetU16(0, ReplaceStyle(start.U16(0)));
            }
        }

        // 0x49A5CB: title parts other than 1 lose their text; part 1 keeps it, and loses its underline.
        private void ConvertTitle()
        {
            if (_title == null)
            {
                return;
            }

            foreach (var part in Parts(_title, OrganizationChartRecordId.TitlePartIndex))
            {
                if (part[0].Id != OrganizationChartRecordId.TitlePartIndex)
                {
                    continue;
                }

                if (part[0].U16(0) == 1)
                {
                    foreach (var styles in part)
                    {
                        if (styles.Id == OrganizationChartRecordId.TextStyleSection)
                        {
                            ClearUnderline(styles);
                        }
                    }
                }
                else if (HasText(part))
                {
                    part.Find(static n => n.Id == OrganizationChartRecordId.Text)!.Payload = [0];
                    Changes |= OtherEditionChanges.Titles;
                }
            }
        }

        // A drawn text box's text loses its underline.
        private void ConvertShapes()
        {
            if (_canvas == null || RecordNode.Find(_canvas.Children!, OrganizationChartRecordId.ShapesSection) is not { } shapes)
            {
                return;
            }

            foreach (var node in shapes.Children!)
            {
                if (node.Id == OrganizationChartRecordId.TextStyleSection)
                {
                    ClearUnderline(node);
                }
            }
        }

        private void ClearUnderline(RecordNode styles)
        {
            foreach (var style in styles.Children!)
            {
                if (style.Id == OrganizationChartRecordId.TextStyle && style.U16(0) == 1 && (style.U32(2) & 4) != 0)
                {
                    style.SetU32(2, style.U32(2) & ~4);
                    Changes |= OtherEditionChanges.TextStyle;
                }
            }
        }

        // 0x49A274: the groups below a box whose branch is hidden are deleted, and the flag cleared.
        private void ExcludeHiddenBranches()
        {
            foreach (var group in _groups.ToArray())
            {
                if (!_groups.Contains(group))
                {
                    continue;
                }

                foreach (var box in group.Boxes)
                {
                    if (box.Box.U16(8) == 0)
                    {
                        continue;
                    }

                    box.Box.SetU16(8, 0);
                    Changes |= OtherEditionChanges.HiddenBranches;
                    foreach (var below in GroupsBelow(group, box))
                    {
                        RemoveBranch(below);
                    }
                }
            }
        }

        private List<GroupItem> GroupsBelow(GroupItem group, BoxItem box) =>
            _groups.FindAll(g => g.ParentId == group.Id && g.ParentBox == box.Number && g != group);

        private void RemoveBranch(GroupItem group)
        {
            _groups.Remove(group);
            foreach (var below in _groups.FindAll(g => g.ParentId == group.Id && g != group))
            {
                RemoveBranch(below);
            }
        }

        // The field definitions, by index: their kind and label node.
        private readonly SortedDictionary<int, int> _kinds = new();

        /// <summary>The fields the four may come from: defined, and not pictures (0x49A861).</summary>
        private bool[] ReadFieldDefinitions()
        {
            var valid = new bool[30];
            if (RecordNode.Find(_global?.Children ?? [], OrganizationChartRecordId.BoxTextPartsSection) is not { } definitions)
            {
                return valid;
            }

            int index = -1;
            foreach (var node in definitions.Children!)
            {
                switch (node.Id)
                {
                    case OrganizationChartRecordId.BoxTextPartIndex:
                        index = node.U16(0);
                        break;
                    case OrganizationChartRecordId.BoxTextPartType when index is >= 0 and < 30:
                        int kind = node.U16(0);
                        if (kind == 3)
                        {
                            // The reader makes amount fields text fields, for every file.
                            kind = 2;
                            Changes |= OtherEditionChanges.AmountFields;
                        }

                        _kinds[index] = kind;
                        valid[index] = kind != 4;
                        if (kind == 4)
                        {
                            Changes |= OtherEditionChanges.Pictures;
                        }

                        break;
                }
            }

            return valid;
        }

        // docs/format/versions.md#the-four-fields-kept (0x4997F1).
        private void PickFields(bool[] valid)
        {
            void Take(Template? template, bool markers)
            {
                if (template == null)
                {
                    return;
                }

                int first = markers ? template.FirstMarkerLine : 0;
                int end = markers && template.SecondMarkerLine >= 0 ? template.SecondMarkerLine : template.LineCount;
                foreach (var (field, line) in template.Fields)
                {
                    if (line >= first && line < end && _picks.Count < 4 && valid[field] && !_picks.Contains(field))
                    {
                        _picks.Add(field);
                    }
                }
            }

            Take(TopTemplate(), markers: true);
            foreach (var template in _templates)
            {
                Take(template, markers: true);
            }

            foreach (var template in _templates)
            {
                Take(template, markers: false);
            }

            // 0x4999DF: new fields take the lowest numbers not picked.
            for (int n = 0; _picks.Count < 4; n++)
            {
                if (!_picks.Contains(n))
                {
                    _picks.Add(n);
                }
            }

            // The saved chart numbers the four in the order of their numbers.
            var sorted = _picks.OrderBy(static p => p).ToList();
            for (int p = 0; p < 4; p++)
            {
                _finalIndex[p] = sorted.IndexOf(_picks[p]);
                _pickAt[_finalIndex[p]] = p;
            }
        }

        /// <summary>The first box of the root group.</summary>
        private BoxItem? TopBox()
        {
            int rootId = First(_canvas, OrganizationChartRecordId.RootGroup)?.U16(0) ?? -1;
            var root = _groups.Find(g => g.Id == rootId) ?? (_groups.Count > 0 ? _groups[0] : null);
            return root?.Boxes.Count > 0 ? root.Boxes[0] : null;
        }

        private Template? TopTemplate() => TopBox() is { } box ? TemplateOf(box) : null;

        private Template? TemplateOf(BoxItem box)
        {
            int id = box.Box.U16(32);
            return _templates.Find(t => t.Id == id);
        }

        // 0x499E67: a box keeps only the text objects of the fields its own template places; the others are made anew.
        // A box whose template isn't found keeps them all.
        private readonly HashSet<(BoxItem, int)> _reset = new();

        private void EmptyFieldsNotShown()
        {
            foreach (var group in _groups)
            {
                foreach (var box in group.Boxes)
                {
                    if (box.IsSilent || TemplateOf(box) is not { } template)
                    {
                        continue;
                    }

                    for (int field = 0; field < 30; field++)
                    {
                        if (!template.Places(field))
                        {
                            _reset.Add((box, field));
                        }
                    }
                }
            }
        }

        // The canvas's default text style at the start of a text: what a text's properties are unless it sets them.
        private readonly Dictionary<int, int> _defaultStyle = new();

        private void ReadDefaultStyle()
        {
            if (First(_canvas, OrganizationChartRecordId.TextStyleSection) is not { } styles)
            {
                return;
            }

            foreach (var style in styles.Children!)
            {
                if (style.Id == OrganizationChartRecordId.TextStyle && style.U16(6) == 0)
                {
                    _defaultStyle[style.U16(0)] = style.U32(2);
                }
            }
        }

        /// <summary>A text's fields, each from its index record: the box's <c>0x0011</c> or the title's <c>0x0026</c>.</summary>
        private static List<List<RecordNode>> Parts(RecordNode text, OrganizationChartRecordId index)
        {
            var parts = new List<List<RecordNode>>();
            foreach (var node in text.Children!)
            {
                if (node.Id == index || parts.Count == 0)
                {
                    parts.Add([]);
                }

                parts[parts.Count - 1].Add(node);
            }

            return parts;
        }

        // 0x49AA08: every box's text objects. Labels, wrapping, name formats and underline go, a wrapping field is cut at
        // its first carriage return, and the fields not kept are cleared. Each box ends with the four, in order.
        private void ConvertTexts()
        {
            ReadDefaultStyle();
            _arial = FontIndex("Arial");
            foreach (var group in _groups)
            {
                foreach (var box in group.Boxes)
                {
                    if (box.IsSilent)
                    {
                        continue; // a silent position holds no text
                    }

                    // A text made anew in a text list (style 5, once replaced) is aligned 2, elsewhere 1 (centred).
                    int alignment = ReplaceStyle(BoxStyle(group, box)) == 5 ? 2 : 1;

                    var kept = new List<RecordNode>[4];
                    var text = box.Text;
                    if (text != null)
                    {
                        foreach (var part in Parts(text, OrganizationChartRecordId.BoxTextPartIndex))
                        {
                            if (part[0].Id != OrganizationChartRecordId.BoxTextPartIndex)
                            {
                                continue;
                            }

                            int field = part[0].U16(0);
                            int pick = _picks.IndexOf(field);
                            if (_reset.Contains((box, field)))
                            {
                                continue;
                            }

                            if (pick < 0)
                            {
                                if (HasText(part))
                                {
                                    Changes |= OtherEditionChanges.Fields;
                                }

                                continue;
                            }

                            ConvertField(part);
                            part[0].SetU16(0, _finalIndex[pick]);
                            kept[_finalIndex[pick]] = part;
                        }
                    }
                    else
                    {
                        text = new RecordNode(OrganizationChartRecordId.BoxTextPartsSection, Array.Empty<byte>(), []);
                        box.Nodes.Insert(TextSectionPlace(box), text);
                    }

                    text.Children!.Clear();
                    for (int i = 0; i < 4; i++)
                    {
                        text.Children.AddRange(kept[i] ?? NewText(i, alignment));
                    }
                }
            }
        }

        /// <summary>Where a box's text section goes: after its own records, before its sections that follow.</summary>
        private static int TextSectionPlace(BoxItem box)
        {
            int at = box.Nodes.Count;
            while (at > 1 && box.Nodes[at - 1].IsSection)
            {
                at--;
            }

            return at;
        }

        // The text the conversion gives a field it makes: empty, unwrapped, black 14 point Arial, with the alignment its
        // group gives it (0x49A311).
        private int _arial;

        private static readonly int[] s_styleOrder = [6, 8, 7, 5, 2, 9, 0x0E, 0x0A, 0x0B, 0x0C, 0x0D, 1, 3];

        private List<RecordNode> NewText(int field, int alignment)
        {
            var values = new Dictionary<int, int>
            {
                [6] = 0, [8] = 0, [7] = alignment, [5] = 0, [2] = _arial, [9] = 14,
                [0x0E] = 0, [0x0A] = 0, [0x0B] = 0xFFFFFF, [0x0C] = 0, [0x0D] = 0, [1] = 0, [3] = 0,
            };
            bool fill = false;
            foreach (int p in (int[])[0x0E, 0x0A, 0x0B, 0x0C, 0x0D])
            {
                fill |= !_defaultStyle.TryGetValue(p, out int d) || d != values[p];
            }

            var styles = new RecordNode(OrganizationChartRecordId.TextStyleSection, Array.Empty<byte>(), []);
            foreach (int property in s_styleOrder)
            {
                bool isFill = property is >= 0x0A and <= 0x0E;
                bool differs = !_defaultStyle.TryGetValue(property, out int d) || d != values[property];
                if (property is 6 or 7 || (isFill ? fill : differs))
                {
                    styles.Children!.Add(Style(property, values[property]));
                }
            }

            return [U16Node(OrganizationChartRecordId.BoxTextPartIndex, field), new RecordNode(OrganizationChartRecordId.Text, [0]), styles];
        }

        private static RecordNode Style(int property, int value)
        {
            var record = new RecordNode(OrganizationChartRecordId.TextStyle, new byte[8]);
            record.SetU16(0, property);
            record.SetU32(2, value);
            return record;
        }

        /// <summary>The index of the first font of that name, adding it to the font table if there is none.</summary>
        private int FontIndex(string name)
        {
            if (_canvas == null || RecordNode.Find(_canvas.Children!, OrganizationChartRecordId.FontSection) is not { } fonts)
            {
                return 0;
            }

            int next = 0;
            bool indexes = false;
            foreach (var node in fonts.Children!)
            {
                if (node.Id == OrganizationChartRecordId.FontIndex)
                {
                    indexes = true;
                }

                if (node.Id != OrganizationChartRecordId.FontName)
                {
                    continue;
                }

                int index = node.U16(0);
                next = Math.Max(next, index + 1);
                int end = Array.IndexOf(node.Payload, (byte)0, 2);
                string font = s_ansi.GetString(node.Payload, 2, (end < 0 ? node.Payload.Length : end) - 2);
                if (string.Equals(font, name, StringComparison.OrdinalIgnoreCase))
                {
                    return index;
                }
            }

            if (indexes)
            {
                fonts.Children.Add(new RecordNode(OrganizationChartRecordId.FontIndex, [(byte)next, (byte)(next >> 8), 0, 0]));
            }

            var payload = new byte[2 + name.Length + 1];
            payload[0] = (byte)next;
            payload[1] = (byte)(next >> 8);
            s_ansi.GetBytes(name, 0, name.Length, payload, 2);
            fonts.Children.Add(new RecordNode(OrganizationChartRecordId.FontName, payload));
            return next;
        }

        /// <summary>The value of a property at the start of a field: its own, else the canvas default.</summary>
        private (RecordNode? Node, int Value) Property(List<RecordNode> part, int property)
        {
            foreach (var styles in part)
            {
                if (styles.Id != OrganizationChartRecordId.TextStyleSection)
                {
                    continue;
                }

                foreach (var style in styles.Children!)
                {
                    if (style.Id == OrganizationChartRecordId.TextStyle && style.U16(0) == property && style.U16(6) == 0)
                    {
                        return (style, style.U32(2));
                    }
                }
            }

            return (null, _defaultStyle.TryGetValue(property, out int value) ? value : 0);
        }

        /// <summary>Sets a property at the start of a field, adding the record (and a style section) if it has none.</summary>
        private static void SetProperty(List<RecordNode> part, RecordNode? node, int property, int value)
        {
            if (node != null)
            {
                node.SetU32(2, value);
                return;
            }

            var styles = part.Find(static n => n.Id == OrganizationChartRecordId.TextStyleSection);
            if (styles == null)
            {
                styles = new RecordNode(OrganizationChartRecordId.TextStyleSection, Array.Empty<byte>(), []);
                part.Add(styles);
            }

            // In the order the program writes a text's properties.
            int rank = Array.IndexOf(s_styleOrder, property);
            int at = styles.Children!.FindIndex(s => s.Id == OrganizationChartRecordId.TextStyle
                                                     && (s.U16(6) > 0 || Array.IndexOf(s_styleOrder, s.U16(0)) > rank));
            styles.Children.Insert(at < 0 ? styles.Children.Count : at, Style(property, value));
        }

        private void ConvertField(List<RecordNode> part)
        {
            var (labels, label) = Property(part, 5);
            if (label != 0)
            {
                SetProperty(part, labels, 5, 0);
                Changes |= OtherEditionChanges.FieldLabels;
            }

            var (formats, format) = Property(part, 8);
            if (format != 0)
            {
                SetProperty(part, formats, 8, 0);
                Changes |= OtherEditionChanges.NameFormats;
            }

            var (fontStyles, fontStyle) = Property(part, 1);
            if ((fontStyle & 4) != 0)
            {
                SetProperty(part, fontStyles, 1, fontStyle & ~4);
                Changes |= OtherEditionChanges.TextStyle;
            }

            foreach (var styles in part)
            {
                if (styles.Id == OrganizationChartRecordId.TextStyleSection)
                {
                    ClearUnderline(styles);
                }
            }

            var (wraps, wrap) = Property(part, 6);
            if (wrap == 0)
            {
                return;
            }

            SetProperty(part, wraps, 6, 0);
            Changes |= OtherEditionChanges.Unwrap;

            // A wrapping field is cut at its first carriage return, with the runs past it.
            var textNode = part.Find(static n => n.Id == OrganizationChartRecordId.Text);
            if (textNode == null)
            {
                return;
            }

            int length = Array.IndexOf(textNode.Payload, (byte)0);
            length = length < 0 ? textNode.Payload.Length : length;
            int cr = Array.IndexOf(textNode.Payload, (byte)13, 0, length);
            if (cr < 0)
            {
                return;
            }

            var cut = new byte[cr + 1];
            Buffer.BlockCopy(textNode.Payload, 0, cut, 0, cr);
            textNode.Payload = cut;
            Changes |= OtherEditionChanges.TextAfterReturn;
            foreach (var styles in part)
            {
                styles.Children?.RemoveAll(s => s.Id == OrganizationChartRecordId.TextStyle && s.U16(6) > 0 && s.U16(6) >= cr);
            }
        }

        private static bool HasText(List<RecordNode>? part) =>
            part?.Find(static n => n.Id == OrganizationChartRecordId.Text) is { } text && text.Payload.Length > 0 && text.Payload[0] != 0;

        // The groups: styles replaced, spacing reset, every box's size reset and its template the one its text needs.
        private void ConvertGroups()
        {
            var canvasLayout = First(_canvas, OrganizationChartRecordId.BoxLayout);
            int width = canvasLayout?.U16(6) ?? DefaultWidth, height = canvasLayout?.U16(8) ?? DefaultHeight;
            var canvasSpacing = canvasLayout != null ? Spacing(canvasLayout) : (DefaultGap, DefaultGap, DefaultGap, DefaultStackGap);
            if (canvasLayout != null)
            {
                SetDefaults(canvasLayout, DefaultWidth, DefaultHeight);
            }

            foreach (var group in _groups)
            {
                if (group.Layout is { } layout)
                {
                    foreach (int offset in (int[])[12, 14])
                    {
                        int style = layout.U16(offset), replaced = ReplaceStyle(style);
                        if (replaced != style)
                        {
                            layout.SetU16(offset, replaced);
                            Changes |= OtherEditionChanges.ChartStyles;
                        }
                    }
                }

                // The group's spacing as the conversion checks it (0x49B1F1): the last box's own record, else the canvas's.
                var spacing = canvasSpacing;
                var last = group.Boxes.LastOrDefault(static b => b.Layout != null)?.Layout;
                if (last != null)
                {
                    spacing = Spacing(last);
                }

                bool reset = spacing != (DefaultGap, DefaultGap, DefaultGap, DefaultStackGap);
                if (reset)
                {
                    Changes |= OtherEditionChanges.Spacing;
                }

                // A reset (0x42A1AF) leaves the separate stacking gap of styles 5 and 6 (internal 13 and 14) at 0, so the
                // boxes laid out in either keep a record that says so
                // (docs/format/versions.md#opening-a-chart-from-another-edition).

                foreach (var box in group.Boxes)
                {
                    var own = box.Layout;
                    int w = own?.U16(6) ?? width, h = own?.U16(8) ?? height;
                    if (box.IsSilent)
                    {
                        // A silent position keeps its size.
                        if (w != DefaultWidth || h != DefaultHeight)
                        {
                            own ??= InsertLayout(box);
                            SetDefaults(own, w, h);
                        }
                        else if (own != null)
                        {
                            box.Nodes.Remove(own);
                        }

                        box.Box.SetU16(32, 0);
                        continue;
                    }

                    if (w != DefaultWidth || h != DefaultHeight || box.Box.U16(10) == 0 || box.Box.U16(12) == 0)
                    {
                        Changes |= OtherEditionChanges.BoxSizes;
                    }

                    if (reset && BoxStyle(group, box) is 5 or 6)
                    {
                        own ??= InsertLayout(box);
                        SetDefaults(own, DefaultWidth, DefaultHeight);
                        own.SetU16(16, 0);
                    }
                    else if (own != null)
                    {
                        box.Nodes.Remove(own);
                    }

                    box.Box.SetU16(10, 1);
                    box.Box.SetU16(12, 1);
                    box.Box.SetU16(32, MaskOf(box));
                }
            }
        }

        /// <summary>The style a box is laid out in: its group's assistant style for an assistant, else the group's.</summary>
        private static int BoxStyle(GroupItem group, BoxItem box) =>
            group.Layout is { } layout ? layout.U16(box.Box.U16(2) == 2 ? 14 : 12) : 0;

        /// <summary>Adds a box layout record after the box's own records that precede it.</summary>
        private static RecordNode InsertLayout(BoxItem box)
        {
            var own = new RecordNode(OrganizationChartRecordId.BoxLayout, new byte[20]);
            own.SetU16(0, 20);
            int at = box.Nodes.IndexOf(box.Box) + 1;
            while (at < box.Nodes.Count && box.Nodes[at].Id is OrganizationChartRecordId.Border or OrganizationChartRecordId.Shadow)
            {
                at++;
            }

            box.Nodes.Insert(at, own);
            return own;
        }

        private static (int, int, int, int) Spacing(RecordNode layout) =>
            (layout.U16(10), layout.U16(12), layout.U16(14), layout.U16(16));

        private static void SetDefaults(RecordNode layout, int width, int height)
        {
            layout.SetU16(6, width);
            layout.SetU16(8, height);
            layout.SetU16(10, DefaultGap);
            layout.SetU16(12, DefaultGap);
            layout.SetU16(14, DefaultGap);
            layout.SetU16(16, DefaultStackGap);
            layout.SetU16(18, DefaultGap);
        }

        // The box's template after the conversion: the kept fields it has text in, as bits in pick order, or 1 for none.
        private int MaskOf(BoxItem box)
        {
            int mask = 0;
            if (box.Text is { } text)
            {
                int index = -1;
                foreach (var node in text.Children!)
                {
                    if (node.Id == OrganizationChartRecordId.BoxTextPartIndex)
                    {
                        index = node.U16(0);
                    }
                    else if (node.Id == OrganizationChartRecordId.Text && node.Payload.Length > 0 && node.Payload[0] != 0 && index is >= 0 and < 4)
                    {
                        mask |= 1 << _pickAt[index];
                    }
                }
            }

            return mask == 0 ? 1 : mask;
        }

        // 0x4999DF: template 0 shows the four in pick order; every box's template is one of its fields'.
        private void WriteTemplates()
        {
            var template0 = TemplatePayload(0);
            foreach (var template in _templates)
            {
                if (template.HasLines)
                {
                    Changes |= OtherEditionChanges.LinesInBoxes;
                }

                if (!SameArrangement(template))
                {
                    Changes |= OtherEditionChanges.FieldArrangement;
                }
            }

            if (_canvas == null)
            {
                return;
            }

            var masks = new SortedSet<int>();
            foreach (var group in _groups)
            {
                foreach (var box in group.Boxes)
                {
                    if (!box.IsSilent)
                    {
                        masks.Add(box.Box.U16(32));
                    }
                }
            }

            if (RecordNode.Find(_canvas.Children!, OrganizationChartRecordId.BoxTemplateSection) is { } section)
            {
                section.Children!.Clear();
                section.Children.Add(new RecordNode(OrganizationChartRecordId.BoxTemplate, template0));
                foreach (int mask in masks)
                {
                    section.Children.Add(new RecordNode(OrganizationChartRecordId.BoxTemplate, TemplatePayload(mask)));
                }
            }

            // The canvas's template, the one a new box takes: the top box's. 🟡
            var top = TopBox();
            int canvasMask = top != null && !top.IsSilent ? top.Box.U16(32) : 1;
            foreach (var node in _canvas.Children!)
            {
                if (node.Id == OrganizationChartRecordId.BoxTemplate)
                {
                    node.Payload = TemplatePayload(canvasMask);
                }
            }
        }

        /// <summary>
        /// Whether a template shows a beginning of the new template 0 (0x498F00): its first marker on the same line, no more
        /// lines or fields, each line holding one field, and its fields the first picks in order.
        /// </summary>
        private bool SameArrangement(Template template)
        {
            int entries = template.Entries.Count;
            if (template.FirstMarkerLine != 0 || entries > 4 || template.LineCount > 4)
            {
                return false;
            }

            int second = template.SecondMarkerLine >= 0 ? template.SecondMarkerLine : template.LineCount;
            if (Math.Min(second, entries) != Math.Min(4, entries))
            {
                return false;
            }

            for (int i = 0; i < entries; i++)
            {
                if (template.Entries[i] != (_picks[i], i))
                {
                    return false;
                }
            }

            return template.LineCount == entries;
        }

        private byte[] TemplatePayload(int id)
        {
            int fields = id == 0 ? 0xF : id;
            var payload = new List<byte>(24);
            payload.Add((byte)id);
            payload.Add((byte)(id >> 8));
            for (int i = 0; i < 4; i++)
            {
                payload.Add(8);
                payload.Add(0);
            }

            payload.Add(4);
            for (int p = 0; p < 4; p++)
            {
                if ((fields & (1 << p)) != 0)
                {
                    payload.Add(1);
                    payload.Add((byte)_finalIndex[p]);
                    payload.Add(6);
                }
            }

            payload.Add(0);
            return payload.ToArray();
        }

        // The global definitions: the four kept, numbered by their numbers, named in pick order, all text fields.
        private void WriteFieldDefinitions()
        {
            if (_global == null)
            {
                return;
            }

            if (First(_global, OrganizationChartRecordId.BoxTextPartCount) is { } count)
            {
                count.SetU16(0, 4);
            }

            if (RecordNode.Find(_global.Children!, OrganizationChartRecordId.BoxTextPartsSection) is not { } definitions)
            {
                return;
            }

            definitions.Children!.Clear();
            for (int i = 0; i < 4; i++)
            {
                definitions.Children.Add(U16Node(OrganizationChartRecordId.BoxTextPartIndex, i));
                definitions.Children.Add(U16Node(OrganizationChartRecordId.BoxTextPartType, 2));
                var name = ImportWriter.KeptNames[_pickAt[i]];
                var bytes = new byte[name.Length + 1];
                s_ansi.GetBytes(name, 0, name.Length, bytes, 0);
                definitions.Children.Add(new RecordNode(OrganizationChartRecordId.Text, bytes));
            }
        }

        private static RecordNode U16Node(OrganizationChartRecordId id, int value) =>
            new(id, [(byte)value, (byte)(value >> 8)]);

        // A group as the pass that takes out hidden boxes sees it: its boxes without its silent position, and the records
        // of each of its line segments after the first.
        private sealed class PassGroup(GroupItem item) : HiddenPassGroup<BoxItem, PassGroup>
        {
            public GroupItem Item { get; } = item;

            public BoxItem? Silent { get; set; }

            /// <summary>Whether the group is of co-managers: its silent position is in memory only, never written.</summary>
            public bool CoManagers { get; set; }

            public List<object?>? ReadLines { get; set; }

            public List<RecordNode> Stem { get; } = [];

            public List<PassGroup> Children { get; } = [];
        }

        // docs/format/versions.md#opening-a-chart-from-another-edition: the hidden boxes are taken out as the .ORG import
        // takes them out (0x40D3EA, 0x40C548; docs/format/org.md#hidden-boxes), their subordinates in their place and the
        // groups' line segments moved with them. The boxes are then numbered again, depth first.
        private void ExcludeHiddenBoxes()
        {
            // Boxes below hidden branches are already gone; their connectors go with the hidden boxes'.
            if (_groups.Exists(static g => g.Boxes.Exists(static b => !b.IsSilent && b.IsHidden)))
            {
                Changes |= OtherEditionChanges.HiddenBoxes;
            }
            else if ((Changes & OtherEditionChanges.HiddenBranches) == 0)
            {
                return;
            }

            var groups = new List<PassGroup>(_groups.Count);
            var byId = new Dictionary<int, PassGroup>();
            foreach (var item in _groups)
            {
                var group = new PassGroup(item) { Id = item.Id, Style = item.Layout?.U16(12) ?? 0 };
                foreach (var box in item.Boxes)
                {
                    if (box.IsSilent)
                    {
                        group.Silent = box;
                    }
                    else
                    {
                        group.Boxes.Add(box);
                    }
                }

                // A co-manager group ends with a silent position too, which the file leaves out (0x0041 offset 16), but
                // the pass takes it as an ordinary group.
                group.CoManagers = item.Record.Payload.Length > 16 && item.Record.Payload[16] != 0;
                group.IsAssistantGroup = group.Silent != null;
                ReadSegments(group);
                groups.Add(group);
                byId[item.Id] = group;
            }

            PassGroup? root = groups.Count > 0 ? groups[0] : null;
            foreach (var group in groups)
            {
                if (group == root || !byId.TryGetValue(group.Item.ParentId, out var parent))
                {
                    continue;
                }

                // A group below co-managers is written with their first box as its parent.
                int number = group.Item.ParentBox;
                if (parent.Silent?.Number == number || parent.CoManagers && parent.Boxes.Count > 0 && parent.Boxes[0].Number == number)
                {
                    group.FromSilent = parent;
                }
                else
                {
                    group.ParentBox = parent.Boxes.Find(b => b.Number == number);
                }

                var above = group;
                while (above.ParentBox == null && above.FromSilent != null)
                {
                    above = above.FromSilent;
                }

                foreach (var box in group.Boxes)
                {
                    box.Manager = above.ParentBox;
                    above.ParentBox?.Children.Add(box);
                }
            }

            var oldPlaces = new Dictionary<BoxItem, (int Number, int Group)>();
            foreach (var group in groups)
            {
                foreach (var box in group.Item.Boxes)
                {
                    oldPlaces[box] = (box.Number, group.Id);
                }
            }

            HiddenBoxPass<BoxItem, PassGroup>.Run(groups, root, root?.Boxes ?? [], topGroup: true, static (aborted, before) => new InvalidDataException(
                $"The program refuses this chart: taking out the hidden boxes stops at box {aborted.Number}, after the hidden box {before.Number}."));

            // Co-managers that joined another group are ordinary boxes there.
            foreach (var group in groups)
            {
                if (!group.CoManagers)
                {
                    foreach (var box in group.Boxes)
                    {
                        if (box.Box.U16(2) == 1)
                        {
                            box.Box.SetU16(2, 0);
                        }
                    }
                }
            }

            // A hidden top box's subordinates can take the top group's place.
            root = groups.Find(static g => g.ParentBox == null && g.FromSilent == null);

            // Link the groups again, a group's subordinate groups following its boxes and the one below its silent
            // position last, and write them depth first.
            var groupOf = new Dictionary<BoxItem, PassGroup>();
            foreach (var group in groups)
            {
                foreach (var box in group.Boxes)
                {
                    groupOf[box] = group;
                }
            }

            foreach (var group in groups)
            {
                if (group == root)
                {
                    continue;
                }

                var parent = group.FromSilent ?? groupOf[group.ParentBox!];
                parent.Children.Add(group);
            }

            _groups.Clear();
            var places = new Dictionary<(int Number, int Group), (int Number, int Group)>();
            int count = 0, selected = 0;
            if (root != null)
            {
                Write(root, -1, 0);
            }

            void Write(PassGroup group, int parentId, int parentBox)
            {
                var item = group.Item;
                item.Boxes.Clear();
                item.Boxes.AddRange(group.Boxes);
                foreach (var box in group.Boxes)
                {
                    box.Nodes[0].SetU16(0, ++count);
                }

                // A silent position is numbered after the boxes, a co-managers' too, though it isn't written.
                int silentNumber = 0;
                if (group.Silent is { } silent)
                {
                    item.Boxes.Add(silent);
                    silent.Nodes[0].SetU16(0, silentNumber = ++count);
                }
                else if (group.CoManagers)
                {
                    silentNumber = ++count;
                }

                foreach (var box in item.Boxes)
                {
                    places[oldPlaces[box]] = (box.Number, group.Id);
                }

                item.Record.SetU16(6, parentId);
                item.Record.SetU16(8, parentBox);
                item.Record.SetU16(10, item.Boxes.Count);
                selected += item.Boxes.Count(static b => b.Nodes.Exists(static n => n.Id == OrganizationChartRecordId.Selected));
                item.Record.SetU16(12, group.Silent != null ? item.Boxes.Count : 0);
                WriteSegments(group);
                _groups.Add(item);

                foreach (var child in group.Children.OrderBy(Place))
                {
                    // Below a silent position the file doesn't hold, a group's parent is the group's first box.
                    int from = child.FromSilent == null ? child.ParentBox!.Number : group.Silent == null ? group.Boxes[0].Number : silentNumber;
                    Write(child, group.Id, from);
                }

                int Place(PassGroup child) => child.FromSilent != null ? int.MaxValue : group.Boxes.IndexOf(child.ParentBox!);
            }

            // docs/format/records/0x0020-page-info.md: every box numbered, a co-managers' silent position too.
            if (_canvas != null && FindRecord(_nodes, OrganizationChartRecordId.BodyInfo) is { } body)
            {
                body.SetU16(2, count);
            }

            // docs/format/records/0x0ffd-global-info.md: the selected boxes left.
            if (First(_global, OrganizationChartRecordId.GlobalInfo) is { } info)
            {
                info.SetU16(24, selected);
            }

            MoveConnectors(places);
        }

        // A group's lines section, by segment: the records that name each one (docs/format/structure.md#the-lines-section).
        private static void ReadSegments(PassGroup group)
        {
            int total = group.Item.Layout?.U16(10) ?? 0;
            var lines = new List<object?>(new object?[Math.Max(0, total - 1)]);
            if (First(group.Item, OrganizationChartRecordId.LinesSection) is { } section)
            {
                foreach (var node in section.Children!)
                {
                    int segment = SegmentOf(node);
                    if (segment == 0)
                    {
                        group.Stem.Add(node);
                    }
                    else if (segment > 0 && segment < total)
                    {
                        if (lines[segment - 1] is not List<RecordNode> records)
                        {
                            lines[segment - 1] = records = [];
                        }

                        records.Add(node);
                    }
                }
            }

            group.LineBoxes = group.ReadLines = lines;
        }

        // A group whose segments moved writes them at their new places, and as many as it now has. Its segments are
        // no longer selected.
        private static void WriteSegments(PassGroup group)
        {
            if (ReferenceEquals(group.LineBoxes, group.ReadLines) || group.LineBoxes is not { } lines)
            {
                return;
            }

            group.Item.Layout?.SetU16(10, lines.Count + 1);
            if (First(group.Item, OrganizationChartRecordId.LinesSection) is not { } section)
            {
                return;
            }

            // A move can leave one segment's line in two places, each with its own copy.
            section.Children!.Clear();
            section.Children.AddRange(group.Stem.Where(static n => n.Id != OrganizationChartRecordId.Selected));
            var written = new HashSet<RecordNode>();
            for (int i = 0; i < lines.Count; i++)
            {
                if (lines[i] is List<RecordNode> records)
                {
                    foreach (var record in records)
                    {
                        if (record.Id == OrganizationChartRecordId.Selected)
                        {
                            continue;
                        }

                        var node = written.Add(record) ? record : new RecordNode(record.Id, (byte[])record.Payload.Clone());
                        SetSegment(node, i + 1);
                        section.Children.Add(node);
                    }
                }
            }
        }

        private static int SegmentOf(RecordNode node) => node.Id switch
        {
            OrganizationChartRecordId.Line => node.U16(6),
            OrganizationChartRecordId.Arrow => node.U16(12),
            OrganizationChartRecordId.Selected => node.U16(0),
            _ => -1,
        };

        private static void SetSegment(RecordNode node, int segment)
        {
            switch (node.Id)
            {
                case OrganizationChartRecordId.Line:
                    node.SetU16(6, segment);
                    break;
                case OrganizationChartRecordId.Arrow:
                    node.SetU16(12, segment);
                    break;
                case OrganizationChartRecordId.Selected:
                    node.SetU16(0, segment);
                    break;
            }
        }

        private static RecordNode? First(GroupItem group, OrganizationChartRecordId id) => group.Nodes.Find(n => n.Id == id);

        // The first record with the id, searching depth first.
        private static RecordNode? FindRecord(List<RecordNode> nodes, OrganizationChartRecordId id)
        {
            foreach (var node in nodes)
            {
                if (node.Id == id)
                {
                    return node;
                }

                if (node.Children != null && FindRecord(node.Children, id) is { } found)
                {
                    return found;
                }
            }

            return null;
        }

        // Connectors follow their boxes to their new numbers and groups. A connector to a box taken out goes, with the
        // records that style it.
        private void MoveConnectors(Dictionary<(int Number, int Group), (int Number, int Group)> places)
        {
            if (RecordNode.Find(_nodes, OrganizationChartRecordId.ConnectorsSection) is not { } section)
            {
                return;
            }

            var kept = new List<RecordNode>(section.Children!.Count);
            bool keeping = true;
            foreach (var node in section.Children!)
            {
                if (node.Id == OrganizationChartRecordId.Connector)
                {
                    keeping = places.TryGetValue((node.U16(2), node.U16(4)), out var from) &
                              places.TryGetValue((node.U16(8), node.U16(10)), out var to);
                    if (keeping)
                    {
                        node.SetU16(2, from.Number);
                        node.SetU16(4, from.Group);
                        node.SetU16(8, to.Number);
                        node.SetU16(10, to.Group);
                    }
                }

                if (keeping)
                {
                    kept.Add(node);
                }
            }

            section.Children.Clear();
            section.Children.AddRange(kept);
        }
    }
}
