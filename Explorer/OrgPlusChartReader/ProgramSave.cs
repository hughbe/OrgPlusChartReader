using System.Buffers.Binary;
using System.Drawing;
using OrgPlusChartReader.Rendering;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader;

/// <summary>
/// The changes the 1995 build makes to a chart when it opens it and saves it again (docs/writing.md#what-the-program-changes).
/// After <see cref="Apply"/>, <see cref="OrganizationChart.ToBytes"/> writes the file the program would save.
/// </summary>
public static partial class ProgramSave
{
    // The records the save builds in its one record buffer (docs/writing.md#the-record-buffer). Bytes a record
    // doesn't set keep what the record before it left there.
    private static bool UsesBuffer(OrganizationChartRecordId id, OrganizationChartRecordId section) => (ushort)id switch
    {
        0x0001 or 0x0002 or 0x0003 or 0x0022 or 0x0023 or 0x0025 or 0x0041 or 0x0042 or 0x0051 or 0x0055 or 0x0056
            or 0x0060 or 0x0080 or 0x0081 or 0x0082 or 0x0083 or 0x0084 or 0x0085 or 0x0090 or 0x0093 or 0x0094
            or 0x0097 or 0x009B or 0x0D0A or 0x0FFD => true,
        // A box's selection marker; the other sections' markers are written from their own value.
        0x0088 => section == OrganizationChartRecordId.BoxesSection,
        _ => false,
    };

    // Sizes the text boxes drawn since the chart was read, as the program does when the typing ends (0x47BC30): from
    // 4 left of the point the text tool was clicked at and half a line above it, 8 wider than the widest line and 8
    // taller than the lines. The tool makes no text box at a point outside the page's margins or within 72 of the
    // right and bottom ones (0x4A74B9), so the save takes such a box out again (docs/editing.md#drawing-tools).
    private static void SizeDrawnText(OrganizationChart chart, List<OrganizationChart.DrawnTextBox> boxes, Chart model,
        ChartLayout layout, Pages pages)
    {
        for (int b = boxes.Count - 1; b >= 0; b--)
        {
            var (shape, at, before) = boxes[b];
            bool opens = at.X >= pages.MarginLeft && at.Y >= pages.MarginTop && at.X < pages.SpanWidth - pages.MarginRight - 72 &&
                at.Y < pages.SpanHeight - pages.MarginBottom - 72;
            if (shape is null)
            {
                // Nothing was typed: where the control opened it deselected the drawing objects, unless one was
                // drawn since.
                if (opens && ReferenceEquals(chart.LastDrawn, before))
                    chart.DeselectDrawings();
                continue;
            }

            if (opens)
            {
                int index = Array.FindIndex(model.Shapes, s => ReferenceEquals(s.Record, shape));
                var size = layout.ShapeFont(index);
                int line = size.Height + 2, widest = 0, count = 0;
                foreach (string text in model.Shapes[index].Text.Split('\r'))
                {
                    widest = Math.Max(widest, size.TextWidth(text));
                    count++;
                }

                int left = at.X - 4, top = at.Y - line / 2 - 4;
                (shape.Left, shape.Top, shape.Right, shape.Bottom) = ((uint)left, (uint)top, (uint)(left + widest + 8), (uint)(top + count * line + 8));
                continue;
            }

            // The shape and the records after it that belong to it go, and the object drawn before it is the one
            // drawn last.
            var section = chart.EnumerateRecords().OfType<OrganizationChartSubstream>().First(s => s.Records.Contains(shape));
            var records = section.Records;
            int start = records.IndexOf(shape), end = start + 1;
            while (end < records.Count && records[end].Id is not (OrganizationChartRecordId.Shape or OrganizationChartRecordId.Connector or OrganizationChartRecordId.Selected))
                end++;
            records.RemoveRange(start, end - start);
            chart.Drawn?.Remove(shape);
            if (ReferenceEquals(chart.LastDrawn, shape))
                chart.LastDrawn = before;
        }
    }

    /// <summary>
    /// Changes the chart as the program's open and save would. The chart must be one the program opens; a chart
    /// from another edition is first converted (<see cref="OtherEditionConversion"/>).
    /// </summary>
    /// <param name="chart">The chart, changed in place.</param>
    /// <param name="fonts">The fonts to measure text with: the program lays the chart out when it opens it, and saves
    /// where the pagination put it.</param>
    /// <param name="windowWidth">The width of the program's chart window, in view units at Actual Size: a chart at
    /// Size to Window is saved at the zoom that fits its pages in it. The default is the harness's window.</param>
    /// <param name="windowHeight">The window's height, likewise.</param>
    /// <exception cref="InvalidDataException">The program refuses the chart.</exception>
    public static void Apply(OrganizationChart chart, FontCatalog fonts, int windowWidth = 800, int windowHeight = 600)
    {
        ArgumentNullException.ThrowIfNull(chart);
        ArgumentNullException.ThrowIfNull(fonts);
        // A new chart nobody has edited is saved as File > New made it (docs/editing.md#a-new-chart).
        if (chart.IsNew && chart.Edits is null)
            return;

        // A chart from another edition is converted as the program opens it, which the model does, with the pages the
        // open settled before converting it (docs/format/versions.md#opening-a-chart-from-another-edition).
        var model = Chart.From(chart);
        var layout = ChartLayout.Compute(model, fonts);
        // After edits, the save writes the groups as the edits left them and the pages where the layout after the last
        // edit put them, which can differ from an open of the same records (docs/editing.md#laying-out-after-an-edit).
        var replayed = chart.Edits is { } edits ? ChartEdit.Replay(edits, fonts) : default;
        if (replayed.Refused is { Count: > 0 } refused)
        {
            ChartEdit.Undo(chart, refused);
            // A refused paste put back the records as they were before it, which are read again.
            if (refused.Exists(static r => r.BeforePaste is not null))
            {
                model = Chart.From(chart);
                layout = ChartLayout.Compute(model, fonts);
            }
        }
        var pages = replayed.Pages ?? layout.Pages;
        if (chart.DrawnText is { } drawnText)
        {
            SizeDrawnText(chart, drawnText, model, layout, pages);
            chart.DrawnText = null;
            model = Chart.From(chart);
            layout = ChartLayout.Compute(model, fonts);
        }

        bool converted = model.FromOtherEdition;
        if (converted)
        {
            chart.Records.Clear();
            chart.Records.AddRange(model.File.Records);
        }

        // The save writes the records and the footer, and nothing the file had between them.
        chart.SlackBytes = [];

        SetBanner(chart.Records);
        var root = chart.Records.OfType<OrganizationChartSubstream>().FirstOrDefault()
            ?? throw new InvalidDataException("The chart has no root section.");
        DropUnread(root.Records);
        var global = Find(root, OrganizationChartRecordId.GlobalInfoSection);
        // The open reads the field definitions before it converts a chart from another edition, which then makes every
        // field a text field. A chart File > New made was never opened.
        if (global is not null && !converted && !chart.IsNew)
        {
            ReadFieldDefinitions(global);
        }

        // The save writes the chart as the open's layout left it, or the edits after it.
        var groups = replayed.Groups ?? layout.Read;
        if (global?.Records.OfType<GlobalInfoRecord>().FirstOrDefault() is { } info)
        {
            SetGlobalInfo(info, groups, chart.CurrentBoxIsSet, chart.SelectedBoxCount);
            chart.CurrentBoxIsSet = false;
            if (info.Magnification < 0)
            {
                info.Magnification = (short)-SizeToWindow(pages, windowWidth, windowHeight);
            }
        }

        if (Find(root, OrganizationChartRecordId.FontSection) is { } fontTable)
        {
            SetFonts(fontTable, groups.Faces);
        }

        var keep = new HashSet<OrganizationChartRecord>();
        if (Find(root, OrganizationChartRecordId.CanvasSection) is { } canvas)
        {
            SetTemplates(canvas, groups, global, chart.IsNew);
            // Connectors and anchors hold the numbers the chart's records give its boxes, which after edits can differ
            // from the numbers the replayed groups were read with.
            var fileNumbers = FileNumbers(layout.Read);
            int boxCount = Renumber(groups);
            var layoutDefaults = SetDefaults(canvas, groups);
            // A shape's line, without its own, is the canvas's as the file gave it.
            var fileLine = canvas.Records.OfType<LineRecord>().FirstOrDefault();
            var fileLineShadow = canvas.Records.OfType<ShadowRecord>().FirstOrDefault(static r => r.Id == OrganizationChartRecordId.LineShadow);
            var (lines, lineFlags) = SetLineDefaults(canvas, groups);
            bool palette = canvas.Records.Any(static r => r.Id == OrganizationChartRecordId.ColorPalette);
            var defaults = new Defaults(layoutDefaults, lines, lineFlags, palette);
            WriteGroups(canvas, groups, defaults);
            SetShapes(canvas, model, layout, defaults, fileLine, fileLineShadow, chart.Drawn, keep);
            // A box the replayed groups don't have, such as one of a paste the program refused, keeps no reference.
            var renumbered = new Dictionary<(int Group, int Order), int>(fileNumbers.Count);
            foreach (var ((g, order), index) in fileNumbers)
            {
                if (groups.Groups.ElementAtOrDefault(g) is { } group && index < group.Count)
                    renumbered[(g, order)] = group.Entries[index].Order;
            }

            RenumberReferences(canvas, groups, renumbered);
            if (canvas.Records.OfType<BodyInfoRecord>().FirstOrDefault() is { Payload.Length: >= 4 } body)
            {
                // Offset 2 counts the boxes the save numbered (0x46FC48).
                BinaryPrimitives.WriteUInt16LittleEndian(body.Payload.Span[2..], (ushort)boxCount);
            }

            SetTextStyles(root, canvas, groups, palette);
            WriteConnectorLines(canvas, defaults, fileLine, fileLineShadow);
            AddPrinterSettings(canvas);
            SetPageSetup(canvas, pages);
            AddCanvasRecords(canvas);
            SelectLastDrawing(canvas, chart.LastDrawn, chart.DrawingsDeselected);
        }

        // A connector drawn since the read keeps its line's colour as the program holds it (as the shapes do).
        if (chart.DrawnLines is { } drawnLines)
        {
            foreach (var (line, high) in drawnLines)
            {
                line.ColorHighByte = high;
                keep.Add(line);
            }
        }

        ClearUnreadBytes(root.Records, keep);
        chart.Drawn = null;
        chart.DrawnLines = null;
        chart.LastDrawn = null;
        chart.DrawingsDeselected = false;
        FillFromBuffer(chart);
    }

