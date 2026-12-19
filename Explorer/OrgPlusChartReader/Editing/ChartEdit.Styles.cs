using System.Drawing;
using OrgPlusChartReader.Rendering.Layout;
using static OrgPlusChartReader.BorderRecord;

namespace OrgPlusChartReader;

// The Boxes menu's commands on one box (docs/editing.md#box-styles).
internal sealed partial class ChartEdit
{
    private static readonly BorderStyle[] Borders =
    [
        BorderStyle.None, BorderStyle.Hairline, BorderStyle.Single1, BorderStyle.Single2, BorderStyle.Single3,
        BorderStyle.Single4, BorderStyle.Double1, BorderStyle.Double2, BorderStyle.Double3, BorderStyle.Double4,
        BorderStyle.Double5, BorderStyle.Double6,
    ];

    /// <summary>A box's border, as its entry holds it once the chart is read.</summary>
    public static BorderStyle BorderOf(Box box)
    {
        var edit = Begin(box.Chart);
        var (group, index) = edit.Locate(box);
        ref var entry = ref group.Entries[index];
        if ((entry.Kind & EntryKind.Borderless) != 0)
            return BorderStyle.None;
        foreach (var style in Borders)
        {
            if (Pen(style) == entry.BorderStyle)
                return style;
        }

        return BorderStyle.Single1;
    }

    // Boxes > Border Style: the pen code (1500 + outer width + 10 x inner width) and the widths of its lines.
    public static Action<ChartEdit, Group, int> Border(BorderStyle style)
    {
        int pen = Pen(style);
        return (_, group, index) =>
        {
            if (Outlineless(group))
                return;
            ref var entry = ref group.Entries[Framed(group) ? 0 : index];
            // None keeps the widths of the single line (the menu's entry for it gives 2, 0, 0), which a shadow, border
            // line or border colour brings back with the line.
            int outer = pen == 1500 ? 2 : (pen - 1500) % 10, inner = (pen - 1500) / 10;
            entry.BorderStyle = pen;
            (entry.BorderOuter, entry.BorderGap, entry.BorderInner) = (outer, inner == 0 ? 0 : 2, inner);
            if (pen == 1500)
                entry.Kind |= EntryKind.Borderless;
            else
                entry.Kind &= ~EntryKind.Borderless;
        };
    }

    private static int Pen(BorderStyle style) => style switch
        {
            BorderStyle.None => 1500,
            BorderStyle.Hairline => 1501,
            BorderStyle.Single1 => 1502,
            BorderStyle.Single2 => 1504,
            BorderStyle.Single3 => 1506,
            BorderStyle.Single4 => 1508,
            BorderStyle.Double1 => 1542,
            BorderStyle.Double2 => 1524,
            BorderStyle.Double3 => 1562,
            BorderStyle.Double4 => 1526,
            BorderStyle.Double5 => 1582,
            BorderStyle.Double6 => 1528,
            _ => throw new ArgumentOutOfRangeException(nameof(style), style, "Microsoft Organization Chart has no such border."),
        };

    // Boxes > Shadow: each of the menu's shadows is a type and offsets; the shadow keeps its colours.
    private static readonly (BoxShadow Shadow, int Type, int X, int Y)[] Shadows =
    [
        (BoxShadow.None, 0, 0, 0), (BoxShadow.DropLeft, 1, -4, 4), (BoxShadow.BlockLeft, 2, -4, 4),
        (BoxShadow.TaperedDown, 3, 4, 4), (BoxShadow.Flared, 4, 4, 4), (BoxShadow.DropRight, 1, 4, 4),
        (BoxShadow.BlockRight, 2, 4, 4), (BoxShadow.TaperedUp, 3, 4, -4),
    ];

    /// <summary>A box's shadow as one of the menu's, or null for a shadow the menu doesn't make.</summary>
    public static BoxShadow? ShadowOf(Box box)
    {
        var edit = Begin(box.Chart);
        var (group, index) = edit.Locate(box);
        ref var entry = ref group.Entries[index];
        foreach (var (shadow, type, x, y) in Shadows)
        {
            if (entry.ShadowType == type && (type == 0 || entry.ShadowX == x && entry.ShadowY == y))
                return shadow;
        }

        return null;
    }

