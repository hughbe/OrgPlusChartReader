using OrgPlusChartReader.Rendering;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader;

/// <summary>One edit made through a chart's boxes, by the place of the box it was made on.</summary>
/// <param name="Tool">The box tool used, or null for Edit &gt; Clear.</param>
/// <summary>One edit: a box tool used on a box, Edit &gt; Clear on it (no tool, text or change), a field of it typed
/// (<see cref="Text"/>), or a command of the Boxes or Styles menu on it alone (<see cref="Change"/>).</summary>
internal readonly record struct EditStep(BoxTool? Tool, int Group, int Index, int Field = -1, string? Text = null,
    string? OldText = null, Action<ChartEdit, Group, int>? Change = null, bool Whole = false, MoveTarget? Move = null,
    bool Lines = false, bool Deselect = false, ConnectStep? Connect = null, PasteStep? Paste = null, CopyStep? Copy = null);

/// <summary>A connector drawn from the step's box to another box: the other box's group and place, the sides, and the
/// connector's record, whose offset the replay sets as the program's first routing does.</summary>
internal readonly record struct ConnectStep(int Group, int Index, ConnectorRecord.Anchor From, ConnectorRecord.Anchor To, ConnectorRecord Record);

/// <summary>Where a box was dragged: the target box's group and place, and the drop zone.</summary>
internal readonly record struct MoveTarget(int Group, int Index, Placement Placement);

/// <summary>A typed text the program refused: the box's group and place once the edits are done, the field, the text it
/// keeps, and whether it was the last edit.</summary>
internal readonly record struct RefusedText(int Group, int Index, int Field, string? OldText, bool Last, byte[]? BeforePaste = null);

/// <summary>The edits made to a chart since it was opened: the chart as it was, its connectors, and each edit in turn.</summary>
internal sealed class EditLog(OrganizationChart chart)
{
    public byte[] Before { get; } = chart.ToBytes();

    // The chart's connectors then, in the order the replay reads them, so that the replay can route them.
    public List<ConnectorRecord> Connectors { get; } = [.. chart.EnumerateRecords().OfType<ConnectorRecord>()];

    public List<EditStep> Steps { get; } = [];
}

