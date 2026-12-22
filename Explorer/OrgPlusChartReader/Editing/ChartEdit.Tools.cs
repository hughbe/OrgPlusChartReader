using OrgPlusChartReader.Rendering;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader;

// The box tools (docs/editing.md#the-box-tools): 0x4140DD works out where the box goes and 0x41179E makes it.
internal sealed partial class ChartEdit
{
    private const int Foreground = 0, Background = 0xFFFFFF;

    /// <summary>Uses a box tool on <paramref name="source"/>, and returns the new box.</summary>
    public static Box AddBox(Box source, BoxTool tool)
    {
        var edit = Begin(source.Chart);
        var (group, index) = edit.Locate(source);
        if (edit.RefusesTool(group, index, tool))
        {
            edit.SelectOnly(group, index);
            throw new InvalidOperationException("Unable to complete operation. You may be out of memory or disk space.");
        }

        edit.Log(tool, group, index);
        var (made, at) = edit.Add(group, index, tool);
        int record = made.Entries[at].Record;
        var written = edit.Commit();
        return source.Chart.BoxFor(written[record]);
    }

    // The Subordinate tool walks down past groups whose silent positions may stand anywhere to the group below the last
    // of them. A group the program makes that way holds only silent positions, each with a group below; one whose
    // records put a box last, with nothing below it, leaves the walk no group, and the program fails with "out of
    // memory" and changes nothing (docs/editing.md#the-box-tools).
    private bool RefusesTool(Group group, int index, BoxTool tool)
    {
        if (tool != BoxTool.Subordinate)
            return false;
        int offset = group.Style == 34 ? group.Count - 1 - index : 0;
        for (var below = Group(group.Entries[index + offset].Below); below is not null;)
        {
            if ((below.Flags & GroupFlags.SilentAnywhere) == 0 && !ProgramSave.EndsSilent(below.Style))
                return false;
            int last = below.Entries[below.Count - 1].Below;
            if (Group(last) is not { } next)
                return (below.Flags & GroupFlags.SilentAnywhere) != 0 && (below.Entries[below.Count - 1].Flags & EntryFlags.Silent) == 0;
            below = next;
        }

        return false;
    }

    public static void Select(Box box)
    {
        var edit = Begin(box.Chart);
        var (group, index) = edit.Locate(box);
        edit.SelectOnly(group, index);
    }

    // A click on the box: it is selected alone and current, and nothing else changes.
    internal void SelectOnly(Group group, int index)
    {
        Action<ChartEdit, Group, int> nothing = static (_, _, _) => { };
        Log(null, group, index, change: nothing);
        Command(group, index, nothing);
        Commit();
    }

    // What a new box takes from the box a tool was used on and from its group, and the window's settings for new
    // groups (0x41179E's first reads).
    internal struct Look
    {
        public int Width, Height;
        public int BorderOuter, BorderGap, BorderInner, BorderStyle;
        public int ShadowType, ShadowColour, ShadowHighlight, ShadowX, ShadowY;
        public Bounds ShadowBounds;
        public int Template, TemplateKind, FillColour, BorderColour, Shape;
        public double ShapeRatio;
        public bool Borderless, Listed;
        public EntryFlags Flags;
        public int LineThickness, LineColour, LineShadow, LineShadowColour, LineShadowHighlight, LineShadowX, LineShadowY;
        public int ParentToLine, HorizontalGap, VerticalGap, LineToBox, Field88;
        public int NewStyle, NewParentOver, AssistantStyle;

