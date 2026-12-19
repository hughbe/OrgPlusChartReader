namespace OrgPlusChartReader.Rendering;

/// <summary>
/// A chart as the program holds it: the tree of groups and boxes, each box's text and styles, and the canvas
/// defaults, resolved from the file's records in one pass. Groups and boxes are kept in flat arrays and refer to
/// each other by index, so layout and drawing walk plain arrays.
/// </summary>
public sealed class Chart
{
    public ChartGroup[] Groups { get; }

    public ChartBox[] Boxes { get; }

    /// <summary>The index of the root group in <see cref="Groups"/>, or -1 for a chart with no boxes.</summary>
    public int RootGroup { get; }

    /// <summary>The canvas default box size and spacing (0x0054 in the canvas section).</summary>
    public BoxLayoutRecord DefaultLayout { get; }

    /// <summary>The canvas default border (0x0053 in the canvas section).</summary>
    public BorderRecord DefaultBorder { get; }

    /// <summary>The canvas default line (0x0056 in the canvas section), which every group's lines start from.</summary>
    public LineRecord? DefaultLine { get; }

    /// <summary>The canvas default text style (0x4010 in the canvas section).</summary>
    public TextStyle DefaultTextStyle { get; }

    /// <summary>The font table: face names by font index.</summary>
    public IReadOnlyDictionary<int, string> Fonts { get; }

    /// <summary>The box templates (label setups) by template id.</summary>
    public IReadOnlyDictionary<int, BoxTemplateRecord> Templates { get; }

    /// <summary>
    /// Whether another Org Plus edition wrote the file (<see cref="VersionBRecord.Writer"/> isn't
    /// <see cref="VersionBRecord.WriterId.MicrosoftOrganizationChart"/>). The program converts such a chart when it opens it,
    /// and the chart is what <see cref="OtherEditionConversion.ToOpx(OrganizationChart)"/> makes of it (docs/format/versions.md).
    /// </summary>
    public bool FromOtherEdition { get; }

    /// <summary>The file the chart was read from: for a chart from another edition, the file as the program converts it.</summary>
    public OrganizationChart File { get; private init; } = null!;

    /// <summary>
    /// For a chart from another edition, the chart as it was before the program converted it, whose pages the program
    /// settled first and keeps.
    /// </summary>
    internal Chart? Unconverted { get; private init; }

    /// <summary>
    /// The document's fields (<c>0x4008</c> in <c>0x4005</c>), as the program takes them when it reads them
    /// (docs/format/records/0x0010-0x0012-field-definitions.md#reading).
    /// </summary>
    public ChartFieldDefinition[] FieldDefinitions { get; private init; } = Array.Empty<ChartFieldDefinition>();

    public PageSetupRecord PageSetup { get; }

    /// <summary>
    /// The chart title's parts (0x4009), by part number: 0 to 2 the left, centre and right titles, 3 to 5 the
    /// footers. Microsoft's edition only shows part 1.
    /// </summary>
    public ChartField[] TitleParts { get; }

    /// <summary>The drawing shapes (<c>0x400E</c>): rectangles, text boxes, lines and pictures, in file order.</summary>
    public ChartShape[] Shapes { get; }

    /// <summary>The connectors between boxes (<c>0x4012</c>), each with both its ends' boxes found.</summary>
    public ChartConnector[] Connectors { get; }

    private Chart(ChartGroup[] groups, ChartBox[] boxes, int rootGroup, BoxLayoutRecord defaultLayout,
        BorderRecord defaultBorder, TextStyle defaultTextStyle, IReadOnlyDictionary<int, string> fonts,
        IReadOnlyDictionary<int, BoxTemplateRecord> templates, PageSetupRecord pageSetup, ChartField[] titleParts,
        LineRecord? defaultLine, ChartShape[] shapes, ChartConnector[] connectors, bool fromOtherEdition)
    {
        FromOtherEdition = fromOtherEdition;
        Connectors = connectors;
        Shapes = shapes;
        DefaultLine = defaultLine;
        TitleParts = titleParts;
        Groups = groups;
        Boxes = boxes;
        RootGroup = rootGroup;
        DefaultLayout = defaultLayout;
        DefaultBorder = defaultBorder;
        DefaultTextStyle = defaultTextStyle;
        Fonts = fonts;
        Templates = templates;
        PageSetup = pageSetup;
    }

    /// <summary>Builds the chart from a parsed file.</summary>
    /// <exception cref="InvalidDataException">A record the chart needs is missing or inconsistent.</exception>
    public static Chart From(OrganizationChart file)
    {
        if (file == null)
        {
            throw new ArgumentNullException(nameof(file));
        }

        // A chart from another edition is drawn as the program converts it when it opens it
        // (docs/format/versions.md#opening-a-chart-from-another-edition).
        if (!OtherEditionConversion.Applies(file))
        {
            return Build(file, fromOtherEdition: false, unconverted: null);
        }

        // The program settles the pages once before converting the chart and keeps what it found then: the layout finds
        // it by laying out the chart as it was.
        var original = Build(file, fromOtherEdition: false, unconverted: null);
        var converted = new OrganizationChart(OtherEditionConversion.ToOpx(file));
        return Build(converted, fromOtherEdition: true, original);
    }