/// <summary>A connector the replay routes: the boxes at its ends by group and place, its sides, and its record in the
/// chart edited.</summary>
internal sealed class LiveConnector(int fromGroup, int fromIndex, ConnectorRecord.Anchor fromSide, int toGroup, int toIndex,
    ConnectorRecord.Anchor toSide, ConnectorRecord record)
{
    public (int Group, int Index) From = (fromGroup, fromIndex);
    public (int Group, int Index) To = (toGroup, toIndex);
    public ConnectorRecord.Anchor FromSide { get; } = fromSide;
    public ConnectorRecord.Anchor ToSide { get; } = toSide;
    public ConnectorRecord Record { get; } = record;

    // The end box as the connector last had it: the layout it was routed in and the box's index there.
    public ChartLayout? Routed;
    public int RoutedTo;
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

    // The chart's connectors as the replay opened it, by the places of their boxes, each with its record in the chart
    // edited.
    private static List<LiveConnector> Connectors(EditLog log, OrganizationChart chart, ChartLayout opened)
    {
        var live = new List<LiveConnector>();
        var read = chart.EnumerateRecords().OfType<ConnectorRecord>().ToList();
        var model = opened.Chart;
        for (int k = 0; k < read.Count && k < log.Connectors.Count; k++)
        {
            var record = read[k];
            int c = Array.FindIndex(model.Connectors, x => ReferenceEquals(x.Record, record));
            if (c < 0 || opened.EntryOfBox(model.Connectors[c].From) is not { } from || opened.EntryOfBox(model.Connectors[c].To) is not { } to)
                continue;
            live.Add(new LiveConnector(from.Group, from.Index, record.FromAnchor, to.Group, to.Index, record.ToAnchor, log.Connectors[k]));
        }

        return live;
    }

    // The connectors' boxes where the edit moved them; a connector whose box the edit took out goes with it.
    private static void Follow(List<LiveConnector> live, ChartEdit edit)
    {
        live.RemoveAll(c => !edit._moves.ContainsKey(c.From) || !edit._moves.ContainsKey(c.To));
        foreach (var connector in live)
            (connector.From, connector.To) = (edit._moves[connector.From], edit._moves[connector.To]);
    }

    // Routes a connector as the program does (0x44FFA1), keeping the offsets the route sets in its record.
    private static void Route(ChartLayout layout, LiveConnector connector, bool drawn)
    {
        var record = connector.Record;
        int from = layout.BoxAt(connector.From.Group, connector.From.Index), to = layout.BoxAt(connector.To.Group, connector.To.Index);
        var (d1, d2, d3) = layout.Route(from, connector.FromSide, to, connector.ToSide,
            drawn ? 0 : (int)record.Distance1, drawn ? 0 : (int)record.Distance2, drawn ? 0 : (int)record.Distance3);
        (record.Distance1, record.Distance2, record.Distance3) = ((uint)d1, (uint)d2, (uint)d3);
        (connector.Routed, connector.RoutedTo) = (layout, to);
    }

    // After an edit the program brings each connector's boxes up to date one at a time, routing it after each
    // (0x453D28): first with the start box where it is now and the end box where the connector last had it.
    private static void RouteAfterEdit(ChartLayout layout, Pages pages, LiveConnector connector)
    {
        if (connector.Routed is { } before)
        {
            var record = connector.Record;
            int from = layout.BoxAt(connector.From.Group, connector.From.Index);
            var (d1, d2, d3) = ChartLayout.Route(layout, from, connector.FromSide, before, connector.RoutedTo, connector.ToSide,
                (int)record.Distance1, (int)record.Distance2, (int)record.Distance3);
            (record.Distance1, record.Distance2, record.Distance3) = ((uint)d1, (uint)d2, (uint)d3);
        }

        Route(layout, connector, drawn: false);
        KeepOnPages(layout, pages, connector);
    }

    // After laying the chart out again the program keeps each connector within the pages' margins (0x453D28).
    private static void KeepOnPages(ChartLayout layout, Pages pages, LiveConnector connector)
    {
        var record = connector.Record;
        int from = layout.BoxAt(connector.From.Group, connector.From.Index), to = layout.BoxAt(connector.To.Group, connector.To.Index);
        var (d1, d2, d3) = layout.KeepOnPages(from, connector.FromSide, to, connector.ToSide,
            (int)record.Distance1, (int)record.Distance2, (int)record.Distance3,
            pages.MarginLeft, pages.MarginTop, pages.SpanWidth - pages.MarginRight, pages.SpanHeight - pages.MarginBottom);
        (record.Distance1, record.Distance2, record.Distance3) = ((uint)d1, (uint)d2, (uint)d3);
    }

    // Notes a connector drawn between two boxes, for the replay to route it where the boxes are then.
    internal static void LogConnector(OrganizationChart chart, Box from, ConnectorRecord.Anchor fromSide, Box to, ConnectorRecord.Anchor toSide, ConnectorRecord record)
    {
        var edit = Begin(chart);
        var (fromGroup, fromIndex) = edit.Locate(from);
        var (toGroup, toIndex) = edit.Locate(to);
        var log = chart.Edits ??= new EditLog(chart);
        log.Steps.Add(new EditStep(null, fromGroup.Id, fromIndex, Connect: new ConnectStep(toGroup.Id, toIndex, fromSide, toSide, record)));
    }

    // Notes an edit about to be made on the box at (group, index), and the chart as it was before its first edit.
    private void Log(BoxTool? tool, Group group, int index, int field = -1, string? text = null, string? old = null,
        Action<ChartEdit, Group, int>? change = null, bool whole = false, MoveTarget? move = null, bool lines = false,
        PasteStep? paste = null, CopyStep? copy = null)
    {
        var log = _chart.Edits ??= new EditLog(_chart);
        // The box is clicked, which deselects every drawing object.
        _chart.DeselectDrawings();
        log.Steps.Add(new EditStep(tool, group.Id, index, field, text, old, change, whole, move, lines, Paste: paste, Copy: copy));
    }

    /// <summary>
    /// The groups and pages of the chart as the program would hold them after <paramref name="log"/>'s edits: the chart
    /// as it was, opened and laid out, then each edit made on its groups and the chart laid out again as the edit does.
    /// The groups number their boxes as the chart's records do after the edits.
    /// </summary>
    public static (ChartGroups Groups, Pages Pages, List<RefusedText> Refused) Replay(EditLog log, FontCatalog fonts)
    {
        var refused = new List<(Box Box, EditStep Step, bool Last)>();
        var chart = new OrganizationChart(log.Before);
        var opened = ChartLayout.Compute(chart, fonts);
        var read = opened.Read;
        var pages = opened.Pages;
        GroupLayout? laidOut = null;
        // The program routes every connector each time it draws the chart (0x44F1E4, 0x44FFA1), which keeps an offset
        // within the boxes' gap; a connector just drawn is routed with its offsets unset.
        var live = Connectors(log, chart, opened);
        foreach (var connector in live)
            Route(opened, connector, drawn: false);
        for (int k = 0; k < log.Steps.Count; k++)
        {
            var step = log.Steps[k];
            if (step.Connect is { } connect)
            {
                var connector = new LiveConnector(step.Group, step.Index, connect.From, connect.Group, connect.Index, connect.To, connect.Record);
                live.Add(connector);
                Route(laidOut is null ? opened : ChartLayout.Placed(Rendering.Chart.From(chart), fonts, read, laidOut, pages), connector, drawn: true);
                continue;
            }

            var edit = BeginOn(chart, read);
            if (step.Copy is { } copy)
            {
                // Copy changes no box: the copy is made again from the chart laid out. Select > All first selects
                // every box and line, which the program doesn't lay out again either.
                if (copy.All)
                {
                    edit.SelectAll();
                    copy.Copied.Replayed = edit.CopyChart();
                    edit.Commit();
                    read = edit.Renumbered();
                }
                else
                {
                    var from = edit.Group(step.Group) ?? throw new InvalidOperationException($"The copy's group {step.Group} isn't in the chart.");
                    copy.Copied.Replayed = edit.CopyOf(from, step.Index, copy.Scope, copy.Cut);
                }

                continue;
            }

            if (step.Deselect)
            {
                // Deselecting changes no box, so the program doesn't lay the chart out again.
                edit.Deselect();
                edit.Commit();
                read = edit.Renumbered();
                continue;
            }

            var group = edit.Group(step.Group) ?? throw new InvalidOperationException($"The edit's group {step.Group} isn't in the chart.");
            if (step.Paste is { Refused: true })
            {
                // A paste refused as too large when it was made changed nothing but the selection: the box pasted on is
                // selected alone and current, which the save keeps when it was the last edit.
                if (k == log.Steps.Count - 1)
                    refused.Add((edit.BoxOf(group.Entries[step.Index])!, step, true));
                edit.Select(group, step.Index);
                edit._current = (group.Id, step.Index);
                edit._selectionCount = 1;
                edit.Commit();
                read = edit.Renumbered();
                (pages, _, laidOut) = edit.LayOut(read, fonts, clear: false);
                Follow(live, edit);
                if (live.Count > 0)
                {
                    var now = ChartLayout.Placed(Rendering.Chart.From(chart), fonts, read, laidOut, pages);
                    foreach (var connector in live)
                        RouteAfterEdit(now, pages, connector);
                }

                continue;
            }

            // A paste the program refuses leaves the chart as it was, so the groups before it are kept apart.
            var readBefore = step.Paste is null ? read : read with
            {
                Groups = Array.ConvertAll(read.Groups, g => g?.CopyAs(g.Id)),
                Levels = read.Levels.Copy(),
            };
            var recordsBefore = step.Paste is null ? null : chart.ToBytes();
            bool clear = step.Tool is null && step.Text is null && step.Change is null && step.Move is null && step.Paste is null;
            if (step.Paste is { } pasted)
            {
                edit.Paste(group, step.Index, pasted.Copied.Replayed ?? pasted.Copied.Clip);
            }
            else if (step.Move is { } move)
            {
                var to = edit.Group(move.Group) ?? throw new InvalidOperationException($"The move's group {move.Group} isn't in the chart.");
                edit.Move(group, step.Index, to, move.Index, move.Placement);
            }
            else if (step is { Lines: true, Change: { } all })
            {
                edit.AllLines(all);
            }
            else if (step.Change is { } change)
            {
                edit.Command(group, step.Index, change, step.Whole);
            }
            else if (step.Text is { } text)
            {
                (edit.BoxOf(group.Entries[step.Index]) ?? throw new InvalidOperationException("The edit's box has no records."))
                    .ReplaceText(step.Field, text);
                edit.Typed(group, step.Index);
            }
            else if (clear)
            {
                edit.Select(group, step.Index);
                edit._current = (group.Id, step.Index);
                edit.Clear();
            }
            else
            {
                edit.Add(group, step.Index, step.Tool!.Value);
            }

            edit.Commit();
            read = edit.Renumbered();
            (pages, var result, laidOut) = edit.LayOut(read, fonts, clear);
            Follow(live, edit);
            if (result == LayoutResult.TooBig && step.Text is not null)
            {
                // Laid out, the chart would be larger than 22 by 17 inches: when the typing ends (0x48141B) the
                // program says so (string 21) and puts the box's text back (0x4811B3), leaving the box selected.
                edit = BeginOn(chart, read);
                group = edit.Group(step.Group)!;
                var box = edit.BoxOf(group.Entries[step.Index])!;
                refused.Add((box, step, k == log.Steps.Count - 1));
                box.TextRecord(step.Field)!.Value = step.OldText!;
                edit.Typed(group, step.Index);
                edit.Select(group, step.Index);
                edit._current = (group.Id, step.Index);
                edit.Commit();
                read = edit.Renumbered();
                (pages, _, laidOut) = edit.LayOut(read, fonts, clear: false);
                Follow(live, edit);
            }
            else if (result == LayoutResult.TooBig && step.Paste is not null)
            {
                // Laid out, the chart would be larger than 22 by 17 inches: the program says so and leaves the chart as
                // it was before the paste, with the box pasted on selected (docs/editing.md#copy-cut-and-paste).
                // Box.Paste finds this with the fonts it is given and marks the step refused, so only a save with other
                // fonts gets here, and only the last edit can be undone.
                for (int later = k + 1; later < log.Steps.Count; later++)
                {
                    if (log.Steps[later] is not ({ Copy: not null } or { Deselect: true }))
                        throw new InvalidOperationException("A paste fitted the chart with the fonts it was made with, but not with the fonts it is saved with.");
                }

                chart.Records.Clear();
                chart.Records.AddRange(new OrganizationChart(recordsBefore!).Records);
                edit = BeginOn(chart, readBefore);
                group = edit.Group(step.Group)!;
                refused.Add((edit.BoxOf(group.Entries[step.Index])!, step, k == log.Steps.Count - 1));
                edit.Select(group, step.Index);
                edit._current = (group.Id, step.Index);
                edit._selectionCount = 1;
                edit.Commit();
                read = edit.Renumbered();
                (pages, _, laidOut) = edit.LayOut(read, fonts, clear: false);
                Follow(live, edit);
            }

            if (live.Count > 0)
            {
                var now = ChartLayout.Placed(Rendering.Chart.From(chart), fonts, read, laidOut, pages);
                foreach (var connector in live)
                    RouteAfterEdit(now, pages, connector);
            }
        }

        // Where each refused box is once the edits are done, which is where it is in the chart edited.
        var done = BeginOn(chart, read);
        var where = new List<RefusedText>(refused.Count);
        foreach (var (box, step, last) in refused)
        {
            var (group, index) = done.Locate(box);
            where.Add(new RefusedText(group.Id, index, step.Field, step.OldText, last, step.Paste is { Refused: false } p ? p.Before : null));
        }

        return (read, pages, where);
    }

    /// <summary>
    /// Puts back in <paramref name="chart"/> what the program refused of its edits: each typed text that made the chart
    /// too large has its old text back, each paste that did loses the template it added, and when the last edit was
    /// refused its box is the current box
    /// (docs/editing.md#typing-a-boxs-text).
    /// </summary>
    public static void Undo(OrganizationChart chart, List<RefusedText> refused)
    {
        // A refused paste, which no edit follows, puts back the records as they were before it.
        foreach (var text in refused)
        {
            if (text.BeforePaste is { } before)
            {
                chart.Records.Clear();
                chart.Records.AddRange(new OrganizationChart(before).Records);
            }
        }

        var edit = Begin(chart);
        foreach (var text in refused)
        {
            var group = edit.Group(text.Group)!;
            if (text.OldText is not null)
                edit.BoxOf(group.Entries[text.Index])!.TextRecord(text.Field)!.Value = text.OldText;

            if (text.Last && edit._info is { } info)
            {
                (info.CurrentBoxGroupId, info.CurrentBoxPosition) = ((short)text.Group, (short)text.Index);
                chart.CurrentBoxIsSet = true;
            }
        }
    }

    private static ChartEdit BeginOn(OrganizationChart chart, ChartGroups read)
    {
        var root = chart.Records.OfType<OrganizationChartSubstream>().First();
        var canvas = ProgramSave.Find(root, OrganizationChartRecordId.CanvasSection)!;
        var info = ProgramSave.Find(root, OrganizationChartRecordId.GlobalInfoSection)?.Records.OfType<GlobalInfoRecord>().FirstOrDefault();
        return new ChartEdit(chart, canvas, info, read, read.Levels);
    }

    // The groups as the program holds them after the edit, numbered as the records the edit wrote: each entry takes
    // its box's number and record from the records read again, and the texts are as the records give them.
    private ChartGroups Renumbered()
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
    private (Pages Pages, LayoutResult Result, GroupLayout Groups) LayOut(ChartGroups read, FontCatalog fonts, bool clear)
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
        var result = layout.LayOut(top, read.SubtreeGap, force: false);
        return (Pages.Settle(_chart, read, layout), result, layout);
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
