using OrgPlusChartReader.Rendering;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader;

/// <summary>
/// The boxes Edit &gt; Copy or Cut took, which <see cref="Box.Paste"/> puts below another box (docs/editing.md#copy-cut-and-paste).
/// They hold copies of the boxes' records, so later edits of the chart don't change them.
/// </summary>
public sealed class CopiedBoxes
{
    internal CopiedBoxes(ChartEdit.Clip clip) => Clip = clip;

    /// <summary>The boxes as the copy found them in the chart's records.</summary>
    internal ChartEdit.Clip Clip { get; }

    /// <summary>The boxes as the copy found them in the chart laid out, which <see cref="ChartEdit.Replay"/> sets when
    /// it makes the copy again.</summary>
    internal ChartEdit.Clip? Replayed { get; set; }

    /// <summary>How many boxes were copied, the boxes of copied branches included.</summary>
    public int Count => Clip.Count;
}

/// <summary>An Edit &gt; Paste in an edit log: what it pasted, and the chart's file before it, which a paste the program
/// refuses puts back.</summary>
internal sealed record PasteStep(CopiedBoxes Copied, byte[] Before)
{
    // The program refused the paste as too large, so it changed nothing but the selection.
    public bool Refused { get; set; }
}

/// <summary>An Edit &gt; Copy in an edit log: what it took, and where its result goes.</summary>
internal sealed record CopyStep(CopiedBoxes Copied, CopyScope Scope, bool Cut, bool All);

// Edit > Copy (0x40A649) and Paste (0x40FD93) of boxes: Copy keeps the selected boxes, and the branches below those
// whose branch was selected, in a store of its own; Paste hangs them below the selected box.
internal sealed partial class ChartEdit
{
    /// <summary>A copied box: its entry's look, its records, and the boxes copied below it.</summary>
    internal sealed record ClipBox(BoxEntry Entry, List<OrganizationChartRecord> Records, ClipGroup? Below);

    /// <summary>A group of copied boxes, with the look its first box's group had.</summary>
    internal sealed record ClipGroup(int Style, GroupFlags Flags, int Extra, Look Look, List<ClipBox> Boxes)
    {
        /// <summary>How many of the group's first lines were selected when it was copied.</summary>
        public int SelectedLines { get; init; }
    }

    /// <summary>What Copy kept: the copied boxes as groups, and whether every box of the chart was.</summary>
    internal sealed record Clip(ClipGroup Top, bool All)
    {
        public int Count => Counted(Top);

        private static int Counted(ClipGroup group)
        {
            int n = 0;
            foreach (var box in group.Boxes)
                n += ((box.Entry.Flags & EntryFlags.Silent) == 0 ? 1 : 0) + (box.Below is { } below ? Counted(below) : 0);
            return n;
        }
    }

    /// <summary>Edit &gt; Copy, or with <paramref name="cut"/> the copy Edit &gt; Cut makes, with the box selected alone,
    /// with its branch (Select &gt; Branch), or with its group (Select &gt; Group).</summary>
    public static CopiedBoxes Copy(Box box, CopyScope scope, bool cut = false)
    {
        var edit = Begin(box.Chart);
        var (group, index) = edit.Locate(box);
        // A box beside silent positions that may stand anywhere, which only a chart's records make, can't be copied:
        // the program says the group would pass 100 boxes, and copies and takes out nothing.
        if ((group.Flags & GroupFlags.SilentAnywhere) != 0)
        {
            edit.SelectOnly(group, index);
            throw new InvalidOperationException("Unable to complete this operation because it would put more than the maximum number of boxes (100) in the same group.");
        }

        var copied = new CopiedBoxes(edit.CopyOf(group, index, scope, cut));
        edit.Log(null, group, index, copy: new CopyStep(copied, scope, cut, All: false));
        return copied;
    }

    /// <summary>Edit &gt; Copy with every box selected (Select &gt; All).</summary>
    public static CopiedBoxes CopyAll(OrganizationChart chart)
    {
        var edit = Begin(chart);
        var top = edit.Group(edit.RootId) ?? throw new InvalidOperationException("The chart has no top group.");
        edit.SelectAll();
        var copied = new CopiedBoxes(edit.CopyChart());
        edit.Log(null, top, 0, copy: new CopyStep(copied, CopyScope.Box, Cut: false, All: true));
        edit.Commit();
        return copied;
    }