    // The save writes every text's styles against defaults it takes from the top box (0x46EE16, 0x46DAD9;
    // docs/format/records/0x0061-text-style.md#saving): the canvas's section is those defaults, and each other text
    // is read against the canvas's defaults as the file has them and written again.
    private static void SetTextStyles(OrganizationChartSubstream root, OrganizationChartSubstream canvas, ChartGroups groups, bool palette)
    {
        int viewUnits = canvas.Records.OfType<ViewUnitsRecord>().FirstOrDefault() is { } units
            ? units.BaseUnits * units.Scale / 100 : 144;
        if (canvas.Records.OfType<OrganizationChartSubstream>().FirstOrDefault(static s => s.Id == OrganizationChartRecordId.TextStyleSection) is not { } own)
            return;
        var read = TextStyles.CanvasDefaults(canvas, groups.Faces, viewUnits);
        var write = TextStyles.SaveDefaults(groups, TopForDefaults(groups));
        Restyle(root.Records);
        TextStyles.WriteDefaults(own.Records, write);

        void Restyle(List<OrganizationChartRecord> records)
        {
            foreach (var record in records)
            {
                if (record is not OrganizationChartSubstream section || ReferenceEquals(section, own))
                    continue;
                if (section.Id == OrganizationChartRecordId.TextStyleSection)
                    TextStyles.Read(section.Records, read, groups.Faces, viewUnits).Write(section.Records, write, palette);
                else
                    Restyle(section.Records);
            }
        }
    }

    // The connector writer (0x46BC34) writes each connector's line and line shadow where they differ from the canvas
    // defaults the save writes, as the shapes' and the groups' lines are (0x46F6D2, 0x46C147), and its line always
    // with a palette. A connector without its own records has the canvas's as the file gave them. A record written
    // as the connector had it is kept, with the colour's high byte the program holds.
    private static void WriteConnectorLines(OrganizationChartSubstream canvas, Defaults defaults, LineRecord? fileLine, ShadowRecord? fileLineShadow)
    {
        if (Find(canvas, OrganizationChartRecordId.ConnectorsSection) is not { } section)
            return;
        var records = section.Records;
        for (int i = 0; i < records.Count; i++)
        {
            if (records[i].Id != OrganizationChartRecordId.Connector)
                continue;
            int end = i + 1;
            while (end < records.Count && records[end].Id is not (OrganizationChartRecordId.Connector or OrganizationChartRecordId.Shape))
                end++;
            var own = records.GetRange(i + 1, end - i - 1);
            var ownLine = own.OfType<LineRecord>().FirstOrDefault(static r => r.Id == OrganizationChartRecordId.Line);
            var ownShadow = own.OfType<ShadowRecord>().FirstOrDefault(static r => r.Id == OrganizationChartRecordId.LineShadow);
            records.RemoveRange(i + 1, own.Count);
            var written = new List<OrganizationChartRecord>();

            var line = ownLine ?? fileLine;
            int thickness = line?.Thickness ?? 2;
            int colour = line is null ? 0 : Rgb(line.Color);
            uint flags = line is null ? 0 : StyleFlags(line);
            if (defaults.Palette || thickness != defaults.Lines.Thickness || (flags & 0x1C00) != (defaults.LineFlags & 0x1C00)
                || colour != (defaults.Lines.Colour & 0xFFFFFF))
            {
                written.Add(ownLine ?? OrganizationChartRecord.Create(OrganizationChartRecordId.Line, LinePayload(LineStyle(flags), thickness, 0, colour)));
            }

            var shadow = (ownShadow ?? fileLineShadow) is { } held ? ShadowOf(held) : (0, 0, 0xFFFFFF, 0, 0);
            if (shadow != defaults.Lines.Shadow)
                written.Add(ownShadow ?? OrganizationChartRecord.Create(OrganizationChartRecordId.LineShadow, LineShadowPayload(shadow)));

            // Its selection marker and arrowheads as they were.
            written.AddRange(own.Where(static r => r.Id is not (OrganizationChartRecordId.Line or OrganizationChartRecordId.LineShadow)));
            records.InsertRange(i + 1, written);
            i += written.Count;
        }
    }

