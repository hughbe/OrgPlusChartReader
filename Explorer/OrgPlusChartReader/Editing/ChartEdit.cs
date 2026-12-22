using System.Buffers.Binary;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader;

/// <summary>
/// One edit of a chart: its groups read as the program's open holds them, changed as the program changes them, and
/// written back as its save writes them (docs/editing.md). The records then read back into the groups as they were
/// left.
/// </summary>
internal sealed partial class ChartEdit
{
    // The program's preferences, which it reads at start from its MSOPrefs stream into 0x52CFF0 (0x4C3C7A): a new
    // box's size (0x52D0A4, 0x52D0A0) and the gap above a new group's line (0x52D08C). Opening a chart doesn't change
    // them.
    internal const int NewBoxWidth = 180, NewBoxHeight = 36, NewGroupParentToLine = 22;

    private readonly OrganizationChart _chart;
    private readonly OrganizationChartSubstream _canvas;
    private readonly GlobalInfoRecord? _info;
    private ChartGroups _read;
    private readonly List<Group?> _groups;
    private readonly List<ProgramSave.BoxRecords> _boxes;

    private ChartEdit(OrganizationChart chart, OrganizationChartSubstream canvas, GlobalInfoRecord? info, ChartGroups read)
    {
        _chart = chart;
        _canvas = canvas;
        _info = info;
        _read = read;
        RootId = read.Root;
        _groups = [.. read.Groups];
        _boxes = ProgramSave.FindBoxes(canvas);
        // Connectors and anchors name a box by its group and number in the file. Each entry carries a tag in its
        // number until the edit is written, so that they can follow it; a new entry's is 0.
        foreach (var group in _groups)
        {
            if (group is null)
                continue;
            for (int i = 0; i < group.Count; i++)
            {
                ref var entry = ref group.Entries[i];
                _tags.Add((group.Id, entry.Order));
                _places.Add((group.Id, i));
                entry.Order = _tags.Count;
            }
        }
    }

    // What each tag stood for: the entry's group and number in the file, and its group and place.
    private readonly List<(int Group, int Order)> _tags = [];
    private readonly List<(int Group, int Index)> _places = [];

    // Where the commit put each entry the edit began with, by its group and place then.
    internal readonly Dictionary<(int Group, int Index), (int Group, int Index)> _moves = [];

    // The current box when nothing is selected: the place of the last box selected (0x43DB0F), which Clear leaves. The
    // window keeps its group's number as it was, though that group may since have gone or been numbered again.
    private (int Group, int Index)? _current;

    // How many boxes the window has selected, when an edit selects boxes without counting them (Paste of a copy of the
    // whole chart): the save writes the window's count.
    private int? _selectionCount;

    // Set by Edit > Clear, which makes the selected boxes current as it ends (0x407230).
    private bool _walk;

    public static ChartEdit Begin(OrganizationChart chart)
    {
        var root = chart.Records.OfType<OrganizationChartSubstream>().FirstOrDefault()
            ?? throw new InvalidOperationException("The chart has no root section.");
        var canvas = ProgramSave.Find(root, OrganizationChartRecordId.CanvasSection)
            ?? throw new InvalidOperationException("The chart has no canvas.");
        var info = ProgramSave.Find(root, OrganizationChartRecordId.GlobalInfoSection)?.Records.OfType<GlobalInfoRecord>().FirstOrDefault();
        return new ChartEdit(chart, canvas, info, GroupReader.Read(chart));
    }

    public OrganizationChart Chart => _chart;

    public GlobalInfoRecord? Info => _info;

    public Group? Group(int id) => (uint)id < (uint)_groups.Count ? _groups[id] : null;

    /// <summary>The top group's id.</summary>
    public int RootId { get; set; }

    /// <summary>The groups, by id.</summary>
    public IReadOnlyList<Group?> Groups => _groups;

    /// <summary>The box record an entry was read from, or null for a silent position or a box made in this edit
    /// before it is written.</summary>
    public BoxRecord? RecordOf(in BoxEntry entry) =>
        (uint)entry.Record < (uint)_boxes.Count && _boxes[entry.Record].List[_boxes[entry.Record].Index] is BoxRecord box ? box : null;