    // What Copy takes with the box selected: the box, its branch or its group. With every box of the chart selected,
    // Copy copies the whole chart as it is (0x40A4FD), its selection included; Cut never does.
    private Clip CopyOf(Group group, int index, CopyScope scope, bool cut)
    {
        // Co-managers share one branch, which hangs below their silent position: Select > Branch on one selects them
        // all and that branch.
        if (scope == CopyScope.Branch && group.Style == 34)
        {
            var all = CopyTree(group);
            var clipped = new Clip(all, All: false);
            return !cut && clipped.Count == BoxCount() ? CopyChart() : clipped;
        }

        var boxes = new List<ClipBox>();
        for (int i = 0; i < group.Count - group.Extra; i++)
        {
            if ((group.Entries[i].Flags & EntryFlags.Silent) == 0 && (scope == CopyScope.Group || i == index))
                boxes.Add(CopyBox(group, i, scope == CopyScope.Branch));
        }

        var clip = new Clip(CopyGroup(group, boxes, whole: false), All: false);
        return !cut && clip.Count == BoxCount() ? CopyChart() : clip;
    }

    // Every box of the chart, each selected as Copy finds it.
    private Clip CopyChart()
    {
        var top = Group(RootId) ?? throw new InvalidOperationException("The chart has no top group.");
        var tree = CopyTree(top);
        Select(tree);
        return new Clip(tree, All: true);

        static void Select(ClipGroup group)
        {
            for (int i = 0; i < group.Boxes.Count; i++)
            {
                var box = group.Boxes[i];
                if ((box.Entry.Flags & EntryFlags.Silent) == 0)
                {
                    var entry = box.Entry;
                    entry.Kind |= EntryKind.Selected;
                    group.Boxes[i] = box with { Entry = entry };
                }

                if (box.Below is { } below)
                    Select(below);
            }
        }
    }

    private int BoxCount()
    {
        int n = 0;
        foreach (var g in _groups)
        {
            if (g is null)
                continue;
            for (int i = 0; i < g.Count; i++)
            {
                if ((g.Entries[i].Flags & EntryFlags.Silent) == 0)
                    n++;
            }
        }

        return n;
    }

    // Select > All: every box is selected, and the current box's group is unset.
    private void SelectAll()
    {
        foreach (var g in _groups)
        {
            if (g is null)
                continue;
            foreach (ref var entry in g.Entries.AsSpan())
            {
                if ((entry.Flags & EntryFlags.Silent) == 0)
                    entry.Kind |= EntryKind.Selected;
            }

            // And every line, as Select > Group selects a group's.
            for (int s = 0; s < g.LineCount && s < g.Segments.Length; s++)
                g.Segments[s].Flags |= 0x100;
        }

        _current = (-1, _info?.CurrentBoxPosition ?? 0);
    }

    // A copied group: its style and look, and either the boxes chosen from it, with the silent position a group of
    // assistants ends in, or all of it.
    private ClipGroup CopyGroup(Group group, List<ClipBox> boxes, bool whole)
    {
        int extra = whole ? group.Extra : Math.Min(group.Extra, 1);
        if (!whole && extra > 0)
            boxes.Add(CopySilent(group, group.Count - 1, below: false));
        int first;
        for (first = 0; first < group.Count - 1 && (group.Entries[first].Flags & EntryFlags.Silent) != 0; first++)
        {
        }

        int lines = 0;
        while (whole && lines < group.LineCount && lines < group.Segments.Length && (group.Segments[lines].Flags & 0x100) != 0)
            lines++;
        return new ClipGroup(group.Style, group.Flags & GroupFlags.SilentAnywhere, extra,
            Look.Of(this, group, first, ownSize: true), boxes) { SelectedLines = lines };
    }

    // A group and everything below it.
    private ClipGroup CopyTree(Group group)
    {
        var boxes = new List<ClipBox>(group.Count);
        for (int i = 0; i < group.Count; i++)
        {
            boxes.Add((group.Entries[i].Flags & EntryFlags.Silent) != 0
                ? CopySilent(group, i, below: true)
                : CopyBox(group, i, branch: true));
        }

        return CopyGroup(group, boxes, whole: true);
    }

    private ClipBox CopySilent(Group group, int index, bool below) =>
        new(group.Entries[index], [], below && Group(group.Entries[index].Below) is { } child ? CopyTree(child) : null);

    private ClipBox CopyBox(Group group, int index, bool branch)
    {
        ref readonly var entry = ref group.Entries[index];
        var records = new List<OrganizationChartRecord>();
        if (RecordsOf(entry) is { } own)
        {
            for (int i = own.Index; i < own.End; i++)
                records.Add(Copy(own.List[i]));
        }

        var copy = entry;
        copy.Places = (FieldPlace[])entry.Places.Clone();
        copy.SparePlaces = null;
        return new ClipBox(copy, records, branch && Group(entry.Below) is { } child ? CopyTree(child) : null);
    }