        // The box at (group, index), with a new box's size from the preferences, or, when the tool goes on into a group
        // below, the size of the box it goes beside.
        public static Look Of(ChartEdit edit, Group group, int index, bool ownSize)
        {
            ref readonly var e = ref group.Entries[index];
            return new Look
            {
                Width = ownSize ? e.StoredWidth : NewBoxWidth,
                Height = ownSize ? e.StoredHeight : NewBoxHeight,
                BorderOuter = e.BorderOuter, BorderGap = e.BorderGap, BorderInner = e.BorderInner, BorderStyle = e.BorderStyle,
                ShadowType = e.ShadowType, ShadowColour = e.ShadowColour, ShadowHighlight = e.ShadowHighlight,
                ShadowX = e.ShadowX, ShadowY = e.ShadowY, ShadowBounds = e.Shadow,
                Template = e.Template, TemplateKind = e.TemplateKind, FillColour = e.FillColour, BorderColour = e.BorderColour,
                Shape = e.Shape, ShapeRatio = e.ShapeRatio,
                Borderless = (e.Kind & EntryKind.Borderless) != 0, Listed = (e.Kind & EntryKind.Listed) != 0,
                Flags = e.Flags,
                LineThickness = group.LineThickness, LineColour = group.LineColour, LineShadow = group.LineShadow,
                LineShadowColour = group.LineShadowColour, LineShadowHighlight = group.LineShadowHighlight,
                LineShadowX = group.LineShadowX, LineShadowY = group.LineShadowY,
                ParentToLine = ownSize ? group.ParentToLine : NewGroupParentToLine,
                HorizontalGap = group.HorizontalGap, VerticalGap = group.VerticalGap, LineToBox = group.LineToBox,
                Field88 = group.Field88,
                // The window keeps these as the program's own style numbers (0x41179E reads +0x1F6 and +0x1FE).
                NewStyle = edit.Info?.GroupsStyle is { } style ? GroupReader.InternalStyle((int)style) : 0,
                NewParentOver = edit.Info?.GroupStyleParameter ?? 0,
                AssistantStyle = GroupReader.InternalStyle(edit.Info?.DefaultAssistantStyle ?? 25),
            };
        }
    }