    private static Chart Build(OrganizationChart file, bool fromOtherEdition, Chart? unconverted)
    {
        var canvas = FindSection(file.Records, OrganizationChartRecordId.CanvasSection)
            ?? throw new InvalidDataException("The chart has no canvas section (0x4003).");

        BoxLayoutRecord? defaultLayout = null;
        BorderRecord? defaultBorder = null;
        ShadowRecord? defaultShadow = null, defaultLineShadow = null;
        LineRecord? defaultLine = null;
        PageSetupRecord? pageSetup = null;
        var defaultStyle = TextStyle.Default;
        var fonts = new Dictionary<int, string>();
        var templates = new Dictionary<int, BoxTemplateRecord>();
        OrganizationChartSubstream? groupsSection = null, shapesSection = null, connectorsSection = null;

        foreach (var record in canvas.Records.AsSpan())
        {
            switch (record)
            {
                case BoxLayoutRecord layout:
                    defaultLayout = layout;
                    break;
                case BorderRecord border when border.Id == OrganizationChartRecordId.Border:
                    defaultBorder = border;
                    break;
                case ShadowRecord shadow when shadow.Id == OrganizationChartRecordId.Shadow:
                    defaultShadow = shadow;
                    break;
                case ShadowRecord shadow when shadow.Id == OrganizationChartRecordId.LineShadow:
                    defaultLineShadow = shadow;
                    break;
                case LineRecord line:
                    defaultLine = line;
                    break;
                case PageSetupRecord setup:
                    pageSetup = setup;
                    break;
                case OrganizationChartSubstream { Id: OrganizationChartRecordId.TextStyleSection } styles:
                    defaultStyle = TextStyle.Apply(defaultStyle, styles.Records);
                    break;
                case OrganizationChartSubstream { Id: OrganizationChartRecordId.FontSection } fontSection:
                    foreach (var font in fontSection.Records.AsSpan())
                    {
                        if (font is FontNameRecord name)
                        {
                            fonts[name.Index] = name.Value;
                        }
                    }

                    break;
                case OrganizationChartSubstream { Id: OrganizationChartRecordId.GroupsSection } section:
                    groupsSection = section;
                    break;
                case OrganizationChartSubstream { Id: OrganizationChartRecordId.ShapesSection } section:
                    shapesSection = section;
                    break;
                case OrganizationChartSubstream { Id: OrganizationChartRecordId.ConnectorsSection } section:
                    connectorsSection = section;
                    break;
                case OrganizationChartSubstream { Id: OrganizationChartRecordId.BoxTemplateSection } templateSection:
                    foreach (var template in templateSection.Records.AsSpan())
                    {
                        if (template is BoxTemplateRecord t)
                        {
                            templates[t.TemplateId] = t;
                        }
                    }

                    break;
            }
        }

        // A canvas without its defaults, such as OrgPlus 5's preview, gets the program's own: those of a new chart
        // (docs/format/structure.md#defaults).
        defaultLayout ??= NewChartLayout();
        defaultBorder ??= NewChartBorder();
        if (pageSetup == null)
        {
            throw new InvalidDataException("The canvas section lacks its page setup.");
        }

        var groups = new List<ChartGroup>();
        var boxes = new List<ChartBox>();
        if (groupsSection != null)
        {
            ReadGroups(groupsSection, groups, boxes, defaultBorder, defaultStyle);
        }

        foreach (var box in boxes)
        {
            box.Shadow ??= defaultShadow;
        }

        // Link each group to its parent box, and each box to the groups below it.
        var boxByGroupAndNumber = new Dictionary<(int, int), int>();
        var groupById = new Dictionary<int, int>();
        for (int g = 0; g < groups.Count; g++)
        {
            groupById[groups[g].Id] = g;
            foreach (int b in groups[g].Boxes)
            {
                boxByGroupAndNumber[(groups[g].Id, boxes[b].Number)] = b;
            }
        }

        var coManagers = new bool[groups.Count];
        for (int g = 0; g < groups.Count; g++)
        {
            coManagers[g] = groups[g].IsCoManager;
            if (groups[g].IsCoManager && groups[g].Boxes.Count == 1)
            {
                // A lone co-manager is laid out as an ordinary box: what is below it hangs from it
                // (docs/rendering/assistants-and-co-managers.md#a-lone-co-manager).
                groups[g].IsCoManager = false;
            }
        }

        int root = -1;
        for (int g = 0; g < groups.Count; g++)
        {
            var group = groups[g];
            if (group.ParentGroupId < 0 || !groupById.TryGetValue(group.ParentGroupId, out int parentGroup))
            {
                if (root < 0)
                {
                    root = g;
                }

                continue;
            }

            group.ParentGroup = parentGroup;
            if (groups[parentGroup].IsCoManager)
            {
                // Groups below co-managers hang from the group's silent position, which isn't stored: they name the
                // first co-manager (docs/format/structure.md). They hang under the co-managers' parent's stem, so that
                // is the box they hang from, though they aren't among its child groups.
                group.ParentBox = groups[parentGroup].ParentBox;
                groups[parentGroup].CoManagerChildren.Add(g);
            }
            else if (boxByGroupAndNumber.TryGetValue((group.ParentGroupId, group.ParentBoxNumber), out int parentBox))
            {
                group.ParentBox = parentBox;
                boxes[parentBox].ChildGroups.Add(g);
            }
        }

        for (int g = 0; g < groups.Count; g++)
        {
            // A group that hangs from a silent position, as those below co-managers do from their group's, or from none
            // is laid out in another style: an enclosed stack as a stack, a chain of assistants as style 25
            // (0x41D067, 0x423193; docs/format/layout-styles.md#styles-the-program-changes-as-it-lays-out).
            var group = groups[g];
            int above = group.ParentGroup;
            bool fromSilent = above < 0 || coManagers[above]
                || group.ParentBox >= 0 && boxes[group.ParentBox].Type == BoxRecord.BoxType.SilentPosition;
            group.LaidOutStyle = !fromSilent ? group.Style : group.Style switch
            {
                19 => 6,
                33 => 28,
                24 or 26 or 32 when above >= 0 => 25,
                var style => style,
            };
        }

        for (int g = 0; g < groups.Count; g++)
        {
            // A chain of assistants whose manager stands beside a line goes all to the side away from it (0x42301E;
            // docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
            var group = groups[g];
            if (group.LaidOutStyle is 24 or 26 or 32 && group.ParentGroup >= 0 && group.ParentBox >= 0
                && ChainSide(groups[group.ParentGroup], group.ParentBox) is int side)
            {
                group.LaidOutStyle = side;
            }
        }

        var titleSection = FindSection(file.Records, OrganizationChartRecordId.TitleSection);
        var titleParts = titleSection != null ? ReadFields(titleSection, defaultStyle) : Array.Empty<ChartField>();

        var shapes = shapesSection != null ? ReadShapes(shapesSection, defaultStyle, boxByGroupAndNumber) : Array.Empty<ChartShape>();
        var connectors = connectorsSection != null
            ? ReadConnectors(connectorsSection, boxByGroupAndNumber)
            : Array.Empty<ChartConnector>();

        foreach (var g in groups)
        {
            g.LineShadow ??= defaultLineShadow;
            if (g.LineShadow?.Type == ShadowRecord.ShadowType.None)
            {
                g.LineShadow = null;
            }
        }

        foreach (var c in connectors)
        {
            c.LineShadow ??= defaultLineShadow;
            if (c.LineShadow?.Type == ShadowRecord.ShadowType.None)
            {
                c.LineShadow = null;
            }
        }

        return new Chart(groups.ToArray(), boxes.ToArray(), root, defaultLayout, defaultBorder, defaultStyle,
            fonts, templates, pageSetup, titleParts, defaultLine, shapes, connectors, fromOtherEdition)
        {
            File = file,
            Unconverted = unconverted,
            FieldDefinitions = ReadFieldDefinitions(file.Records),
        };
    }