    /// <summary>Edit &gt; Paste with the box selected alone.</summary>
    public static IReadOnlyList<Box> Paste(Box box, CopiedBoxes copied, FontCatalog fonts)
    {
        var chart = box.Chart;
        var before = chart.ToBytes();
        var held = chart.HeldBoxes();
        var edit = Begin(chart);
        var (group, index) = edit.Locate(box);
        var step = new PasteStep(copied, before);
        edit.Log(null, group, index, paste: step);
        var made = edit.Paste(group, index, copied.Clip);
        var written = edit.Commit();

        // The program lays the chart out after the paste, and refuses one that makes it larger than 22 by 17 inches
        // (docs/editing.md#copy-cut-and-paste): the chart goes back to how it was, and later edits are made on that.
        var (_, _, refused) = Replay(chart.Edits!, fonts);
        if (refused.Exists(r => ReferenceEquals(r.BeforePaste, before)))
        {
            step.Refused = true;
            chart.Restore(before, held);
            throw new InvalidOperationException("Your chart cannot exceed the MS Organization Chart size limit (22 x 17 inches).");
        }

        return [.. made.Select(r => chart.BoxFor(written[r]))];
    }

    // Hangs the copied boxes below the box (0x40FD93). They are made into groups of their own (0x40F279), each box
    // counted in its level with the size it had when it was copied. With no group below the box they hang there
    // (0x4281FA); otherwise that group is taken off (0x42932D), the copied boxes are put into it as groups are joined
    // (0x4191F5), and it hangs there again. Every pasted box is then to be measured again (flag 2, from 0x40EE23).
    // Returns the new boxes' records.
    private List<int> Paste(Group group, int index, Clip clip)
    {
        var made = new List<int>();
        ref var target = ref group.Entries[index];
        if (clip.Count == 1 && !ShowsAnything(target))
        {
            // One box pasted onto a box that shows nothing, such as one a tool has just made, fills it: the box takes
            // the copied box's records, and nothing is added below it.
            _boxes[target.Record] = new ProgramSave.BoxRecords([.. clip.Top.Boxes[0].Records.Select(Copy)], 0);
            made.Add(target.Record);
            target.Kind |= EntryKind.Unsized;
            MarkUp(group);
            Select(group, index);
            _current = (group.Id, index);
            return made;
        }

        // Paste acts on the box selected alone; the pasted boxes are selected only as a copy of the whole chart left them,
        // and the window still counts the one box.
        Select(group, index);
        _selectionCount = 1;
        var top = Graft(clip.Top, made, clip.All);
        // Below a co-manager the boxes go below the group's silent position, as the Subordinate tool's do.
        int at = group.Style == 34 ? group.Count - 1 : index;
        if (Group(group.Entries[at].Below) is not { } below)
        {
            Attach(group, at, top, keepBelow: false, levels: true);
        }
        else
        {
            Detach(group, at);
            (below.Parent, below.ParentEntry) = (-1, 0);
            SetLevels(top, below.Depth, below.Level, _levels);
            Merge(ref below, top, -1, keepAnywhere: true);
            Attach(group, at, below, keepBelow: false);
        }

        // The pasted boxes are to be measured again where they ended up, which a merge may have moved them to.
        var pasted = new HashSet<int>(made);
        foreach (var g in _groups)
        {
            if (g is null)
                continue;
            for (int i = 0; i < g.Count; i++)
            {
                if ((g.Entries[i].Flags & EntryFlags.Silent) == 0 && pasted.Contains(g.Entries[i].Record))
                {
                    g.Entries[i].Kind |= EntryKind.Unsized;
                    MarkUp(g);
                }
            }
        }

        AddPastedTemplate();
        MarkUp(group);
        _current = (group.Id, index);
        return made;
    }

    // Whether a box shows text or a label: the measure's flag 0x10 (EntryKind.Shown), which a box's text of some
    // length, labelled, or of kind 1 sets. Read here from the box's texts, which the edit holds before any measure.
    private bool ShowsAnything(in BoxEntry entry)
    {
        if ((uint)entry.Box >= (uint)_read.Texts.Length || _read.Texts[entry.Box] is not { } texts)
            return false;
        for (int slot = 0; slot < TextCollection.Slots; slot++)
        {
            if (texts[slot] is { } text && (text.Kind == 1 || text.Length != 0 || (text.Flags & TextFlags.Labelled) != 0))
                return true;
        }

        return false;
    }