    // 0x41179E for one box. Returns where the new box is selected: the new box, or for the Manager tool the place the
    // box was, which the new box takes.
    private (Group Group, int Index) Add(Group group, int index, BoxTool tool)
    {
        var look = Look.Of(this, group, Math.Min(index, group.Count - group.Extra - 1), ownSize: false);
        index = Math.Min(index, group.Count - group.Extra - 1);
        int offset = 0, belowBefore = -1;
        if (tool is BoxTool.Manager or BoxTool.ManagerOfSome
            && (group.Style == 34 || ProgramSave.EndsSilent(group.Style) && group.Count == 2))
        {
            tool = BoxTool.ManagerOfGroup;
        }

        if (tool is BoxTool.Subordinate or BoxTool.Assistant)
        {
            // Below a co-manager the box goes below the group's silent position.
            if (group.Style == 34)
                offset = group.Count - 1 - index;
            belowBefore = group.Entries[index + offset].Below;
            if (Group(belowBefore) is { } below)
            {
                // A subordinate goes last in the group below, past assistants and silent positions that may be anywhere
                // down to the first group that has neither, or below the last silent position when none is below it.
                // An assistant goes beside the last assistant, or into a group of its own when the box has none.
                int lastBelow = below.Entries[below.Count - 1].Below;
                bool anywhere = (below.Flags & GroupFlags.SilentAnywhere) != 0;
                bool endsSilent = ProgramSave.EndsSilent(below.Style);
                bool on = tool != BoxTool.Assistant || endsSilent;
                if (tool == BoxTool.Assistant)
                    endsSilent = false;
                if (on)
                {
                    (group, index, tool) = (below, below.Count - 1 - below.Extra, BoxTool.CoWorkerRight);
                }

                while (true)
                {
                    if (!anywhere && !endsSilent || !on)
                    {
                        if (tool == BoxTool.CoWorkerRight)
                            look = Look.Of(this, group, index, ownSize: true) with
                            {
                                NewStyle = look.NewStyle, NewParentOver = look.NewParentOver, AssistantStyle = look.AssistantStyle,
                            };
                        break;
                    }

                    if (Group(lastBelow) is not { } next)
                    {
                        (tool, offset) = (BoxTool.Subordinate, 1);
                        break;
                    }

                    (group, index, tool) = (next, next.Count - 1 - next.Extra, BoxTool.CoWorkerRight);
                    anywhere = (next.Flags & GroupFlags.SilentAnywhere) != 0;
                    endsSilent = ProgramSave.EndsSilent(next.Style);
                    lastBelow = next.Entries[next.Count - 1].Below;
                }
            }
        }

        if (tool == BoxTool.Subordinate && look.NewStyle == 34)
            look.AssistantStyle = 34;
        index = Math.Min(index, group.Count - group.Extra - 1);
        int record = group.Entries[index].Record;
        int anchored = group.Entries[index].Anchored;
        if (look.NewStyle > 28)
            (look.NewStyle, look.Listed) = (0, false);
        int parent = group.Parent, parentEntry = group.ParentEntry;
        if (tool == BoxTool.ManagerOfGroup && group.Count == 1)
            tool = BoxTool.Manager;
        var flags = tool == BoxTool.Manager ? look.Flags : look.Flags & ~(EntryFlags.Hidden | EntryFlags.GroupsHidden);
        var rect = new Bounds(0, 0, NewBoxWidth, NewBoxWidth);

        Group target;
        int at;
        var selected = (Group: group, Index: index);
        switch (tool)
        {
            case BoxTool.Subordinate:
            {
                target = NewGroup(look.NewStyle, rect, NewBox(record), flags);
                SetLines(target, look);
                target.ParentOver = look.NewParentOver;
                SetGaps(target, look);
                Attach(group, index + offset, target, keepBelow: false, levels: true);
                at = 0;
                break;
            }
            case BoxTool.CoWorkerLeft:
            case BoxTool.CoWorkerRight:
                at = tool == BoxTool.CoWorkerLeft ? index : index + 1;
                Insert(group, at, NewBox(record), rect, look.Template, flags, levels: true);
                target = group;
                break;
            case BoxTool.Manager:
            {
                // The new box takes the box's place, and the box goes into a group below it with the boxes below it.
                target = NewGroup(look.NewStyle, rect, NewBox(record), flags);
                SetGaps(target, look);
                SetLines(target, look);
                target.ParentOver = look.NewParentOver;
                ref var moved = ref target.Entries[0];
                int made = moved.Record;
                moved.Record = record;
                moved.Anchored = anchored;
                moved.Kind |= EntryKind.UnsizedBelow;
                Attach(group, index, target, keepBelow: true, levels: true);
                ref var place = ref group.Entries[index];
                place.Record = made;
                place.Anchored = 0;
                // The new box is counted in its level again, unmeasured: a level the box had set is worked out again.
                // Its place is marked as having boxes below it to measure, so the box is measured in the same pass.
                place.Kind |= EntryKind.Unsized | EntryKind.UnsizedBelow;
                if (_levels is not null && (place.Flags & (EntryFlags.SharesWidth | EntryFlags.SharesHeight)) != 0)
                {
                    _levels.Remove(group, ref place, index);
                    place.Kind |= EntryKind.Unsized;
                    _levels.Add(group, ref place, index);
                }
                // What names the box by its place goes with it (its connectors, +0xC4).
                (moved.Order, place.Order) = (place.Order, 0);
                place.Flags &= ~(EntryFlags.Hidden | EntryFlags.GroupsHidden);
                at = 0;
                break;
            }
            case BoxTool.Assistant:
            {
                if (look.AssistantStyle is 23 or 25 or 29)
                    look.ParentToLine = 0;
                target = NewGroup(look.AssistantStyle, rect, NewBox(record), flags);
                SetGaps(target, look);
                if (belowBefore >= 0)
                    Detach(group, index);
                Attach(group, index + offset, target, keepBelow: false, levels: true);
                Insert(target, 1, -1, rect, 0, 0);
                SetLines(target, look);
                MakeSilent(target, 1, -1);
                target.Extra = 1;
                if (Group(belowBefore) is { } below)
                    Attach(target, 1, below, keepBelow: false);
                at = 0;
                break;
            }
            case BoxTool.ManagerOfGroup:
            {
                // A new box above the whole group.
                target = NewGroup(look.NewStyle, rect, NewBox(record), flags);
                target.ParentOver = look.NewParentOver;
                SetLines(target, look);
                SetGaps(target, look);
                if (Group(parent) is not { } above)
                {
                    // 0x41179E counts the new top box in its level and takes the old top group's boxes out of theirs
                    // before hanging it below (0x419A8B, 0x4291AF).
                    if (_levels is not null)
                    {
                        _levels.Add(target, ref target.Entries[0], 0);
                        _levels.RemoveSubtree(_groups, group, 0, 101);
                    }

                    Attach(target, 0, group, keepBelow: false, levels: true);
                    RootId = target.Id;
                }
                else
                {
                    group.Flags &= ~GroupFlags.ParentSilentAnywhere;
                    if ((above.Flags & GroupFlags.SilentAnywhere) != 0)
                        target.Flags |= GroupFlags.ParentSilentAnywhere;
                    Attach(above, parentEntry, target, keepBelow: true, levels: true);
                }

                at = 0;
                break;
            }
            default:
                throw new ArgumentOutOfRangeException(nameof(tool), tool, null);
        }

        TakeLook(target, at, look);
        MarkUp(group);
        if (tool != BoxTool.Manager)
            selected = (target, at);
        Select(selected.Group, selected.Index);
        _current = (selected.Group.Id, selected.Index);
        return (target, at);
    }

