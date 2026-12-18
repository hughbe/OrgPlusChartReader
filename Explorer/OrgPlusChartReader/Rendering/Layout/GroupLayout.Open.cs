namespace OrgPlusChartReader.Rendering.Layout;

public partial class GroupLayout
{
    /// <summary>Each box's texts by field index, by box: what <see cref="TextsOf"/> gives.</summary>
    public TextCollection[]? Texts { get; set; }

    /// <summary>The run the sizing driver's text control starts with (the document's <c>+0x24A</c> to <c>+0x252</c>),
    /// or null when the layout is given a control as it is (<see cref="Control"/>).</summary>
    public TextRun? ControlFormat { get; set; }

    /// <summary>The alignment the driver's text control starts with (the document's <c>+0x256</c>).</summary>
    public int ControlAlignment { get; set; }

    /// <summary>The text format of a document the program makes (<c>0x4B0E63</c>), which a chart it opens keeps: font
    /// 0 at 14 points, plain and black, with no shadow (its colours black and white), left-aligned.</summary>
    public static TextRun DocumentFormat => new() { Size = 14, Field44 = 0xFFFFFF };

    /// <summary>
    /// A layout of a chart as the program's open reads it: its groups, levels, texts, fields and templates, and a
    /// text control that measures with <paramref name="catalog"/>, each run's face taken through the document's face
    /// map. The control is made again for each sizing, as the program's driver makes it.
    /// </summary>
    public static GroupLayout Open(ChartGroups chart, FontCatalog catalog) => Open(chart, catalog, null);

    /// <summary>
    /// Makes a layout of <paramref name="chart"/>'s groups as <see cref="Open(ChartGroups, FontCatalog)"/> does, with
    /// <paramref name="reuse"/>'s text control when it measures with the same catalog: a layout before, which is no
    /// longer valid.
    /// </summary>
    public static GroupLayout Open(ChartGroups chart, FontCatalog catalog, GroupLayout? reuse)
    {
        var faces = chart.Faces;
        Func<int, string?> faceName = face =>
        {
            // A face past the map is the first installed font (0x4DEB14). For an index the file's table doesn't
            // give, the program takes the bytes before the font list as the font: in the harness they name no
            // installed face, so GDI gives its stand-in for a proportional face.
            int at = (uint)face < (uint)faces.Length ? faces[face] : 0;
            return at >= 0 ? FontCatalog.InstalledFamilies[at] : "";
        };

        TextControl control;
        if (reuse?.Control is { } old && ReferenceEquals(old.Catalog, catalog))
        {
            old.Reset(faceName, reuse._faces.AsSpan().SequenceEqual(faces));
            control = old;
        }
        else
        {
            control = new TextControl(catalog, faceName);
        }

        return new GroupLayout(chart.Groups)
        {
            SubtreeGap = chart.SubtreeGap,
            Levels = chart.Levels,
            Fields = chart.Fields,
            Templates = chart.Templates,
            Texts = chart.Texts,
            ControlFormat = DocumentFormat,
            Control = control,
            _faces = faces,
        };
    }

    /// <summary>The face map the control's face names come from.</summary>
    private int[] _faces = [];

    /// <summary>
    /// Makes the sizing driver's text control (<c>0x43F494</c>, docs/rendering/text-control.md#making-the-control):
    /// kind 2, from <see cref="ControlFormat"/> and <see cref="ControlAlignment"/>, then 32,000 wide; and the blank
    /// text a missing field starts from, the control's empty text read back with its kind and extra size cleared.
    /// Does nothing when the layout has no format to make it from.
    /// </summary>
    public void MakeControl()
    {
        if (ControlFormat is not { } format || Control is not { } control)
            return;
        control.Create(format, 2, ControlAlignment);
        control.SetWidth(32000 | 32000 << 16);
        var blank = control.Read() ?? throw new InvalidOperationException("The blank text is a few hundred bytes.");
        blank.Kind = 0;
        blank.Field04 = 0;
        Blank = blank;
    }
}