    public static Action<ChartEdit, Group, int> Shadow(BoxShadow shadow)
    {
        var (_, type, x, y) = Array.Find(Shadows, s => s.Shadow == shadow) is { Shadow: var found } match && found == shadow
            ? match
            : throw new ArgumentOutOfRangeException(nameof(shadow), shadow, "Microsoft Organization Chart has no such shadow.");
        return (_, group, index) =>
        {
            if (Outlineless(group))
                return;
            bool framed = Framed(group);
            ref var entry = ref group.Entries[framed ? 0 : index];
            bool changed = entry.ShadowType != type || (entry.Kind & EntryKind.Borderless) != 0;
            (entry.ShadowType, entry.ShadowX, entry.ShadowY) = (type, x, y);
            entry.Shadow = GroupReader.ShadowRoom(type, x, y);
            // The routine passes its own command where the border routine passes "none" (_PGSetShadow, 0x40142C), so
            // the box keeps a border: a box without one gets it back, as a single line when it had none (0x43ED30).
            if (framed)
            {
                entry.Kind = (entry.Kind & ~EntryKind.Borderless) | EntryKind.Unsized;
            }
            else if (changed)
            {
                if ((entry.Kind & EntryKind.Borderless) != 0 && entry.BorderStyle == 1500)
                    entry.BorderStyle = 1502;
                entry.Kind &= ~EntryKind.Borderless;
            }
        };
    }

    // Boxes > Border Line Style: the pattern of the border's lines.
    // A box without a border that is given a border line or colour gets a single line (_PGSetBorderPat, 0x4050AB).
    public static Action<ChartEdit, Group, int> BorderLine(LinePattern style)
    {
        int pattern = style switch
        {
            LinePattern.Solid => 1,
            LinePattern.Dotted => 2,
            LinePattern.Dashed => 3,
            _ => throw new ArgumentOutOfRangeException(nameof(style), style, "Microsoft Organization Chart has no such line style."),
        };
        return (_, group, index) =>
        {
            if (Outlineless(group))
                return;
            ref var entry = ref group.Entries[Framed(group) ? 0 : index];
            if (entry.BorderPattern == pattern)
                return;
            entry.BorderPattern = pattern;
            if ((entry.Kind & EntryKind.Borderless) != 0)
                SingleBorder(ref entry);
        };
    }

    // The border Single1 gives, which the border line and colour commands give a box without one.
    private static void SingleBorder(ref BoxEntry entry)
    {
        (entry.BorderOuter, entry.BorderGap, entry.BorderInner, entry.BorderStyle) = (2, 0, 0, 1502);
        entry.Kind &= ~EntryKind.Borderless;
    }

    // The boxes of the stacks and of an assistants' stack share one frame, which the group's first entry holds, and
    // the boxes of text lists and enclosed stacks have no outline: the Boxes menu's border, shadow, border line and
    // border colour commands set the frame for the first, and do nothing for the second (_PGSetBorder, 0x40179D, and
    // the others, on the group's internal style).
    private static bool Framed(Group group) => group.Style is 4 or 9 or 14 or 33;

    private static bool Outlineless(Group group) => group.Style is 13 or 18 or 19 or 28;

    public static LinePattern BorderLineOf(Box box)
    {
        var edit = Begin(box.Chart);
        var (group, index) = edit.Locate(box);
        return group.Entries[index].BorderPattern switch { 2 => LinePattern.Dotted, 3 => LinePattern.Dashed, _ => LinePattern.Solid };
    }

    // Boxes > Box Color: the fill, or the default fill (the colour dialog's "default" swatch), which isn't painted.
    public static Action<ChartEdit, Group, int> Fill(Color? colour) => (_, group, index) =>
        group.Entries[index].FillColour = colour is { } c ? GroupReader.ColourRef(c) : unchecked((int)0xFF000000) | GroupReader.Background;

    public static Color? FillOf(Box box)
    {
        var edit = Begin(box.Chart);
        var (group, index) = edit.Locate(box);
        int fill = group.Entries[index].FillColour;
        return (fill & unchecked((int)0xFF000000)) != 0 ? null : Colour(fill);
    }