    // Each new box takes the box's look, with the size it was given.
    private void TakeLook(Group target, int at, in Look look)
    {
        ref var e = ref target.Entries[at];
        e.StoredHeight = look.Height;
        e.StoredWidth = look.Width;
        (e.BorderOuter, e.BorderGap, e.BorderInner, e.BorderStyle) = (look.BorderOuter, look.BorderGap, look.BorderInner, look.BorderStyle);
        (e.ShadowType, e.ShadowColour, e.ShadowHighlight, e.ShadowX, e.ShadowY) =
            (look.ShadowType, look.ShadowColour, look.ShadowHighlight, look.ShadowX, look.ShadowY);
        (e.Template, e.TemplateKind) = (look.Template, look.TemplateKind);
        (e.FillColour, e.BorderColour) = (look.FillColour, look.BorderColour);
        (e.Shape, e.ShapeRatio) = (look.Shape, look.ShapeRatio);
        e.Shadow = look.ShadowBounds;
        e.Kind = (e.Kind & ~(EntryKind.Borderless | EntryKind.Listed))
            | (look.Borderless ? EntryKind.Borderless : 0) | (look.Listed ? EntryKind.Listed : 0) | EntryKind.Unsized;
        // The box is counted in its level again with its new look (0x41A372, then 0x419A8B).
        if (_levels is not null && (e.Flags & (EntryFlags.SharesWidth | EntryFlags.SharesHeight)) != 0)
        {
            _levels.Remove(target, ref e, at);
            _levels.Add(target, ref e, at);
        }
    }

    // 0x4381F6 with flags 2 and 8: a group and each group above it are to be laid out again, and each entry a group
    // hangs from has boxes below it to measure.
    private void MarkUp(Group group)
    {
        for (var g = group; ;)
        {
            g.Flags |= GroupFlags.Stale;
            if (Group(g.Parent) is not { } parent)
                break;
            parent.Entries[g.ParentEntry].Kind |= EntryKind.UnsizedBelow;
            g = parent;
        }
    }

    /// <summary>Types a field of a box: what the program does when its text editing of the box ends.</summary>
    public static void SetText(Box box, int field, TextRecord record, string text)
    {
        var edit = Begin(box.Chart);
        var (group, index) = edit.Locate(box);
        edit.Log(null, group, index, field, text, record.Value);
        box.ReplaceText(field, text);
        edit.Typed(group, index);
        edit.Commit();
    }

    // Typing into a box (0x4C8E27): the first character opens the box's text for editing, which takes the selection
    // away and leaves the current box's group unset (the document's +0x42 is -1); its text is measured again.
    private void Typed(Group group, int index)
    {
        foreach (var g in _groups)
        {
            if (g is null)
                continue;
            foreach (ref var entry in g.Entries.AsSpan())
                entry.Kind &= ~EntryKind.Selected;
        }

        _current = (-1, index);
        group.Entries[index].Kind |= EntryKind.Unsized;
        MarkUp(group);
    }

    /// <summary>A command of the Boxes or Styles menu with <paramref name="box"/> selected alone.</summary>
    public static void Command(Box box, Action<ChartEdit, Group, int> change)
    {
        var edit = Begin(box.Chart);
        var (group, index) = edit.Locate(box);
        edit.Log(null, group, index, change: change);
        edit.Command(group, index, change);
        edit.Commit();
    }

