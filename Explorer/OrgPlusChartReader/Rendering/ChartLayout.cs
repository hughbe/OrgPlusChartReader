using System.Diagnostics.CodeAnalysis;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader.Rendering;

/// <summary>Where a box goes: its rectangle and the outline the program draws around it, in page view units.</summary>
public readonly struct BoxPlacement
{
    public BoxPlacement(int left, int top, int right, int bottom, int outlineLeft, int outlineTop, int outlineRight,
        int outlineBottom, int ownBottom = int.MinValue)
    {
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
        OutlineLeft = outlineLeft;
        OutlineTop = outlineTop;
        OutlineRight = outlineRight;
        OutlineBottom = outlineBottom;
        OwnBottom = ownBottom == int.MinValue ? bottom : ownBottom;
        Encloses = ownBottom != int.MinValue;
    }

    public int Left { get; }
    public int Top { get; }
    public int Right { get; }
    public int Bottom { get; }
    public int OutlineLeft { get; }
    public int OutlineTop { get; }
    public int OutlineRight { get; }
    public int OutlineBottom { get; }

    /// <summary>Whether the box encloses the group below it, which it reaches down round
    /// (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).</summary>
    public bool Encloses { get; }

    /// <summary>Where the box's own part ends: <see cref="Bottom"/>, unless it encloses a group below it.</summary>
    public int OwnBottom { get; }

    public int CentreX => (Left + Right) / 2;
}

/// <summary>
/// A string the program draws, with the font it asks GDI for: at (X, Y), the left end of its baseline (text alignment
/// <c>TA_BASELINE</c>), in page view units.
/// </summary>
public readonly struct TextPlacement
{
    public TextPlacement(int box, int x, int y, string text, string face, int height, bool bold, bool italic,
        bool underline, int colour, int shape = -1)
    {
        Shape = shape;
        Box = box;
        X = x;
        Y = y;
        Text = text;
        Face = face;
        Height = height;
        Bold = bold;
        Italic = italic;
        Underline = underline;
        Colour = colour;
    }

    /// <summary>The index of the box in <see cref="Chart.Boxes"/>, or -1 for the chart title and text boxes.</summary>
    public int Box { get; }

    /// <summary>The index of the text box in <see cref="Chart.Shapes"/>, or -1.</summary>
    public int Shape { get; }

    public int X { get; }
    public int Y { get; }
    public string Text { get; }

    /// <summary>The face name as the chart's font table gives it (Windows substitutes a face it doesn't have).</summary>
    public string Face { get; }

    /// <summary>The <c>LOGFONT</c> height: −2 × the point size.</summary>
    public int Height { get; }

    public bool Bold { get; }
    public bool Italic { get; }
    public bool Underline { get; }

    /// <summary>The colour as a Windows COLORREF (0x00BBGGRR).</summary>
    public int Colour { get; }
}

/// <summary>
/// A chart laid out as Microsoft Organization Chart lays it out when it opens it (docs/rendering): its groups by the
/// program's routines (<see cref="GroupLayout"/>), its pages and title (<see cref="Pages"/>), and the drawing shapes
/// and connectors placed against the boxes.
/// </summary>
public sealed partial class ChartLayout
{
    /// <summary>The width of a Letter page in portrait, in view units: what the program lays out on without a printer.</summary>
    public const int LetterPageWidth = 1224;

    /// <summary>The height of a Letter page in portrait, in view units.</summary>
    public const int LetterPageHeight = 1584;

    private readonly Chart _chart;
    private readonly FontCatalog _fonts;

    // Per box, in the order of Chart.Boxes, from the group entry the walk found it in (docs/rendering/groups.md).
    private readonly int[] _centre; // the x a connector leaves its top or bottom at
    private readonly int[] _aboveFrame; // how far its frame's top is below its rectangle's top
    private readonly int[] _belowFrame; // how far its frame's bottom is above its rectangle's bottom
    private readonly int[] _outer; // the border's outer width it is anchored by
    private readonly BoxKind[] _kind;