    // The save writes the program's banner first, whatever the file had (docs/format/records/0x0d0a-banner.md).
    private static void SetBanner(List<OrganizationChartRecord> records)
    {
        var banner = OrganizationChartRecord.Create(OrganizationChartRecordId.Copyright, CopyrightRecord.ProgramBanner.ToArray());
        int index = records.FindIndex(static r => r.Id == OrganizationChartRecordId.Copyright);
        if (index >= 0)
        {
            records[index] = banner;
        }
        else
        {
            records.Insert(0, banner);
        }
    }

    // A box's place in the file: the list its box record (0x0051) is in, and where.
    internal readonly record struct BoxRecords(List<OrganizationChartRecord> List, int Index)
    {
        // The box's own records: those after its box record, up to the next box.
        public int End
        {
            get
            {
                int end = Index + 1;
                while (end < List.Count && List[end].Id is not (OrganizationChartRecordId.BoxIndex
                    or OrganizationChartRecordId.Box or OrganizationChartRecordId.Group))
                {
                    end++;
                }

                return end;
            }
        }

        public T? Find<T>(OrganizationChartRecordId id) where T : OrganizationChartRecord
        {
            for (int i = Index + 1, end = End; i < end; i++)
            {
                if (List[i].Id == id)
                {
                    return (T)List[i];
                }
            }

            return null;
        }
    }

    // The box records in the order the group reader reads them (GroupReader.ReadGroups), which BoxEntry.Record counts.
    internal static List<BoxRecords> FindBoxes(OrganizationChartSubstream canvas)
    {
        var boxes = new List<BoxRecords>();
        if (Find(canvas, OrganizationChartRecordId.GroupsSection) is { } groups)
        {
            Collect(groups.Records);
        }

        return boxes;

        void Collect(List<OrganizationChartRecord> records)
        {
            for (int i = 0; i < records.Count; i++)
            {
                if (records[i] is OrganizationChartSubstream section)
                {
                    if (section.Id is not (OrganizationChartRecordId.BoxTextPartsSection or OrganizationChartRecordId.LinesSection))
                    {
                        Collect(section.Records);
                    }
                }
                else if (records[i].Id == OrganizationChartRecordId.Box)
                {
                    boxes.Add(new BoxRecords(records, i));
                }
            }
        }
    }

    // docs/format/structure.md#defaults: the canvas defaults are the top box's border, shadow, layout and template,
    // and its group's style (0x46EE16). A group whose silent positions may go anywhere gives way to the group below its
    // first box. Returns the default layout, which each box's is written against.
    internal static byte[] SetDefaults(OrganizationChartSubstream canvas, ChartGroups groups)
    {
        var records = canvas.Records;
        if (TopForDefaults(groups) is not { } top)
        {
            // With no group to take them from, the defaults are kept, but new boxes get template 0.
            SetDefaultTemplate(canvas, 0);
            return records.OfType<BoxLayoutRecord>().FirstOrDefault()?.Payload.ToArray() ?? [];
        }

        ref readonly var entry = ref top.Entries[0];
        Replace(records, OrganizationChartRecordId.Border, BorderPayload(entry));
        Replace(records, OrganizationChartRecordId.Shadow, ShadowPayload(entry));
        if (records.OfType<StartGroupStyleRecord>().FirstOrDefault() is { } style)
        {
            style.Style = (ushort)FileStyle(top.Style);
        }

        // The template for new boxes is the top box's (0x4701BB).
        SetDefaultTemplate(canvas, entry.Template);

        var defaults = Layout(entry, top, groups.SubtreeGap);
        int layout = records.FindIndex(static r => r.Id == OrganizationChartRecordId.BoxLayout);
        if (layout >= 0)
        {
            records[layout] = OrganizationChartRecord.Create(OrganizationChartRecordId.BoxLayout, defaults);
        }
        else
        {
            int after = records.FindLastIndex(static r => r.Id is OrganizationChartRecordId.Border or OrganizationChartRecordId.Shadow);
            records.Insert(after + 1, OrganizationChartRecord.Create(OrganizationChartRecordId.BoxLayout, defaults));
        }

        return defaults;
    }

    private static void SetDefaultTemplate(OrganizationChartSubstream canvas, int template)
    {
        var records = canvas.Records;
        if (records.FindIndex(static r => r.Id == OrganizationChartRecordId.BoxTemplate) is >= 0 and var at
            && Find(canvas, OrganizationChartRecordId.BoxTemplateSection)?.Records.OfType<BoxTemplateRecord>()
                .FirstOrDefault(t => t.TemplateId == template) is { } used)
        {
            records[at] = OrganizationChartRecord.Create(OrganizationChartRecordId.BoxTemplate, used.Payload.ToArray());
        }
    }

    private static Group? TopForDefaults(ChartGroups groups)
    {
        if (Top(groups) is not { Count: > 0 } top)
        {
            return null;
        }

        // A top group whose silent positions may stand anywhere gives way to the group below its first entry. Only a
        // chart's records put a box first in such a group, with nothing below it, and then there is no group to take
        // the defaults from.
        if ((top.Flags & GroupFlags.SilentAnywhere) == 0)
            return top;
        return Below(groups, top.Entries[0]) is { Count: > 0 } next ? next : null;
    }

    private static void Replace(List<OrganizationChartRecord> records, OrganizationChartRecordId id, byte[] payload)
    {
        int at = records.FindIndex(r => r.Id == id);
        if (at >= 0)
        {
            records[at] = OrganizationChartRecord.Create(id, payload);
        }
    }

    // Size to Window's zoom, in thousandths (0x4BA551): what fits the pages' span and half an inch round it in the
    // window, across and down, the smaller of the two; 0 for Actual Size when they fit.
    private static int SizeToWindow(Pages pages, int width, int height)
    {
        int across = pages.SpanWidth + 72, down = pages.SpanHeight + 72, zoom = 0;
        if (width < across)
        {
            zoom = width * 1000 / across;
        }

        if (height < down && (height * 1000 / down < zoom || zoom == 0))
        {
            zoom = height * 1000 / down;
        }

        return zoom;
    }

