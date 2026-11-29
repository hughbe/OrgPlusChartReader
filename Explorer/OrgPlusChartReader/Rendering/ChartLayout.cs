namespace OrgPlusChartReader.Rendering;

/// <summary>Where a box goes: its rectangle and the outline the program draws around it, in page view units.</summary>
public readonly struct BoxPlacement
{
    public BoxPlacement(int left, int top, int right, int bottom, int outlineLeft, int outlineTop, int outlineRight,
        int outlineBottom)
    {
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
        OutlineLeft = outlineLeft;
        OutlineTop = outlineTop;
        OutlineRight = outlineRight;
        OutlineBottom = outlineBottom;
    }

    public int Left { get; }
    public int Top { get; }
    public int Right { get; }
    public int Bottom { get; }
    public int OutlineLeft { get; }
    public int OutlineTop { get; }
    public int OutlineRight { get; }
    public int OutlineBottom { get; }

    public int CentreX => (Left + Right) / 2;
}

/// <summary>Which part of a group's connecting lines a segment is (Display.md §9).</summary>
public enum ConnectingLinePart
{
    /// <summary>The line down from the parent box to the joining line, or, for a group of one, to the child.</summary>
    Stem,

    /// <summary>A piece of the horizontal joining line, between two neighbouring child centres or the stem.</summary>
    Joining,

    /// <summary>The short line down from the joining line to a child's top.</summary>
    Drop,
}

/// <summary>
/// A straight piece of a group's connecting lines, in page view units, from (X1, Y1) to (X2, Y2), and the pen it is
/// drawn with.
/// </summary>
public readonly struct ConnectingLine
{
    public ConnectingLine(int group, int index, ConnectingLinePart part, int x1, int y1, int x2, int y2, LineStyle style,
        int thickness, int colour)
    {
        Group = group;
        Index = index;
        Part = part;
        Style = style;
        Thickness = thickness;
        Colour = colour;
        X1 = x1;
        Y1 = y1;
        X2 = x2;
        Y2 = y2;
    }

    /// <summary>The index of the group in <see cref="Chart.Groups"/>.</summary>
    public int Group { get; }

    /// <summary>
    /// The segment's number, as a lines section's <see cref="LineRecord.ItemIndex"/> counts them: 0 the stem, 1 to n
    /// the drops to the n children, then the joining line's pieces from left to right.
    /// </summary>
    public int Index { get; }

    public ConnectingLinePart Part { get; }

    /// <summary>The line style: <see cref="LineStyle.None"/> for a segment that isn't drawn.</summary>
    public LineStyle Style { get; }

    /// <summary>The pen width in view units: 1 for a hairline.</summary>
    public int Thickness { get; }

    /// <summary>The colour as a Windows COLORREF (0x00BBGGRR).</summary>
    public int Colour { get; }
    public int X1 { get; }
    public int Y1 { get; }
    public int X2 { get; }
    public int Y2 { get; }
}