    // The box is clicked, which selects it alone and makes it the current box, then the command changes it; the box is
    // measured again.
    private void Command(Group group, int index, Action<ChartEdit, Group, int> change, bool whole = false)
    {
        // A group command on a group a group command left selected acts on the selection as it stands, as the
        // program's next command does: a group style rebuilds the group's lines unselected, and a Boxes command
        // after it leaves them so.
        if (whole && _info!.CurrentBoxGroupId == -1 && WhollySelected(group))
        {
            change(this, group, index);
            MarkUp(group);
            return;
        }

        Select(group, index);
        if (whole)
        {
            // Select > Group (1106): every box of the group, its silent positions left out.
            for (int i = 0; i < group.Count; i++)
            {
                if ((group.Entries[i].Flags & EntryFlags.Silent) == 0)
                    group.Entries[i].Kind |= EntryKind.Selected;
            }

            // And all the group's lines (CHF_SelMsgL, 0x43A4CA, with message 0x452).
            for (int s = 0; s < group.LineCount && s < group.Segments.Length; s++)
                group.Segments[s].Flags |= 0x100;
        }

        // Select > Group unsets the current box's group (the document's +0x42 is -1) and keeps its place.
        _current = (whole ? -1 : group.Id, index);
        change(this, group, index);
        // A change can take the box out of the group, as a style on the box alone splits it (0x417636).
        if (!whole && index < group.Count)
            group.Entries[index].Kind |= EntryKind.Unsized;
        MarkUp(group);
    }