    /// <summary>
    /// The document's fields as the program reads them (docs/format/records/0x0010-0x0012-field-definitions.md#reading):
    /// a kind other than 1, 2 or 4 is a text field, a field from index 30 on is dropped and a label is cut to 255
    /// characters. Each Name field takes a spare index for its formatted name, or is a text field when none is left;
    /// with no Name field, the first text field becomes one in the same way.
    /// </summary>
    private static ChartFieldDefinition[] ReadFieldDefinitions(IReadOnlyList<OrganizationChartRecord> records)
    {
        // Indexed, since a foreach would box the lists' enumerators.
        var fields = Section(Find(records, OrganizationChartRecordId.GlobalInfoSection)?.Records, OrganizationChartRecordId.BoxTextPartsSection);
        if (fields == null)
        {
            return Array.Empty<ChartFieldDefinition>();
        }

        // A definition ends with its label; one from index 30 on is dropped.
        var list = fields.Records;
        int count = 0, index = -1;
        for (int i = 0; i < list.Count; i++)
        {
            var record = list[i];
            if (record is BoxTextPartIndexRecord part)
                index = (ushort)part.Index;
            else if (record is TextRecord && index is >= 0 and < 30)
            {
                count++;
                index = -1;
            }
        }

        if (count == 0)
        {
            return Array.Empty<ChartFieldDefinition>();
        }

        var result = new ChartFieldDefinition[count];
        Span<bool> used = stackalloc bool[30];
        int spare = 30, n = 0;
        var kind = BoxTextPartTypeRecord.BoxTextPartType.Text;
        index = -1;
        for (int i = 0; i < list.Count; i++)
        {
            switch (list[i])
            {
                case BoxTextPartIndexRecord part:
                    index = (ushort)part.Index;
                    kind = BoxTextPartTypeRecord.BoxTextPartType.Text;
                    break;
                case BoxTextPartTypeRecord type:
                    kind = type.Type is BoxTextPartTypeRecord.BoxTextPartType.Name or BoxTextPartTypeRecord.BoxTextPartType.Picture
                        ? type.Type : BoxTextPartTypeRecord.BoxTextPartType.Text;
                    break;
                case TextRecord label when index is >= 0 and < 30:
                    result[n++] = new ChartFieldDefinition(index, kind, label.Value.Length > 255 ? label.Value[..255] : label.Value);
                    spare -= used[index] ? 0 : 1;
                    used[index] = true;
                    index = -1;
                    break;
            }
        }

        // Each Name field's formatted name goes in an index no field has: without one it is a text field. With no
        // Name field, the first text field becomes one.
        bool named = false;
        for (int i = 0; i < result.Length; i++)
        {
            if (result[i].Kind == BoxTextPartTypeRecord.BoxTextPartType.Name)
            {
                if (spare > 0)
                {
                    spare--;
                    named = true;
                }
                else
                {
                    result[i] = new ChartFieldDefinition(result[i].Index, BoxTextPartTypeRecord.BoxTextPartType.Text, result[i].Label);
                }
            }
        }

        for (int i = 0; !named && spare > 0 && i < result.Length; i++)
        {
            if (result[i].Kind == BoxTextPartTypeRecord.BoxTextPartType.Text)
            {
                result[i] = new ChartFieldDefinition(result[i].Index, BoxTextPartTypeRecord.BoxTextPartType.Name, result[i].Label);
                named = true;
            }
        }

        return result;

        // The first section with the id, depth first.
        static OrganizationChartSubstream? Find(IReadOnlyList<OrganizationChartRecord> records, OrganizationChartRecordId id)
        {
            for (int i = 0; i < records.Count; i++)
            {
                if (records[i] is OrganizationChartSubstream section && (section.Id == id ? section : Find(section.Records, id)) is { } found)
                    return found;
            }

            return null;
        }

        // A section with the id among the records.
        static OrganizationChartSubstream? Section(IReadOnlyList<OrganizationChartRecord>? records, OrganizationChartRecordId id)
        {
            for (int i = 0; records != null && i < records.Count; i++)
            {
                if (records[i] is OrganizationChartSubstream section && section.Id == id)
                    return section;
            }

            return null;
        }
    }

