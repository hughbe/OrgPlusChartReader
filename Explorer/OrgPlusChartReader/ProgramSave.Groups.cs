using System.Buffers.Binary;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader;

// The groups section as the save writes it from the chart it holds (docs/format/structure.md#one-group).
public static partial class ProgramSave
{
    // The save numbers the boxes again before it writes them (0x46FD2F): a group's entries one after another, silent
    // positions included, then the groups below them in the order of their entries. It returns how many there are.
    internal static int Renumber(ChartGroups groups)
    {
        int next = 1;
        if (Top(groups) is { } top)
        {
            Number(groups, top, ref next);
        }

        return next - 1;

        static void Number(ChartGroups groups, Group group, ref int next)
        {
            foreach (ref var entry in group.Entries.AsSpan())
            {
                entry.Order = next++;
            }

            foreach (ref readonly var entry in group.Entries.AsSpan())
            {
                if (Below(groups, entry) is { } below)
                {
                    Number(groups, below, ref next);
                }
            }
        }
    }

    internal static Group? Top(ChartGroups groups) =>
        (uint)groups.Root < (uint)groups.Groups.Length ? groups.Groups[groups.Root] : null;

    internal static Group? Below(ChartGroups groups, in BoxEntry entry) =>
        (uint)entry.Below < (uint)groups.Groups.Length ? groups.Groups[entry.Below] : null;

    // The styles whose last box may be a silent position (0x4384A4), whose boxes the save writes as assistants.
    internal static bool EndsSilent(int style) => style is 23 or 24 or 25 or 26 or 28 or 29 or 32 or 33;

    // What the canvas defaults are, which a box's layout, a group's line shadow and a segment's line are written
    // against (docs/format/structure.md#defaults).
    // Palette: the chart has a colour palette, so the save writes every line and text colour, whether or not it differs
    // from the default (0x468EC0 sets 0x531670; docs/format/records/0x0090-color-palette.md#saving).
    internal readonly record struct Defaults(byte[] Layout, Lines Lines, uint LineFlags, bool Palette);

    // Writes the groups section (0x46B4EC) from the top group down (0x46B5CF). Each box keeps its texts from the file;
    // the rest is written from the chart as the open left it.
    internal static void WriteGroups(OrganizationChartSubstream canvas, ChartGroups groups, Defaults defaults,
        List<BoxRecords>? boxes = null, List<(int Record, BoxRecord Written)>? written = null)
    {
        if (Find(canvas, OrganizationChartRecordId.GroupsSection) is not { } section || Top(groups) is not { } top)
        {
            return;
        }

        boxes ??= FindBoxes(canvas);
        var records = new List<OrganizationChartRecord>(section.Records.Count);
        WriteGroup(records, groups, top, parentOrder: 0, boxes, defaults, written);
        section.Records.Clear();
        section.Records.AddRange(records);
    }