    /// <summary>The records after an entry's box record, up to the next box's.</summary>
    public ProgramSave.BoxRecords? RecordsOf(in BoxEntry entry) =>
        (uint)entry.Record < (uint)_boxes.Count ? _boxes[entry.Record] : null;

    /// <summary>Where a box is: its group and its entry there.</summary>
    // The box's group and its number there (the 0x0050 number), by which connectors and anchors name it.
    internal static (int Group, int Number) Address(Box box)
    {
        var edit = Begin(box.Chart);
        var (group, index) = edit.Locate(box);
        return (group.Id, group.Entries[index].Order);
    }

    public (Group Group, int Index) Locate(Box box)
    {
        var record = box.Record ?? throw new InvalidOperationException("The box has been deleted.");
        foreach (var group in _groups)
        {
            if (group is null)
                continue;
            for (int i = 0; i < group.Count; i++)
            {
                if (RecordOf(group.Entries[i]) == record)
                    return (group, i);
            }
        }

        throw new InvalidOperationException("The box isn't in its chart's groups.");
    }

    /// <summary>The box an entry holds, or null for a silent position.</summary>
    public Box? BoxOf(in BoxEntry entry) =>
        (entry.Flags & EntryFlags.Silent) == 0 && RecordOf(entry) is { } record ? _chart.BoxFor(record) : null;

    /// <summary>
    /// The id the program gives a new group: one more than the last group's (<c>0x475BEE</c>, which takes the next id
    /// after the highest of the class's objects).
    /// </summary>
    public int NewGroupId()
    {
        int last = _groups.Count - 1;
        while (last >= 0 && _groups[last] is null)
            last--;
        return last + 1;
    }

    public void AddGroup(Group group)
    {
        while (_groups.Count <= group.Id)
            _groups.Add(null);
        _groups[group.Id] = group;
    }

    public void RemoveGroup(int id)
    {
        if ((uint)id < (uint)_groups.Count)
            _groups[id] = null;
    }

    /// <summary>Records for a box this edit makes: a copy of <paramref name="from"/>'s box record and its texts. Returns
    /// the entry's <see cref="BoxEntry.Record"/>.</summary>
    public int AddBoxRecords(BoxRecord box, OrganizationChartSubstream? texts)
    {
        var list = new List<OrganizationChartRecord>(2) { box };
        if (texts is not null)
            list.Add(texts);
        _boxes.Add(new ProgramSave.BoxRecords(list, 0));
        return _boxes.Count - 1;
    }

    /// <summary>
    /// Writes the groups back as the save writes them (docs/format/structure.md): numbered again, against the canvas
    /// defaults the top box gives, with each connector and anchor following the box it was on.
    /// </summary>
    public Dictionary<int, BoxRecord> Commit()
    {
        var groups = _read with { Groups = [.. _groups], Root = RootId };
        if (RootId != _read.Root && _canvas.Records.OfType<RootGroupRecord>().FirstOrDefault() is { } root)
            root.GroupId = (short)RootId;
        if (ProgramSave.Top(groups) is null)
            throw new InvalidOperationException("The chart has no top group.");

        // Where each box the file numbered now is.
        var moved = new Dictionary<(int Group, int Order), (int Group, int Index)>();
        foreach (var group in groups.Groups)
        {
            if (group is null)
                continue;
            for (int i = 0; i < group.Count; i++)
            {
                // A silent position a style command leaves where a box was keeps its number, but not the box.
                if (group.Entries[i].Order is > 0 and var tag && tag <= _tags.Count && (group.Entries[i].Flags & EntryFlags.Silent) == 0)
                {
                    moved.TryAdd(_tags[tag - 1], (group.Id, i));
                    _moves.TryAdd(_places[tag - 1], (group.Id, i));
                }
            }
        }

        int count = ProgramSave.Renumber(groups);
        var layout = ProgramSave.SetDefaults(_canvas, groups);
        var (lines, flags) = ProgramSave.SetLineDefaults(_canvas, groups);
        var written = new List<(int Record, BoxRecord Written)>();
        ProgramSave.WriteGroups(_canvas, groups, new ProgramSave.Defaults(layout, lines, flags, _canvas.Records.Any(static r => r.Id == OrganizationChartRecordId.ColorPalette)), _boxes, written);

        var records = new Dictionary<int, BoxRecord>();
        foreach (var (index, box) in written)
        {
            records.TryAdd(index, box);
            if (RecordOf(new BoxEntry { Record = index }) is { } old)
                _chart.MoveBox(old, box);
        }

        Renumber(_canvas.Records, groups, moved, [.. _tags]);
        if (_canvas.Records.OfType<BodyInfoRecord>().FirstOrDefault() is { Payload.Length: >= 4 } body)
            BinaryPrimitives.WriteUInt16LittleEndian(body.Payload.Span[2..], (ushort)count);
        if (_info is not null)
        {
            if (_current is var (place, index))
            {
                (_info.CurrentBoxGroupId, _info.CurrentBoxPosition) = ((short)place, (short)index);
                _chart.CurrentBoxIsSet = true;
            }
            SetSelection(_info, groups, _walk);
            if (_selectionCount is { } selectedCount)
                _info.SelectedBoxCount = (ushort)selectedCount;
            _chart.SelectedBoxCount = _selectionCount;
        }

        _selectionCount = null;

        _current = null;
        _walk = false;

        _read = groups;
        _boxes.Clear();
        _boxes.AddRange(ProgramSave.FindBoxes(_canvas));
        _tags.Clear();
        _places.Clear();
        return records;
    }