    /// <summary>
    /// The chain style a manager's place gives its assistants: 24 (left) when it stands left of its group's line, 32
    /// (right) when right of it, or null where it stands beside none (docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32).
    /// </summary>
    private static int? ChainSide(ChartGroup managers, int manager)
    {
        int i = managers.Boxes.IndexOf(manager);
        bool? left = managers.LaidOutStyle switch
        {
            2 or 5 or 12 => false,
            16 or 18 or 22 => true,
            3 or 15 => i % 2 == 0,
            4 => i % 2 == 0,
            8 => i % 4 < 2,
            _ => null,
        };
        return left is bool l ? (l ? 24 : 32) : null;
    }

    private static void ReadGroups(OrganizationChartSubstream section, List<ChartGroup> groups, List<ChartBox> boxes,
        BorderRecord defaultBorder, TextStyle defaultStyle)
    {
        ChartGroup? group = null;
        foreach (var record in section.Records.AsSpan())
        {
            switch (record)
            {
                case GroupRecord g:
                    group = new ChartGroup(g);
                    groups.Add(group);
                    break;
                case GroupLayoutRecord layout when group != null:
                    group.Layout = layout;
                    break;
                case ShadowRecord shadow when group != null && shadow.Id == OrganizationChartRecordId.LineShadow:
                    group.LineShadow = shadow;
                    break;
                case OrganizationChartSubstream { Id: OrganizationChartRecordId.BoxesSection } boxSection when group != null:
                    ReadBoxes(boxSection, group, groups.Count - 1, boxes, defaultBorder, defaultStyle);
                    break;
                case OrganizationChartSubstream { Id: OrganizationChartRecordId.LinesSection } lines when group != null:
                    foreach (var line in lines.Records.AsSpan())
                    {
                        if (line is LineRecord l)
                        {
                            group.LineEntries.Add(l);
                        }
                    }

                    break;
            }
        }
    }

    /// <summary>A new chart's border (<c>0x0053</c>): a single black line.</summary>
    internal static BorderRecord NewChartBorder() =>
        (BorderRecord)OrganizationChartRecord.Create(OrganizationChartRecordId.Border,
            new byte[] { 16, 0, 1, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0 });

    /// <summary>A new chart's box size and spacing (<c>0x0054</c>): 180 × 36, gaps of 22, and 14 between stacked boxes.</summary>
    internal static BoxLayoutRecord NewChartLayout() =>
        (BoxLayoutRecord)OrganizationChartRecord.Create(OrganizationChartRecordId.BoxLayout,
            new byte[] { 20, 0, 0, 0, 0, 0, 180, 0, 36, 0, 22, 0, 22, 0, 22, 0, 14, 0, 22, 0 });

    private static void ReadBoxes(OrganizationChartSubstream section, ChartGroup group, int groupIndex,
        List<ChartBox> boxes, BorderRecord defaultBorder, TextStyle defaultStyle)
    {
        ChartBox? box = null;
        int number = 0;
        foreach (var record in section.Records.AsSpan())
        {
            switch (record)
            {
                case BoxIndexRecord index:
                    number = index.Index;
                    break;
                case BoxRecord b:
                    box = new ChartBox(number, b, groupIndex, defaultBorder);
                    group.Boxes.Add(boxes.Count);
                    boxes.Add(box);
                    break;
                case BoxLayoutRecord layout when box != null:
                    box.Layout = layout;
                    group.Spacing = layout; // its group part is the group's, so the last box's wins
                    break;
                case BorderRecord border when box != null && border.Id == OrganizationChartRecordId.Border:
                    box.Border = border;
                    break;
                case ShadowRecord shadow when box != null && shadow.Id == OrganizationChartRecordId.Shadow:
                    box.Shadow = shadow;
                    break;
                case OrganizationChartSubstream { Id: OrganizationChartRecordId.BoxTextPartsSection } text when box != null:
                    box.Fields = ReadFields(text, defaultStyle);
                    break;
            }
        }
    }

