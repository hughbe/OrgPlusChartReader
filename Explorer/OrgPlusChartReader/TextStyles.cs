using OrgPlusChartReader.Rendering.Layout;
using static OrgPlusChartReader.TextStyleRecord;

namespace OrgPlusChartReader;

/// <summary>
/// A text's style section as the program reads it (0x48FE71) and writes it (0x46DAD9): the text's own properties and
/// its runs, each with the run properties that apply from its first character
/// (docs/format/records/0x0061-text-style.md#saving).
/// </summary>
internal sealed class TextStyles
{
    /// <summary>The text's own properties: wrapping, the name format, the alignment (0 left, 1 centre, 2 right) and
    /// whether the field's label shows.</summary>
    public uint Wraps, NameFormat, Alignment, Labelled;

    /// <summary>Each run's first character and properties.</summary>
    public readonly List<(int At, Run Values)> Runs = [];

    /// <summary>Special text (properties 0x14 to 0x16), which the writer repeats after each run's style.</summary>
    public TextStyleRecord? Special;

    /// <summary>The date code of 0x29 a hidden box's first text starts with, which the save adds.</summary>
    public TextStyleRecord? Mark;

    /// <summary>A run's properties: its face (a font index), size, style and colour, and its text shadow's kind (as the
    /// file gives it), colours and offsets.</summary>
    public record struct Run(uint Face, uint Size, uint Style, uint Colour, uint ShadowKind, uint ShadowColour,
        uint ShadowHighlight, uint ShadowDown, uint ShadowAcross);

    /// <summary>The defaults a text is read and written against: the canvas's when reading, and the top box's when
    /// writing (0x46EE16).</summary>
    public sealed record Defaults(uint Wraps, uint NameFormat, uint Alignment, uint Labelled, Run Run)
    {
        /// <summary>The program's own, before a canvas is read (0x48DBF4 starts from them).</summary>
        public static readonly Defaults Program = new(1, 0, 0, 0, new Run(0, 12, 0, 0, 0, 0, 0xFFFFFF, 0, 0));
    }

    // The order the writer puts a run's properties in.
    private static readonly TextStyleProperty[] RunOrder =
    [
        TextStyleProperty.FontIndex, TextStyleProperty.FontSize, TextStyleProperty.TextShadowType,
        TextStyleProperty.TextShadowColor, TextStyleProperty.TextShadowSecondaryColor, TextStyleProperty.TextShadowOffsetY,
        TextStyleProperty.TextShadowOffsetX, TextStyleProperty.FontStyle, TextStyleProperty.TextColor,
    ];

    /// <summary>Reads a style section against <paramref name="defaults"/>: a run property at a character after the
    /// last run's start starts a new run there, which starts as the run before it.</summary>
    public static TextStyles Read(IReadOnlyList<OrganizationChartRecord> records, Defaults defaults, int[] faces, int viewUnits)
    {
        var styles = new TextStyles
        {
            Wraps = defaults.Wraps, NameFormat = defaults.NameFormat, Alignment = defaults.Alignment,
            Labelled = defaults.Labelled,
        };
        bool first = true;
        foreach (var record in records)
        {
            if (record is not TextStyleRecord style)
                continue;
            uint value = style.Value;
            int at = style.CharacterPosition;
            switch (style.Property)
            {
                case TextStyleProperty.DateCode:
                    if (first && value == 0x29)
                        styles.Mark = style;
                    break;
                case TextStyleProperty.ShowFieldLabel: styles.Labelled = value != 0 ? 1u : 0; break;
                case TextStyleProperty.WrapText: styles.Wraps = value != 0 ? 1u : 0; break;
                case TextStyleProperty.Alignment: styles.Alignment = value is 1 or 2 ? value : 0; break;
                case TextStyleProperty.NameFormat: styles.NameFormat = value; break;
                case TextStyleProperty.FontIndex: Set(styles, defaults, at, (ref Run r) => r.Face = Font(value, faces)); break;
                case TextStyleProperty.FontSize: Set(styles, defaults, at, (ref Run r) => r.Size = value); break;
                case TextStyleProperty.FontStyle: Set(styles, defaults, at, (ref Run r) => r.Style = value); break;
                case TextStyleProperty.TextColor: Set(styles, defaults, at, (ref Run r) => r.Colour = value & 0xFFFFFF); break;
                case TextStyleProperty.TextShadowColor: Set(styles, defaults, at, (ref Run r) => r.ShadowColour = value & 0xFFFFFF); break;
                case TextStyleProperty.TextShadowSecondaryColor: Set(styles, defaults, at, (ref Run r) => r.ShadowHighlight = value & 0xFFFFFF); break;
                case TextStyleProperty.TextShadowOffsetY: Set(styles, defaults, at, (ref Run r) => r.ShadowDown = (uint)((short)value * 0x90 / viewUnits)); break;
                case TextStyleProperty.TextShadowOffsetX: Set(styles, defaults, at, (ref Run r) => r.ShadowAcross = (uint)((short)value * 0x90 / viewUnits)); break;
                case TextStyleProperty.TextShadowType: Set(styles, defaults, at, (ref Run r) => r.ShadowKind = ShadowKind(value)); break;
                case (TextStyleProperty)0x14 or (TextStyleProperty)0x15 or (TextStyleProperty)0x16: styles.Special = style; break;
            }

            first = false;
        }

        if (styles.Runs.Count == 0)
            styles.Runs.Add((0, defaults.Run));
        return styles;
    }