    private enum BoxKind : byte
    {
        Ordinary,
        Stacked, // drawn in a stack's frame: internal styles 4, 9, 14, 19, 28 and 33
        TextList, // in a text list: internal styles 13 and 18
    }

    private ChartLayout(Chart chart, FontCatalog fonts, ChartGroups read, GroupLayout groups, Pages pages, ChartLayout? reuse)
    {
        _chart = chart;
        _fonts = fonts;
        Read = read;
        Groups = groups;
        Pages = pages;
        int n = chart.Boxes.Length;
        Boxes = Cleared(reuse?.Boxes, n);
        _centre = Cleared(reuse?._centre, n);
        _aboveFrame = Cleared(reuse?._aboveFrame, n);
        _belowFrame = Cleared(reuse?._belowFrame, n);
        _outer = Cleared(reuse?._outer, n);
        _kind = Cleared(reuse?._kind, n);
    }

    /// <summary><paramref name="old"/> cleared when it is <paramref name="length"/> long, or else a new array.</summary>
    private static T[] Cleared<T>(T[]? old, int length)
    {
        if (old is null || old.Length != length)
            return new T[length];
        Array.Clear(old);
        return old;
    }

    /// <summary>Whether another layout took this one's storage (<see cref="Compute(OrganizationChart, FontCatalog, int, int, DateTime?, ChartLayout?)"/>'s <c>reuse</c>): its groups,
    /// texts and placements are then that layout's.</summary>
    public bool IsReused { get; private set; }

    /// <summary>The chart laid out.</summary>
    public Chart Chart => _chart;

    /// <summary>The fonts the text was measured with, which drawing it uses too.</summary>
    public FontCatalog Fonts => _fonts;

    /// <summary>
    /// Draws the whole chart, every page of it, as the program prints it (docs/rendering/drawing.md), with its metafile
    /// pictures played as the program shows them on screen. With <paramref name="printed"/> the metafiles are left
    /// out, as the program's print leaves them out.
    /// </summary>
    /// <exception cref="InvalidOperationException">Another layout took this one's storage.</exception>
    public ChartDrawing Draw(bool printed = false) =>
        ChartDrawing.Draw(this, new Bounds(0, 0, PagesAcross * PageWidth, PagesDown * PageHeight), printed);

    /// <summary>
    /// Draws what the program draws into <paramref name="area"/>, in page view units, as it does for each printed
    /// page, with metafile pictures unless <paramref name="printed"/>.
    /// </summary>
    /// <exception cref="InvalidOperationException">Another layout took this one's storage.</exception>
    public ChartDrawing Draw(in Bounds area, bool printed = false) => ChartDrawing.Draw(this, area, printed);