    // Connectors and anchors name a box by its group and number, which follow the entry it was on. A connector to or
    // from a box that was taken out goes with its line and arrowheads (docs/editing.md#connectors).
    private static void Renumber(List<OrganizationChartRecord> records, ChartGroups groups, Dictionary<(int Group, int Order), (int Group, int Index)> moved,
        HashSet<(int Group, int Order)> read)
    {
        for (int k = 0; k < records.Count; k++)
        {
            switch (records[k])
            {
                case OrganizationChartSubstream section:
                    Renumber(section.Records, groups, moved, read);
                    break;
                case ConnectorRecord connector:
                    (int, int) start = (connector.FromGroupId, connector.FromBoxIndex), end = (connector.ToGroupId, connector.ToBoxIndex);
                    if (read.Contains(start) && !moved.ContainsKey(start) || read.Contains(end) && !moved.ContainsKey(end))
                    {
                        int next = k + 1;
                        while (next < records.Count && records[next].Id is OrganizationChartRecordId.Line or OrganizationChartRecordId.Arrow)
                            next++;
                        records.RemoveRange(k, next - k);
                        k--;
                        break;
                    }

                    if (moved.TryGetValue(start, out var from))
                        (connector.FromGroupId, connector.FromBoxIndex) = ((ushort)from.Group, (ushort)groups.Groups[from.Group]!.Entries[from.Index].Order);
                    if (moved.TryGetValue(end, out var to))
                        (connector.ToGroupId, connector.ToBoxIndex) = ((ushort)to.Group, (ushort)groups.Groups[to.Group]!.Entries[to.Index].Order);
                    break;
                case AnchorRecord anchor when moved.TryGetValue((anchor.GroupId, anchor.BoxIndex), out var at):
                    (anchor.GroupId, anchor.BoxIndex) = ((ushort)at.Group, (ushort)groups.Groups[at.Group]!.Entries[at.Index].Order);
                    break;
            }
        }
    }

    // The current box and how many are selected, from the selected boxes (0x407230), as the save writes them.
    // Only Edit > Clear makes each selected box the current one in turn (0x407230); after other edits the current box
    // is the one the edit left.
    private static void SetSelection(GlobalInfoRecord info, ChartGroups groups, bool walk)
    {
        short group = info.CurrentBoxGroupId, position = info.CurrentBoxPosition;
        int selected = 0;
        if (ProgramSave.Top(groups) is { } top)
            ProgramSave.WalkSelection(groups, top, ref group, ref position, ref selected);
        if (walk)
            (info.CurrentBoxGroupId, info.CurrentBoxPosition) = (group, position);
        info.SelectedBoxCount = (ushort)selected;
    }
}
