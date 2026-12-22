using System.Diagnostics.CodeAnalysis;
using System.Drawing;

namespace OrgPlusChartReader.Rendering.Layout;

/// <summary>A chart's groups as the program holds them once it has read the file, before it lays them out.</summary>
/// <param name="Groups">The groups by id; a missing id is null.</param>
/// <param name="Levels">The table of levels the sizing shares widths and heights through.</param>
/// <param name="Root">The top group's id (<c>0x0024</c>).</param>
/// <param name="SubtreeGap">The gap the layout keeps between neighbouring subtrees (<c>0x0020</c> offset 20), in view
/// units.</param>
/// <param name="Texts">Each box's texts by field index (its document object <c>0x66</c>), by box.</param>
/// <param name="Fields">The document's fields by index (its object 100, <c>0x67</c>): each field's label, kind and
/// name format.</param>
/// <param name="Title">The title's parts by index (its object 100, <c>0x66</c>).</param>
/// <param name="Faces">The document's face map: each font index's place in the installed fonts
/// (<see cref="FontCatalog.Families"/>), or -1.</param>
/// <param name="Templates">The compiled templates by class and id.</param>
/// <param name="SilentPositions">Each silent position's group and entry, in the order of the file's box records. The
/// groups number only the boxes that aren't silent positions (<see cref="BoxEntry.Box"/>), so this is how a silent
/// position's entry is found from its record.</param>
[Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
public sealed record ChartGroups(Group?[] Groups, Levels Levels, int Root, int SubtreeGap, TextCollection[] Texts,
    TextCollection Fields, TextCollection Title, int[] Faces, Dictionary<(int Class, int Id), TemplateLayout> Templates,
    (int Group, int Entry)[] SilentPositions)
{
    /// <summary>
    /// The chart frame's border and shadow (<c>0x0095</c>, <c>0x0096</c>; the document's <c>+0x25A</c> to <c>+0x286</c>
    /// and <c>+0x398</c>), read as a box's are (docs/rendering/drawing.md#the-chart-frame). Its border widths are 0 when
    /// the chart has no frame.
    /// </summary>
    public BoxEntry Frame { get; init; }

    /// <summary>
    /// The pictures in boxes' fields, by the class and first store id a picture field's data holds (<c>+0</c> and
    /// <c>+4</c>), or null when no box has one.
    /// </summary>
    public Dictionary<(int Class, int Id), ChartPicture>? Pictures { get; init; }
}

/// <summary>
/// Reads a chart's groups as the program's open does (docs/rendering/groups.md#reading-the-groups): the canvas's
/// defaults (<c>0x48CA3B</c>), then each group of the groups section (<c>0x48DE5F</c>) with its assistants split into
/// a group of their own, each box's records applied to its entry, and each group hung below its parent box; then, in
/// a chart Microsoft's edition wrote, every box takes template 0 (<c>0x49C325</c>). A chart from another edition is
/// converted next (<c>0x498AE4</c>, <c>0x49A311</c>), which isn't ported.
/// </summary>
[Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
public static partial class GroupReader
{
    /// <summary>
    /// What the canvas section sets for every group and box read after it: until it sets them, a new chart's
    /// (docs/format/structure.md#defaults).
    /// </summary>
    private sealed class Defaults
    {
        public int ViewUnits = 144;
        public BorderRecord? Border = Chart.NewChartBorder();
        public BoxLayoutRecord? Layout = Chart.NewChartLayout();
        public ShadowRecord? Shadow;
        public uint SegmentFlags;
        public int LineThickness = 2, LineColour;
        public LineShadowValues LineShadow;
    }

    private record struct LineShadowValues(int Type, int Colour, int Highlight, int X, int Y);

    /// <summary>Reads the groups of a chart.</summary>
    /// <exception cref="InvalidDataException">The program refuses the chart: a group or box record out of place, a
    /// group with no boxes, a silent position where the group allows none, a parent box that isn't there, or groups
    /// hung more than 50 deep.</exception>
    /// <param name="today">The date a date code shows (<c>0x0061</c> property 4); now when not given.</param>
    /// <param name="reuse">Groups read before, whose arrays and text blocks these take where they are the sizes they
    /// need. They are no longer valid.</param>
    public static ChartGroups Read(OrganizationChart file, DateTime? today = null, ChartGroups? reuse = null)
    {
        using var reader = new Reader(reuse);
        if (today is { } date)
            reader.Today = date;
        reader.FollowRecordBuffer(file.Records);
        reader.ReadSections(file.Records);

        // The open then gives every box of a chart Microsoft's edition wrote the chart's one template, template 0
        // (0x49C325).
        foreach (var group in reader.Groups)
        {
            if (group is null || reader.OtherEdition)
                continue;
            foreach (ref var entry in group.Entries.AsSpan())
            {
                if ((entry.Flags & EntryFlags.Silent) == 0 && entry.Template >= 0)
                    entry.Template = 0;
            }
        }

        return new ChartGroups(ToArray(reader.Groups, reuse?.Groups), reader.Levels, reader.Root, reader.SubtreeGap,
            ToArray(reader.BoxTexts, reuse?.Texts), reader.FieldTexts, reader.TitleTexts, reader.Faces, reader.Templates,
            reader.SilentPositions.ToArray()) { Frame = reader.Frame, Pictures = reader.Pictures };
    }

    /// <summary>A list's items in <paramref name="old"/> when it is as long, or else in a new array.</summary>
    private static T[] ToArray<T>(List<T> list, T[]? old)
    {
        if (old is null || old.Length != list.Count)
            return list.ToArray();
        list.CopyTo(old);
        return old;
    }

    private sealed partial class Reader
    {
        /// <summary>The groups and texts of a layout before, whose storage this one takes.</summary>
        private readonly ChartGroups? _old;

        public Reader(ChartGroups? old)
        {
            _old = old;
            FieldTexts = old?.Fields ?? new TextCollection();
            TitleTexts = old?.Title ?? new TextCollection();
            FieldTexts.Clear();
            TitleTexts.Clear();
        }

        /// <summary>The group with this id in the layout before, if any.</summary>
        private Group? OldGroup(int id) => _old is { } old && (uint)id < (uint)old.Groups.Length ? old.Groups[id] : null;

        /// <summary>A box's texts: those of the box read in the same place in the layout before, emptied, or new.</summary>
        private TextCollection NewBoxTexts(int box)
        {
            if (_old is { } old && (uint)box < (uint)old.Texts.Length)
            {
                var texts = old.Texts[box];
                texts.Clear();
                return texts;
            }

            return new TextCollection();
        }

        public readonly List<Group?> Groups = [];
        public readonly List<(int Group, int Entry)> SilentPositions = [];
        public readonly Levels Levels = new(0, 1);
        public readonly Defaults Canvas = new();
        public bool OlderFormat;

        /// <summary>Whether another edition wrote the chart: any writer id but 4 (<c>0x0002</c>), or none.</summary>
        public bool OtherEdition = true;
        public int Root = -1;
        public int SubtreeGap;
        public BoxEntry Frame = new() { Box = -1 };
        private int _boxes;

        /// <summary>Reads the sections in the file's order: the global info section's <c>0x0FFC</c> marks an older
        /// format, and the canvas holds the groups.</summary>
        public void ReadSections(IReadOnlyList<OrganizationChartRecord> records)
        {
            foreach (var record in records.AsSpan())
            {
                switch (record)
                {
                    case VersionBRecord version:
                        OtherEdition = version.Writer != VersionBRecord.WriterId.MicrosoftOrganizationChart;
                        break;
                    case OrganizationChartSubstream { Id: OrganizationChartRecordId.GlobalInfoSection } info:
                        foreach (var r in info.Records.AsSpan())
                        {
                            if (r.Id == OrganizationChartRecordId.PrintTimeCode)
                                OlderFormat = true;
                            else if (r is OrganizationChartSubstream { Id: OrganizationChartRecordId.BoxTextPartsSection } fields)
                                ReadFieldDefinitions(fields.Records);
                        }

                        break;
                    case OrganizationChartSubstream { Id: OrganizationChartRecordId.CanvasSection } canvas:
                        ReadCanvas(canvas.Records);
                        break;
                    case OrganizationChartSubstream section:
                        ReadSections(section.Records);
                        break;
                }
            }
        }

        private void ReadCanvas(IReadOnlyList<OrganizationChartRecord> records)
        {
            foreach (var record in records.AsSpan())
            {
                switch (record)
                {
                    case ViewUnitsRecord units:
                        Canvas.ViewUnits = units.BaseUnits * units.Scale / 100;
                        if (Canvas.ViewUnits == 0)
                            throw new InvalidDataException("The chart's view units are 0.");
                        break;
                    case BorderRecord border when border.Id == OrganizationChartRecordId.Border:
                        Canvas.Border = border;
                        break;
                    case BorderRecord frame when frame.Id == OrganizationChartRecordId.ChartFrameBorder:
                        ApplyBorder(ref Frame, frame);
                        break;
                    case ShadowRecord frame when frame.Id == OrganizationChartRecordId.ChartFrameShadow:
                        ApplyShadow(ref Frame, frame);
                        break;
                    case BoxLayoutRecord layout:
                        Canvas.Layout = layout;
                        break;
                    case ShadowRecord shadow when shadow.Id == OrganizationChartRecordId.Shadow:
                        Canvas.Shadow = shadow;
                        break;
                    case ShadowRecord shadow when shadow.Id == OrganizationChartRecordId.LineShadow:
                        Canvas.LineShadow = LineShadow(shadow);
                        break;
                    case LineRecord line:
                        Canvas.SegmentFlags = SegmentFlags(Canvas.SegmentFlags, line);
                        Canvas.LineThickness = Units(line.Thickness);
                        Canvas.LineColour = ColourRef(line.Color);
                        break;
                    case BodyInfoRecord body:
                        ReadCharacterSet(body);
                        SubtreeGap = Units(body.SubtreeGap);
                        break;
                    case OrganizationChartSubstream { Id: OrganizationChartRecordId.FontSection } fonts:
                        ReadFonts(fonts.Records);
                        break;
                    case OrganizationChartSubstream { Id: OrganizationChartRecordId.TextStyleSection } styles:
                        ReadTextDefaults(styles.Records);
                        break;
                    case OrganizationChartSubstream { Id: OrganizationChartRecordId.TitleSection } title:
                        ReadTitle(title.Records);
                        break;
                    case OrganizationChartSubstream { Id: OrganizationChartRecordId.BoxTemplateSection } templates:
                        ReadTemplates(templates.Records);
                        break;
                    case RootGroupRecord root:
                        Root = root.GroupId;
                        break;
                    case OrganizationChartSubstream { Id: OrganizationChartRecordId.GroupsSection } groups:
                        ReadGroups(groups.Records);
                        break;
                    case OrganizationChartSubstream { Id: OrganizationChartRecordId.ShapesSection } shapes:
                        ReadAnchors(shapes.Records);
                        break;
                }
            }
        }

        /// <summary>Counts each drawing object anchored to a box on the box's entry (<c>0x492054</c>,
        /// <c>0x491F42</c>), which it finds by the box's number as a group below finds its parent.</summary>
        private void ReadAnchors(IReadOnlyList<OrganizationChartRecord> records)
        {
            for (int r = 0; r < records.Count; r++)
            {
                var record = records[r];
                if (record is OrganizationChartSubstream section)
                {
                    ReadAnchors(section.Records);
                }
                else if (record.Id == OrganizationChartRecordId.PictureData)
                {
                    // A shape's picture, read by the same routine as a picture field's (0x4911BF).
                    CheckPicture(records, r);
                    r += Math.Max((int)(short)U16(record.Payload.Span, 4), 1) - 1;
                }
                else if (record is AnchorRecord anchor)
                {
                    var group = Find((short)anchor.GroupId);
                    int i = 0;
                    for (; i < group.Count; i++)
                    {
                        int order = group.Entries[i].Order;
                        if (order == 0)
                            i = group.Count;
                        else if (order == (short)anchor.BoxIndex)
                            break;
                    }

                    if (i >= group.Count)
                        throw new InvalidDataException($"A drawing object is anchored to box {anchor.BoxIndex}, which isn't in group {anchor.GroupId}.");
                    group.Entries[i].Anchored++;
                }
            }
        }

        /// <summary>The groups reader (<c>0x48DE5F</c>). It reads the records of nested sections as its own, except a
        /// box's texts (<c>0x4008</c>) and lines (<c>0x400C</c>), which have readers of their own.</summary>
        private void ReadGroups(IReadOnlyList<OrganizationChartRecord> records)
        {
            Group? main = null, assistants = null;
            int mainPlaced = 0, assistantsPlaced = 0, order = 0, boxRecords = 0;
            bool inAssistants = false, boxSinceGroup = true;

            // The group the last box went into, and how many boxes it has had.
            (Group Group, int Placed) Current() =>
                assistants is not null && inAssistants ? (assistants, assistantsPlaced) : (main!, mainPlaced);

            ref BoxEntry Last()
            {
                var (group, placed) = Current();
                if (placed <= 0 || placed > group.Count)
                    throw new InvalidDataException("A box's record comes before the box.");
                return ref group.Entries[placed - 1];
            }

            void Read(IReadOnlyList<OrganizationChartRecord> list)
            {
                foreach (var record in list.AsSpan())
                {
                    if (record is OrganizationChartSubstream section
                        && section.Id is not (OrganizationChartRecordId.BoxTextPartsSection or OrganizationChartRecordId.LinesSection))
                    {
                        Read(section.Records);
                        continue;
                    }

                    if (main is null && record.Id is not (OrganizationChartRecordId.Group or OrganizationChartRecordId.BoxIndex)
                        && IsGroupRecord(record.Id))
                        throw new InvalidDataException($"A {record.Id} record comes before its group.");

                    switch (record)
                    {
                        case GroupRecord g:
                            if (!boxSinceGroup)
                                throw new InvalidDataException("A group has no boxes.");
                            Finish(main, assistants);
                            main = Create(g, false);
                            assistants = Create(g, true);
                            boxSinceGroup = false;
                            inAssistants = false;
                            mainPlaced = assistantsPlaced = order = 0;
                            break;
                        case GroupLayoutRecord layout:
                            ApplyLayout(main!, layout, false);
                            if (assistants is not null)
                                ApplyLayout(assistants, layout, true);
                            break;
                        case ShadowRecord shadow when shadow.Id == OrganizationChartRecordId.LineShadow:
                            SetLineShadow(main!, LineShadow(shadow));
                            if (assistants is not null)
                                SetLineShadow(assistants, LineShadow(shadow));
                            break;
                        case BoxIndexRecord index:
                            order = (short)index.Index;
                            break;
                        case BoxRecord box:
                            boxSinceGroup = true;
                            inAssistants = assistants is not null && (int)box.Type == 2;
                            if (inAssistants)
                                ReadBox(assistants!, assistantsPlaced++, box, order);
                            else
                                ReadBox(main!, mainPlaced++, box, order);
                            Last().Record = boxRecords++;
                            break;
                        case BorderRecord border:
                            ApplyBorder(ref Last(), border);
                            break;
                        case BoxLayoutRecord layout:
                            ref var sized = ref Last();
                            sized.StoredWidth = Units(layout.BoxWidth);
                            sized.StoredHeight = Units(layout.BoxHeight);
                            ApplySpacing(Current().Group, layout);
                            break;
                        case LineRecord line:
                        {
                            var (group, placed) = Current();
                            if (placed <= 0 || placed > group.Count)
                                throw new InvalidDataException("A box's line comes before the box.");
                            if (placed < group.SegmentRoom)
                                group.Segments[placed].Flags = SegmentFlags(group.Segments[placed].Flags, line);
                            break;
                        }
                        case ShadowRecord shadow:
                            ApplyShadow(ref Last(), shadow);
                            break;
                        case PictureBoxRecord:
                            Last().TemplateKind = TemplateLayout.PictureClass;
                            break;
                        case SelectedRecord:
                            Last().Kind |= EntryKind.Selected;
                            break;
                        case ExcludeFromCalculationsRecord exclude:
                            Set(ref Last().Flags, EntryFlags.Excluded, exclude.Excluded);
                            break;
                        case OrganizationChartSubstream { Id: OrganizationChartRecordId.BoxTextPartsSection } texts:
                        {
                            int box = Last().Box;
                            if (box < 0)
                                throw new InvalidDataException("A silent position has texts.");
                            ReadBoxTexts(box, texts.Records);
                            break;
                        }
                        case OrganizationChartSubstream { Id: OrganizationChartRecordId.LinesSection } lines:
                        {
                            var (group, placed) = Current();
                            if (placed > 0 && placed <= group.Count)
                                ReadLines(group, lines.Records);
                            break;
                        }
                    }
                }
            }

            Read(records);
            if (!boxSinceGroup)
                throw new InvalidDataException("A group has no boxes.");
            Finish(main, assistants);
        }

        private static bool IsGroupRecord(OrganizationChartRecordId id) => id is OrganizationChartRecordId.GroupLayout
            or OrganizationChartRecordId.BoxTextPartsSection or OrganizationChartRecordId.LinesSection
            or OrganizationChartRecordId.LineShadow or OrganizationChartRecordId.Box or OrganizationChartRecordId.Border
            or OrganizationChartRecordId.BoxLayout or OrganizationChartRecordId.Line or OrganizationChartRecordId.Shadow
            or OrganizationChartRecordId.PictureBox or OrganizationChartRecordId.Selected
            or OrganizationChartRecordId.ExcludeFromCalculations;

        /// <summary>
        /// Makes a group (<c>0x4957A4</c>): the group's own boxes, or with <paramref name="ofAssistants"/> its
        /// assistants, each entry from the canvas's defaults. A group of assistants ends in a silent position, as does a
        /// co-manager group. A group of nothing but assistants is made as the group of assistants, and an older file's
        /// gets one more entry for the silent position it doesn't store. Null when there are no boxes for it.
        /// </summary>
        private Group? Create(GroupRecord record, bool ofAssistants)
        {
            int id, count;
            bool silentLast = false;
            if (!ofAssistants)
            {
                id = record.GroupId;
                count = record.Count - record.AssistantCount;
                if (count == 0)
                {
                    count = record.AssistantCount;
                    id = record.AssistantPartGroupId;
                    silentLast = true;
                    ofAssistants = true;
                    if (OlderFormat)
                        count++;
                }
                else if (record.IsCoManager)
                {
                    silentLast = true;
                    count++;
                }
            }
            else
            {
                count = record.AssistantCount;
                if (record.Count == count || count == 0)
                    return null;
                count++;
                silentLast = true;
                id = record.AssistantPartGroupId;
            }

            if (count == 0)
                return null;
            if (id < Groups.Count && Groups[id] is not null)
                throw new InvalidDataException($"Group {id} is in the file twice.");

            int parent = record.ParentGroupId;
            var group = Group.Recycle(id, count, OldGroup(id));
            group.Flags = GroupFlags.Stale | (record.AllowsSilentPositionAnywhere ? GroupFlags.SilentAnywhere : 0);
            group.Parent = parent;
            group.ParentEntry = record.ParentBoxNumber;
            group.Style = ofAssistants ? 29 : 0;
            group.LineThickness = Canvas.LineThickness;
            group.LineColour = Canvas.LineColour;
            group.Extra = silentLast ? 1 : 0;
            SetLineShadow(group, Canvas.LineShadow);
            ApplySpacing(group, Canvas.Layout);
            for (int i = 0; i < count; i++)
            {
                ref var entry = ref group.Entries[i];
                entry.LevelBelow = record.AllowsSilentPositionAnywhere ? -1 : 0;
                entry.Below = -1;
                entry.Box = -1;
                entry.Record = -1;
                entry.Kind = EntryKind.Unsized;
                entry.StoredWidth = Units(Canvas.Layout?.BoxWidth ?? 0);
                entry.StoredHeight = Units(Canvas.Layout?.BoxHeight ?? 0);
                if (i == count - 1 && silentLast)
                {
                    entry.Flags = EntryFlags.Silent;
                    if (ofAssistants)
                        entry.LevelBelow = -1;
                }

                entry.Template = -1;
                entry.TemplateKind = TemplateLayout.Class;
                entry.Places = [];
                ApplyBorder(ref entry, Canvas.Border);
                ApplyShadow(ref entry, Canvas.Shadow);
                // A new entry takes the window's colours whatever the canvas's border says (0x4957A4).
                entry.FillColour = Background;
                entry.BorderColour = Foreground;
            }

            if (parent >= 0 || count > 1)
            {
                ResizeSegments(group, Room(count));
                for (int s = 0; s < group.SegmentRoom; s++)
                    group.Segments[s] = new Segment { Flags = Canvas.SegmentFlags };
            }

            while (Groups.Count <= id)
                Groups.Add(null);
            Groups[id] = group;
            return group;
        }

        /// <summary>The line segments a group of <paramref name="count"/> boxes has room for.</summary>
        internal static int Room(int count) => count / 2 + count * 4 + 4;

        /// <summary>Ends a group: a group with assistants hangs below their silent position, the assistants below the
        /// box the group names, each in turn (<c>0x48DD1C</c>, <c>0x496E3B</c>).</summary>
        private void Finish(Group? main, Group? assistants)
        {
            if (assistants is not null)
            {
                main!.Parent = assistants.Id;
                main.ParentEntry = assistants.Count - 1;
                FindParentEntry(assistants);
                Hang(assistants);
                Hang(main);
            }
            else if (main is not null)
            {
                FindParentEntry(main);
                Hang(main);
            }
        }

        private Group Find(int id) => (id >= 0 && id < Groups.Count ? Groups[id] : null)
            ?? throw new InvalidDataException($"Group {id} isn't in the chart.");

        /// <summary>Finds the entry of the box a group names as its parent by number (<c>0x48DD1C</c>): a chain's
        /// group hangs from the chain's last entry.</summary>
        private void FindParentEntry(Group group)
        {
            if (group.Parent < 0)
                return;
            var parent = Find(group.Parent);
            if (parent.Style == 34)
            {
                group.ParentEntry = parent.Count - 1;
                return;
            }

            for (int i = 0; i < parent.Count; i++)
            {
                int order = parent.Entries[i].Order;
                if (order == 0)
                    break;
                if (order == group.ParentEntry)
                {
                    group.ParentEntry = i;
                    return;
                }
            }

            throw new InvalidDataException($"Group {group.Id}'s parent box {group.ParentEntry} isn't in group {group.Parent}.");
        }

        /// <summary>Hangs a group below its parent box (<c>0x496E3B</c>, <c>0x4281FA</c>): the parent's entry takes it,
        /// the subtree's depths grow up to the top group, and the group and the groups below it take their depth and
        /// level, their boxes counted in the levels.</summary>
        private void Hang(Group child)
        {
            int parentId = child.Parent, index = child.ParentEntry;
            child.Parent = -1;
            if (parentId < 0)
                return;
            var parent = Find(parentId);
            if (parent.Style == 34)
                index = parent.Count - 1;

            parent.Flags |= GroupFlags.Stale;
            if (index < 0 || index > parent.Count - 1)
                throw new InvalidDataException($"Group {child.Id} hangs below entry {index} of group {parent.Id}, which has {parent.Count}.");
            ref var entry = ref parent.Entries[index];
            int existing = entry.Below, existingDepth = entry.DepthBelow;
            bool between = existing != -1;
            if ((between ? existingDepth : 0) + parent.Depth + child.ContourDepth + 2 >= 51)
                throw new InvalidDataException($"Group {child.Id} would hang more than 50 groups deep.");
            for (var above = parent; ; above = Find(above.Parent))
            {
                if (above == child)
                    throw new InvalidDataException($"Group {child.Id} would hang below itself.");
                if (above.Parent < 0)
                    break;
            }

            child.Parent = parent.Id;
            Set(ref child.Flags, GroupFlags.ParentSilentAnywhere, (parent.Flags & GroupFlags.SilentAnywhere) != 0);
            child.ParentEntry = index;
            if (child.ContourDepth > 0)
                between = false;
            SetDepth(child, between ? 0 : -1, between ? child.ContourDepth + existingDepth : child.ContourDepth);
            ResizeSegments(child, Room(child.Count));

            entry.Below = child.Id;
            bool encloses = Encloses(child.Style);
            if (((entry.Kind & EntryKind.Encloses) != 0) != encloses)
                entry.Kind |= EntryKind.Unsized;
            Set(ref entry.Kind, EntryKind.Encloses, encloses);
            Set(ref entry.Flags, EntryFlags.ChainBelow, IsChain(child.Style));

            if (between)
            {
                // A group already hung from the box: it moves below the new group's first box.
                var moved = Find(existing);
                Levels.RemoveSubtree(Groups, moved);
                moved.Parent = child.Id;
                moved.ParentEntry = 0;
                ref var first = ref child.Entries[0];
                first.Below = existing;
                Set(ref first.Kind, EntryKind.Encloses, Encloses(moved.Style));
                Set(ref first.Flags, EntryFlags.ChainBelow, IsChain(moved.Style));
            }

            SetLevels(child, parent.Depth + 1, entry.LevelBelow + parent.Level + 1);
        }

        private static bool Encloses(int style) => style is 19 or 28;

        private static bool IsChain(int style) => style is 24 or 26 or 32;

        /// <summary>Sets how deep the subtree below a group's entry goes, and the group's contour depth, then its
        /// parent's, up to the top group (<c>0x427C9D</c>).</summary>
        private void SetDepth(Group group, int index, int depth)
        {
            while (true)
            {
                group.Flags |= GroupFlags.Stale;
                if (index >= 0)
                    group.Entries[index].DepthBelow = depth;
                if (depth < group.ContourDepth)
                {
                    depth = 0;
                    foreach (ref readonly var entry in group.Entries.AsSpan())
                        depth = Math.Max(depth, entry.DepthBelow);
                }

                if (depth != group.ContourDepth)
                {
                    // The block grows at its end, where the contour is: the steps already there stay where they are.
                    group.SetContourDepth(depth);
                }

                if (group.Parent == -1)
                    return;
                index = group.ParentEntry;
                group = Find(group.Parent);
                depth++;
            }
        }

        /// <summary>Gives a group room for <paramref name="room"/> line segments (<c>0x42799D</c>): new ones take the
        /// group's default flags.</summary>
        internal static void ResizeSegments(Group group, int room)
        {
            if (room == group.SegmentRoom)
                return;
            uint flags = 2;
            if (group.SegmentRoom != 0 && (group.Segments[0].Flags & 8) != 0)
                flags |= 0x18;
            var segments = Group.Resize(group.Segments, Math.Max(room, 1), ref group.SpareSegments);
            for (int s = group.SegmentRoom; s < room; s++)
                segments[s] = new Segment { Flags = flags };
            group.Segments = segments;
            group.SegmentRoom = room;
            group.LineCount = room;
        }

        /// <summary>Gives a group and the groups below it their depth and level, and counts their boxes in their
        /// levels (<c>0x427FCA</c>).</summary>
        private void SetLevels(Group group, int depth, int level)
        {
            group.Depth = depth;
            group.Level = level;
            for (int i = 0; i < group.Count; i++)
            {
                ref var entry = ref group.Entries[i];
                Levels.Add(group, ref entry, i);
                if (entry.Below != -1)
                    SetLevels(Find(entry.Below), depth + 1, entry.LevelBelow + level + 1);
            }
        }

        /// <summary>A group's layout (<c>0x0042</c>, <c>0x495E7E</c>): its stem, the drop above it, its style, the
        /// assistants' style for a group of assistants, and where its parent goes; then its spacing goes back to the
        /// canvas's.</summary>
        private void ApplyLayout(Group group, GroupLayoutRecord record, bool ofAssistants)
        {
            if (group.Style == 29)
                ofAssistants = true;
            group.StemOffset = Units(record.StemOffset);
            group.StemAbove = Units(record.ExtraDrop);
            group.Style = InternalStyle(ofAssistants ? record.AssistantStyle : record.Style);
            group.ParentOver = record.StemPosition; // the program's test of this for -1 never holds
            ApplySpacing(group, Canvas.Layout);
        }

        /// <summary>A group's spacing from a box layout record (<c>0x495F50</c>). A style that stacks boxes also takes
        /// the gap between stacked boxes as its own and lists its boxes (<c>0x436A37</c>).</summary>
        private void ApplySpacing(Group group, BoxLayoutRecord? layout)
        {
            group.ParentToLine = Units(layout?.ParentToLineGap ?? 0);
            group.LineToBox = Units(layout?.LineToBoxGap ?? 0);
            group.HorizontalGap = Units(layout?.HorizontalGap ?? 0);
            group.VerticalGap = Units(layout?.VerticalGap ?? 0);
            if (GroupLayout.Stacks(group.Style))
            {
                group.Field88 = Units(layout?.VerticalGap ?? 0);
                GroupLayout.Relist(group, true);
            }
        }

        /// <summary>A box (<c>0x0051</c>, <c>0x496B97</c>): a silent position, where the group allows one, or a box
        /// of its own, numbered as the boxes are read; then its flags, the space before it and its template.</summary>
        private void ReadBox(Group group, int index, BoxRecord box, int order)
        {
            if (index >= group.Count)
                throw new InvalidDataException($"Group {group.Id} has more boxes than its {group.Count}.");
            ref var entry = ref group.Entries[index];
            entry.Order = order;
            if ((int)box.Type == 4)
            {
                bool anywhere = (group.Flags & GroupFlags.SilentAnywhere) != 0;
                if (!(anywhere || index == group.Count - 1 && (EndsSilent(group.Style) || group.Style == 34)))
                    throw new InvalidDataException($"Group {group.Id} has a silent position where its style allows none.");
                entry.Flags |= EntryFlags.Silent;
                SilentPositions.Add((group.Id, index));
            }
            else
            {
                entry.Box = _boxes++;
                BoxTexts.Add(NewBoxTexts(_boxes - 1));
            }

            Set(ref entry.Flags, EntryFlags.Hidden, box.IsHidden);
            if (box.IsBranchHidden)
                entry.Flags |= EntryFlags.GroupsHidden;
            Set(ref entry.Flags, EntryFlags.Excluded, box.ExcludedFromCalculations);
            Set(ref entry.Flags, EntryFlags.SharesWidth, box.SharesWidth);
            Set(ref entry.Flags, EntryFlags.SharesHeight, box.SharesHeight);
            Set(ref entry.Flags, EntryFlags.AmountsNotCounted, box.AmountsNotCounted);
            entry.GapBefore = Units(box.SpaceBefore);
            entry.Template = box.TemplateId;
            // A default fill is the background's colour, flagged in its top byte (0x496B97).
            entry.FillColour = box.IsDefaultFill ? unchecked((int)0xFF000000) | Background : ColourRef(box.FillColor);
        }

        /// <summary>The styles whose last box may be a silent position (<c>0x4384A4</c>): chains, assistants and the
        /// styles that end in a link.</summary>
        private static bool EndsSilent(int style) => style is 23 or 24 or 25 or 26 or 28 or 29 or 32 or 33;

        /// <summary>A group's lines section (<c>0x400C</c>, <c>0x491548</c>): each line's style on its segment, the
        /// first line's pen and colour as the group's; selected segments; arrows.</summary>
        private void ReadLines(Group group, IReadOnlyList<OrganizationChartRecord> records)
        {
            foreach (var record in records.AsSpan())
            {
                switch (record)
                {
                    case LineRecord line when line.ItemIndex < group.SegmentRoom:
                        group.Segments[line.ItemIndex].Flags = SegmentFlags(group.Segments[line.ItemIndex].Flags, line);
                        if (line.ItemIndex == 0)
                        {
                            group.LineThickness = Units(line.Thickness);
                            group.LineColour = ColourRef(line.Color);
                        }

                        break;
                    case SelectedRecord selected when (short)selected.Value >= 0 && (short)selected.Value < group.SegmentRoom:
                        group.Segments[(short)selected.Value].Flags |= 0x100;
                        break;
                    case ArrowRecord arrow when arrow.Size > 13 && arrow.ItemIndex < group.SegmentRoom:
                        group.Segments[arrow.ItemIndex].Flags |= (int)arrow.End switch { 0 => 8u, 1 => 0x10u, _ => 0u };
                        break;
                }
            }
        }

        private int Units(uint value) => (int)(unchecked((uint)(value * 144)) / (uint)Canvas.ViewUnits);

        private int SignedUnits(int value) => value * 144 / Canvas.ViewUnits;

        /// <summary>A box's border (<c>0x0053</c>, <c>0x496232</c>): its widths, whether it has none, a shadow by the
        /// border's shadow edges, and its shape.</summary>
        private static void ApplyBorder(ref BoxEntry entry, BorderRecord? border)
        {
            entry.BorderPattern = (int)(border?.LineStyle ?? 0) switch { 3 => 2, 4 => 3, _ => 1 };
            if ((int)(border?.Style ?? 0) == 3)
                entry.BorderPattern = 3;
            entry.BorderStyle = (int)(border?.Style ?? 0) switch
            {
                0 => 0x5DC,
                10 => 0x5DD,
                4 or 5 or 0x16 => 0x5F4,
                12 => 0x5E0,
                13 => 0x5E2,
                14 => 0x5E4,
                0x17 => 0x5F6,
                0x18 => 0x5F8,
                0x1F => 0x606,
                0x29 => 0x61A,
                0x33 => 0x62E,
                _ => 0x5DE,
            };
            entry.BorderColour = border is null ? 0 : ColourRef(border.Color);
            (entry.BorderOuter, entry.BorderGap, entry.BorderInner) = (int)(border?.Style ?? 0) switch
            {
                0 => (0, 0, 0),
                10 => (1, 0, 0),
                4 or 5 or 0x16 => (4, 2, 2),
                12 => (4, 0, 0),
                13 => (6, 0, 0),
                14 => (8, 0, 0),
                0x17 => (6, 2, 2),
                0x18 => (8, 2, 2),
                0x1F => (2, 2, 4),
                0x29 => (2, 2, 6),
                0x33 => (2, 2, 8),
                _ => (2, 0, 0),
            };
            Set(ref entry.Kind, EntryKind.Borderless, (int)(border?.Style ?? 0) == 0);
            var (type, x, y) = SummaryShadow(border);
            (entry.ShadowType, entry.ShadowColour, entry.ShadowHighlight, entry.ShadowX, entry.ShadowY) =
                (type, Foreground, Background, x, y);
            entry.Shadow = ShadowRoom(type, x, y);
            entry.Shape = (int)(border?.Shape ?? 0);
            entry.ShapeRatio = entry.Shape switch { 1 => 0.25, 2 => 0.2, _ => 0.0 };
        }

        /// <summary>A box's shadow (<c>0x0092</c>, <c>0x49607A</c>): its type, at most 9, and offsets.</summary>
        private void ApplyShadow(ref BoxEntry entry, ShadowRecord? shadow) => ApplyShadow(ref entry, shadow, Canvas.ViewUnits);

        private static void ApplyShadow(ref BoxEntry entry, ShadowRecord? shadow, int viewUnits)
        {
            entry.ShadowType = Math.Min((int)(shadow?.Type ?? 0), 9);
            entry.ShadowColour = shadow is null ? 0 : ColourRef(shadow.Color);
            entry.ShadowHighlight = shadow is null ? 0 : ColourRef(shadow.HighlightColor);
            entry.ShadowX = (shadow?.OffsetX ?? 0) * 144 / viewUnits;
            entry.ShadowY = (shadow?.OffsetY ?? 0) * 144 / viewUnits;
            entry.Shadow = ShadowRoom(entry.ShadowType, entry.ShadowX, entry.ShadowY);
        }

        /// <summary>The shadow a border record's summary of one gives (<c>0x496232</c>): its type and offsets.</summary>
        internal static (int Type, int X, int Y) SummaryShadow(BorderRecord? border) => (border?.ShadowEdges ?? 0) switch
        {
            1 or 0x5B => (2, -4, 4),
            2 or 0x5C => (1, -4, 4),
            0x29 => (3, 4, -4),
            0x51 => (3, 4, 4),
            0x65 => (2, 4, 4),
            0x66 => (1, 4, 4),
            0x6F => (4, 4, 4),
            _ => (0, 0, 0),
        };

        /// <summary>
        /// A drawing shape's border and shadow, which the open reads as a box's (<c>0x4972CB</c>, <c>0x49607A</c>). A
        /// rectangle with no border style gets a hairline; a text box or picture with none gets the default single
        /// border once a shadow with a type is set, by the border's summary or a shadow record, even if a later
        /// record sets none (docs/rendering/shapes.md#borders).
        /// </summary>
        internal static BoxEntry ShapeFrame(ShapeRecord.ShapeType type, BorderRecord? border, ShadowRecord? shadow, int viewUnits)
        {
            var entry = default(BoxEntry);
            ApplyBorder(ref entry, border);
            entry.Kind = default;
            bool shadowed = SummaryShadow(border).Type != 0;
            if (shadow is not null)
            {
                ApplyShadow(ref entry, shadow, viewUnits);
                shadowed |= entry.ShadowType != 0;
            }

            if (entry.BorderStyle == 0x5DC && type == ShapeRecord.ShapeType.Rectangle)
            {
                (entry.BorderStyle, entry.BorderOuter) = (0x5DD, 1);
            }
            else if (entry.BorderStyle == 0x5DC && shadowed)
            {
                (entry.BorderStyle, entry.BorderOuter) = (0x5DE, 2);
            }

            return entry;
        }

        /// <summary>The room a shadow takes beside its box (<c>0x425F90</c>).</summary>
        internal static Bounds ShadowRoom(int type, int x, int y)
        {
            var room = default(Bounds);
            switch (type)
            {
                case 1 or 2 or 9:
                    if (x < 0) room.Left = -x; else room.Right = x;
                    if (y < 0) room.Top = -y; else room.Bottom = y;
                    break;
                case 3:
                    if (y < 0) room.Top = -y; else room.Bottom = y;
                    break;
                case 4:
                    room.Left = room.Right = Math.Abs(x);
                    if (y < 0) room.Top = -y; else room.Bottom = y;
                    break;
                case 5 or 6 or 7 or 8:
                    room.Left = room.Right = Math.Abs(x);
                    room.Top = room.Bottom = Math.Abs(y);
                    break;
            }

            return room;
        }

        /// <summary>The lines' shadow (<c>0x0093</c>, <c>0x496181</c>).</summary>
        private LineShadowValues LineShadow(ShadowRecord shadow) => new(
            (int)shadow.Type switch { 0 => 0, 1 => 1, 2 => 2, 7 => 3, 8 => 4, _ => 1 },
            ColourRef(shadow.Color), ColourRef(shadow.HighlightColor), SignedUnits(shadow.OffsetX), SignedUnits(shadow.OffsetY));

        private static void SetLineShadow(Group group, LineShadowValues shadow)
        {
            group.LineShadow = shadow.Type;
            group.LineShadowColour = shadow.Colour;
            group.LineShadowHighlight = shadow.Highlight;
            group.LineShadowX = shadow.X;
            group.LineShadowY = shadow.Y;
        }
    }

    /// <summary>A segment's flags with a line record's style (<c>0x496A63</c>): <c>0x800</c> for no line, <c>0x400</c>
    /// for style 3, <c>0x1000</c> for style 4.</summary>
    private static uint SegmentFlags(uint flags, LineRecord line) => (flags & ~0x1C00u) | (short)line.Style switch
    {
        0 => 0x800u,
        3 => 0x400u,
        4 => 0x1000u,
        _ => 0u,
    };

    /// <summary>A drawing shape's border and shadow as the open reads them, the way it reads a box's.</summary>
    internal static BoxEntry ShapeFrame(ShapeRecord.ShapeType type, BorderRecord? border, ShadowRecord? shadow, int viewUnits) =>
        Reader.ShapeFrame(type, border, shadow, viewUnits);

    /// <summary>The line segments a group of <paramref name="count"/> boxes has room for (<c>0x42799D</c>).</summary>
    internal static int SegmentRoom(int count) => Reader.Room(count);

    /// <summary>The document's face map from its font table: each font index's place in the installed fonts, or -1.</summary>
    internal static int[] FaceMap(IReadOnlyList<OrganizationChartRecord> fontTable) => Reader.FaceMap(fontTable);

    /// <summary>The first installed font with a face name, and a character set unless it is -1; or -1.</summary>
    internal static int InstalledFont(ReadOnlySpan<byte> face, int characterSet) => Reader.LookUp(face, characterSet);

    /// <summary>The room a box's shadow keeps round it, by its type and offsets (docs/rendering/reach.md).</summary>
    internal static Bounds ShadowRoom(int type, int x, int y) => Reader.ShadowRoom(type, x, y);

    /// <summary>Gives a group room for <paramref name="room"/> line segments, the new ones as the program makes them
    /// (<c>0x42799D</c>).</summary>
    internal static void ResizeSegments(Group group, int room) => Reader.ResizeSegments(group, room);

    /// <summary>The internal layout style for a file's style number (<c>0x496F65</c>); 0 for a number it doesn't
    /// know.</summary>
    public static int InternalStyle(int style) => style switch
    {
        1 => 2, 2 => 6, 3 => 5, 4 => 3, 5 => 13, 6 => 14, 7 => 9, 8 => 8, 9 => 4,
        12 or 15 or 16 or 18 or 19 or 22 or 23 or 24 or 25 or 26 or 29 or 32 or 34 => style,
        28 => 33,
        33 => 28,
        _ => 0,
    };

    internal static int ColourRef(Color colour) => colour.R | colour.G << 8 | colour.B << 16;

    /// <summary>The window's text and background colours (<c>0x5333DC</c>, <c>0x5334A4</c>), black and white.</summary>
    internal const int Foreground = 0, Background = 0xFFFFFF;

    private static void Set(ref EntryFlags flags, EntryFlags flag, bool on) => flags = on ? flags | flag : flags & ~flag;

    private static void Set(ref EntryKind kind, EntryKind flag, bool on) => kind = on ? kind | flag : kind & ~flag;

    private static void Set(ref GroupFlags flags, GroupFlags flag, bool on) => flags = on ? flags | flag : flags & ~flag;
}