    private static void WriteGroup(List<OrganizationChartRecord> records, ChartGroups groups, Group group, int parentOrder,
        List<BoxRecords> boxes, Defaults defaults, List<(int Record, BoxRecord Written)>? written)
    {
        // A co-manager group's silent position isn't written.
        int count = group.Style == 34 ? group.Count - 1 : group.Count;
        var record = new byte[17];
        BinaryPrimitives.WriteUInt16LittleEndian(record, 17);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(2), (ushort)group.Id);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(4), (ushort)group.Id);
        BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(6), (short)group.Parent);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(8), (ushort)parentOrder);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(10), (ushort)count);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(12), EndsSilent(group.Style) ? (ushort)count : (ushort)0);
        record[14] = (group.Flags & GroupFlags.SilentAnywhere) != 0 ? (byte)1 : (byte)0;
        record[15] = (group.Flags & GroupFlags.ParentSilentAnywhere) != 0 ? (byte)1 : (byte)0;
        record[16] = group.Style == 34 ? (byte)1 : (byte)0;
        records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Group, record));

        var layout = new byte[18];
        BinaryPrimitives.WriteUInt16LittleEndian(layout, 18);
        BinaryPrimitives.WriteInt32LittleEndian(layout.AsSpan(2), group.StemOffset);
        BinaryPrimitives.WriteInt32LittleEndian(layout.AsSpan(6), group.StemAbove);
        BinaryPrimitives.WriteUInt16LittleEndian(layout.AsSpan(10), (ushort)group.SegmentRoom);
        BinaryPrimitives.WriteUInt16LittleEndian(layout.AsSpan(12), (ushort)FileStyle(group.Style));
        BinaryPrimitives.WriteUInt16LittleEndian(layout.AsSpan(14), (ushort)FileStyle(group.Style));
        BinaryPrimitives.WriteUInt16LittleEndian(layout.AsSpan(16), (ushort)group.ParentOver);
        records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.GroupLayout, layout));

        var shadow = (group.LineShadow, group.LineShadowColour, group.LineShadowHighlight, group.LineShadowX, group.LineShadowY);
        if (shadow != defaults.Lines.Shadow)
        {
            records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.LineShadow, LineShadowPayload(shadow)));
        }

        var boxesSection = new OrganizationChartSubstream(OrganizationChartRecordId.BoxesSection);
        for (int i = 0; i < count; i++)
        {
            WriteBox(boxesSection.Records, groups, group, group.Entries[i], boxes, defaults);
            if (written is not null && boxesSection.Records.FindLast(static r => r.Id == OrganizationChartRecordId.Box) is BoxRecord box)
            {
                written.Add((group.Entries[i].Record, box));
            }
        }

        records.Add(boxesSection);
        records.Add(WriteLines(group, defaults));

        for (int i = 0; i < group.Count; i++)
        {
            if (Below(groups, group.Entries[i]) is { } below)
            {
                WriteGroup(records, groups, below, group.Style == 34 ? group.Entries[0].Order : group.Entries[i].Order, boxes, defaults, written);
            }
        }
    }

    // A box (0x46D40F): its number, its record, its picture and selection markers, its exclusion from calculations,
    // its border and shadow, its layout where it differs from the default, and its texts unless it is silent.
    private static void WriteBox(List<OrganizationChartRecord> records, ChartGroups groups, Group group, in BoxEntry entry,
        List<BoxRecords> boxes, Defaults defaults)
    {
        var index = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(index, (ushort)entry.Order);
        records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.BoxIndex, index));

        var type = (entry.Flags & EntryFlags.Silent) != 0 ? BoxRecord.BoxType.SilentPosition
            : EndsSilent(group.Style) ? BoxRecord.BoxType.Assistant
            : group.Style == 34 ? BoxRecord.BoxType.CoManager
            : BoxRecord.BoxType.Normal;
        BoxRecords? file = (uint)entry.Record < (uint)boxes.Count ? boxes[entry.Record] : null;
        var box = new byte[36];
        BinaryPrimitives.WriteUInt16LittleEndian(box, 36);
        BinaryPrimitives.WriteUInt16LittleEndian(box.AsSpan(2), (ushort)type);
        box[6] = (entry.Flags & EntryFlags.Hidden) != 0 ? (byte)1 : (byte)0;
        box[8] = (entry.Flags & EntryFlags.GroupsHidden) != 0 ? (byte)1 : (byte)0;
        box[10] = (entry.Flags & EntryFlags.SharesWidth) != 0 ? (byte)1 : (byte)0;
        box[12] = (entry.Flags & EntryFlags.SharesHeight) != 0 ? (byte)1 : (byte)0;
        BinaryPrimitives.WriteInt32LittleEndian(box.AsSpan(20), entry.GapBefore);
        // Offset 24 is kept and written back (docs/format/records/0x0051-box.md).
        if (file is { } kept && kept.List[kept.Index].Payload.Length >= 28)
        {
            kept.List[kept.Index].Payload.Span.Slice(24, 4).CopyTo(box.AsSpan(24));
        }

        int fill = entry.FillColour;
        if ((uint)fill >> 24 == 0xFF)
        {
            box[31] = 1;
            fill = (int)((uint)fill & 0xFF000000) | Window;
        }

        (box[28], box[29], box[30]) = ((byte)fill, (byte)(fill >> 16), (byte)(fill >> 8));
        BinaryPrimitives.WriteInt16LittleEndian(box.AsSpan(32), (short)entry.Template);
        BinaryPrimitives.WriteUInt16LittleEndian(box.AsSpan(34), (byte)((uint)fill >> 24));
        records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Box, box));

        // Both markers are the first two bytes of the record buffer, which still holds the box record.
        if (entry.TemplateKind == TemplateLayout.PictureClass)
        {
            records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.PictureBox, box.AsSpan(0, 2).ToArray()));
        }

        if ((entry.Kind & EntryKind.Selected) != 0)
        {
            records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Selected, box.AsSpan(0, 2).ToArray()));
        }

        if ((entry.Flags & EntryFlags.Excluded) != 0)
        {
            records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.ExcludeFromCalculations, [4, 0, 1, 0]));
        }

        records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Border, BorderPayload(entry)));
        records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Shadow, ShadowPayload(entry)));
        var own = Layout(entry, group, groups.SubtreeGap);
        if (!own.AsSpan(6).SequenceEqual(defaults.Layout.AsSpan(6)))
        {
            records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.BoxLayout, own));
        }

        if (type != BoxRecord.BoxType.SilentPosition && file is { } texts
            && texts.Find<OrganizationChartSubstream>(OrganizationChartRecordId.BoxTextPartsSection) is { } section)
        {
            MarkHidden(section, group.Style == 14 && (entry.Flags & EntryFlags.Hidden) != 0);
            records.Add(section);
        }
    }

    // A hidden box in a group of internal style 14 starts its first text's styles with a date code of 0x29, which no
    // reader uses (0x46D40F, 0x46DAD9; docs/format/records/0x0061-text-style.md#date-codes). The texts come from the
    // file, so a mark the file has is dropped first.
    private static void MarkHidden(OrganizationChartSubstream texts, bool hidden)
    {
        bool first = true;
        foreach (var record in texts.Records)
        {
            if (record is not OrganizationChartSubstream { Id: OrganizationChartRecordId.TextStyleSection } styles)
            {
                continue;
            }

            styles.Records.RemoveAll(static r => r.Id == OrganizationChartRecordId.TextStyle
                && r.Payload.Span is [4, 0, 0x29, 0, 0, 0, 0, 0]);
            if (first && hidden)
            {
                styles.Records.Insert(0, OrganizationChartRecord.Create(OrganizationChartRecordId.TextStyle, [4, 0, 0x29, 0, 0, 0, 0, 0]));
            }

            first = false;
        }
    }

    // The window's background colour, which the save writes for a default fill (0x5334A4): white in the harness.
    private const int Window = 0xFFFFFF;

    // A box's border as the save writes it (0x46AC46): its style, none for a borderless box; its shape; the edges its
    // shadow takes, from the shadow's type and the sides it falls on; its line style; and its colour.
    private static byte[] BorderPayload(in BoxEntry entry)
    {
        var border = new byte[16];
        border[0] = 0x10;
        int style = 0, edges = 0;
        if (entry.BorderStyle != 0x5DC && (entry.Kind & EntryKind.Borderless) == 0)
        {
            style = entry.BorderStyle switch
            {
                0x5DD => 10,
                < 0x5DF => 1,
                _ => (entry.BorderStyle - 0x5DC) / 2 + 10,
            };
            if (entry.ShadowType >= 1)
            {
                edges = entry.ShadowType is >= 2 and <= 4 ? 1 : 2;
                if (entry.Shadow.Left != 0)
                    edges += 10;
                if (entry.Shadow.Right != 0)
                    edges += 20;
                if (entry.Shadow.Top != 0)
                    edges += 40;
                if (entry.Shadow.Bottom != 0)
                    edges += 80;
            }
        }

        BinaryPrimitives.WriteUInt16LittleEndian(border.AsSpan(2), (ushort)style);
        BinaryPrimitives.WriteUInt16LittleEndian(border.AsSpan(4), (ushort)entry.Shape);
        BinaryPrimitives.WriteUInt16LittleEndian(border.AsSpan(6), (ushort)edges);
        BinaryPrimitives.WriteUInt16LittleEndian(border.AsSpan(8), entry.BorderPattern switch { 0 => 0, 2 => 3, 3 => 4, _ => (ushort)1 });
        int colour = entry.BorderColour;
        (border[10], border[11], border[12], border[14]) = ((byte)colour, (byte)(colour >> 16), (byte)(colour >> 8), (byte)((uint)colour >> 24));
        return border;
    }

    // A box's shadow (0x46AF29): its type, offsets and colours.
    private static byte[] ShadowPayload(in BoxEntry entry)
    {
        var shadow = new byte[16];
        shadow[0] = 0x10;
        BinaryPrimitives.WriteInt16LittleEndian(shadow.AsSpan(2), (short)entry.ShadowType);
        BinaryPrimitives.WriteInt16LittleEndian(shadow.AsSpan(4), (short)entry.ShadowY);
        BinaryPrimitives.WriteInt16LittleEndian(shadow.AsSpan(6), (short)entry.ShadowX);
        (shadow[8], shadow[9], shadow[10]) = ((byte)entry.ShadowColour, (byte)(entry.ShadowColour >> 16), (byte)(entry.ShadowColour >> 8));
        (shadow[12], shadow[13], shadow[14]) = ((byte)entry.ShadowHighlight, (byte)(entry.ShadowHighlight >> 16), (byte)(entry.ShadowHighlight >> 8));
        return shadow;
    }

    // A group's lines section: each segment's line where it differs from the default, its arrowheads, and a selection
    // marker for each selected segment the group draws (0x46B5CF, 0x46F6D2, 0x46C167).
    private static OrganizationChartSubstream WriteLines(Group group, Defaults defaults)
    {
        var section = new OrganizationChartSubstream(OrganizationChartRecordId.LinesSection);
        for (int s = 0; s < group.SegmentRoom; s++)
        {
            uint flags = group.Segments[s].Flags;
            if (defaults.Palette || group.LineThickness != defaults.Lines.Thickness || (flags & 0x1C00) != (defaults.LineFlags & 0x1C00)
                || (group.LineColour & 0xFFFFFF) != (defaults.Lines.Colour & 0xFFFFFF))
            {
                section.Records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Line,
                    LinePayload(LineStyle(flags), group.LineThickness, s, group.LineColour)));
            }

            if ((flags & 0x8) != 0)
            {
                section.Records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Arrow, ArrowPayload(s, 0)));
            }

            if ((flags & 0x10) != 0)
            {
                section.Records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Arrow, ArrowPayload(s, 1)));
            }

            if (s < group.LineCount && (flags & 0x100) != 0)
            {
                var selected = new byte[2];
                BinaryPrimitives.WriteUInt16LittleEndian(selected, (ushort)s);
                section.Records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Selected, selected));
            }
        }

        return section;
    }

    private static byte[] ArrowPayload(int segment, ushort end)
    {
        var arrow = new byte[14];
        arrow[0] = 14;
        BinaryPrimitives.WriteUInt16LittleEndian(arrow.AsSpan(8), end);
        BinaryPrimitives.WriteUInt16LittleEndian(arrow.AsSpan(12), (ushort)segment);
        return arrow;
    }

    // Connectors and anchors name a box by its group and number, which the save gives as renumbered.
    private static void RenumberReferences(OrganizationChartSubstream canvas, ChartGroups groups, Dictionary<(int Group, int Order), int> numbers)
    {
        foreach (var record in Enumerate(canvas.Records))
        {
            switch (record)
            {
                case ConnectorRecord connector:
                    if (numbers.TryGetValue((connector.FromGroupId, connector.FromBoxIndex), out int from))
                        connector.FromBoxIndex = (ushort)from;
                    if (numbers.TryGetValue((connector.ToGroupId, connector.ToBoxIndex), out int to))
                        connector.ToBoxIndex = (ushort)to;
                    break;
                case AnchorRecord anchor when numbers.TryGetValue((anchor.GroupId, anchor.BoxIndex), out int number):
                    anchor.BoxIndex = (ushort)number;
                    break;
            }
        }

        static IEnumerable<OrganizationChartRecord> Enumerate(List<OrganizationChartRecord> records)
        {
            foreach (var record in records)
            {
                if (record is OrganizationChartSubstream inner)
                {
                    foreach (var child in Enumerate(inner.Records))
                        yield return child;
                }
                else
                {
                    yield return record;
                }
            }
        }
    }

    // Each box's number as the file gave it, by group, before the save numbers them again.
    private static Dictionary<(int Group, int Order), int> FileNumbers(ChartGroups groups)
    {
        var numbers = new Dictionary<(int, int), int>();
        foreach (var group in groups.Groups)
        {
            if (group is null)
                continue;
            for (int i = 0; i < group.Count; i++)
                numbers.TryAdd((group.Id, group.Entries[i].Order), i);
        }

        return numbers;
    }
}