    // The copied boxes as new groups: each copied group with its style, lines and gaps.
    private Group Graft(ClipGroup from, List<int> made, bool selected)
    {
        Group? group = null;
        var rect = new Bounds(0, 0, NewBoxWidth, NewBoxWidth);
        foreach (var box in from.Boxes)
        {
            bool silent = (box.Entry.Flags & EntryFlags.Silent) != 0;
            int record = silent ? -1 : PastedRecords(box, made);
            int at;
            if (group is null)
            {
                group = NewGroup(from.Style, rect, record, box.Entry.Flags & ~EntryFlags.Silent);
                group.Flags |= from.Flags;
                SetLines(group, from.Look);
                SetGaps(group, from.Look);
                group.ParentOver = from.Look.NewParentOver;
                at = 0;
            }
            else
            {
                at = group.Count;
                Insert(group, at, record, rect, box.Entry.Template, box.Entry.Flags & ~EntryFlags.Silent);
            }

            if (silent)
            {
                MakeSilent(group, at, box.Entry.LevelBelow);
                ref var silentEntry = ref group.Entries[at];
                silentEntry.Flags = box.Entry.Flags & ~EntryFlags.ChainBelow;
                // It keeps the copied silent position's sizes, the stored one the save writes included.
                (silentEntry.StoredWidth, silentEntry.StoredHeight) = (box.Entry.StoredWidth, box.Entry.StoredHeight);
                (silentEntry.OwnWidth, silentEntry.OwnHeight) = (box.Entry.OwnWidth, box.Entry.OwnHeight);
                (silentEntry.SharedWidth, silentEntry.SharedHeight) = (box.Entry.SharedWidth, box.Entry.SharedHeight);
            }
            else
            {
                Overlay(ref group.Entries[at], box.Entry, selected);
            }

            if (box.Below is { Boxes.Count: > 0 } below)
                Attach(group, at, Graft(below, made, selected), keepBelow: false);
        }

        group!.Extra = from.Extra;
        // A copied group's lines stay selected as they were, as far as it had lines.
        GroupReader.ResizeSegments(group, GroupReader.SegmentRoom(group.Count));
        for (int s = 0; s < from.SelectedLines && s < group.Segments.Length; s++)
            group.Segments[s].Flags |= 0x100;
        return group;
    }

    // A pasted entry is the copied one in its new place: the place's record, number, links and level are kept, and
    // nothing is yet anchored to it or hangs below it. It stays selected only from a copy of the whole chart.
    private static void Overlay(ref BoxEntry entry, in BoxEntry copied, bool selected)
    {
        var (record, box, below, depthBelow, order, anchored, levelBelow) =
            (entry.Record, entry.Box, entry.Below, entry.DepthBelow, entry.Order, entry.Anchored, entry.LevelBelow);
        entry = copied;
        entry.Places = (FieldPlace[])copied.Places.Clone();
        entry.SparePlaces = null;
        (entry.Record, entry.Box, entry.Below, entry.DepthBelow, entry.Order, entry.Anchored, entry.LevelBelow) =
            (record, box, below, depthBelow, order, anchored, levelBelow);
        entry.Flags &= ~(EntryFlags.Silent | EntryFlags.ChainBelow);
        entry.Kind &= ~(EntryKind.Unsized | EntryKind.UnsizedBelow | (selected ? 0 : EntryKind.Selected));
    }

    private int PastedRecords(ClipBox box, List<int> made)
    {
        _boxes.Add(new ProgramSave.BoxRecords([.. box.Records.Select(Copy)], 0));
        made.Add(_boxes.Count - 1);
        return _boxes.Count - 1;
    }

    // Paste adds the copied store's own first template to the chart's with the next id (0x40EAD0): the boxes' templates
    // are found among the chart's, and this one is added each time.
    private void AddPastedTemplate()
    {
        if (ProgramSave.Find(_canvas, OrganizationChartRecordId.BoxTemplateSection) is not { } section)
            return;
        var templates = section.Records.OfType<BoxTemplateRecord>().ToList();
        if (templates.FirstOrDefault(t => t.TemplateId == 0) is not { } first)
            return;
        var copy = (BoxTemplateRecord)Copy(first);
        copy.TemplateId = (ushort)(templates.Max(t => t.TemplateId) + 1);
        section.Records.Insert(section.Records.IndexOf(templates[^1]) + 1, copy);
    }
}

/// <summary>What Edit &gt; Copy takes with a box selected.</summary>
public enum CopyScope
{
    /// <summary>The box alone.</summary>
    Box,

    /// <summary>The box and every box below it (Select &gt; Branch).</summary>
    Branch,

    /// <summary>Every box of the box's group (Select &gt; Group).</summary>
    Group,
}