    private static ChartConnector[] ReadConnectors(OrganizationChartSubstream section,
        Dictionary<(int, int), int> boxByGroupAndNumber)
    {
        var connectors = new List<ChartConnector>();
        ChartConnector? connector = null;
        foreach (var record in section.Records.AsSpan())
        {
            switch (record)
            {
                case ConnectorRecord r:
                    connector = boxByGroupAndNumber.TryGetValue((r.FromGroupId, r.FromBoxIndex), out int from)
                        && boxByGroupAndNumber.TryGetValue((r.ToGroupId, r.ToBoxIndex), out int to)
                        ? new ChartConnector(r, from, to)
                        : null; // the program refuses such a file
                    if (connector != null)
                    {
                        connectors.Add(connector);
                    }

                    break;
                case LineRecord line when connector != null:
                    connector.Line = line;
                    break;
                case ShadowRecord shadow when connector != null && shadow.Id == OrganizationChartRecordId.LineShadow:
                    connector.LineShadow = shadow;
                    break;
                case ArrowRecord arrow when connector != null:
                    connector.Arrows.Add(arrow.End);
                    break;
            }
        }

        return connectors.ToArray();
    }

    private static ChartShape[] ReadShapes(OrganizationChartSubstream section, TextStyle defaultStyle,
        Dictionary<(int, int), int> boxByGroupAndNumber)
    {
        var shapes = new List<ChartShape>();
        ChartShape? shape = null;
        BitmapHeaderRecord? bitmap = null;
        List<BitmapDataRecord>? bands = null;
        List<PictureDataRecord>? chunks = null;
        foreach (var record in section.Records.AsSpan())
        {
            switch (record)
            {
                case ShapeRecord r:
                    shape = new ChartShape(r, defaultStyle);
                    shapes.Add(shape);
                    break;
                // A picture's records, closed by its size (docs/format/pictures.md#the-records).
                case BitmapHeaderRecord header when shape != null:
                    bitmap = header;
                    (bands ??= []).Clear();
                    break;
                case BitmapDataRecord band when bitmap != null:
                    bands!.Add(band);
                    break;
                case PictureDataRecord chunk when shape != null:
                    if (chunk.ChunkCount != 0)
                        (chunks ??= []).Clear();
                    (chunks ??= []).Add(chunk);
                    break;
                case PictureSizeRecord when shape != null:
                    if (bitmap != null)
                        shape.Picture = ChartPicture.FromBitmap(bitmap, bands!);
                    else if (chunks is { Count: > 0 })
                        shape.Picture = ChartPicture.FromChunks(chunks);
                    bitmap = null;
                    chunks?.Clear();
                    break;
                case BorderRecord border when shape != null && border.Id == OrganizationChartRecordId.Border:
                    shape.Border = border;
                    break;
                case ShadowRecord shadow when shape != null && shadow.Id == OrganizationChartRecordId.Shadow:
                    // A shadow of type None is kept: it takes away the shadow the border's summary gave.
                    shape.Shadow = shadow;
                    break;
                case ShadowRecord shadow when shape != null && shadow.Id == OrganizationChartRecordId.LineShadow:
                    shape.LineShadow = shadow.Type == ShadowRecord.ShadowType.None ? null : shadow;
                    break;
                case ShapeColorRecord fill when shape != null:
                    shape.Fill = fill;
                    break;
                case LineRecord line when shape != null:
                    shape.Line = line;
                    break;
                case ArrowRecord arrow when shape != null:
                    shape.Arrows.Add(arrow.End);
                    break;
                case AnchorRecord anchor when shape != null:
                    // A box that doesn't exist makes the program refuse the file.
                    if (boxByGroupAndNumber.TryGetValue((anchor.GroupId, anchor.BoxIndex), out int anchorBox))
                    {
                        shape.Anchor = anchor;
                        shape.AnchorBox = anchorBox;
                    }

                    break;
                case TextRecord text when shape != null:
                    shape.Text = text.Value;
                    break;
                case OrganizationChartSubstream { Id: OrganizationChartRecordId.TextStyleSection } styles when shape != null:
                    shape.TextStyle = TextStyle.Apply(shape.TextStyle, styles.Records);
                    break;
            }
        }

        return shapes.ToArray();
    }

    private static ChartField[] ReadFields(OrganizationChartSubstream section, TextStyle defaultStyle)
    {
        var fields = new List<ChartField>();
        int index = -1;
        string text = "";
        var style = defaultStyle;
        (int, TextStyle)[]? runs = null;
        void Flush()
        {
            if (index >= 0)
            {
                fields.Add(new ChartField(index, text, style, runs));
            }

            runs = null;
        }

        foreach (var record in section.Records.AsSpan())
        {
            switch (record)
            {
                case BoxTextPartIndexRecord part:
                    Flush();
                    index = (ushort)part.Index;
                    text = "";
                    style = defaultStyle;
                    break;
                case TitlePartIndexRecord part:
                    Flush();
                    index = part.Index;
                    text = "";
                    style = defaultStyle;
                    break;
                case TextRecord t:
                    text = t.Value;
                    break;
                case OrganizationChartSubstream { Id: OrganizationChartRecordId.TextStyleSection } styles:
                    style = TextStyle.Apply(style, styles.Records);
                    runs = TextStyle.Runs(style, styles.Records);
                    break;
            }
        }

        Flush();
        return fields.ToArray();
    }

    private static OrganizationChartSubstream? FindSection(IEnumerable<OrganizationChartRecord> records,
        OrganizationChartRecordId id)
    {
        foreach (var record in records)
        {
            if (record is OrganizationChartSubstream section)
            {
                if (section.Id == id)
                {
                    return section;
                }

                var found = FindSection(section.Records, id);
                if (found != null)
                {
                    return found;
                }
            }
        }

        return null;
    }
}

/// <summary>A connector (<c>0x0055</c>) and the records after it.</summary>
public sealed class ChartConnector
{
    internal ChartConnector(ConnectorRecord record, int from, int to)
    {
        Record = record;
        From = from;
        To = to;
    }