    private static bool WhollySelected(Group group)
    {
        for (int i = 0; i < group.Count; i++)
        {
            if ((group.Entries[i].Flags & EntryFlags.Silent) == 0 && (group.Entries[i].Kind & EntryKind.Selected) == 0)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Deselects every box, as the text tool does before it opens its text control (0x454ABC, called from 0x4A74B9).
    /// The current box stays.
    /// </summary>
    public static void DeselectBoxes(OrganizationChart chart)
    {
        var edit = Begin(chart);
        if (!edit.Deselect())
            return;
        // The step is logged with the chart as it was before it, then made again on the chart.
        edit = Begin(chart);
        var log = chart.Edits ??= new EditLog(chart);
        log.Steps.Add(new EditStep(null, -1, -1, Deselect: true));
        edit.Deselect();
        edit.Commit();
    }

    // Takes every box out of the selection; returns whether any was selected. The current box stays the one the
    // program holds, which after the open is the last selected box its walk found (CurrentPlace).
    private bool Deselect()
    {
        if (_current is null && _info is not null && !_chart.CurrentBoxIsSet)
        {
            short group = _info.CurrentBoxGroupId, position = group;
            int selected = 0;
            if (Group(RootId) is { } top)
                ProgramSave.WalkSelection(_read with { Groups = [.. _groups], Root = RootId }, top, ref group, ref position, ref selected);
            _current = (group, position);
        }

        bool any = false;
        foreach (var g in _groups)
        {
            if (g is null)
                continue;
            foreach (ref var entry in g.Entries.AsSpan())
            {
                any |= (entry.Kind & EntryKind.Selected) != 0;
                entry.Kind &= ~EntryKind.Selected;
            }

            any |= DeselectLines(g);
        }

        return any;
    }

    // The new box is selected alone (0x43DB0F with 0x457).
    private void Select(Group group, int index)
    {
        foreach (var g in _groups)
        {
            if (g is null)
                continue;
            foreach (ref var entry in g.Entries.AsSpan())
                entry.Kind &= ~EntryKind.Selected;
            DeselectLines(g);
        }

        group.Entries[index].Kind |= EntryKind.Selected;
    }

    // A click on a box or on the page deselects the lines Select > Group selected (flag 0x100 of a segment).
    private static bool DeselectLines(Group group)
    {
        bool any = false;
        for (int s = 0; s < group.LineCount && s < group.Segments.Length; s++)
        {
            any |= (group.Segments[s].Flags & 0x100) != 0;
            group.Segments[s].Flags &= ~0x100u;
        }

        return any;
    }

    // A copy of a box for a new one (0x4115D4): its records with every field's text cleared. Returns the new entry's
    // record.
    private int NewBox(int record)
    {
        if (RecordsOf(new BoxEntry { Record = record }) is not { } from)
            throw new InvalidOperationException("The box has no records.");
        var box = (BoxRecord)Copy(from.List[from.Index]);
        var texts = from.Find<OrganizationChartSubstream>(OrganizationChartRecordId.BoxTextPartsSection) is { } section
            ? (OrganizationChartSubstream)Copy(section) : null;
        if (texts is not null)
        {
            foreach (var r in texts.Records)
            {
                if (r is TextRecord text)
                    text.Value = "";
            }
        }

        return AddBoxRecords(box, texts);
    }

    private static OrganizationChartRecord Copy(OrganizationChartRecord record)
    {
        if (record is OrganizationChartSubstream section)
        {
            var copy = new OrganizationChartSubstream(section.Id);
            foreach (var r in section.Records)
                copy.Records.Add(Copy(r));
            return copy;
        }

        return OrganizationChartRecord.Create(record.Id, record.Payload.ToArray());
    }

    // A new group of one box (0x42662E), with its entry as 0x42613C makes one.
    private Group NewGroup(int style, Bounds rect, int record, EntryFlags flags)
    {
        var group = new Group(NewGroupId(), 1, 0, 0)
        {
            Flags = GroupFlags.Stale,
            Rect = rect,
            Parent = -1,
            ParentEntry = 0,
            Style = style,
            Field40 = 2,
            LineThickness = 2,
            LineColour = Foreground,
            LineShadowColour = Foreground,
            LineShadowHighlight = Background,
        };
        InitEntry(ref group.Entries[0], rect, record, 0, flags);
        AddGroup(group);
        return group;
    }

    // A new entry (0x42613C): unsized, with a single border, no shadow and the window's colours.
    private static void InitEntry(ref BoxEntry e, Bounds rect, int record, int template, EntryFlags flags)
    {
        e = default;
        e.Below = -1;
        e.Box = record;
        e.Record = record;
        e.Kind = EntryKind.Unsized;
        e.Rect = e.Frame = rect;
        int w = rect.Right - rect.Left, h = rect.Bottom - rect.Top;
        (e.OwnHeight, e.SharedHeight, e.StoredHeight) = (h, h, h);
        (e.OwnWidth, e.SharedWidth, e.StoredWidth) = (w, w, w);
        e.Flags = flags;
        e.LineX = e.Middle = w / 2;
        e.Template = template;
        e.TemplateKind = TemplateLayout.Class;
        (e.BorderOuter, e.BorderGap, e.BorderInner, e.BorderStyle, e.BorderPattern) = (2, 0, 0, 0x5DE, 1);
        (e.ShadowColour, e.ShadowHighlight) = (Foreground, Background);
        (e.FillColour, e.BorderColour) = (Background, Foreground);
        e.Places = [];
    }

    // Puts a new entry at `at` (0x426DD1 for one box): the group's segments grow with it, and the groups below the
    // entries after it name their new places.
    // With `levels`, the new box is counted in its level when it shares a size, as though it were measured.
    private void Insert(Group group, int at, int record, Bounds rect, int template, EntryFlags flags, bool levels = false)
    {
        group.Flags |= GroupFlags.Stale;
        at = Math.Min(at, group.Count);
        var entries = new BoxEntry[group.Count + 1];
        group.Entries.AsSpan(0, at).CopyTo(entries);
        group.Entries.AsSpan(at).CopyTo(entries.AsSpan(at + 1));
        InitEntry(ref entries[at], rect, record, template, flags);
        group.Entries = entries;
        GroupReader.ResizeSegments(group, GroupReader.SegmentRoom(group.Count));
        for (int i = at; i < group.Count; i++)
        {
            if (Group(group.Entries[i].Below) is { } below)
                (below.Parent, below.ParentEntry) = (group.Id, i);
        }

        if (levels && _levels is not null && (flags & (EntryFlags.SharesWidth | EntryFlags.SharesHeight)) != 0)
        {
            ref var entry = ref group.Entries[at];
            entry.Kind &= ~EntryKind.Unsized;
            _levels.Add(group, ref entry, at);
            entry.Kind |= EntryKind.Unsized;
        }
    }

    // A silent position (0x426444).
    private static void MakeSilent(Group group, int index, int levelBelow)
    {
        ref var e = ref group.Entries[index];
        e.LevelBelow = levelBelow;
        e.Box = -1;
        e.Record = -1;
        e.Rect = e.Frame = default;
        e.Template = -1;
        e.Flags = EntryFlags.Silent;
        e.LineX = e.Middle = e.GapBefore = 0;
        e.Kind = EntryKind.None;
    }

    // Hangs `child` below entry `index` of `group` (0x4281FA). With keepBelow, what hung there before hangs below the
    // child's first box.
    // With `levels`, what hung there before leaves its levels, and the child's boxes are counted in theirs.
    private void Attach(Group group, int index, Group child, bool keepBelow, bool levels = false)
    {
        if ((uint)index >= (uint)group.Count)
            throw new InvalidOperationException("There is no such box.");
        ref var entry = ref group.Entries[index];
        int old = entry.Below;
        if (old < 0)
            keepBelow = false;
        for (var up = group; up is not null; up = Group(up.Parent))
        {
            if (up == child)
                throw new InvalidOperationException("A box can't go below itself.");
        }

        group.Flags |= GroupFlags.Stale;
        child.Parent = group.Id;
        child.ParentEntry = index;
        child.Flags = (group.Flags & GroupFlags.SilentAnywhere) != 0
            ? child.Flags | GroupFlags.ParentSilentAnywhere : child.Flags & ~GroupFlags.ParentSilentAnywhere;
        GroupReader.ResizeSegments(child, GroupReader.SegmentRoom(child.Count));
        entry.Below = child.Id;
        Hung(ref entry, child);
        if (keepBelow && Group(old) is { } before)
        {
            if (levels)
                _levels?.RemoveSubtree(_groups, before, 0, 100);
            before.Parent = child.Id;
            before.ParentEntry = 0;
            ref var first = ref child.Entries[0];
            first.Below = old;
            Hung(ref first, before);
        }

        SetLevels(child, group.Depth + 1, entry.LevelBelow + group.Level + 1, levels ? _levels : null);
    }

    // An entry encloses a group of style 19 or 28 and chains one of 24, 26 or 32.
    private static void Hung(ref BoxEntry entry, Group below)
    {
        bool encloses = below.Style is 19 or 28;
        if (((entry.Kind & EntryKind.Encloses) != 0) != encloses)
            entry.Kind |= EntryKind.Unsized;
        entry.Kind = encloses ? entry.Kind | EntryKind.Encloses : entry.Kind & ~EntryKind.Encloses;
        entry.Flags = below.Style is 24 or 26 or 32 ? entry.Flags | EntryFlags.ChainBelow : entry.Flags & ~EntryFlags.ChainBelow;
    }

    // Takes the group below an entry off it (0x42932D).
    private static void Detach(Group group, int index)
    {
        ref var entry = ref group.Entries[index];
        entry.Below = -1;
        if ((entry.Kind & EntryKind.Encloses) == 0)
            entry.Kind |= EntryKind.Unsized;
        entry.Kind &= ~EntryKind.Encloses;
        entry.Flags &= ~EntryFlags.ChainBelow;
    }

    private static void SetLines(Group group, in Look look)
    {
        (group.LineShadow, group.LineShadowColour, group.LineShadowHighlight, group.LineShadowX, group.LineShadowY) =
            (look.LineShadow, look.LineShadowColour, look.LineShadowHighlight, look.LineShadowX, look.LineShadowY);
        (group.LineColour, group.LineThickness) = (look.LineColour, look.LineThickness);
    }

    // A new group's gaps (0x42A1AF): the parent group's, but the gap above its line, which is the preferences' unless
    // the tool went into a group below; the +0x88 gap only in the styles that use it.
    private static void SetGaps(Group group, in Look look)
    {
        (group.ParentToLine, group.HorizontalGap, group.VerticalGap, group.LineToBox) =
            (look.ParentToLine, look.HorizontalGap, look.VerticalGap, look.LineToBox);
        group.Field88 = group.Style is 4 or 9 or 13 or 14 or 18 or 19 or 28 or 33 ? look.Field88 : 0;
    }
}