    private delegate void RunChange(ref Run run);

    private static void Set(TextStyles styles, Defaults defaults, int at, RunChange change)
    {
        var runs = styles.Runs;
        if (runs.Count == 0)
            runs.Add((0, defaults.Run));
        if (at > runs[^1].At)
            runs.Add((at, runs[^1].Values));
        var (start, values) = runs[^1];
        change(ref values);
        runs[^1] = (start, values);
    }

    // A text style's font (0x48FDB8): the index when the document has a font there, else its first font, else the
    // index (0 when out of range).
    private static uint Font(uint index, int[] faces)
    {
        if (index < faces.Length && faces[index] >= 0)
            return index;
        for (int i = 0; i < faces.Length; i++)
        {
            if (faces[i] >= 0)
                return (uint)i;
        }

        return index < faces.Length ? index : 0;
    }

    // A text shadow's kind as the reader keeps it (0x4978E0) and the writer gives it back (0x47008D): 0, 2, 7 and 8
    // as they are, any other 1.
    private static uint ShadowKind(uint value) => value is 0 or 2 or 7 or 8 ? value : 1;

    /// <summary>Writes the section as the save does (0x46DAD9): the date code the save gave a hidden box first; the
    /// text's own properties that differ from the defaults, and its alignment always; then each run's properties that
    /// differ from the run before it, the first run's from the defaults, the five of the text shadow together.</summary>
    public void Write(List<OrganizationChartRecord> records, Defaults defaults, bool everyColour = false)
    {
        records.Clear();
        if (Mark is { } mark)
            records.Add(mark);
        if (Wraps != defaults.Wraps)
            records.Add(Style(TextStyleProperty.WrapText, Wraps, 0));
        if (NameFormat != defaults.NameFormat)
            records.Add(Style(TextStyleProperty.NameFormat, NameFormat, 0));
        records.Add(Style(TextStyleProperty.Alignment, Alignment, 0));
        if (Labelled != defaults.Labelled)
            records.Add(Style(TextStyleProperty.ShowFieldLabel, Labelled, 0));
        var before = defaults.Run;
        foreach (var (at, run) in Runs)
        {
            WriteRun(records, run, before, at, all: false, Special, everyColour);
            before = run;
        }
    }

    /// <summary>Writes the canvas's defaults: every property (0x46DAD9 with no text).</summary>
    public static void WriteDefaults(List<OrganizationChartRecord> records, Defaults defaults)
    {
        records.Clear();
        records.Add(Style(TextStyleProperty.WrapText, defaults.Wraps, 0));
        records.Add(Style(TextStyleProperty.NameFormat, defaults.NameFormat, 0));
        records.Add(Style(TextStyleProperty.Alignment, 6, 0));
        records.Add(Style(TextStyleProperty.ShowFieldLabel, defaults.Labelled, 0));
        WriteRun(records, defaults.Run, defaults.Run, 0, all: true, null, false);
    }