    // Boxes > Border Color.
    // A frame's border colour also gives it a single line: the routine compares the frame's border line with the
    // command's code, 500, which no line has (_PGSetBorderColor, 0x405523).
    public static Action<ChartEdit, Group, int> BorderColour(Color colour) => (_, group, index) =>
    {
        if (Outlineless(group))
            return;
        bool framed = Framed(group);
        ref var entry = ref group.Entries[framed ? 0 : index];
        entry.BorderColour = GroupReader.ColourRef(colour);
        if (framed || (entry.Kind & EntryKind.Borderless) != 0)
            SingleBorder(ref entry);
    };

    public static Color BorderColourOf(Box box)
    {
        var edit = Begin(box.Chart);
        var (group, index) = edit.Locate(box);
        return Colour(group.Entries[index].BorderColour);
    }

    private static Color Colour(int colourRef) => Color.FromArgb(colourRef & 0xFF, colourRef >> 8 & 0xFF, colourRef >> 16 & 0xFF);

    // Styles > a group style with the group selected (Select > Group): each command is 300 + the internal style.
    public static int StyleCommand(GroupStyle style) => style switch
    {
        GroupStyle.Row => 300,
        GroupStyle.Column => 306,
        GroupStyle.Pairs => 305,
        GroupStyle.Fours => 303,
        GroupStyle.TextList => 313,
        GroupStyle.Stack => 314,
        GroupStyle.Assistants => 325,
        GroupStyle.CoManagers => 334,
        _ => throw new ArgumentOutOfRangeException(nameof(style), style, "Microsoft Organization Chart has no such style."),
    };

    /// <summary>Sets the style of the box's whole group, as the Styles menu does with the group selected.</summary>
    public static void SetGroupStyle(Box box, GroupStyle style)
    {
        int command = StyleCommand(style);
        var edit = Begin(box.Chart);
        var (group, index) = edit.Locate(box);
        if ((group.Flags & GroupFlags.SilentAnywhere) != 0)
        {
            // _PGGroup styles only the groups below the silent positions of a group whose silent positions may stand
            // anywhere, never the group itself, so a box beside them keeps its style. Co-managers refuse such a group
            // (0x4194DC) and become the default style for new groups instead.
            Action<ChartEdit, Group, int> nothing = style == GroupStyle.CoManagers
                ? (e, _, _) => e.SetDefaultStyle(command - 300)
                : (_, _, _) => { };
            edit.Log(null, group, index, change: nothing, whole: true);
            edit.Command(group, index, nothing, whole: true);
            edit.Commit();
            if (style == GroupStyle.CoManagers)
                throw new InvalidOperationException("Co-managers must have the same manager and be adjacent within their own group.");
            return;
        }

        // _PGSetBranchID refuses co-managers (error 0x6E, "You cannot perform this operation on a hidden branch") when
        // any box of the group has its branch hidden, before 0x4194DC gathers the groups below. The group is left as it
        // was and the default style isn't set, but the group's last selected box becomes the current box.
        if (style == GroupStyle.CoManagers && group.Style != 34 && HasHiddenBranch(group))
        {
            Action<ChartEdit, Group, int> refused = (e, g, _) =>
            {
                for (int i = g.Count - 1; i >= 0; i--)
                {
                    if ((g.Entries[i].Kind & EntryKind.Selected) != 0)
                    {
                        e._current = (g.Id, i);
                        break;
                    }
                }
            };
            edit.Log(null, group, index, change: refused, whole: true);
            edit.Command(group, index, refused, whole: true);
            edit.Commit();
            throw new InvalidOperationException("You cannot perform this operation on a hidden branch.");
        }

        // The Styles menu refuses a group style for an assistant (0x41CA83), and then makes it the default style for
        // new groups instead, as it does whenever it styles nothing (0x41B63B).
        // The assistants' style is set by _PGAsst instead (command 325).
        int internalStyle = command - 300;
        bool assistants = ProgramSave.EndsSilent(group.Style) && internalStyle is < 23 or 34;
        Action<ChartEdit, Group, int> change = assistants
            ? (e, _, _) => e.SetDefaultStyle(internalStyle)
            : style == GroupStyle.Assistants
                ? (e, g, _) => e.ApplyAssistantStyles(g, internalStyle)
                : (e, g, _) => e.ApplyGroupStyle(g, internalStyle);
        edit.Log(null, group, index, change: change, whole: true);
        edit.Command(group, index, change, whole: true);
        edit.Commit();
        if (assistants)
            throw new InvalidOperationException("You cannot change the style of an assistant position.");
    }