    /// <summary>The chart's groups as the program reads them.</summary>
    [Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
    public ChartGroups Read { get; }

    /// <summary>The groups laid out.</summary>
    [Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
    public GroupLayout Groups { get; }

    /// <summary>The pages, the title's parts and the anchor the walk starts the top group at.</summary>
    [Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
    public Pages Pages { get; }

    /// <summary>
    /// What laying out the chart came to: <see cref="LayoutResult.Done"/>, or the error the program stops opening the
    /// chart with (<see cref="LayoutResult.NotFound"/>, <see cref="LayoutResult.TooBig"/> or <see cref="LayoutResult.Refused"/>). The layout is still
    /// placed and drawn as far as it went.
    /// </summary>
    public LayoutResult Result { get; private init; }

    /// <summary>The width of one page, in view units: the chart spans <see cref="PagesAcross"/> of them.</summary>
    public int PageWidth => Pages.PageWidth;

    /// <summary>The height of the page, in view units.</summary>
    public int PageHeight => Pages.PageHeight;

    /// <summary>How many pages wide the chart is printed (docs/rendering/page.md).</summary>
    public int PagesAcross => Pages.Across;

    /// <summary>How many pages down the chart is printed.</summary>
    public int PagesDown => Pages.Down;

    /// <summary>
    /// Each box as the program draws it, in the order of <see cref="Chart.Boxes"/>: its rectangle inside its border
    /// and the outline its border is drawn along. A silent position is the point where its line meets its group's
    /// joining line, or the branch it takes in a column; a box the layout doesn't reach, below hidden boxes, is empty.
    /// </summary>
    public BoxPlacement[] Boxes { get; }

    /// <summary>
    /// Each drawing shape's rectangle as the program holds it and the outline its border is drawn along, in the order
    /// of <see cref="Chart.Shapes"/>.
    /// </summary>
    public BoxPlacement[] Shapes { get; private set; } = [];

    /// <summary>
    /// How far each drawing shape was moved from where it is stored to keep it on the page, in the order of
    /// <see cref="Chart.Shapes"/>; (0, 0) for an anchored shape. The program saves the shape moved.
    /// </summary>
    public (int X, int Y)[] ShapeMoves { get; private set; } = [];

    /// <summary>
    /// Each anchored shape's anchor as the open keeps it: the offsets the shape is drawn at and its box's size now
    /// (docs/format/records/0x0097-anchor.md#saving). Zero for a shape with no anchor.
    /// </summary>
    public (int OffsetX, int OffsetY, int BoxWidth, int BoxHeight)[] Anchors { get; private set; } = [];

    /// <summary>For each drawing shape, whether it isn't drawn: a text box sized wholly above or left of the page.</summary>
    public bool[] HiddenShapes { get; private set; } = [];

    /// <summary>The text boxes' lines.</summary>
    public TextPlacement[] Texts { get; private set; } = [];

    /// <summary>
    /// Lays a chart out on a Letter page, or on the page given in view units, as the program does when it opens it on
    /// <paramref name="today"/> (the date a date code shows; now when not given).
    /// </summary>
    /// <param name="reuse">A layout whose storage this one takes, for a viewer that lays a chart out again: its groups,
    /// entries, texts and placements, where they are the sizes this layout needs. Laying out the same chart again
    /// then allocates little. <paramref name="reuse"/> is no longer valid afterwards (<see cref="IsReused"/>).</param>
    /// <exception cref="InvalidOperationException"><paramref name="reuse"/> was reused already.</exception>
    public static ChartLayout Compute(OrganizationChart file, FontCatalog fonts, int pageWidth = LetterPageWidth,
        int pageHeight = LetterPageHeight, DateTime? today = null, ChartLayout? reuse = null) =>
        Compute(Chart.From(file), fonts, pageWidth, pageHeight, today, reuse);

    /// <inheritdoc cref="Compute(OrganizationChart, FontCatalog, int, int, DateTime?, ChartLayout?)"/>
    public static ChartLayout Compute(Chart chart, FontCatalog fonts, int pageWidth = LetterPageWidth,
        int pageHeight = LetterPageHeight, DateTime? today = null, ChartLayout? reuse = null)
    {
        ArgumentNullException.ThrowIfNull(chart);
        ArgumentNullException.ThrowIfNull(fonts);
        if (reuse is not null)
        {
            if (reuse.IsReused)
                throw new InvalidOperationException("The layout's storage was given to another layout already.");
            reuse.IsReused = true;
        }

        var read = GroupReader.Read(chart.File, today, reuse?.Read);
        var groups = GroupLayout.Open(read, fonts, reuse?.Groups);
        var result = LayoutResult.Done;
        if ((uint)read.Root < (uint)read.Groups.Length && read.Groups[read.Root] is { } top)
        {
            groups.Size(top, force: true);
            result = groups.LayOut(top, read.SubtreeGap, force: true);
        }

        // A chart from another edition keeps the pages, and the shapes' places, the program settled when it opened the
        // chart as it was before converting it (docs/format/versions.md#opening-a-chart-from-another-edition).
        var opened = chart.Unconverted is { } before ? Compute(before, fonts, pageWidth, pageHeight, today) : null;
        var pages = Pages.Settle(chart.File, read, groups, pageWidth, pageHeight, opened?.Pages);
        var layout = new ChartLayout(chart, fonts, read, groups, pages, reuse) { Result = result };
        layout.PlaceBoxes();
        var texts = new List<TextPlacement>();
        layout.PlaceShapes(texts, opened?.ShapeMoves);
        layout.Texts = texts.ToArray();
        layout.Connectors = layout.PlaceConnectors();
        return layout;
    }

    // A layout of groups an edit laid out, with its boxes placed: what the program holds between edits.
    internal static ChartLayout Placed(Chart chart, FontCatalog fonts, ChartGroups read, GroupLayout groups, Pages pages)
    {
        var layout = new ChartLayout(chart, fonts, read, groups, pages, null);
        layout.PlaceBoxes();
        return layout;
    }

    // The index in Chart.Boxes of the box at a group's entry.
    internal int BoxAt(int group, int index)
    {
        int box = Read.Groups[group]!.Entries[index].Box;
        return ChartBoxes is { } map ? map[box] : box;
    }

    /// <summary>Takes each box's placement from the group entry the walk finds it in.</summary>
    private void PlaceBoxes()
    {
        if ((uint)Read.Root >= (uint)Read.Groups.Length || Read.Groups[Read.Root] is not { } top)
            return;

        // The groups number their boxes as they are read, without the silent positions the chart counts.
        var chartIndex = new int[_chart.Boxes.Length];
        int count = 0;
        for (int b = 0; b < _chart.Boxes.Length; b++)
        {
            if (_chart.Boxes[b].Type != SilentType)
                chartIndex[count++] = b;
        }

        if (count != _chart.Boxes.Length)
            ChartBoxes = chartIndex;

        // The k-th silent position the chart reads is the k-th the groups read.
        int[]?[]? silents = null;
        var positions = Read.SilentPositions;
        for (int b = 0, k = 0; b < _chart.Boxes.Length; b++)
        {
            if (_chart.Boxes[b].Type != SilentType || k >= positions.Length)
                continue;
            var (g, entry) = positions[k++];
            if ((uint)g >= (uint)Read.Groups.Length || Read.Groups[g] is not { } group)
                continue;
            silents ??= new int[]?[Read.Groups.Length];
            if (silents[g] is null)
            {
                silents[g] = new int[group.Count];
                Array.Fill(silents[g]!, -1);
            }
            silents[g]![entry] = b;
        }

        var placer = new Placer(this, chartIndex, count, silents);
        Groups.Walk(top, Pages.AnchorX, Pages.AnchorY, Everywhere, ref placer);
    }

    /// <summary>
    /// The index in <see cref="Chart.Boxes"/> of each box the groups number, when they differ: the groups don't count
    /// silent positions.
    /// </summary>
    internal int[]? ChartBoxes { get; private set; }

    private const BoxRecord.BoxType SilentType = (BoxRecord.BoxType)4;

    private static readonly Bounds Everywhere = new(-0x10000000, -0x10000000, 0x10000000, 0x10000000);

    private readonly struct Placer(ChartLayout layout, int[] chartIndex, int count, int[]?[]? silents) : IGroupPainter
    {
        // A silent position has no box to paint: it is placed with its group's lines, at the point its entry's
        // rectangle stands on the line.
        public void Lines(Group group, int x, int y, bool whole)
        {
            if (silents is null || (uint)group.Id >= (uint)silents.Length || silents[group.Id] is not { } map)
                return;
            for (int i = 0; i < map.Length && i < group.Count; i++)
            {
                if (map[i] >= 0)
                    layout.PlaceSilent(map[i], group.Entries[i], x, y);
            }
        }

        public void Box(Group group, int entry, int x, int y, bool whole)
        {
            ref var e = ref group.Entries[entry];
            if ((uint)e.Box < (uint)count)
                layout.Place(chartIndex[e.Box], group.Style, e, x, y);
        }
    }

    /// <summary>
    /// A box as the box painter draws it from its entry (ChartDrawing.Groups.cs): its rectangle cut to its frame, less
    /// its shadow's room when it has a border; its outline half the border's outer width inside that, where the fill
    /// goes; and the box inside the whole border. A box that encloses the group below it reaches down round the group.
    /// A text list's box is a unit inside its frame across and a unit above it (docs/rendering/lists-and-stacks.md).
    /// </summary>
    private void Place(int b, int style, in BoxEntry e, int x, int y)
    {
        bool encloses = (e.Kind & EntryKind.Encloses) != 0;
        bool stacked = !encloses && style is 4 or 9 or 14 or 19 or 28 or 33;
        bool textList = !encloses && style is 13 or 18;
        bool bordered = (e.Kind & (EntryKind.Listed | EntryKind.Borderless)) == 0 || encloses;
        int left = x + e.Rect.Left, top = y + e.Rect.Top + e.Frame.Top, right = x + e.Rect.Right;
        int bottom = y + (e.Frame.Bottom != 0 ? e.Rect.Top + e.Frame.Bottom : e.Rect.Bottom);
        if (textList)
            Boxes[b] = new BoxPlacement(left + 1, top - 1, right - 1, bottom - 1, left + 1, top - 1, right - 1, bottom - 1);
        else if (!bordered)
            Boxes[b] = new BoxPlacement(left, top, right, bottom, left, top, right, bottom);
        else
        {
            var s = e.Shadow;
            left += s.Left;
            top += s.Top;
            right -= s.Right;
            int own = bottom;
            bottom -= s.Bottom;
            int whole = e.BorderOuter + e.BorderGap + e.BorderInner, near = e.BorderOuter / 2, far = e.BorderOuter - near;
            int reach = encloses && (e.Flags & EntryFlags.GroupsHidden) == 0 ? bottom + e.Field100 : bottom;
            Boxes[b] = new BoxPlacement(left + whole, top + whole, right - whole, reach - whole, left + near, top + near,
                right - far, reach - far, ownBottom: encloses ? own : int.MinValue);
        }

        _kind[b] = stacked ? BoxKind.Stacked : textList ? BoxKind.TextList : BoxKind.Ordinary;
        _centre[b] = stacked ? x + (e.Rect.Left + e.Rect.Right) / 2 : x + e.Rect.Left + e.Middle;
        _aboveFrame[b] = e.Frame.Top;
        _belowFrame[b] = e.Rect.Height - e.Frame.Bottom;
        _outer[b] = textList ? 2 : e.BorderOuter;
    }

    /// <summary>A silent position: a point where its line meets its group's joining line, or the branch it takes in
    /// a column, its entry's rectangle standing there with no size.</summary>
    private void PlaceSilent(int b, in BoxEntry e, int x, int y)
    {
        int px = x + e.Rect.Left + e.LineX, py = y + e.Rect.Top;
        Boxes[b] = new BoxPlacement(px, py, px, py, px, py, px, py);
        _kind[b] = BoxKind.Ordinary;
        _centre[b] = px;
        _aboveFrame[b] = 0;
        _belowFrame[b] = 0;
        _outer[b] = 0;
    }

    private bool IsStacked(int box) => _kind[box] == BoxKind.Stacked;

    private bool IsTextList(int box) => _kind[box] == BoxKind.TextList;

    private int Outer(int box) => _outer[box];

    private int GroupOf(int box) => _chart.Boxes[box].Group;

    private bool HasGroups(int box) => _chart.Boxes[box].ChildGroups.Count > 0;

    // ----- text ------------------------------------------------------------------------------------------------

    private readonly List<(int Font, int Points, bool Bold, bool Italic, FontSize Size)> _sizes = [];

    // The font a shape's text is measured in.
    internal FontSize ShapeFont(int shape) => FontFor(_chart.Shapes[shape].TextStyle);

    private FontSize FontFor(in TextStyle style)
    {
        foreach (var known in _sizes)
        {
            if (known.Font == style.FontIndex && known.Points == style.PointSize && known.Bold == style.Bold &&
                known.Italic == style.Italic)
                return known.Size;
        }

        var size = _fonts.GetFace(FaceName(style), style.Bold, style.Italic).AtHeight(-2 * style.PointSize);
        _sizes.Add((style.FontIndex, style.PointSize, style.Bold, style.Italic, size));
        return size;
    }

    /// <summary>The face a text style is drawn in (docs/rendering/text.md).</summary>
    private string FaceName(in TextStyle style)
    {
        if (!_chart.Fonts.TryGetValue(style.FontIndex, out string? face))
        {
            // A text style that names a missing font gets the first font that exists.
            face = "Arial";
            int first = int.MaxValue;
            foreach (var pair in _chart.Fonts)
            {
                if (pair.Key < first)
                {
                    first = pair.Key;
                    face = pair.Value;
                }
            }
        }

        // A face that isn't installed is replaced (docs/rendering/text.md).
        return FontCatalog.HasFamily(face) ? face : FontCatalog.Substitute;
    }

    /// <summary>
    /// Where a line of the given width starts in its space, by alignment property 7: centred (1, halves to the left)
    /// or right-aligned (2), else left; but never before the space's start.
    /// </summary>
    private static int Align(int alignment, int space, int width) => Math.Max(0, alignment switch
    {
        1 => FloorHalf(space - width),
        2 => space - width,
        _ => 0,
    });

    private static int FloorHalf(int value) => value >= 0 ? value / 2 : -((-value + 1) / 2);

    /// <summary>A string drawn in a text style: in its own colour, or a shadow's.</summary>
    private TextPlacement Text(int box, int x, int y, string text, TextStyle style, int? colour = null, int shape = -1) =>
        new(box, x, y, text, FaceName(style), -2 * style.PointSize, style.Bold, style.Italic, style.Underline,
            colour ?? style.Colour, shape);

    // ----- borders and shadows ---------------------------------------------------------------------------------

    /// <summary>The outer line, gap and inner line widths of a border style (docs/format/records/0x0053-border.md).</summary>
    public static (int Outer, int Gap, int Inner) BorderWidths(BorderRecord.BorderStyle style) => (int)style switch
    {
        0x00 => (0, 0, 0),
        0x01 or 0x02 or 0x03 => (2, 0, 0),
        0x0A => (1, 0, 0),
        0x0C => (4, 0, 0),
        0x0D => (6, 0, 0),
        0x0E => (8, 0, 0),
        0x16 or 0x04 or 0x05 => (4, 2, 2),
        0x17 => (6, 2, 2),
        0x18 => (8, 2, 2),
        0x1F => (2, 2, 4),
        0x29 => (2, 2, 6),
        0x33 => (2, 2, 8),
        _ => (2, 0, 0),
    };

    /// <summary>
    /// The room a shadow reserves beyond what it shades, on each side (docs/rendering/reach.md): a drop, block or outline
    /// shadow its offsets on the sides they point to; a tapered one only its vertical offset; a flared one its
    /// horizontal offset on both sides and its vertical offset on one; the raised, sunken and frame types both offsets
    /// on every side.
    /// </summary>
    internal static (int Left, int Top, int Right, int Bottom) ShadowRoom(ShadowRecord? shadow)
    {
        if (shadow == null)
            return (0, 0, 0, 0);

        int h = shadow.OffsetX, v = shadow.OffsetY;
        int ah = Math.Abs(h), av = Math.Abs(v);
        return shadow.Type switch
        {
            ShadowRecord.ShadowType.Drop or ShadowRecord.ShadowType.Block or ShadowRecord.ShadowType.Outline =>
                (h < 0 ? ah : 0, v < 0 ? av : 0, h > 0 ? ah : 0, v > 0 ? av : 0),
            ShadowRecord.ShadowType.Tapered => (0, v < 0 ? av : 0, 0, v > 0 ? av : 0),
            ShadowRecord.ShadowType.Flared => (ah, v < 0 ? av : 0, ah, v > 0 ? av : 0),
            ShadowRecord.ShadowType.Raised or ShadowRecord.ShadowType.Sunken or ShadowRecord.ShadowType.RaisedFrame
                or ShadowRecord.ShadowType.SunkenFrame => (ah, av, ah, av),
            _ => (0, 0, 0, 0),
        };
    }
}