    private static void WriteRun(List<OrganizationChartRecord> records, Run run, Run before, int at, bool all, TextStyleRecord? special, bool colour)
    {
        if (all || run.Face != before.Face)
            records.Add(Style(TextStyleProperty.FontIndex, run.Face, at));
        if (all || run.Size != before.Size)
            records.Add(Style(TextStyleProperty.FontSize, run.Size, at));
        if (all || run.ShadowKind != before.ShadowKind || run.ShadowColour != before.ShadowColour
            || run.ShadowHighlight != before.ShadowHighlight || run.ShadowDown != before.ShadowDown
            || run.ShadowAcross != before.ShadowAcross)
        {
            records.Add(Style(TextStyleProperty.TextShadowType, run.ShadowKind, at));
            records.Add(Style(TextStyleProperty.TextShadowColor, run.ShadowColour, at));
            records.Add(Style(TextStyleProperty.TextShadowSecondaryColor, run.ShadowHighlight, at));
            records.Add(Style(TextStyleProperty.TextShadowOffsetY, run.ShadowDown, at));
            records.Add(Style(TextStyleProperty.TextShadowOffsetX, run.ShadowAcross, at));
        }

        if (all || run.Style != before.Style)
            records.Add(Style(TextStyleProperty.FontStyle, run.Style, at));
        if (special is not null)
            records.Add(Style(special.Property, special.Value, 0));
        if (all || colour || run.Colour != before.Colour)
            records.Add(Style(TextStyleProperty.TextColor, run.Colour, at));
    }

    /// <summary>The canvas's defaults as the reader takes them: the program's, with the canvas's style section over
    /// them.</summary>
    public static Defaults CanvasDefaults(OrganizationChartSubstream? canvas, int[] faces, int viewUnits)
    {
        if (canvas?.Records.OfType<OrganizationChartSubstream>().FirstOrDefault(static s => s.Id == OrganizationChartRecordId.TextStyleSection) is not { } section)
            return Defaults.Program;
        var read = Read(section.Records, Defaults.Program, faces, viewUnits);
        return new Defaults(read.Wraps, read.NameFormat, read.Alignment, read.Labelled, read.Runs[0].Values);
    }

    /// <summary>The defaults the save writes against (0x46EE16): wrapping on, no field label, an alignment no text
    /// has, the name format of the top box's first named text, and the first run of its first text, in its
    /// template's order, that isn't an amount.</summary>
    public static Defaults SaveDefaults(ChartGroups groups, Group? top)
    {
        var run = new Run(0, 12, 0, 0, 0, 0, 0xFFFFFF, 0, 0);
        uint nameFormat = 0;
        if (top is { Count: > 0 } && top.Entries[0] is var entry && (uint)entry.Box < (uint)groups.Texts.Length)
        {
            // A template the save made for the box shows its texts in their order (ProgramSave.SetTemplates).
            var texts = groups.Texts[entry.Box];
            int[] order = groups.Templates.TryGetValue((entry.TemplateKind, entry.Template), out var template)
                ? Array.ConvertAll(template.Fields, f => f.Text)
                : Enumerable.Range(0, TextCollection.Slots).ToArray();
            bool found = false, named = false;
            foreach (int slot in order)
            {
                if (slot < 0 || texts[slot] is not { } text)
                    continue;
                if (!found && text.Kind != 1)
                {
                    var first = text.Runs[0];
                    run = new Run((uint)first.Face, (uint)first.Size, (uint)first.Style, (uint)first.Colour,
                        WrittenShadowKind(first.Shadow), (uint)first.Field40, (uint)first.Field44, (uint)first.ShadowDown,
                        (uint)first.ShadowAcross);
                    found = true;
                }

                if (!named && (text.Flags & TextFlags.Named) != 0)
                {
                    nameFormat = (uint)text.NameFormat;
                    named = true;
                }
            }
        }

        return new Defaults(1, nameFormat, 6, 0, run);
    }

    // The writer's text shadow kind (0x47008D): 3 and 4 are 7 and 8.
    private static uint WrittenShadowKind(int kind) => kind switch { 3 => 7, 4 => 8, _ => (uint)kind };

    public static TextStyleRecord Style(TextStyleProperty property, uint value, int at)
    {
        var payload = new byte[8];
        payload[0] = (byte)property;
        payload[1] = (byte)((ushort)property >> 8);
        payload[2] = (byte)value;
        payload[3] = (byte)(value >> 8);
        payload[4] = (byte)(value >> 16);
        payload[5] = (byte)(value >> 24);
        payload[6] = (byte)at;
        payload[7] = (byte)(at >> 8);
        return (TextStyleRecord)OrganizationChartRecord.Create(OrganizationChartRecordId.TextStyle, payload);
    }
}
