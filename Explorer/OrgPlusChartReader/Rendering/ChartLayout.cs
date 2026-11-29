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

    public BoxPlacement[] Boxes { get; private set; } = Array.Empty<BoxPlacement>();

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
        Boxes = new BoxPlacement[n];
        if (_chart.RootGroup < 0)
        {
            return;
        }

        int levels = AssignLevels(_chart.RootGroup, 0) + 1;
        MeasureBoxes(levels);

        var rootContour = PlaceGroup(_chart.RootGroup, out int[] rootCentres);
        var root = _chart.Groups[_chart.RootGroup];
        for (int i = 0; i < root.Boxes.Count; i++)
        {
            _centre[root.Boxes[i]] = rootCentres[i];
            ResolveCentres(root.Boxes[i]);
        }

        PlaceVertically();
        CentreOnPage(rootContour);

        for (int b = 0; b < n; b++)
        {
            int left = _centre[b] - _width[b] / 2;
            var (el, et, er, eb) = Extent(_chart.Boxes[b].Border);
            Boxes[b] = new BoxPlacement(left, _top[b], left + _width[b], _top[b] + _height[b],
                left - el, _top[b] - et, left + _width[b] + er, _top[b] + _height[b] + eb);
        }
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

    private FontSize FontFor(TextStyle style)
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

        return _fonts.GetFace(face, style.Bold, style.Italic).AtHeight(-2 * style.PointSize);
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
            foreach (int child in _chart.Groups[g].Boxes)
            {
                var (_, et, _, _) = Reach(child);
                _top[child] = line + spacing.LineToBoxGap + Outer(child) / 2 + et;
                PlaceChildren(child);
            }
        }
    }

    // ----- the page ------------------------------------------------------------------------------------------------

    private void CentreOnPage(Contour rootContour)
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
    }
}
