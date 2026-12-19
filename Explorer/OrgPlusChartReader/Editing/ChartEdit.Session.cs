using OrgPlusChartReader.Rendering;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader;

/// <summary>One edit made through a chart's boxes, by the place of the box it was made on.</summary>
/// <param name="Tool">The box tool used, or null for Edit &gt; Clear.</param>
internal readonly record struct EditStep(BoxTool? Tool, int Group, int Index);

/// <summary>The edits made to a chart since it was opened: the chart as it was, and each edit in turn.</summary>
internal sealed class EditLog(byte[] before)
{
    public byte[] Before { get; } = before;

    public List<EditStep> Steps { get; } = [];
}

// The program keeps a chart laid out between edits: each edit changes the groups it laid out, and lays out again only
// what the edit marked (docs/editing.md#laying-out-after-an-edit). A box keeps the size it was measured at, and the
// table of levels the sizes it shares, so the layout after an edit can differ from the layout of the same chart opened
// afresh. The save writes where that layout put the chart (the page setup's anchor), so ProgramSave plays the edits
// again on the groups as the program held them.
internal sealed partial class ChartEdit
{
    // The table of levels, when this edit works on the groups as the program laid them out (0x41179E and the routines
    // it calls keep the table, window +0x1BE); null when the groups were read from the records.
    private readonly Levels? _levels;

    private ChartEdit(OrganizationChart chart, OrganizationChartSubstream canvas, GlobalInfoRecord? info, ChartGroups read,
        Levels levels) : this(chart, canvas, info, read) => _levels = levels;

    // Notes an edit about to be made on the box at (group, index), and the chart as it was before its first edit.
    private void Log(BoxTool? tool, Group group, int index)
    {
        var log = _chart.Edits ??= new EditLog(_chart.ToBytes());
        log.Steps.Add(new EditStep(tool, group.Id, index));
    }

    /// <summary>
    /// The groups and pages of the chart as the program would hold them after <paramref name="log"/>'s edits: the chart
    /// as it was, opened and laid out, then each edit made on its groups and the chart laid out again as the edit does.
    /// The groups number their boxes as the chart's records do after the edits.
    /// </summary>
    public static (ChartGroups Groups, Pages Pages) Replay(EditLog log, FontCatalog fonts)
    {
        var chart = new OrganizationChart(log.Before);
        var opened = ChartLayout.Compute(chart, fonts);
        var read = opened.Read;
        var pages = opened.Pages;
        foreach (var step in log.Steps)
        {
            var edit = BeginOn(chart, read);
            var group = edit.Group(step.Group) ?? throw new InvalidOperationException($"The edit's group {step.Group} isn't in the chart.");
            bool clear = step.Tool is null;
            if (clear)
            {
                edit.Select(group, step.Index);
                edit._current = (group.Id, step.Index);
                edit.Clear();
            }
            else
            {
                edit.Add(group, step.Index, step.Tool!.Value);
            }

            var fresh = edit.NewEntries();
            edit.Commit();
            read = edit.Renumbered(fresh);
            pages = edit.LayOut(read, fonts, clear);
        }

        return (read, pages);
    }

    private static ChartEdit BeginOn(OrganizationChart chart, ChartGroups read)
    {
        var root = chart.Records.OfType<OrganizationChartSubstream>().First();
        var canvas = ProgramSave.Find(root, OrganizationChartRecordId.CanvasSection)!;
        var info = ProgramSave.Find(root, OrganizationChartRecordId.GlobalInfoSection)?.Records.OfType<GlobalInfoRecord>().FirstOrDefault();
        return new ChartEdit(chart, canvas, info, read, read.Levels);
    }

    // The entries this edit made, which carry no tag: (group, index) once the edit is done.
    private HashSet<(int Group, int Index)> NewEntries()
    {
        var made = new HashSet<(int, int)>();
        foreach (var group in _groups)
        {
            if (group is null)
                continue;
            for (int i = 0; i < group.Count; i++)
            {
                if (group.Entries[i].Order == 0)
                    made.Add((group.Id, i));
            }
        }

        return made;
    }

    // The groups as the program holds them after the edit, numbered as the records the edit wrote: each entry takes
    // its box's number and record from the records read again, and a new entry is as the records give it.
    private ChartGroups Renumbered(HashSet<(int Group, int Index)> made)
    {
        var read = GroupReader.Read(_chart);
        var groups = new Group?[Math.Max(_groups.Count, read.Groups.Length)];
        for (int id = 0; id < _groups.Count; id++)
        {
            if (_groups[id] is not { } group)
                continue;
            groups[id] = group;
            if (read.Groups.ElementAtOrDefault(id) is not { } written || written.Count != group.Count)
                throw new InvalidOperationException($"Group {id} was written differently from how the edit left it.");
            for (int i = 0; i < group.Count; i++)
            {
                ref var entry = ref group.Entries[i];
                ref readonly var from = ref written.Entries[i];
                (entry.Record, entry.Box, entry.Order) = (from.Record, from.Box, from.Order);
            }
        }

        return read with { Groups = groups, Levels = _levels!, Root = RootId };
    }

    // Lays the chart out again as the edit does: Edit > Clear sets the levels of every box again from an emptied
    // table and measures every box (0x40D3EA: 0x427FCA, then 0x43F494 forced), a tool measures what it marked
    // (0x4140DD); then the groups that are stale are laid out (0x4375BE) and the pages worked out (0x41A77F).
    private Pages LayOut(ChartGroups read, FontCatalog fonts, bool clear)
    {
        var top = read.Groups[read.Root]!;
        if (clear)
        {
            // 0x40D3EA empties the table's first level and its count before adding the boxes again; the levels below
            // keep their sizes until a box is added to them.
            var levels = read.Levels;
            levels.Count = 1;
            (levels.Width[0].Boxes, levels.Width[0].Value, levels.Width[0].Flags) = (0, 0, LevelFlags.None);
            (levels.Height[0].Boxes, levels.Height[0].Value, levels.Height[0].Flags) = (0, 0, LevelFlags.None);
            SetLevels(top, 0, 0, levels);
        }

        var layout = GroupLayout.Open(read, fonts);
        layout.Size(top, force: clear);
        layout.LayOut(top, read.SubtreeGap, force: false);
        return Pages.Settle(_chart, read, layout);
    }

    // 0x427FCA: a group's depth and level, and those of the groups below it, each box counted in its level's shared
    // sizes when there is a table.
    private void SetLevels(Group group, int depth, int level, Levels? levels)
    {
        group.Depth = depth;
        group.Level = level;
        for (int i = 0; i < group.Count; i++)
        {
            ref var entry = ref group.Entries[i];
            levels?.Add(group, ref entry, i);
            if (Group(entry.Below) is { } below)
                SetLevels(below, depth + 1, entry.LevelBelow + level + 1, levels);
        }
    }
}