    public ConnectorRecord Record { get; }

    /// <summary>The box the connector starts at, as stored (an index in <see cref="Chart.Boxes"/>).</summary>
    public int From { get; }

    /// <summary>The box it ends at.</summary>
    public int To { get; }

    /// <summary>The connector's own pen, or null for the canvas default.</summary>
    public LineRecord? Line { get; internal set; }

    /// <summary>The connector's line shadow (its own <c>0x0093</c> or the canvas default), or null for none.</summary>
    public ShadowRecord? LineShadow { get; internal set; }

    /// <summary>The ends with arrowheads: the start is the stored start box.</summary>
    public List<ArrowRecord.ArrowEnd> Arrows { get; } = new();
}

/// <summary>A drawing shape and the records after its <c>0x0083</c> (docs/format/structure.md).</summary>
public sealed class ChartShape
{
    internal ChartShape(ShapeRecord record, TextStyle textStyle)
    {
        Record = record;
        TextStyle = textStyle;
    }

    public ShapeRecord Record { get; }

    public ShapeRecord.ShapeType Type => Record.Type;

    /// <summary>The shape's border, for rectangles, text boxes and pictures; null when it has none.</summary>
    public BorderRecord? Border { get; internal set; }

    /// <summary>The shape's shadow record, or null when it has none. One of type None takes away a shadow the border's summary gives.</summary>
    public ShadowRecord? Shadow { get; internal set; }

    /// <summary>A drawn line's shadow (<c>0x0093</c>), or null for none: copies of the line, moved (docs/rendering/connecting-lines.md).</summary>
    public ShadowRecord? LineShadow { get; internal set; }

    /// <summary>The fill (<c>0x0084</c>): none drawn when it is the default.</summary>
    public ShapeColorRecord? Fill { get; internal set; }

    /// <summary>A line's own pen, or null for the canvas default.</summary>
    public LineRecord? Line { get; internal set; }

    /// <summary>The ends of a line that have arrowheads.</summary>
    public List<ArrowRecord.ArrowEnd> Arrows { get; } = new();

    /// <summary>A text box's text, its lines separated by carriage returns.</summary>
    public string Text { get; internal set; } = "";

    public TextStyle TextStyle { get; internal set; }

    /// <summary>The shape's anchor (<c>0x0097</c>), or null: it is centred on <see cref="AnchorBox"/>'s centre plus the anchor's offsets.</summary>
    public AnchorRecord? Anchor { get; internal set; }

    /// <summary>A picture shape's picture (types 6 and 8), or null.</summary>
    public ChartPicture? Picture { get; internal set; }

    /// <summary>The box the shape is anchored to (an index in <see cref="Chart.Boxes"/>), or -1.</summary>
    public int AnchorBox { get; internal set; } = -1;
}

/// <summary>A group of boxes that share a parent box and a layout style.</summary>
public sealed class ChartGroup
{
    internal ChartGroup(GroupRecord record)
    {
        Id = record.GroupId;
        ParentGroupId = record.ParentGroupId;
        ParentBoxNumber = record.ParentBoxNumber;
        IsCoManager = record.IsCoManager;
        IsAssistant = record.AssistantCount > 0;
        AllowsSilentPositionAnywhere = record.AllowsSilentPositionAnywhere;
    }

    /// <summary>Whether the group holds assistants (0x0041's assistant count isn't 0).</summary>
    public bool IsAssistant { get; }

    /// <summary>
    /// Whether a silent position may stand anywhere in the group (0x0041 offset 14): the groups below its boxes are
    /// then at its level (docs/rendering/box-size.md#silent-positions).
    /// </summary>
    public bool AllowsSilentPositionAnywhere { get; }

    /// <summary>The group's id (0x0041 offset 2).</summary>
    public int Id { get; }

    public int ParentGroupId { get; }

    public int ParentBoxNumber { get; }

    /// <summary>
    /// Whether the group holds co-managers (0x0041 offset 16), two or more: a lone co-manager is laid out as an
    /// ordinary box (docs/rendering/assistants-and-co-managers.md#a-lone-co-manager).
    /// </summary>
    public bool IsCoManager { get; internal set; }

    /// <summary>The index of the parent group in <see cref="Chart.Groups"/>, or -1 for the root group.</summary>
    public int ParentGroup { get; internal set; } = -1;

    /// <summary>
    /// The index of the box the group hangs from in <see cref="Chart.Boxes"/>, or -1 for the root group. For a group
    /// below co-managers it is the co-managers' parent, under whose stem it hangs, though it isn't one of that box's
    /// <see cref="ChartBox.ChildGroups"/>.
    /// </summary>
    public int ParentBox { get; internal set; } = -1;

    /// <summary>The group's layout record (0x0042), or null.</summary>
    public GroupLayoutRecord? Layout { get; internal set; }

    /// <summary>
    /// The group's spacing, <c>0x0054</c> offsets 10–16: the last of its boxes' own records, or null for the canvas
    /// default (docs/format/records/0x0054-box-layout.md#a-boxs-record-sets-its-groups-spacing).
    /// </summary>
    public BoxLayoutRecord? Spacing { get; internal set; }

    /// <summary>
    /// The file style code (docs/format/layout-styles.md): for an assistant group, the assistant part's
    /// (<c>0x0042</c> offset 14), which the program reads for it (docs/format/records/0x0042-group-layout.md).
    /// </summary>
    public int Style => (IsAssistant ? Layout?.AssistantStyle : Layout?.Style) ?? 0;