    // The save gives each box the template of the fields it fills, numbered by a bit for each of template 0's first four
    // fields that holds text (1 when none does), and makes the templates no chart has yet, one field to a line
    // (0x49BC3A). It reads the four fields from template 0's block as the layout left it, past its fields when it
    // has fewer (docs/format/records/0x0023-box-template.md#saving).
    // In a chart File > New made, the program holds each template only while a box uses it, and the save leaves out
    // the rest but template 0; the templates a file gave it stay (docs/editing.md#a-new-chart).
    private static void SetTemplates(OrganizationChartSubstream canvas, ChartGroups groups, OrganizationChartSubstream? global,
        bool dropUnused)
    {
        if (!groups.Templates.TryGetValue((TemplateLayout.Class, 0), out var first))
        {
            return;
        }

        Span<int> fields = stackalloc int[4];
        for (int i = 0; i < fields.Length; i++)
        {
            fields[i] = first.ValueAt(first.ValueAt(0x34) + i * 0x14 + 0xC);
        }

        Span<bool> used = stackalloc bool[16];
        foreach (var group in groups.Groups)
        {
            if (group is null)
            {
                continue;
            }

            foreach (ref var entry in group.Entries.AsSpan(0, group.Count))
            {
                if ((entry.Flags & EntryFlags.Silent) != 0 || (uint)entry.Box >= (uint)groups.Texts.Length)
                {
                    continue;
                }

                var texts = groups.Texts[entry.Box];
                int mask = 0;
                for (int i = 0; i < fields.Length; i++)
                {
                    if (texts[fields[i]] is { Length: not 0 })
                    {
                        mask |= 1 << i;
                    }
                }

                mask = mask == 0 ? 1 : mask;
                used[mask] = true;
                entry.Template = mask;
            }
        }

        if (Find(canvas, OrganizationChartRecordId.BoxTemplateSection) is not { } section)
        {
            return;
        }

        // A template's fields are written by their place in the field definitions (0x4694A2), which the save lists
        // in order.
        int definitions = global?.Records.OfType<BoxTextPartCountRecord>().FirstOrDefault()?.Count ?? 0;
        var templates = section.Records;
        for (int t = 0; t < templates.Count; t++)
        {
            if (templates[t] is BoxTemplateRecord template && Recompiled(template.Payload.Span, definitions) is { } payload)
            {
                templates[t] = OrganizationChartRecord.Create(OrganizationChartRecordId.BoxTemplate, payload);
            }
        }

        if (dropUnused)
        {
            for (int t = templates.Count - 1; t >= 0; t--)
            {
                if (templates[t] is BoxTemplateRecord { TemplateId: var id and not 0 } && (id >= used.Length || !used[id]))
                {
                    templates.RemoveAt(t);
                }
            }
        }

        for (int mask = 1; mask < used.Length; mask++)
        {
            if (!used[mask] || templates.Exists(t => t is BoxTemplateRecord { TemplateId: var id } && id == mask))
            {
                continue;
            }

            var program = new List<byte>(26) { 4 };
            for (int i = 0; i < fields.Length; i++)
            {
                if ((mask & 1 << i) != 0)
                {
                    program.Add(1);
                    program.Add((uint)fields[i] < (uint)definitions ? (byte)fields[i] : (byte)0xFF);
                    program.Add(6);
                }
            }

            program.Add(0);
            var payload = new byte[10 + program.Count];
            BinaryPrimitives.WriteUInt16LittleEndian(payload, (ushort)mask);
            for (int inset = 0; inset < 4; inset++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(2 + inset * 2), 8);
            }

            program.CopyTo(payload, 10);
            int at = templates.FindIndex(t => t is BoxTemplateRecord { TemplateId: var id } && id > mask);
            templates.Insert(at < 0 ? templates.Count : at, OrganizationChartRecord.Create(OrganizationChartRecordId.BoxTemplate, payload));
        }
    }


    /// <summary>
    /// A template as the save writes it again from its compiled form (<c>0x46EB64</c>), or null when that is the record
    /// as it is: its id and insets, then each row's markers (<c>04</c> on the frame's first row, <c>05</c> on the row
    /// after it), its fields, each followed by <c>09</c> when hidden, <c>02</c> and <c>03</c> for its lines, and
    /// <c>06</c>; then one <c>00</c>. What the compiler ignored or left out of every row is gone, and a field is
    /// written by its place among the field definitions, or <c>FF</c> (docs/format/records/0x0023-box-template.md#saving).
    /// </summary>
    private static byte[]? Recompiled(ReadOnlySpan<byte> record, int definitions)
    {
        if (record.Length < 10)
        {
            return null;
        }

        var layout = TemplateLayout.Compile(record);
        Span<byte> program = stackalloc byte[TemplateLayout.MaxProgram];
        int n = 0;
        for (int r = 0; r < layout.Rows.Length; r++)
        {
            if (layout.FrameFirstRow == r)
            {
                program[n++] = 4;
            }

            if (layout.FrameEndRow == r)
            {
                program[n++] = 5;
            }

            var row = layout.Rows[r];
            for (int k = row.First; k < row.First + row.Count; k++)
            {
                var field = layout.Fields[k];
                program[n++] = 1;
                program[n++] = (uint)field.Text < (uint)definitions ? (byte)field.Text : (byte)0xFF;
                if ((field.Flags & 1) != 0)
                {
                    program[n++] = 9;
                }

                if (field.LineAfter is 1 or 2)
                {
                    program[n++] = 2;
                    program[n++] = (byte)(field.LineAfter == 1 ? 1 : 0);
                }

                if (field.LineUnder is 1 or 2)
                {
                    program[n++] = 3;
                    program[n++] = (byte)(field.LineUnder == 1 ? 1 : 0);
                }
            }

            program[n++] = 6;
        }

        program[n++] = 0;
        if (record.Length == 10 + n && record[10..].SequenceEqual(program[..n]))
        {
            return null;
        }

        var payload = new byte[10 + n];
        record[..10].CopyTo(payload);
        program[..n].CopyTo(payload.AsSpan(10));
        return payload;
    }

    // A box layout record as the program writes it for a box (0x46B191): the box's stored size, its group's spacing,
    // the stacking gap for a style that keeps one, and the gap between subtrees.
    private static byte[] Layout(in BoxEntry entry, Group group, int subtreeGap)
    {
        var record = new byte[20];
        var span = record.AsSpan();
        BinaryPrimitives.WriteInt16LittleEndian(span, 20);
        BinaryPrimitives.WriteInt16LittleEndian(span[6..], (short)entry.StoredWidth);
        BinaryPrimitives.WriteInt16LittleEndian(span[8..], (short)entry.StoredHeight);
        BinaryPrimitives.WriteInt16LittleEndian(span[10..], (short)group.ParentToLine);
        BinaryPrimitives.WriteInt16LittleEndian(span[12..], (short)group.LineToBox);
        BinaryPrimitives.WriteInt16LittleEndian(span[14..], (short)group.HorizontalGap);
        BinaryPrimitives.WriteInt16LittleEndian(span[16..], (short)(GroupLayout.Stacks(group.Style) ? group.Field88 : group.VerticalGap));
        BinaryPrimitives.WriteInt16LittleEndian(span[18..], (short)subtreeGap);
        return record;
    }


    // The file's number for an internal layout style (0x46FEB2), the reverse of GroupReader.InternalStyle.
    internal static int FileStyle(int style) => style switch
    {
        2 => 1, 3 => 4, 4 => 9, 5 => 3, 6 => 2, 8 => 8, 9 => 7, 13 => 5, 14 => 6,
        12 or 15 or 16 or 18 or 19 or 22 or 23 or 24 or 25 or 26 or 29 or 32 or 34 => style,
        28 => 33,
        33 => 28,
        _ => 0,
    };

    // A group's lines as the reader keeps them: the pen and colour, the shadow, and each segment's style bits.
    internal readonly record struct Lines(int Thickness, int Colour, (int Type, int Colour, int Highlight, int X, int Y) Shadow);

    private static int Rgb(Color colour) => colour.R | colour.G << 8 | colour.B << 16;

    // A line record's style as a segment's flags (0x496A63), and back (0x46D162).
    private static uint StyleFlags(LineRecord line) => (short)line.Style switch { 0 => 0x800u, 3 => 0x400u, 4 => 0x1000u, _ => 0u };

    private static ushort LineStyle(uint flags) => (flags & 0x400) != 0 ? (ushort)3 : (flags & 0x1000) != 0 ? (ushort)4 : (flags & 0x800) != 0 ? (ushort)0 : (ushort)1;

    private static (int, int, int, int, int) ShadowOf(ShadowRecord shadow) =>
        ((int)shadow.Type switch { 0 => 0, 1 => 1, 2 => 2, 7 => 3, 8 => 4, _ => 1 }, Rgb(shadow.Color), Rgb(shadow.HighlightColor), shadow.OffsetX, shadow.OffsetY);

    private static byte[] LinePayload(ushort style, int thickness, int index, int colour)
    {
        var line = new byte[14];
        BinaryPrimitives.WriteUInt16LittleEndian(line, 14);
        BinaryPrimitives.WriteUInt16LittleEndian(line.AsSpan(2), style);
        BinaryPrimitives.WriteInt16LittleEndian(line.AsSpan(4), (short)thickness);
        BinaryPrimitives.WriteInt16LittleEndian(line.AsSpan(6), (short)index);
        (line[8], line[9], line[10]) = ((byte)colour, (byte)(colour >> 16), (byte)(colour >> 8));
        return line;
    }

    // 0x46D293, with the internal shadow type written as the file's (0x47011A).
    private static byte[] LineShadowPayload((int Type, int Colour, int Highlight, int X, int Y) shadow)
    {
        var record = new byte[16];
        BinaryPrimitives.WriteUInt16LittleEndian(record, 16);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(2), shadow.Type switch { 1 => 1, 2 => 2, 3 => 7, 4 => 8, _ => 0 });
        BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(4), (short)shadow.Y);
        BinaryPrimitives.WriteInt16LittleEndian(record.AsSpan(6), (short)shadow.X);
        (record[8], record[9], record[10]) = ((byte)shadow.Colour, (byte)(shadow.Colour >> 16), (byte)(shadow.Colour >> 8));
        (record[12], record[13], record[14]) = ((byte)shadow.Highlight, (byte)(shadow.Highlight >> 16), (byte)(shadow.Highlight >> 8));
        return record;
    }

    // docs/format/structure.md#defaults: the canvas line and line shadow are the starting group's, or, when it has no
    // connecting lines, the first of the group below its first box; otherwise a new chart's (0x46EE16). A group then
    // writes its line shadow, and each segment its line, only when they differ from the defaults (0x46B5CF, 0x46F6D2).
    internal static (Lines Lines, uint Flags) SetLineDefaults(OrganizationChartSubstream canvas, ChartGroups groups)
    {
        // The segment template starts solid and only the group below changes it (0x46EE16's 0x52DD70).
        var lines = new Lines(2, 0, (0, 0, 0xFFFFFF, 0, 0));
        uint flags = 0;
        if (TopForDefaults(groups) is not { } top)
        {
            return (lines, flags);
        }

        if (top.LineCount != 0)
        {
            lines = new Lines(top.LineThickness, top.LineColour,
                (top.LineShadow, top.LineShadowColour, top.LineShadowHighlight, top.LineShadowX, top.LineShadowY));
        }
        else if (Below(groups, top.Entries[0]) is { } child)
        {
            flags = child.SegmentRoom > 0 ? child.Segments[0].Flags & 0x1C00 : 0;
            lines = new Lines(child.LineThickness, child.LineColour,
                (child.LineShadow, child.LineShadowColour, child.LineShadowHighlight, child.LineShadowX, child.LineShadowY));
        }

        var records = canvas.Records;
        Put(records, OrganizationChartRecordId.Line, LinePayload(LineStyle(flags), lines.Thickness, 0, lines.Colour),
            OrganizationChartRecordId.BoxLayout);
        Put(records, OrganizationChartRecordId.LineShadow, LineShadowPayload(lines.Shadow), OrganizationChartRecordId.Line);
        return (lines, flags);
    }

    // The program's printer settings on a computer with no printer (0x4E14D9), as in the harness: it keeps the
    // block's length and what follows dmDuplex, clears the device name and sets the standard fields to a Letter page
    // in landscape (docs/format/records/0x0089-dev-mode.md).
    private static void NoPrinter(Span<byte> devMode)
    {
        if (devMode.Length < 0x40)
        {
            return;
        }

        devMode[0] = 0;
        BinaryPrimitives.WriteUInt16LittleEndian(devMode[0x20..], 0x0400); // dmSpecVersion
        BinaryPrimitives.WriteUInt16LittleEndian(devMode[0x22..], 0);      // dmDriverVersion
        BinaryPrimitives.WriteUInt16LittleEndian(devMode[0x24..], 0x94);   // dmSize
        BinaryPrimitives.WriteUInt16LittleEndian(devMode[0x26..], 0);      // dmDriverExtra
        BinaryPrimitives.WriteUInt32LittleEndian(devMode[0x28..], 0x713);  // dmFields
        BinaryPrimitives.WriteInt16LittleEndian(devMode[0x2C..], 2);       // dmOrientation: landscape
        BinaryPrimitives.WriteInt16LittleEndian(devMode[0x2E..], 1);       // dmPaperSize: Letter
        BinaryPrimitives.WriteInt16LittleEndian(devMode[0x30..], 0xAEA);   // dmPaperLength
        BinaryPrimitives.WriteInt16LittleEndian(devMode[0x32..], 0x86F);   // dmPaperWidth
        BinaryPrimitives.WriteInt16LittleEndian(devMode[0x34..], 100);     // dmScale
        BinaryPrimitives.WriteInt16LittleEndian(devMode[0x36..], 1);       // dmCopies
        BinaryPrimitives.WriteInt16LittleEndian(devMode[0x38..], 8);       // dmDefaultSource
        BinaryPrimitives.WriteInt16LittleEndian(devMode[0x3A..], -4);      // dmPrintQuality
        BinaryPrimitives.WriteInt16LittleEndian(devMode[0x3C..], 1);       // dmColor
        BinaryPrimitives.WriteInt16LittleEndian(devMode[0x3E..], 1);       // dmDuplex
    }

    // The 1995 build always saves its printer settings, after the page setup (docs/format/records/0x0089-dev-mode.md):
    // a chart's own, as the program reopens the printer with them, or a new chart's.
    private static void AddPrinterSettings(OrganizationChartSubstream canvas)
    {
        var records = canvas.Records;
        if (records.Find(static r => r.Id == OrganizationChartRecordId.DevMode) is { } saved)
        {
            NoPrinter(saved.Payload.Span);

            // With no printer, the printer the page setup names is replaced by the default, which there isn't (0x48D7D3).
            if (records.OfType<PageSetupRecord>().FirstOrDefault() is { } named)
            {
                named.UseDefaultPrinter |= named.Printer.Length == 0 || named.UseDefaultPrinter;
                named.Printer = "";
            }

            return;
        }

        var devMode = new byte[0x94];
        NoPrinter(devMode);
        int setup = records.FindIndex(static r => r.Id == OrganizationChartRecordId.PageSetup);
        records.Insert(setup + 1, OrganizationChartRecord.Create(OrganizationChartRecordId.DevMode, devMode));
    }

    // The page setup (0x46A829): the centring, margins, edge allowance and anchor as the open's pagination left them,
    // and the orientation and paper from the printer settings (docs/format/records/0x0022-page-setup.md). Then how
    // the chart fits its pages (0x009B), which the program always writes after the printer settings.
    private static void SetPageSetup(OrganizationChartSubstream canvas, Pages pages)
    {
        var records = canvas.Records;
        var devMode = records.Find(static r => r.Id == OrganizationChartRecordId.DevMode)?.Payload ?? default;
        if (records.OfType<PageSetupRecord>().FirstOrDefault() is { } setup)
        {
            if (devMode.Length >= 0x30)
            {
                setup.Orientation = BinaryPrimitives.ReadInt16LittleEndian(devMode.Span[0x2C..]) != 1
                    ? PageSetupRecord.PageOrientation.Landscape : PageSetupRecord.PageOrientation.Portrait;
                setup.PaperSize = BinaryPrimitives.ReadUInt16LittleEndian(devMode.Span[0x2E..]);
            }

            setup.CenterVertically = pages.CentreDown;
            setup.CenterHorizontally = pages.CentreAcross;
            setup.LeftMargin = (uint)pages.MarginLeft;
            setup.RightMargin = (uint)pages.MarginRight;
            setup.TopMargin = (uint)pages.MarginTop;
            setup.BottomMargin = (uint)pages.MarginBottom;
            setup.PrinterEdgeAllowance = (uint)pages.Edge;
            setup.AnchorX = (uint)pages.AnchorX;
            setup.AnchorY = (uint)pages.AnchorY;
        }

        var fit = new byte[10];
        BinaryPrimitives.WriteUInt16LittleEndian(fit, 10);
        BinaryPrimitives.WriteUInt16LittleEndian(fit.AsSpan(2), pages.Fit ? (ushort)1 : (ushort)0);
        BinaryPrimitives.WriteUInt16LittleEndian(fit.AsSpan(4), (ushort)pages.Scale);
        BinaryPrimitives.WriteUInt16LittleEndian(fit.AsSpan(6), (ushort)pages.FitAcross);
        BinaryPrimitives.WriteUInt16LittleEndian(fit.AsSpan(8), (ushort)pages.FitDown);
        Put(records, OrganizationChartRecordId.FitToPages, fit, OrganizationChartRecordId.DevMode);
    }

    // The canvas records the program always writes, with what a new chart has when the file has none: recalculation
    // on (0x0098), and a chart frame with no border or shadow (0x0095, 0x0096).
    private static void AddCanvasRecords(OrganizationChartSubstream canvas)
    {
        var records = canvas.Records;
        if (!records.Exists(static r => r.Id == OrganizationChartRecordId.Recalculation))
        {
            Put(records, OrganizationChartRecordId.Recalculation, [4, 0, 1, 0], OrganizationChartRecordId.BodyInfo);
        }

        if (!records.Exists(static r => r.Id == OrganizationChartRecordId.ChartFrameBorder))
        {
            Put(records, OrganizationChartRecordId.ChartFrameBorder, [16, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0],
                OrganizationChartRecordId.LineShadow);
        }

        if (!records.Exists(static r => r.Id == OrganizationChartRecordId.ChartFrameShadow))
        {
            Put(records, OrganizationChartRecordId.ChartFrameShadow, [16, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0],
                OrganizationChartRecordId.ChartFrameBorder);
        }

        // The body information's currency symbol is "$" and a NUL; the two bytes after it are 0 in every save.
        if (records.Find(static r => r.Id == OrganizationChartRecordId.BodyInfo) is { Payload.Length: >= 8 } info)
        {
            info.Payload.Span[6..8].Clear();
        }
    }

    // Replaces the record with the id, or puts it after the record with the other id.
    private static void Put(List<OrganizationChartRecord> records, OrganizationChartRecordId id, byte[] payload, OrganizationChartRecordId after)
    {
        var record = OrganizationChartRecord.Create(id, payload);
        int at = records.FindIndex(r => r.Id == id);
        if (at >= 0)
        {
            records[at] = record;
        }
        else
        {
            records.Insert(records.FindIndex(r => r.Id == after) + 1, record);
        }
    }

    // docs/format/records/0x0025-0x009c-fonts.md: the program saves the installed font it matched each font to, by its
    // face name and character set, each as a character set record then a name.
    private static void SetFonts(OrganizationChartSubstream section, int[] faces)
    {
        var records = section.Records;
        records.RemoveAll(static r => r.Id is OrganizationChartRecordId.FontIndex or OrganizationChartRecordId.FontName);
        var families = FontCatalog.InstalledFamilyNames;
        for (int i = 0; i < faces.Length; i++)
        {
            if (faces[i] < 0)
            {
                continue;
            }

            var set = new byte[4];
            BinaryPrimitives.WriteUInt16LittleEndian(set, (ushort)i);
            BinaryPrimitives.WriteUInt16LittleEndian(set.AsSpan(2), (ushort)FontCatalog.CharacterSet(faces[i]));
            var name = new byte[2 + families[faces[i]].Length + 1];
            BinaryPrimitives.WriteUInt16LittleEndian(name, (ushort)i);
            families[faces[i]].CopyTo(name.AsSpan(2));
            records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.FontIndex, set));
            records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.FontName, name));
        }
    }

    // The save writes each drawing shape from what the open holds (0x46C36C): its rectangle where the open placed it;
    // for a rectangle, text box or picture its border, shadow and fill, read and written as a box's (0x46B07D,
    // 0x46B147), then its text or picture; for a line its own records; then its anchor, with the offsets it was drawn at
    // and its box's size now (0x46C217, docs/format/records/0x0097-anchor.md#saving).
    // A shape drawn since the chart was read (drawn) has its line or border colour's high byte as the drawing tool set
    // it, which the save writes (keep); the open doesn't read that byte (docs/editing.md#drawing-tools).
    private static void SetShapes(OrganizationChartSubstream canvas, Chart model, ChartLayout layout, Defaults defaults,
        LineRecord? fileLine, ShadowRecord? fileLineShadow, Dictionary<ShapeRecord, byte>? drawn,
        HashSet<OrganizationChartRecord> keep)
    {
        if (model.Shapes.Length == 0 || Find(canvas, OrganizationChartRecordId.ShapesSection) is not { } section)
        {
            return;
        }

        int viewUnits = canvas.Records.OfType<ViewUnitsRecord>().FirstOrDefault() is { } units
            ? units.BaseUnits * units.Scale / 100 : 144;
        var records = section.Records;
        var written = new List<OrganizationChartRecord>(records.Count);
        int s = -1;
        for (int at = 0; at < records.Count;)
        {
            if (records[at] is not ShapeRecord record)
            {
                // Before the first shape: nothing the program writes, but keep it in place.
                written.Add(records[at++]);
                continue;
            }

            int end = at + 1;
            while (end < records.Count && records[end] is not ShapeRecord)
            {
                end++;
            }

            s++;
            var shape = s < model.Shapes.Length && model.Shapes[s].Record == record ? model.Shapes[s] : null;
            if (shape is null || s >= layout.Shapes.Length)
            {
                written.AddRange(records.GetRange(at, end - at));
                at = end;
                continue;
            }

            var placed = layout.Shapes[s];
            var (left, top, right, bottom) = (placed.Left, placed.Top, placed.Right, placed.Bottom);
            if (shape.Type is ShapeRecord.ShapeType.BitmapPicture or ShapeRecord.ShapeType.DataPicture)
            {
                // The open holds a picture's rectangle grown by its border and shadow; the writer takes them off
                // again for a bitmap picture but not for a data picture, and gives the picture's size as that
                // rectangle 6 larger each side (docs/rendering/shapes.md#pictures).
                var grow = ChartLayout.Frame(shape, model.DefaultBorder);
                var (l, t, r, b) = (left - grow.Left, top - grow.Top, right + grow.Right, bottom + grow.Bottom);
                if (shape.Type == ShapeRecord.ShapeType.DataPicture)
                {
                    (left, top, right, bottom) = (l, t, r, b);
                }

                for (int k = at + 1; k < end; k++)
                {
                    if (records[k] is PictureSizeRecord size)
                    {
                        (size.Width, size.Height) = ((uint)(r - l + 12), (uint)(b - t + 12));
                        (size.Width2, size.Height2, size.Width3, size.Height3) = (size.Width, size.Height, size.Width, size.Height);
                    }
                }
            }

            // A shape drawn since the open is where the tool put it: only the open keeps shapes on the page.
            if (drawn is null || !drawn.ContainsKey(record))
                (record.Left, record.Top, record.Right, record.Bottom) = ((uint)left, (uint)top, (uint)right, (uint)bottom);
            if (shape.Type is not (ShapeRecord.ShapeType.FreeLine or ShapeRecord.ShapeType.DataPicture))
            {
                record.DiagonalDirection = 0;
            }

            int first = written.Count;
            written.Add(record);
            bool framed = shape.Type is ShapeRecord.ShapeType.Rectangle or ShapeRecord.ShapeType.Text
                or ShapeRecord.ShapeType.BitmapPicture or ShapeRecord.ShapeType.DataPicture;
            if (framed)
            {
                var frame = GroupReader.ShapeFrame(shape.Type, shape.Border ?? model.DefaultBorder, shape.Shadow, viewUnits);
                written.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Border, BorderPayload(frame)));
                written.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Shadow, ShadowPayload(frame)));
            }

            if (framed)
            {
                for (int r = at + 1; r < end; r++)
                {
                    if (records[r].Id is not (OrganizationChartRecordId.Anchor or OrganizationChartRecordId.Selected
                        or OrganizationChartRecordId.Border or OrganizationChartRecordId.Shadow))
                    {
                        written.Add(records[r]);
                    }
                }
            }
            else
            {
                WriteShapeLine(written, shape, defaults, fileLine, fileLineShadow);
            }

            if (drawn is not null && drawn.TryGetValue(record, out byte high))
            {
                for (int k = first; k < written.Count; k++)
                {
                    switch (written[k])
                    {
                        case LineRecord line when line.Id == OrganizationChartRecordId.Line:
                            line.ColorHighByte = high;
                            keep.Add(line);
                            break;
                        case BorderRecord border:
                            border.ColorHighByte = high;
                            keep.Add(border);
                            break;
                    }
                }
            }

            if (shape.Anchor is { } anchor)
            {
                var now = layout.Anchors[s];
                (anchor.OffsetX, anchor.OffsetY, anchor.BoxWidth, anchor.BoxHeight) = (now.OffsetX, now.OffsetY, now.BoxWidth, now.BoxHeight);
                written.Add(anchor);
            }

            at = end;
        }

        records.Clear();
        records.AddRange(written);
    }

    // A line shape's records (0x46C36C): its line and its line shadow where they differ from the canvas defaults the
    // save writes, then an arrowhead for its start and one for its end. A line without its own records has the
    // canvas's as the file gave them.
    private static void WriteShapeLine(List<OrganizationChartRecord> written, ChartShape shape, Defaults defaults,
        LineRecord? fileLine, ShadowRecord? fileLineShadow)
    {
        var line = shape.Line ?? fileLine;
        int thickness = line?.Thickness ?? 2;
        int colour = line is null ? 0 : Rgb(line.Color);
        uint flags = line is null ? 0 : StyleFlags(line);
        if (defaults.Palette || thickness != defaults.Lines.Thickness || (flags & 0x1C00) != (defaults.LineFlags & 0x1C00)
            || colour != (defaults.Lines.Colour & 0xFFFFFF))
        {
            written.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Line, LinePayload(LineStyle(flags), thickness, 0, colour)));
        }

        var shadow = (shape.LineShadow ?? fileLineShadow) is { } own ? ShadowOf(own) : (0, 0, 0xFFFFFF, 0, 0);
        if (shadow != defaults.Lines.Shadow)
        {
            written.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.LineShadow, LineShadowPayload(shadow)));
        }

        if (shape.Arrows.Contains(ArrowRecord.ArrowEnd.Start))
        {
            written.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Arrow, ArrowPayload(0, 0)));
        }

        if (shape.Arrows.Contains(ArrowRecord.ArrowEnd.End))
        {
            written.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Arrow, ArrowPayload(0, 1)));
        }
    }

    // The open selects the drawing object it read last, and no other: the last shape, or with none the last connector.
    // After drawing, the object drawn last is selected instead. The selection's value is its place among the
    // connectors and shapes together (docs/format/records/0x0088-selected.md). After a click on a box none is.
    private static void SelectLastDrawing(OrganizationChartSubstream canvas, OrganizationChartRecord? drawn, bool deselected)
    {
        var shapes = Find(canvas, OrganizationChartRecordId.ShapesSection);
        var connectors = Find(canvas, OrganizationChartRecordId.ConnectorsSection);
        shapes?.Records.RemoveAll(static r => r.Id == OrganizationChartRecordId.Selected);
        connectors?.Records.RemoveAll(static r => r.Id == OrganizationChartRecordId.Selected);
        int shapeCount = shapes?.Records.Count(static r => r.Id == OrganizationChartRecordId.Shape) ?? 0;
        int connectorCount = connectors?.Records.Count(static r => r.Id == OrganizationChartRecordId.Connector) ?? 0;
        if (drawn is null && deselected)
            return;
        if (drawn is not null && (shapes?.Records.Contains(drawn) == true || connectors?.Records.Contains(drawn) == true))
        {
            // After the drawn object's records: a shape's up to the next shape, a connector's before its arrowheads.
            bool shape = drawn.Id == OrganizationChartRecordId.Shape;
            var records = shape ? shapes!.Records : connectors!.Records;
            int index = records.IndexOf(drawn), place = 0;
            for (int i = 0; i < index; i++)
            {
                if (records[i].Id == drawn.Id)
                    place++;
            }

            if (shape)
                place += connectorCount;
            int at = index + 1;
            while (at < records.Count && records[at].Id is not (OrganizationChartRecordId.Shape or OrganizationChartRecordId.Connector)
                   && !(!shape && records[at].Id == OrganizationChartRecordId.Arrow))
                at++;
            var selected = new byte[2];
            BinaryPrimitives.WriteUInt16LittleEndian(selected, (ushort)place);
            records.Insert(at, OrganizationChartRecord.Create(OrganizationChartRecordId.Selected, selected));
        }
        else if (shapeCount + connectorCount > 0)
        {
            var value = new byte[2];
            BinaryPrimitives.WriteUInt16LittleEndian(value, (ushort)(shapeCount + connectorCount - 1));
            var marker = OrganizationChartRecord.Create(OrganizationChartRecordId.Selected, value);
            if (shapeCount > 0)
            {
                // After the last shape's records.
                shapes!.Records.Add(marker);
            }
            else
            {
                // After the last connector's records, before its arrowheads (0x0094).
                var records = connectors!.Records;
                int at = records.Count;
                while (at > 0 && records[at - 1].Id == OrganizationChartRecordId.Arrow)
                {
                    at--;
                }

                records.Insert(at, marker);
            }
        }
    }

    // docs/format/records/README.md#what-each-section-reader-handles: the records no reader takes, which the save
    // doesn't write.
    private static void DropUnread(List<OrganizationChartRecord> records)
    {
        records.RemoveAll(static r => r.Id is OrganizationChartRecordId.DocumentHeader or OrganizationChartRecordId.Formula
            or OrganizationChartRecordId.NumericValue or OrganizationChartRecordId.NumberFormat
            or OrganizationChartRecordId.FieldFlags or OrganizationChartRecordId.Link or OrganizationChartRecordId.LinkLength
            or >= OrganizationChartRecordId.BackgroundKey and <= OrganizationChartRecordId.BackgroundLength
            or OrganizationChartRecordId.ReportsData or OrganizationChartRecordId.ReportsLength
            or OrganizationChartRecordId.ReportsSection
            or OrganizationChartRecordId.EmbeddedDocumentData or OrganizationChartRecordId.BackgroundsSection
            or OrganizationChartRecordId.BackgroundSection or OrganizationChartRecordId.EmbeddedDocumentSection
            or >= (OrganizationChartRecordId)0x1000 and <= (OrganizationChartRecordId)0x13E7
            or >= (OrganizationChartRecordId)0x2000 and <= (OrganizationChartRecordId)0x23E7);
        foreach (var record in records)
        {
            if (record is OrganizationChartSubstream section)
            {
                DropUnread(section.Records);
            }
        }
    }

    // docs/format/records/0x0010-0x0012-field-definitions.md#reading: a kind other than 1-4 is read as 2, as is an
    // amount field; each Name field takes a spare slot for its formatted name, and a chart with no Name field makes
    // its first Text field one.
    private static void ReadFieldDefinitions(OrganizationChartSubstream global)
    {
        const int Slots = 30;
        var kinds = new List<BoxTextPartTypeRecord>();
        foreach (var definition in global.Records.OfType<OrganizationChartSubstream>())
        {
            if (definition.Id == OrganizationChartRecordId.BoxTextPartsSection
                && definition.Records.OfType<BoxTextPartTypeRecord>().FirstOrDefault() is { } kind)
            {
                kinds.Add(kind);
            }
        }

        foreach (var kind in kinds)
        {
            if (kind.Type is not (BoxTextPartTypeRecord.BoxTextPartType)1 and not (BoxTextPartTypeRecord.BoxTextPartType)2
                and not (BoxTextPartTypeRecord.BoxTextPartType)4)
            {
                kind.Type = (BoxTextPartTypeRecord.BoxTextPartType)2;
            }
        }

        int spare = Slots - kinds.Count;
        bool anyName = false;
        foreach (var kind in kinds)
        {
            if (kind.Type == (BoxTextPartTypeRecord.BoxTextPartType)1)
            {
                if (spare > 0)
                {
                    spare--;
                    anyName = true;
                }
                else
                {
                    kind.Type = (BoxTextPartTypeRecord.BoxTextPartType)2;
                }
            }
        }

        if (!anyName && spare > 0 && kinds.Find(static k => k.Type == (BoxTextPartTypeRecord.BoxTextPartType)2) is { } first)
        {
            first.Type = (BoxTextPartTypeRecord.BoxTextPartType)1;
        }
    }

    // docs/format/records/0x0ffd-global-info.md: what the open reads and the save writes back.
    internal static void SetGlobalInfo(GlobalInfoRecord info, ChartGroups groups, bool currentBoxIsSet = false, int? selectedCount = null)
    {
        info.Version = 4;
        info.IncludeTitleInExportedPictures = true;
        info.IncludeDrawingObjectsInExportedPictures = true;

        // The open reads offset 20 into both halves of the current box (0x48C60B), and then makes each selected box it
        // finds the current one, walking down from the top group (0x407230). A chart edited since it was read keeps the
        // current box the edit left.
        short group = info.CurrentBoxGroupId, position = currentBoxIsSet ? info.CurrentBoxPosition : group;
        int selected = 0;
        if (groups.Groups[groups.Root] is { } top)
        {
            WalkSelection(groups, top, ref group, ref position, ref selected);
        }

        if (!currentBoxIsSet)
            (info.CurrentBoxGroupId, info.CurrentBoxPosition) = (group, position);
        info.SelectedBoxCount = (ushort)(selectedCount ?? selected);
    }

    internal static void WalkSelection(ChartGroups groups, Group group, ref short current, ref short position, ref int selected)
    {
        for (int i = 0; i < group.Count; i++)
        {
            ref readonly var entry = ref group.Entries[i];
            if ((entry.Kind & EntryKind.Selected) != 0)
            {
                selected++;
                current = (short)group.Id;
                position = (short)i;
            }

            if (group.GroupBelow(entry) is >= 0 and var below && below < groups.Groups.Length && groups.Groups[below] is { } next)
            {
                WalkSelection(groups, next, ref current, ref position, ref selected);
            }
        }
    }

    // Bytes the open doesn't read, which the save writes as 0: a line's colour HH and a border's
    // (docs/format/records/0x0056-line.md, docs/format/records/0x0053-border.md); and a bitmap's header, which the open
    // keeps in an object 44 bytes longer than its data and the save writes whole
    // (docs/format/records/0x0081-0x0082-bitmap.md).
    private static void ClearUnreadBytes(List<OrganizationChartRecord> records, HashSet<OrganizationChartRecord> keep)
    {
        for (int i = 0; i < records.Count; i++)
        {
            if (keep.Contains(records[i]))
                continue;
            switch (records[i])
            {
                case LineRecord line:
                    line.ColorHighByte = 0;
                    break;
                case BorderRecord border:
                    border.ColorHighByte = 0;
                    break;
                case BitmapHeaderRecord header:
                    var start = header.BitmapStart;
                    var longer = new byte[start.Length + 44];
                    start.Span.CopyTo(longer);
                    header.BitmapStart = longer;
                    break;
                case OrganizationChartSubstream section:
                    ClearUnreadBytes(section.Records, keep);
                    break;
            }
        }
    }

    // docs/writing.md#the-record-buffer: the bytes of a record the save never sets are what the record before it in the
    // buffer left there. Only three records have such bytes: the password record after its flag, GLOBALINFO's offsets
    // 26-29 and a box's selection marker.
    private static void FillFromBuffer(OrganizationChart chart)
    {
        var buffer = new byte[1024];
        int length = 0;
        Walk(chart.Records, (OrganizationChartRecordId)0);

        void Walk(List<OrganizationChartRecord> records, OrganizationChartRecordId section)
        {
            foreach (var record in records)
            {
                if (record is OrganizationChartSubstream inner)
                {
                    Walk(inner.Records, inner.Id);
                    continue;
                }

                if (!UsesBuffer(record.Id, section))
                {
                    continue;
                }

                var payload = record.Payload.Span;
                switch (record.Id)
                {
                    case OrganizationChartRecordId.Password when payload.Length > 4:
                        buffer.AsSpan(4, Math.Min(payload.Length, length) - 4).CopyTo(payload[4..]);
                        break;
                    case OrganizationChartRecordId.GlobalInfo when payload.Length >= 30:
                        buffer.AsSpan(26, 4).CopyTo(payload[26..]);
                        break;
                    case OrganizationChartRecordId.Selected when payload.Length >= 2:
                        buffer.AsSpan(0, 2).CopyTo(payload);
                        break;
                }

                if (payload.Length > buffer.Length)
                {
                    Array.Resize(ref buffer, payload.Length);
                }

                payload.CopyTo(buffer);
                length = Math.Max(length, payload.Length);
            }
        }
    }

    internal static OrganizationChartSubstream? Find(OrganizationChartSubstream section, OrganizationChartRecordId id)
    {
        foreach (var record in section.Records)
        {
            if (record is OrganizationChartSubstream inner)
            {
                if (inner.Id == id)
                {
                    return inner;
                }

                if (Find(inner, id) is { } found)
                {
                    return found;
                }
            }
        }

        return null;
    }
}