/// <summary>
/// A string the program draws, with the font it asks GDI for: at (X, Y), the left end of its baseline (text alignment
/// <c>TA_BASELINE</c>), in page view units.
/// </summary>
public readonly struct TextPlacement
{
    public TextPlacement(int box, int x, int y, string text, string face, int height, bool bold, bool italic,
        bool underline, int colour)
    {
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

    /// <summary>The index of the box in <see cref="Chart.Boxes"/>, or -1 for the chart title.</summary>
    public int Box { get; }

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
/// Lays a chart out the way Microsoft Organization Chart does (Display.md): box sizes from their text, shared
/// by level; each group's subtrees packed row by row; each parent centred over its children's subtrees; the levels
/// spaced by the canvas gaps; the chart centred between the page margins.
/// </summary>
public sealed class ChartLayout
{
    private const int MinEmptyWidth = 34;
    private const int MinEmptyHeight = 25;
    private const int EndInset = 10; // a parent stays this far inside its first and last child's centres

    /// <summary>The width of a Letter page in portrait, in view units: what the program lays out on without a printer.</summary>
    public const int LetterPageWidth = 1224;

    private readonly Chart _chart;
    private readonly FontCatalog _fonts;
    private readonly int _pageWidth;

    // Per box, in the order of Chart.Boxes.
    private int[] _level = Array.Empty<int>();
    private int[] _width = Array.Empty<int>();
    private int[] _height = Array.Empty<int>();
    private int[] _centre = Array.Empty<int>();
    private int[] _top = Array.Empty<int>();
    private int[] _joining = Array.Empty<int>(); // per group: the y of its joining line
    private int _rootStem; // the x the top-level boxes' joining line meets, as if they had a parent
    private int _pagesAcross = 1;

    public BoxPlacement[] Boxes { get; private set; } = Array.Empty<BoxPlacement>();

    /// <summary>The connecting lines of every group, in group order.</summary>
    public ConnectingLine[] Lines { get; private set; } = Array.Empty<ConnectingLine>();

    /// <summary>Every string drawn: the chart title, then each box's lines in box order.</summary>
    public TextPlacement[] Texts { get; private set; } = Array.Empty<TextPlacement>();

    private ChartLayout(Chart chart, FontCatalog fonts, int pageWidth)
    {
        _chart = chart;
        _fonts = fonts;
        _pageWidth = pageWidth;
    }

    /// <summary>
    /// Lays the chart out on a page <paramref name="pageWidth"/> view units wide. The program takes the page from the
    /// printer, not from the chart: the orientation and paper size saved in <c>0x0022</c> and <c>0x0089</c> make no
    /// difference to the layout.
    /// </summary>
    public static ChartLayout Compute(Chart chart, FontCatalog fonts, int pageWidth = LetterPageWidth)
    {
        if (pageWidth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pageWidth));
        }

        var layout = new ChartLayout(chart ?? throw new ArgumentNullException(nameof(chart)),
            fonts ?? throw new ArgumentNullException(nameof(fonts)), pageWidth);
        layout.Run();
        return layout;
    }

    private void Run()
    {
        int n = _chart.Boxes.Length;
        _level = new int[n];
        _width = new int[n];
        _height = new int[n];
        _centre = new int[n];
        _top = new int[n];
        _joining = new int[_chart.Groups.Length];
        Boxes = new BoxPlacement[n];
        if (_chart.RootGroup < 0)
        {
            return;
        }

        int levels = AssignLevels(_chart.RootGroup, 0) + 1;
        MeasureBoxes(levels);

        var rootContour = PlaceGroup(_chart.RootGroup, out int[] rootCentres);
        var root = _chart.Groups[_chart.RootGroup];
        _rootStem = ParentCentre(_chart.RootGroup, rootCentres, rootContour, wholeSpan: true);
        for (int i = 0; i < root.Boxes.Count; i++)
        {
            _centre[root.Boxes[i]] = rootCentres[i];
            ResolveCentres(root.Boxes[i]);
        }

        PlaceVertically();
        int shift = CentreOnPage(rootContour);
        _rootStem += shift;

        for (int b = 0; b < n; b++)
        {
            int left = _centre[b] - _width[b] / 2;
            var (el, et, er, eb) = Extent(_chart.Boxes[b].Border);
            Boxes[b] = new BoxPlacement(left, _top[b], left + _width[b], _top[b] + _height[b],
                left - el, _top[b] - et, left + _width[b] + er, _top[b] + _height[b] + eb);
        }

        Lines = ConnectLines();
        Texts = PlaceTexts();
    }

    // ----- text ----------------------------------------------------------------------------------------------------

    private TextPlacement[] PlaceTexts()
    {
        var texts = new List<TextPlacement>();
        PlaceTitle(texts);
        var line = new List<ChartField>();
        for (int b = 0; b < _chart.Boxes.Length; b++)
        {
            var box = _chart.Boxes[b];
            if (!_chart.Templates.TryGetValue(box.Record.TemplateId, out var template))
            {
                continue;
            }

            var p = Boxes[b];
            int top = template.Margins[0], left = template.Margins[1], right = template.Margins[3];
            int y = p.Top + top;
            var instructions = template.Instructions;
            for (int i = 0; i <= instructions.Count; i++)
            {
                bool end = i == instructions.Count || instructions[i].Opcode == BoxTemplateRecord.Opcode.EndOfLine;
                if (!end)
                {
                    var instruction = instructions[i];
                    bool hidden = i + 1 < instructions.Count && instructions[i + 1].Opcode == BoxTemplateRecord.Opcode.HideField;
                    if (instruction.Opcode == BoxTemplateRecord.Opcode.Field && !hidden
                        && TryGetField(box, instruction.Operand, out var field) && field.Text.Length > 0)
                    {
                        line.Add(field);
                    }

                    continue;
                }

                if (line.Count == 0)
                {
                    continue;
                }

                // The line's height and baseline come from its tallest font; it is aligned as its first field says.
                int width = 0, ascent = 0, height = 0;
                foreach (var field in line)
                {
                    var size = FontFor(field.Style);
                    width += size.TextWidth(field.Text);
                    ascent = Math.Max(ascent, size.Ascent);
                    height = Math.Max(height, size.Height + 2);
                }

                int space = p.Right - p.Left - left - right;
                int x = p.Left + left + Align(line[0].Style.Alignment, space, width);
                foreach (var field in line)
                {
                    var size = FontFor(field.Style);
                    texts.Add(Text(b, x, y + ascent, field.Text, field.Style));
                    x += size.TextWidth(field.Text);
                }

                y += height;
                line.Clear();
            }
        }

        return texts.ToArray();
    }

    /// <summary>
    /// Part 1 of the title, centred between the margins, across as many pages as the chart is, with its baseline
    /// 4 + its ascent below the top margin.
    /// </summary>
    private void PlaceTitle(List<TextPlacement> texts)
    {
        int at = Array.FindIndex(_chart.TitleParts, p => p.Index == 1);
        if (at < 0 || _chart.TitleParts[at].Text.Length == 0)
        {
            return;
        }

        var part = _chart.TitleParts[at];
        var page = _chart.PageSetup;
        int y = (int)page.TopMargin + 4;
        foreach (string line in part.Text.Split('\r'))
        {
            var size = FontFor(part.Style);
            int space = _pagesAcross * Math.Max(1, _pageWidth - (int)page.LeftMargin - (int)page.RightMargin);
            if (line.Length > 0)
            {
                int x = (int)page.LeftMargin + Align(part.Style.Alignment, space, size.TextWidth(line));
                texts.Add(Text(-1, x, y + size.Ascent, line, part.Style));
            }

            y += size.Height + 2;
        }
    }

    /// <summary>Where a line of the given width starts in a space, for alignment property 7: 1 centre, 2 right, else left.</summary>
    private static int Align(int alignment, int space, int width) => alignment switch
    {
        1 => FloorHalf(space - width),
        2 => space - width,
        _ => 0,
    };

    private TextPlacement Text(int box, int x, int y, string text, TextStyle style) =>
        new(box, x, y, text, FaceName(style), -2 * style.PointSize, style.Bold, style.Italic, style.Underline,
            style.Colour);

    // ----- connecting lines --------------------------------------------------------------------------------------

    /// <summary>
    /// Each group's connecting lines (Display.md §9). A group of one box hangs from a single line between the parent's
    /// outline and the child's. A larger group has a stem from the parent down to the joining line, a drop to each
    /// child, and the joining line in pieces: one for each gap between neighbouring children, with the gap the stem
    /// meets split in two at the stem. The top-level boxes, when there are several, hang from a joining line too,
    /// with no stem above it. Segments are numbered in that order (stem, drops, pieces), and a piece of no length
    /// keeps its number but isn't listed.
    /// </summary>
    private ConnectingLine[] ConnectLines()
    {
        var lines = new List<ConnectingLine>();
        for (int g = 0; g < _chart.Groups.Length; g++)
        {
            var group = _chart.Groups[g];
            var boxes = group.Boxes;
            if (boxes.Count == 0)
            {
                continue;
            }

            int parent = group.ParentBox;
            bool top = g == _chart.RootGroup;
            if (top && boxes.Count == 1 || !top && parent < 0)
            {
                continue;
            }

            var pens = new GroupPens(_chart, group);
            if (!top && boxes.Count == 1)
            {
                int x = _centre[boxes[0]];
                Add(lines, pens, g, 0, ConnectingLinePart.Stem, x, Boxes[parent].OutlineBottom, x, Boxes[boxes[0]].OutlineTop);
                continue;
            }

            int y = _joining[g];
            int stem = top ? _rootStem : _centre[parent];
            if (!top)
            {
                Add(lines, pens, g, 0, ConnectingLinePart.Stem, stem, Boxes[parent].OutlineBottom, stem, y);
            }

            for (int i = 0; i < boxes.Count; i++)
            {
                int x = _centre[boxes[i]];
                Add(lines, pens, g, 1 + i, ConnectingLinePart.Drop, x, y, x, Boxes[boxes[i]].OutlineTop);
            }

            int index = 1 + boxes.Count;
            bool split = false;
            for (int i = 0; i + 1 < boxes.Count; i++)
            {
                int left = _centre[boxes[i]], right = _centre[boxes[i + 1]];
                if (!split && left <= stem && stem <= right)
                {
                    split = true;
                    Add(lines, pens, g, index++, ConnectingLinePart.Joining, left, y, stem, y);
                    Add(lines, pens, g, index++, ConnectingLinePart.Joining, stem, y, right, y);
                }
                else
                {
                    Add(lines, pens, g, index++, ConnectingLinePart.Joining, left, y, right, y);
                }
            }
        }

        return lines.ToArray();
    }

    private static void Add(List<ConnectingLine> lines, in GroupPens pens, int group, int index, ConnectingLinePart part,
        int x1, int y1, int x2, int y2)
    {
        if (x1 == x2 && y1 == y2)
        {
            return; // a piece of no length: the stem met a child's centre
        }

        lines.Add(new ConnectingLine(group, index, part, x1, y1, x2, y2, pens.Style(index), pens.Thickness, pens.Colour));
    }

    /// <summary>
    /// How a group's lines are drawn. They start from the canvas default line. In the group's lines section, an entry
    /// for segment 0 sets the thickness and colour of every segment, and an entry for any segment sets that segment's
    /// style; the last entry for a segment wins, and one numbered beyond the group's segment count is ignored.
    /// </summary>
    private readonly struct GroupPens
    {
        private readonly LineStyle _defaultStyle;
        private readonly List<LineRecord> _entries;
        private readonly int _count;

        public GroupPens(Chart chart, ChartGroup group)
        {
            var line = chart.DefaultLine;
            _defaultStyle = Normalise(line?.Style ?? LineStyle.Solid);
            Thickness = line?.Thickness ?? 2;
            int colour = line != null ? ToColorRef(line.Color) : 0;
            _entries = group.LineEntries;
            _count = group.Layout?.LineSegmentCount ?? int.MaxValue;
            foreach (var entry in _entries)
            {
                if (entry.ItemIndex == 0 && entry.ItemIndex < _count)
                {
                    Thickness = entry.Thickness;
                    colour = ToColorRef(entry.Color);
                }
            }

            Colour = colour;
        }

        public int Thickness { get; }

        public int Colour { get; }

        public LineStyle Style(int index)
        {
            var style = _defaultStyle;
            if (index < _count)
            {
                foreach (var entry in _entries)
                {
                    if (entry.ItemIndex == index)
                    {
                        style = Normalise(entry.Style);
                    }
                }
            }

            return style;
        }

        /// <summary>As the reader takes a line style: 0 no line, 3 dotted, 4 dashed, anything else solid.</summary>
        private static LineStyle Normalise(LineStyle style) => style switch
        {
            LineStyle.None or LineStyle.Dotted or LineStyle.Dashed => style,
            _ => LineStyle.Solid,
        };

        private static int ToColorRef(System.Drawing.Color colour) => colour.R | colour.G << 8 | colour.B << 16;
    }

    private int AssignLevels(int group, int level)
    {
        int deepest = level;
        foreach (int b in _chart.Groups[group].Boxes)
        {
            _level[b] = level;
            foreach (int child in _chart.Boxes[b].ChildGroups)
            {
                deepest = Math.Max(deepest, AssignLevels(child, level + 1));
            }
        }

        return deepest;
    }

    // ----- sizes -----------------------------------------------------------------------------------------------

    /// <summary>
    /// Shares sizes by level. The program sizes each tree under a top-level box in turn, carrying the levels' sizes
    /// from one tree to the next: within a tree every box at a level shares, but a top-level box only gets the
    /// sizes of the trees before it, not after.
    /// </summary>
    private void MeasureBoxes(int levels)
    {
        int n = _chart.Boxes.Length;
        var naturalWidth = new int[n];
        var naturalHeight = new int[n];
        for (int b = 0; b < n; b++)
        {
            Measure(_chart.Boxes[b], out naturalWidth[b], out naturalHeight[b]);
        }

        var sharedWidth = new int[levels];
        var sharedHeight = new int[levels];
        var widthBelow = new int[levels];
        var subtree = new List<int>(n);
        foreach (int top in _chart.Groups[_chart.RootGroup].Boxes)
        {
            subtree.Clear();
            CollectSubtree(top, subtree);
            foreach (int b in subtree)
            {
                var record = _chart.Boxes[b].Record;
                if (record.SharesWidth)
                {
                    sharedWidth[_level[b]] = Math.Max(sharedWidth[_level[b]], naturalWidth[b]);
                }

                if (record.SharesHeight)
                {
                    sharedHeight[_level[b]] = Math.Max(sharedHeight[_level[b]], naturalHeight[b]);
                }
            }

            // A box shares the widest width at its level or any level below it.
            widthBelow[levels - 1] = sharedWidth[levels - 1];
            for (int level = levels - 2; level >= 0; level--)
            {
                widthBelow[level] = Math.Max(sharedWidth[level], widthBelow[level + 1]);
            }

            foreach (int b in subtree)
            {
                var record = _chart.Boxes[b].Record;
                _width[b] = record.SharesWidth ? widthBelow[_level[b]] : naturalWidth[b];
                _height[b] = record.SharesHeight ? sharedHeight[_level[b]] : naturalHeight[b];
                if (!record.SharesWidth && !record.SharesHeight)
                {
                    var stored = _chart.Boxes[b].Layout ?? _chart.DefaultLayout;
                    _width[b] = Math.Max(_width[b], (int)stored.BoxWidth);
                    _height[b] = Math.Max(_height[b], (int)stored.BoxHeight);
                }
            }
        }
    }

    private void CollectSubtree(int box, List<int> into)
    {
        into.Add(box);
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            foreach (int child in _chart.Groups[g].Boxes)
            {
                CollectSubtree(child, into);
            }
        }
    }

    /// <summary>A box's own size: its text's, or the stored size when it has none.</summary>
    private void Measure(ChartBox box, out int width, out int height)
    {
        var stored = box.Layout ?? _chart.DefaultLayout;
        _chart.Templates.TryGetValue(box.Record.TemplateId, out var template);
        int top = 8, left = 8, bottom = 8, right = 8;
        if (template != null)
        {
            top = template.Margins[0];
            left = template.Margins[1];
            bottom = template.Margins[2];
            right = template.Margins[3];
        }

        int textWidth = 0, textHeight = 0;
        bool anyText = false;
        if (template != null)
        {
            int lineWidth = 0, lineHeight = 0;
            var instructions = template.Instructions;
            for (int i = 0; i < instructions.Count; i++)
            {
                var instruction = instructions[i];
                if (instruction.Opcode == BoxTemplateRecord.Opcode.Field)
                {
                    bool hidden = i + 1 < instructions.Count && instructions[i + 1].Opcode == BoxTemplateRecord.Opcode.HideField;
                    if (hidden || !TryGetField(box, instruction.Operand, out var field) || field.Text.Length == 0)
                    {
                        continue;
                    }

                    var size = FontFor(field.Style);
                    lineWidth += size.TextWidth(field.Text);
                    lineHeight = Math.Max(lineHeight, size.Height + 2);
                }
                else if (instruction.Opcode == BoxTemplateRecord.Opcode.EndOfLine)
                {
                    if (lineHeight > 0)
                    {
                        anyText = true;
                        textWidth = Math.Max(textWidth, lineWidth);
                        textHeight += lineHeight;
                    }

                    lineWidth = lineHeight = 0;
                }
            }

            if (lineHeight > 0)
            {
                anyText = true;
                textWidth = Math.Max(textWidth, lineWidth);
                textHeight += lineHeight;
            }
        }

        if (anyText)
        {
            width = textWidth + left + right;
            height = textHeight + top + bottom;
        }
        else
        {
            width = Math.Max((int)stored.BoxWidth, MinEmptyWidth);
            height = Math.Max((int)stored.BoxHeight, MinEmptyHeight);
        }
    }

    private static bool TryGetField(ChartBox box, int index, out ChartField field)
    {
        foreach (var f in box.Fields)
        {
            if (f.Index == index)
            {
                field = f;
                return true;
            }
        }

        field = default;
        return false;
    }

    private readonly Dictionary<(int, int, bool, bool), FontSize> _sizes = new();

    private FontSize FontFor(TextStyle style)
    {
        var key = (style.FontIndex, style.PointSize, style.Bold, style.Italic);
        if (!_sizes.TryGetValue(key, out var size))
        {
            size = _fonts.GetFace(FaceName(style), style.Bold, style.Italic).AtHeight(-2 * style.PointSize);
            _sizes[key] = size;
        }

        return size;
    }

    private string FaceName(TextStyle style)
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

        return face;
    }

    // ----- borders ---------------------------------------------------------------------------------------------

    /// <summary>The outer line, gap and inner line widths of a border style (Notes.md §5.1).</summary>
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

    /// <summary>How far the drawn outline reaches beyond the box's rectangle on each side.</summary>
    private static (int Left, int Top, int Right, int Bottom) Extent(BorderRecord border)
    {
        var (outer, gap, inner) = BorderWidths(border.Style);
        int beyond = gap + inner;
        int first = outer / 2, second = outer - outer / 2;
        return (second + beyond, second + beyond, first + beyond, first + beyond);
    }

    /// <summary>
    /// How far a box reaches beyond its rectangle when boxes are packed and levels spaced: its drawn outline plus the
    /// room its shadow reserves. A drop, block or outline shadow reserves its offsets on the sides they point to; a
    /// tapered one only its vertical offset; a flared one its horizontal offset on both sides and its vertical
    /// offset on one; the raised, sunken and frame types both offsets on every side.
    /// </summary>
    private (int Left, int Top, int Right, int Bottom) Reach(int box)
    {
        var (l, t, r, b) = Extent(_chart.Boxes[box].Border);
        var shadow = _chart.Boxes[box].Shadow;
        if (shadow == null)
        {
            return (l, t, r, b);
        }

        int h = shadow.OffsetX, v = shadow.OffsetY;
        int ah = Math.Abs(h), av = Math.Abs(v);
        switch (shadow.Type)
        {
            case ShadowRecord.ShadowType.Drop:
            case ShadowRecord.ShadowType.Block:
            case ShadowRecord.ShadowType.Outline:
                return (l + (h < 0 ? ah : 0), t + (v < 0 ? av : 0), r + (h > 0 ? ah : 0), b + (v > 0 ? av : 0));
            case ShadowRecord.ShadowType.Tapered:
                return (l, t + (v < 0 ? av : 0), r, b + (v > 0 ? av : 0));
            case ShadowRecord.ShadowType.Flared:
                return (l + ah, t + (v < 0 ? av : 0), r + ah, b + (v > 0 ? av : 0));
            case ShadowRecord.ShadowType.Raised:
            case ShadowRecord.ShadowType.Sunken:
            case ShadowRecord.ShadowType.RaisedFrame:
            case ShadowRecord.ShadowType.SunkenFrame:
                return (l + ah, t + av, r + ah, b + av);
            default:
                return (l, t, r, b);
        }
    }

    private int Outer(int box) => BorderWidths(_chart.Boxes[box].Border.Style).Outer;

    // ----- horizontal placement ----------------------------------------------------------------------------------

    /// <summary>
    /// The extent of a subtree at each level below its top, as the drawn outlines' left and right relative to the
    /// subtree's own box centre.
    /// </summary>
    private sealed class Contour
    {
        public readonly List<int> Left = new();
        public readonly List<int> Right = new();
    }

    private Contour Subtree(int box)
    {
        var (el, _, er, _) = Reach(box);
        var contour = new Contour();
        int half = _width[box] / 2;
        contour.Left.Add(-half - el);
        contour.Right.Add(_width[box] - half + er);
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            var below = PlaceGroup(g, out int[] centres);
            int parent = ParentCentre(g, centres, below, wholeSpan: _chart.Boxes[box].Group == _chart.RootGroup);
            var group = _chart.Groups[g];
            for (int i = 0; i < group.Boxes.Count; i++)
            {
                _centre[group.Boxes[i]] = centres[i] - parent; // relative to this box until ResolveCentres
            }

            for (int level = 0; level < below.Left.Count; level++)
            {
                int l = below.Left[level] - parent, r = below.Right[level] - parent;
                if (level + 1 < contour.Left.Count)
                {
                    contour.Left[level + 1] = Math.Min(contour.Left[level + 1], l);
                    contour.Right[level + 1] = Math.Max(contour.Right[level + 1], r);
                }
                else
                {
                    contour.Left.Add(l);
                    contour.Right.Add(r);
                }
            }
        }

        return contour;
    }

    /// <summary>
    /// Places a group's boxes side by side: each subtree as close to its left neighbours as the gap allows at every
    /// level. Returns the group's combined contour, relative to its first box's centre, and each box's centre.
    /// </summary>
    private Contour PlaceGroup(int group, out int[] centres)
    {
        var boxes = _chart.Groups[group].Boxes;
        centres = new int[boxes.Count];
        var combined = new Contour();
        int gap = (_chart.DefaultLayout.HorizontalGap);
        for (int i = 0; i < boxes.Count; i++)
        {
            var sub = Subtree(boxes[i]);
            int centre = 0;
            if (i > 0)
            {
                int spacing = gap + Outer(boxes[i]);
                centre = int.MinValue;
                int common = Math.Min(sub.Left.Count, combined.Right.Count);
                for (int level = 0; level < common; level++)
                {
                    centre = Math.Max(centre, combined.Right[level] - sub.Left[level] + spacing);
                }
            }

            centres[i] = centre;
            for (int level = 0; level < sub.Left.Count; level++)
            {
                int l = sub.Left[level] + centre, r = sub.Right[level] + centre;
                if (level < combined.Left.Count)
                {
                    combined.Left[level] = Math.Min(combined.Left[level], l);
                    combined.Right[level] = Math.Max(combined.Right[level], r);
                }
                else
                {
                    combined.Left.Add(l);
                    combined.Right.Add(r);
                }
            }
        }

        return combined;
    }

    /// <summary>
    /// Where the parent goes over a placed group, relative to the group's first box centre: midway across the
    /// children's row, or, for a top-level box, across every level of the children's subtrees. Either way it is
    /// kept inside the end boxes' centres.
    /// </summary>
    private int ParentCentre(int group, int[] centres, Contour contour, bool wholeSpan)
    {
        if (centres.Length == 1)
        {
            return centres[0];
        }

        int first = centres[0], last = centres[centres.Length - 1];
        int stem = _chart.Groups[group].Layout?.StemPosition ?? 0;
        if (stem == 1)
        {
            return first + EndInset;
        }

        if (stem == 2)
        {
            return last - EndInset;
        }

        int min = int.MaxValue, max = int.MinValue;
        for (int level = 0; level < (wholeSpan ? contour.Left.Count : 1); level++)
        {
            min = Math.Min(min, contour.Left[level]);
            max = Math.Max(max, contour.Right[level]);
        }

        int centre = FloorHalf(min + max);
        return Math.Max(first + EndInset, Math.Min(last - EndInset, centre));
    }

    private static int FloorHalf(int value) => value >= 0 ? value / 2 : -((-value + 1) / 2);

    /// <summary>
    /// Turns the centres below a box, each held relative to its parent's while the subtrees are packed, into
    /// positions: one pass down the tree, so placing a deep chart stays linear.
    /// </summary>
    private void ResolveCentres(int box)
    {
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            foreach (int child in _chart.Groups[g].Boxes)
            {
                _centre[child] += _centre[box];
                ResolveCentres(child);
            }
        }
    }

    // ----- vertical placement ------------------------------------------------------------------------------------

    private void PlaceVertically()
    {
        var spacing = _chart.DefaultLayout;
        var root = _chart.Groups[_chart.RootGroup];
        int drop = (int)(root.Layout?.ExtraDrop ?? 0);
        // The anchor is a position on the page, but the chart never starts above the title's block.
        int anchor = Math.Max((int)_chart.PageSetup.AnchorY, TitleBottom());
        foreach (int b in root.Boxes)
        {
            var (_, et, _, _) = Reach(b);
            int line = anchor + spacing.ParentToLineGap + drop;
            _joining[_chart.RootGroup] = line;
            _top[b] = line + spacing.LineToBoxGap + Outer(b) / 2 + et;
            PlaceChildren(b);
        }
    }

    /// <summary>
    /// The bottom of the chart title's block: the top margin, 4, a line per line of title part 1 (its font's cell
    /// height + 2; an empty title still takes one), and 4.
    /// </summary>
    private int TitleBottom()
    {
        int height = 0;
        int at = Array.FindIndex(_chart.TitleParts, p => p.Index == 1);
        if (at >= 0)
        {
            var part = _chart.TitleParts[at];
            var size = FontFor(part.Style);
            int lines = 1;
            foreach (char c in part.Text)
            {
                if (c == '\r')
                {
                    lines++;
                }
            }

            height = lines * (size.Height + 2);
        }

        return (int)_chart.PageSetup.TopMargin + 4 + height + 4;
    }

    private void PlaceChildren(int box)
    {
        var spacing = _chart.DefaultLayout;
        var (_, _, _, eb) = Reach(box);
        int bottom = _top[box] + _height[box] + eb;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            int drop = (int)(_chart.Groups[g].Layout?.ExtraDrop ?? 0);
            int line = bottom + spacing.ParentToLineGap + drop + Outer(box) / 2;
            _joining[g] = line;
            foreach (int child in _chart.Groups[g].Boxes)
            {
                var (_, et, _, _) = Reach(child);
                _top[child] = line + spacing.LineToBoxGap + Outer(child) / 2 + et;
                PlaceChildren(child);
            }
        }
    }

    // ----- the page ------------------------------------------------------------------------------------------------

    /// <summary>Moves the chart across the page (Display.md §3.1), and returns how far.</summary>
    private int CentreOnPage(Contour rootContour)
    {
        var page = _chart.PageSetup;
        int pageWidth = _pageWidth;
        int offset;
        if (page.CenterHorizontally)
        {
            int min = int.MaxValue, max = int.MinValue;
            for (int b = 0; b < _centre.Length; b++)
            {
                var (el, _, er, _) = Reach(b);
                int left = _centre[b] - _width[b] / 2;
                min = Math.Min(min, left - el);
                max = Math.Max(max, left + _width[b] + er);
            }

            // A chart wider than a page is centred across as many pages as it needs.
            int usable = Math.Max(1, pageWidth - (int)page.LeftMargin - (int)page.RightMargin);
            int extent = max - min;
            int pages = Math.Max(1, (extent + usable - 1) / usable);
            _pagesAcross = pages;
            offset = (int)page.LeftMargin + FloorHalf(pages * usable - extent) - min;
        }
        else
        {
            int rootBox = _chart.Groups[_chart.RootGroup].Boxes[0];
            offset = (int)page.LeftMargin + (int)page.AnchorX - _centre[rootBox];
        }

        for (int b = 0; b < _centre.Length; b++)
        {
            _centre[b] += offset;
        }

        return offset;
    }
}