    /// <summary>
    /// The style the group is laid out in: <see cref="Style"/>, but for a group hanging from a silent position or
    /// from none, an enclosed stack's (19, 33) as a stack (6, 28) and a chain of assistants (24, 26, 32) as style 25
    /// (docs/format/layout-styles.md#styles-the-program-changes-as-it-lays-out).
    /// </summary>
    public int LaidOutStyle { get; internal set; }

    /// <summary>The indexes of the group's boxes in <see cref="Chart.Boxes"/>, in order.</summary>
    public List<int> Boxes { get; } = new();

    /// <summary>For a co-manager group, the groups that hang below the co-managers.</summary>
    public List<int> CoManagerChildren { get; } = new();

    /// <summary>
    /// The group's lines section (0x400C): a line for each connecting-line segment that differs from the canvas
    /// default, numbered by <see cref="LineRecord.ItemIndex"/> (docs/rendering/connecting-lines.md).
    /// </summary>
    public List<LineRecord> LineEntries { get; } = new();

    /// <summary>The shadow of the group's connecting lines (<c>0x0093</c>, or the canvas default), or null for none.</summary>
    public ShadowRecord? LineShadow { get; internal set; }
}

/// <summary>A box: its type, flags, size and border overrides, and text.</summary>
public sealed class ChartBox
{
    internal ChartBox(int number, BoxRecord record, int group, BorderRecord defaultBorder)
    {
        Number = number;
        Record = record;
        Group = group;
        Border = defaultBorder;
    }

    /// <summary>The box's number (0x0050), unique within its group.</summary>
    public int Number { get; }

    public BoxRecord Record { get; }

    public BoxRecord.BoxType Type => Record.Type;

    /// <summary>The index of the box's group in <see cref="Chart.Groups"/>.</summary>
    public int Group { get; }

    /// <summary>The box's own size and spacing (0x0054), or null to use the canvas default.</summary>
    public BoxLayoutRecord? Layout { get; internal set; }

    /// <summary>The box's border: its own 0x0053, or the canvas default.</summary>
    public BorderRecord Border { get; internal set; }

    /// <summary>The box's shadow: its own 0x0092, or the canvas default.</summary>
    public ShadowRecord? Shadow { get; internal set; }

    public ChartField[] Fields { get; internal set; } = Array.Empty<ChartField>();

    /// <summary>The indexes of the groups below this box in <see cref="Chart.Groups"/>.</summary>
    public List<int> ChildGroups { get; } = new();
}

/// <summary>One of the document's fields (docs/format/records/0x0010-0x0012-field-definitions.md).</summary>
public readonly struct ChartFieldDefinition(int index, BoxTextPartTypeRecord.BoxTextPartType kind, string label)
{
    /// <summary>The field's index, which a box's text for it gives.</summary>
    public int Index { get; } = index;

    /// <summary>Name, Text or Picture: a Name field shows its text in the name format.</summary>
    public BoxTextPartTypeRecord.BoxTextPartType Kind { get; } = kind;

    /// <summary>The field's label, such as "Name" or "Title", drawn before its text when its style shows it.</summary>
    public string Label { get; } = label;
}

/// <summary>One text field of a box: its field index, text and style.</summary>
public readonly struct ChartField
{
    public ChartField(int index, string text, TextStyle style, (int Start, TextStyle Style)[]? runs = null)
    {
        Index = index;
        Text = text;
        Style = style;
        Runs = runs ?? Array.Empty<(int, TextStyle)>();
    }

    /// <summary>
    /// The style runs after the first character: from each start (a character index) the text takes that style, the
    /// one before with the run's properties applied (<c>0x0061</c> offset 6, docs/format/records/0x0061-text-style.md).
    /// </summary>
    public (int Start, TextStyle Style)[] Runs { get; }

    public int Index { get; }

    public string Text { get; }

    public TextStyle Style { get; }

    /// <summary>The runs of a piece of a line that draws a field's label and ": ": none, in an array of its own.</summary>
    internal static readonly (int Start, TextStyle Style)[] LabelRuns = new (int, TextStyle)[0];

    /// <summary>Whether this is a piece of a line the layout draws as the field's label and ": ".</summary>
    internal bool IsLabel => ReferenceEquals(Runs, LabelRuns);
}