    private static bool HasHiddenBranch(Group group)
    {
        for (int i = 0; i < group.Count; i++)
        {
            if ((group.Entries[i].Flags & EntryFlags.GroupsHidden) != 0)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Sets the style of the box alone, as the Styles menu does with only the box selected: _PGGroup splits the box's
    /// group round it (0x417636), so that the boxes before it, the box and the boxes after it each hang in a group of
    /// their own below a silent position, and the box's group takes the style.
    /// </summary>
    public static void SetBoxStyle(Box box, GroupStyle style)
    {
        var edit = Begin(box.Chart);
        var (group, index) = edit.Locate(box);
        if (group.Count - group.Extra == 1 || (group.Flags & GroupFlags.SilentAnywhere) != 0 || ProgramSave.EndsSilent(group.Style))
        {
            SetGroupStyle(box, style);
            return;
        }

        int internalStyle = StyleCommand(style) - 300;
        Action<ChartEdit, Group, int> change = style == GroupStyle.Assistants
            // _PGAsst keeps the box and moves the others below it (0x417E0C).
            ? (e, g, _) => e.ApplyAssistantStyles(g, internalStyle)
            : (e, g, i) =>
        {
            e.Split(g, i, i + 1, g.Count - g.Extra);
            if (e.Group(g.Entries[i == 0 ? 0 : 1].Below) is { } alone)
                e.ApplyGroupStyle(alone, internalStyle);
        };
        edit.Log(null, group, index, change: change);
        edit.Command(group, index, change);
        edit.Commit();
    }

    // The document's default styles (+0x1F6 and +0x1FE), which the save writes to 0x0FFD offsets 14 and 18.
    private void SetDefaultStyle(int style)
    {
        if (_info is null)
            return;
        if (style is >= 23 and <= 33)
        {
            _info.DefaultAssistantStyle = (ushort)ProgramSave.FileStyle(style);
        }
        else
        {
            _info.GroupsStyle = (GlobalInfoRecord.GlobalGroupsStyle)ProgramSave.FileStyle(style);
            _info.GroupStyleParameter = 0;
        }
    }

    // The Styles menu's walk (0x401000) calls _PGAsst on a group after the groups below it, so after the group selected
    // come the groups above it, which the first may have flagged to be joined.
    private void ApplyAssistantStyles(Group group, int style)
    {
        var above = new List<Group>();
        for (var g = Group(group.Parent); g is not null; g = Group(g.Parent))
            above.Add(g);
        ApplyAssistantStyle(group, style);
        foreach (var g in above)
        {
            if (Group(g.Id) == g)
                ApplyAssistantStyle(g, style);
        }
    }

    // _PGAsst (0x40578C) on a whole group: the group becomes a group of assistants. A group that isn't one yet gets a
    // silent position last (0x417E0C), and co-managers stop being co-managers first. The box above is flagged for its
    // group to be joined with this one when it is styled in turn. A group already of the style is left alone.
    private void ApplyAssistantStyle(Group group, int style)
    {
        if ((group.Flags & JoinSilent) != 0)
            JoinSilentGroups(group);
        if (group.Style == style)
            return;
        bool anywhere = (group.Flags & GroupFlags.SilentAnywhere) != 0;
        bool selected = false;
        if (!anywhere)
        {
            for (int i = 0; i < group.Count; i++)
                selected |= (group.Entries[i].Kind & EntryKind.Selected) != 0;
        }
        else
        {
            selected = (group.Flags & JoinAnywhere) != 0;
        }

        if (!selected)
            return;
        for (int s = 0; s < group.LineCount && s < group.Segments.Length; s++)
            group.Segments[s].Flags &= ~0x100u;
        if (ProgramSave.EndsSilent(group.Style))
        {
            SetBranchStyle(group, style);
        }
        else if (anywhere)
        {
            JoinAnywhereGroups(group);
            SetBranchStyle(group, style);
        }
        else
        {
            if (WhollySelected(group))
                MakeAssistants(group, style);
            else
                MakeSomeAssistants(group, style);
            SetBranchStyle(group, style == 0x1F ? (group.Count < 3 ? 0x1D : 0x19) : style);
        }
    }

    // 0x417E0C with some of the group's boxes selected: the selected boxes stay and become the assistants, and the
    // others go into a copy of the group (0x417C0F takes each run out with 0x4294D2), which hangs below the silent
    // position the group gets last.
    private void MakeSomeAssistants(Group group, int style)
    {
        Forget(group);
        if (Group(group.Parent) is { } parent)
        {
            bool parentAnywhere = (parent.Flags & GroupFlags.SilentAnywhere) != 0;
            if (parentAnywhere)
                parent.Flags |= JoinAnywhere;
            if (parent.Count - 1 == group.ParentEntry && ProgramSave.EndsSilent(parent.Style))
                parent.Flags |= JoinSilent;
            else if (!parentAnywhere && style is 0x18 or 0x1A or 0x20)
                parent.Entries[group.ParentEntry].Flags |= EntryFlags.ChainBelow;
        }

        var rest = group.CopyAs(NewGroupId());
        AddGroup(rest);
        rest.Parent = -1;
        rest.ParentEntry = -1;
        // Out of the copy go the selected boxes; out of the group the others and its silent positions.
        TakeOutRuns(rest, static e => (e.Flags & EntryFlags.Silent) == 0 && (e.Kind & EntryKind.Selected) != 0);
        group.Extra = 0;
        TakeOutRuns(group, static e => (e.Flags & EntryFlags.Silent) != 0 || (e.Kind & EntryKind.Selected) == 0);
        Reparent(rest, 0);
        Insert(group, group.Count, -1, default, 0, EntryFlags.None);
        MakeSilent(group, group.Count - 1, -1);
        group.Extra = 1;
        Attach(group, group.Count - 1, rest, keepBelow: false);
    }

    // 0x417C0F: each run of entries the test picks is taken out of the group (0x4294D2).
    private void TakeOutRuns(Group group, Func<BoxEntry, bool> takeOut)
    {
        for (int i = 0; i < group.Count;)
        {
            if (!takeOut(group.Entries[i]))
            {
                i++;
                continue;
            }

            int end = i + 1;
            while (end < group.Count && takeOut(group.Entries[end]))
                end++;
            RemoveRun(group, i, end);
        }
    }

    // 0x417E0C with the whole group selected: a silent position last, unless the group has one.
    private void MakeAssistants(Group group, int style)
    {
        Forget(group);
        if (Group(group.Parent) is { } parent)
        {
            bool parentAnywhere = (parent.Flags & GroupFlags.SilentAnywhere) != 0;
            if (parentAnywhere)
                parent.Flags |= JoinAnywhere;
            if (parent.Count - 1 == group.ParentEntry && ProgramSave.EndsSilent(parent.Style))
                parent.Flags |= JoinSilent;
            else if (!parentAnywhere && style is 0x18 or 0x1A or 0x20)
                parent.Entries[group.ParentEntry].Flags |= EntryFlags.ChainBelow;
        }

        if (group.Style == 34)
            EndCoManagers(group);
        if (group.Extra < 1)
        {
            Insert(group, group.Count, -1, default, 0, EntryFlags.None);
            MakeSilent(group, group.Count - 1, -1);
            group.Extra = 1;
        }
    }

    // _PGGroup (0x401D24) on a whole group. A group below a silent position of a group whose silent positions may stand
    // anywhere is styled from that group, which counts its selected lines and so leaves the group's own selected; an
    // assistants' group is left alone; any other has its lines deselected first.
    private void ApplyGroupStyle(Group group, int style)
    {
        if ((group.Flags & GroupFlags.ParentSilentAnywhere) == 0)
        {
            if (ProgramSave.EndsSilent(group.Style))
                return;
            for (int s = 0; s < group.LineCount && s < group.Segments.Length; s++)
                group.Segments[s].Flags &= ~0x100u;
        }

        SetBranchStyle(group, style);
    }

    // _PGSetBranchID (0x405C9F): a whole group takes a style. A text list (13) aligns its boxes' texts left and style 18
    // right; the group's stack gap is kept only by the stacking styles; its lines take the first segment's settings;
    // and the box above encloses the group for styles 19 and 28, or hangs a chain for 24, 26 and 32. The menu always
    // passes a stem position of 0, which only rows, columns and co-managers keep (0x4013C1).
    private void SetBranchStyle(Group group, int style)
    {
        int old = group.Style;
        if (old == style && group.ParentOver == 0)
            return;
        if (style == 34 && HasHiddenBranch(group))
            throw new InvalidOperationException("You cannot perform this operation on a hidden branch.");

        group.Style = style;
        group.StemOffset = 0;
        group.ParentOver = 0;
        switch (style)
        {
            case 0x17 or 0x19 or 0x1D:
                group.ParentToLine = 0;
                break;
            case 0x18 or 0x1A or 0x20:
                group.StemAbove = 0;
                break;
        }

        for (int i = 0; i < group.Count; i++)
        {
            // Each box's space before it and the value at 0x0051 offset 24 (+0x58 and +0x5C) are cleared.
            group.Entries[i].GapBefore = 0;
            if (RecordOf(group.Entries[i]) is { Payload.Length: >= 28 } record)
                record.Payload.Span.Slice(24, 4).Clear();
            if (style is 13 or 18)
            {
                group.Entries[i].Kind |= EntryKind.Unsized;
                if (BoxOf(group.Entries[i]) is { } box)
                    Align(box, style == 13 ? 0u : 2u);
            }
        }

        if (style is not (4 or 9 or 13 or 14 or 18 or 19 or 28 or 33))
            group.Field88 = 0;
        group.Flags |= GroupFlags.Stale;

        // The walk's count of selected lines includes this group's, so they are deselected.
        var segments = group.Segments;
        for (int s = 0; s < group.LineCount && s < segments.Length; s++)
            segments[s].Flags &= ~0x100u;
        int from = style switch
        {
            4 or 9 or 14 or 33 => old is 19 or 28 ? 0 : 1,
            19 or 28 => 0,
            _ => old is 19 or 28 ? 0 : group.Count - group.Extra + 1,
        };
        for (int s = from; s < group.SegmentRoom && s < segments.Length; s++)
            segments[s].Flags = segments[0].Flags;

        if (Group(group.Parent) is { } parent)
        {
            ref var above = ref parent.Entries[group.ParentEntry];
            if (style is 19 or 28)
            {
                above.Kind |= EntryKind.Unsized | EntryKind.Encloses;
            }
            else if ((above.Kind & EntryKind.Encloses) != 0)
            {
                above.Kind = (above.Kind | EntryKind.Unsized) & ~EntryKind.Encloses;
            }

            if (style is 0x18 or 0x1A or 0x20)
                above.Flags |= EntryFlags.ChainBelow;
            else
                above.Flags &= ~EntryFlags.ChainBelow;
        }

        if (old == 34 && !ProgramSave.EndsSilent(group.Style))
        {
            group.Style = old;
            EndCoManagers(group);
            group.Style = style;
        }

        if (style == 34)
            MakeCoManagers(group);
    }

    // 0x4DA77C: every field of a box's text takes an alignment (0 left, 1 centre, 2 right).
    private static void Align(Box box, uint alignment)
    {
        if (box.Texts() is not { } texts)
            return;
        foreach (var record in texts.Records)
        {
            if (record is not OrganizationChartSubstream { Id: OrganizationChartRecordId.TextStyleSection } styles)
                continue;
            foreach (var style in styles.Records)
            {
                if (style is TextStyleRecord { Property: TextStyleRecord.TextStyleProperty.Alignment } aligned)
                    aligned.Value = alignment;
            }
        }
    }
}