/// <summary>The text-style properties that measuring and drawing text need (0x0061 records, docs/format/records/0x0061-text-style.md).</summary>
public readonly struct TextStyle
{
    public static readonly TextStyle Default = new(0, 12, false, false, false, 1, false, 0);

    public TextStyle(int fontIndex, int pointSize, bool bold, bool italic, bool underline, int alignment, bool wrap,
        int colour, int shadowType = 0, int shadowX = 0, int shadowY = 0, int shadowColour = 0,
        int shadowColour2 = 0xFFFFFF, int nameFormat = 0, bool showsLabel = false)
    {
        _nameFormat = (byte)(nameFormat is >= 0 and <= 28 ? nameFormat : 0);
        ShowsLabel = showsLabel;
        ShadowType = shadowType;
        ShadowX = shadowX;
        ShadowY = shadowY;
        ShadowColour = shadowColour;
        ShadowColour2 = shadowColour2;
        Colour = colour;
        FontIndex = fontIndex;
        PointSize = pointSize;
        Bold = bold;
        Italic = italic;
        Underline = underline;
        Alignment = alignment;
        Wrap = wrap;
    }

    // The four-byte values first and the one-byte ones after them, so the struct packs to 44 bytes.

    public int FontIndex { get; }

    public int PointSize { get; }

    /// <summary>The value of property 7 as stored. The program takes 1 as centre, 2 as right and anything else as left.</summary>
    public int Alignment { get; }

    /// <summary>The text colour (property 3) as a Windows COLORREF (0x00BBGGRR).</summary>
    public int Colour { get; }

    /// <summary>The text shadow (property <c>0x0E</c>): 0 none, 1 drop, 2 block, 7 and 8 the two 3D kinds.</summary>
    public int ShadowType { get; }

    /// <summary>The text shadow's horizontal offset (property <c>0x0D</c>), + right.</summary>
    public int ShadowX { get; }

    /// <summary>The text shadow's vertical offset (property <c>0x0C</c>), + down.</summary>
    public int ShadowY { get; }

    /// <summary>The text shadow's colour (property <c>0x0A</c>) as a COLORREF.</summary>
    public int ShadowColour { get; }

    /// <summary>The text shadow's second colour (property <c>0x0B</c>), for the 3D kinds, as a COLORREF.</summary>
    public int ShadowColour2 { get; }

    /// <summary>
    /// The name format (property <c>0x08</c>), 1 to 28, or 0 for none: the box measure takes any other value as none
    /// (docs/format/name-formats.md). The canvas default holds the chart's, and every other style stores 0, so only a
    /// field that inherits it has one; it shows only in the Name field.
    /// </summary>
    public int NameFormat => _nameFormat;

    private readonly byte _nameFormat;

    public bool Bold { get; }

    public bool Italic { get; }

    public bool Underline { get; }

    public bool Wrap { get; }

    /// <summary>Whether the field is drawn after its label (property <c>0x05</c>, docs/rendering/text.md#field-labels).</summary>
    public bool ShowsLabel { get; }

    /// <summary>The style runs a style section sets after the first character, each building on the one before.</summary>
    internal static (int Start, TextStyle Style)[]? Runs(TextStyle style, IEnumerable<OrganizationChartRecord> records)
    {
        var starts = records.OfType<TextStyleRecord>().Where(r => r.CharacterPosition > 0)
            .Select(r => (int)r.CharacterPosition).Distinct().OrderBy(x => x).ToList();
        if (starts.Count == 0)
        {
            return null;
        }

        var runs = new (int, TextStyle)[starts.Count];
        for (int i = 0; i < starts.Count; i++)
        {
            style = Apply(style, records, starts[i]);
            runs[i] = (starts[i], style);
        }

        return runs;
    }

    /// <summary>
    /// The style after a text-style section's properties. Only the properties at the start of the text
    /// (character position 0) apply; later runs are for formatting part-way through.
    /// </summary>
    internal static TextStyle Apply(TextStyle style, IEnumerable<OrganizationChartRecord> records, int position = 0)
    {
        int font = style.FontIndex, size = style.PointSize, alignment = style.Alignment, colour = style.Colour;
        int shadow = style.ShadowType, sx = style.ShadowX, sy = style.ShadowY, sc = style.ShadowColour, sc2 = style.ShadowColour2;
        int nameFormat = style.NameFormat;
        bool bold = style.Bold, italic = style.Italic, underline = style.Underline, wrap = style.Wrap, label = style.ShowsLabel;
        foreach (var record in records)
        {
            if (record is not TextStyleRecord property || property.CharacterPosition != position)
            {
                continue;
            }

            uint value = property.Value;
            switch (property.Property)
            {
                case TextStyleRecord.TextStyleProperty.FontStyle:
                    bold = (value & 1) != 0;
                    italic = (value & 2) != 0;
                    underline = (value & 4) != 0;
                    break;
                case TextStyleRecord.TextStyleProperty.FontIndex:
                    font = (int)value;
                    break;
                case TextStyleRecord.TextStyleProperty.FontSize:
                    size = (int)value;
                    break;
                case TextStyleRecord.TextStyleProperty.Alignment:
                    alignment = (int)value;
                    break;
                case TextStyleRecord.TextStyleProperty.WrapText:
                    wrap = value != 0;
                    break;
                case TextStyleRecord.TextStyleProperty.ShowFieldLabel:
                    label = value != 0;
                    break;
                case TextStyleRecord.TextStyleProperty.NameFormat:
                    nameFormat = (int)value;
                    break;
                case TextStyleRecord.TextStyleProperty.TextColor:
                    colour = (int)(value & 0xFFFFFF); // RGB4: red, green, blue, as a COLORREF
                    break;
                case TextStyleRecord.TextStyleProperty.TextShadowType:
                    shadow = (int)value;
                    break;
                case TextStyleRecord.TextStyleProperty.TextShadowOffsetX:
                    sx = (int)value;
                    break;
                case TextStyleRecord.TextStyleProperty.TextShadowOffsetY:
                    sy = (int)value;
                    break;
                case TextStyleRecord.TextStyleProperty.TextShadowColor:
                    sc = (int)(value & 0xFFFFFF);
                    break;
                case TextStyleRecord.TextStyleProperty.TextShadowSecondaryColor:
                    sc2 = (int)(value & 0xFFFFFF);
                    break;
            }
        }

        return new TextStyle(font, size, bold, italic, underline, alignment, wrap, colour, shadow, sx, sy, sc, sc2, nameFormat, label);
    }
}
