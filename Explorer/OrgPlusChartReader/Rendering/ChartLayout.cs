namespace OrgPlusChartReader.Rendering;

/// <summary>Where a box goes: its rectangle and the outline the program draws around it, in page view units.</summary>
public readonly struct BoxPlacement
{
    public BoxPlacement(int left, int top, int right, int bottom, int outlineLeft, int outlineTop, int outlineRight,
        int outlineBottom, int divider = int.MinValue, int ownBottom = 0, int dividerInset = 0)
    {
        DividerInset = dividerInset;
        Divider = divider;
        OwnBottom = divider == int.MinValue ? bottom : ownBottom;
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

    /// <summary>
    /// For a box that encloses its group of the Org Plus style 19, the y of the hairline under its own part: where its
    /// own rectangle ends, or one below its row's other outlines; otherwise <see cref="int.MinValue"/>
    /// (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
    /// </summary>
    public int Divider { get; }

    /// <summary>How far short of the box's outline, or of a double border's inner line, the hairline stops at each end.</summary>
    public int DividerInset { get; }

    /// <summary>Where the box's own rectangle ends: <see cref="Bottom"/>, unless it encloses a group below it.</summary>
    public int OwnBottom { get; }

    public int CentreX => (Left + Right) / 2;
}

/// <summary>Which part of a group's connecting lines a segment is (docs/rendering/connecting-lines.md).</summary>
public enum ConnectingLinePart
{
    /// <summary>
    /// The line down from the parent box: to the joining line, or in a column arrangement to its first box's middle.
    /// </summary>
    Stem,

    /// <summary>A row of one box's single line, from the parent down to the child.</summary>
    Single,

    /// <summary>A piece of the horizontal joining line, between two neighbouring child centres or the stem.</summary>
    Joining,

    /// <summary>The short line down from the joining line to a child's top.</summary>
    Drop,

    /// <summary>A column arrangement's vertical line, from one box's middle (or the joining line) to the next.</summary>
    Column,

    /// <summary>The short horizontal line from a column arrangement's line to a box's side, at its middle.</summary>
    Branch,

    /// <summary>A co-manager's line up from its outline bottom to the co-managers' second joining line.</summary>
    Rise,

    /// <summary>The horizontal between two neighbours in a chain of assistants beside their manager (styles 24, 26 and 32).</summary>
    Link,
}

/// <summary>
/// A straight piece of a group's connecting lines, in page view units, from (X1, Y1) to (X2, Y2), and the pen it is
/// drawn with.
/// </summary>
public readonly struct ConnectingLine
{
    public ConnectingLine(int group, int index, ConnectingLinePart part, int x1, int y1, int x2, int y2, LineStyle style,
        int thickness, int colour, int layer = 2, bool boxLeft = false)
    {
        Layer = layer;
        BoxLeft = boxLeft;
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

    /// <summary>
    /// The drawing order within a segment: 0 the copies of a line shadow in its shadow colour, 1 those in its second
    /// colour, 2 the line itself (docs/rendering/connecting-lines.md).
    /// </summary>
    public int Layer { get; }

    /// <summary>
    /// For a branch, whether its box is on the left of its line, which a fours group's second line can run through
    /// (docs/rendering/columns.md#fours-style-4).
    /// </summary>
    public bool BoxLeft { get; }

    public int X1 { get; }
    public int Y1 { get; }
    public int X2 { get; }
    public int Y2 { get; }
}

/// <summary>
/// The frame round a stacked group (style 6), in page view units: the rectangle its four lines are drawn along, with
/// the pen of its first box's border (docs/rendering/lists-and-stacks.md).
/// </summary>
public readonly struct GroupFrame
{
    public GroupFrame(int group, int left, int top, int right, int bottom)
    {
        Group = group;
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
    }

    /// <summary>The index of the group in <see cref="Chart.Groups"/>.</summary>
    public int Group { get; }

    public int Left { get; }
    public int Top { get; }
    public int Right { get; }
    public int Bottom { get; }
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
/// Lays a chart out the way Microsoft Organization Chart does (docs/rendering): box sizes from their text, shared
/// by level; each group's subtrees packed row by row; each parent centred over its children's subtrees; the levels
/// spaced by the canvas gaps; the chart centred between the page margins.
/// </summary>
public sealed partial class ChartLayout
{
    private const int MinEmptyWidth = 34;
    private const int MinEmptyHeight = 25;
    private const int MinTextWidth = 18; // the least width the measure gives a box's text (0x4428CF)
    private const int EndInset = 10; // a parent stays this far inside its first and last child's centres

    /// <summary>The width of a Letter page in portrait, in view units: what the program lays out on without a printer.</summary>
    public const int LetterPageWidth = 1224;

    /// <summary>The height of a Letter page in portrait, in view units.</summary>
    public const int LetterPageHeight = 1584;

    private readonly Chart _chart;
    private readonly FontCatalog _fonts;
    private readonly int _pageWidth;
    private readonly int _pageHeight;

    // Per box, in the order of Chart.Boxes.
    private int[] _level = Array.Empty<int>();
    private int[] _width = Array.Empty<int>();
    private int[] _height = Array.Empty<int>();
    private int[] _centre = Array.Empty<int>();
    private int[] _top = Array.Empty<int>();
    private int[] _firstLine = Array.Empty<int>(); // per box: the height of its first line of text, or 0
    private int[] _joining = Array.Empty<int>(); // per group: the y of its joining line
    private int[][] _rowLines = Array.Empty<int[]>(); // per group hung from a trunk (styles 8, 15): each row's joining line
    private int _rootStem; // the x the top-level boxes' joining line meets, as if they had a parent
    private int[] _shapeInset = Array.Empty<int>(); // what a box's shape adds to each of its insets
    private int[] _naturalShapeInset = Array.Empty<int>(); // the same from its natural size: what its text wraps within
    private int[] _textWrap = Array.Empty<int>(); // per wrapping box: the width its text was last wrapped to, as drawn
    private int[] _divider = Array.Empty<int>(); // per box enclosing a style 19 group: its hairline's y, or int.MinValue
    private int[] _ownBottom = Array.Empty<int>(); // per box enclosing a style 19 group: its own rectangle's bottom
    private int[] _dividerInset = Array.Empty<int>(); // per box enclosing a style 19 group: how far its hairline stops short
    private int _pagesAcross = 1;
    private int _titleLineCount = -1; // the title's lines once wrapped, or -1 before the chart's pages are known

    /// <summary>The width of one page, in view units: the chart spans <see cref="PagesAcross"/> of them.</summary>
    public int PageWidth => _pageWidth;

    /// <summary>The height of the page, in view units.</summary>
    public int PageHeight => _pageHeight;

    /// <summary>How many pages wide the chart is printed (docs/rendering/page.md).</summary>
    public int PagesAcross => _pagesAcross;

    /// <summary>
    /// Where a parent of the top-level boxes would stand, in page view units: the x their joining line meets. The
    /// program saves it, less the left margin, as the anchor x (<c>0x0022</c> offset 36, docs/rendering/page.md).
    /// </summary>
    public int RootStem => _rootStem;

    public BoxPlacement[] Boxes { get; private set; } = Array.Empty<BoxPlacement>();

    /// <summary>The connecting lines of every group, in group order.</summary>
    public ConnectingLine[] Lines { get; private set; } = Array.Empty<ConnectingLine>();

    /// <summary>
    /// Each drawing shape's rectangle as the program holds it and the outline its border is drawn along, in the order
    /// of <see cref="Chart.Shapes"/>.
    /// </summary>
    public BoxPlacement[] Shapes { get; private set; } = Array.Empty<BoxPlacement>();

    /// <summary>For each drawing shape, whether it isn't drawn: a text box sized wholly above or left of the page.</summary>
    public bool[] HiddenShapes { get; private set; } = Array.Empty<bool>();

    /// <summary>The frames round the stacked groups, in group order.</summary>
    public GroupFrame[] Frames { get; private set; } = Array.Empty<GroupFrame>();

    /// <summary>Every string drawn: the chart title, then each box's lines in box order.</summary>
    public TextPlacement[] Texts { get; private set; } = Array.Empty<TextPlacement>();

    private ChartLayout(Chart chart, FontCatalog fonts, int pageWidth, int pageHeight)
    {
        _pageHeight = pageHeight;
        _chart = chart;
        _fonts = fonts;
        _pageWidth = pageWidth;
    }

    /// <summary>
    /// Lays the chart out on a page <paramref name="pageWidth"/> × <paramref name="pageHeight"/> view units. The program
    /// takes the page from the printer, not from the chart: the orientation and paper size saved in <c>0x0022</c> and
    /// <c>0x0089</c> make no difference to the layout.
    /// </summary>
    public static ChartLayout Compute(Chart chart, FontCatalog fonts, int pageWidth = LetterPageWidth,
        int pageHeight = LetterPageHeight)
    {
        if (pageWidth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pageWidth));
        }

        if (pageHeight <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(pageHeight));
        }

        var layout = new ChartLayout(chart ?? throw new ArgumentNullException(nameof(chart)),
            fonts ?? throw new ArgumentNullException(nameof(fonts)), pageWidth, pageHeight);
        layout.Run();

        // The title wraps to the width of the pages the chart is printed on, which the layout settles only after
        // placing the chart down the page below the title: when wrapping changes its line count, lay out again.
        int lines = layout.TitleLines().Count;
        if (lines != layout.TitleLineCount())
        {
            layout = new ChartLayout(chart, fonts, pageWidth, pageHeight) { _titleLineCount = lines };
            layout.Run();
        }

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
        _firstLine = new int[n];
        _shapeInset = new int[n];
        _naturalShapeInset = new int[n];
        _textWrap = new int[n];
        _divider = new int[n];
        _ownBottom = new int[n];
        _dividerInset = new int[n];
        for (int b = 0; b < n; b++)
        {
            _divider[b] = int.MinValue;
        }
        _joining = new int[_chart.Groups.Length];
        _rowLines = new int[_chart.Groups.Length][];
        _frameTop = new int[_chart.Groups.Length];
        _secondLine = new int[_chart.Groups.Length];
        _frameBottom = new int[_chart.Groups.Length];
        Boxes = new BoxPlacement[n];
        if (_chart.RootGroup < 0)
        {
            return;
        }

        int levels = AssignLevels(_chart.RootGroup, 0) + 1;
        MeasureBoxes(levels);

        // Vertically first: the arrangements stack rows by their subtrees' heights, which packing then needs.
        PlaceVertically();
        _lineX = new int[_chart.Groups.Length];
        _nearer = new bool[_chart.Groups.Length];
        _lineX2 = new int[_chart.Groups.Length];
        _frameLeft = new int[_chart.Groups.Length];
        _frameRight = new int[_chart.Groups.Length];
        _ownPush = new int[n];
        _belowLeft = new int[n];
        _belowRight = new int[n];
        _belowOutlineLeft = new int[n];
        _belowOutlineRight = new int[n];
        var chartShape = PlaceGroup(_chart.RootGroup, -1);
        foreach (int box in _chart.Groups[_chart.RootGroup].Boxes)
        {
            ResolveCentres(box);
        }

        int shift = CentreOnPage(chartShape);
        _rootStem += shift;

        for (int b = 0; b < n; b++)
        {
            int left = _centre[b] - _width[b] / 2;
            var (el, et, er, eb) = BoxExtent(b);
            Boxes[b] = new BoxPlacement(left, _top[b], left + _width[b], _top[b] + _height[b],
                left - el, _top[b] - et, left + _width[b] + er, _top[b] + _height[b] + eb, _divider[b], _ownBottom[b], _dividerInset[b]);
        }

        Lines = ConnectLines();
        Frames = PlaceFrames();
        Connectors = PlaceConnectors();
        Texts = PlaceTexts();
    }

    /// <summary>
    /// The level a box gives its width to: its own, or, for a box enclosing a group (styles 19 and 33), the one above
    /// it, so that it widens the levels above but not its own (docs/rendering/box-size.md#stacked-boxes).
    /// </summary>
    private int GivesTo(int box) =>
        _chart.Boxes[box].ChildGroups.Exists(IsEnclosed) ? Math.Max(0, _level[box] - 1) : _level[box];

    private int AssignLevels(int group, int level)
    {
        int deepest = level;
        foreach (int b in _chart.Groups[group].Boxes)
        {
            _level[b] = level;
            // The groups below a silent position are at its level, with the assistants beside it: the program's levels
            // count boxes drawn, and the silent position isn't (docs/rendering/box-size.md#assistants).
            int step = IsSilent(b) ? 0 : 1;
            foreach (int child in _chart.Boxes[b].ChildGroups)
            {
                deepest = Math.Max(deepest, AssignLevels(child, level + step));
            }
        }

        // The groups below co-managers are a level below them.
        foreach (int below in _chart.Groups[group].CoManagerChildren)
        {
            deepest = Math.Max(deepest, AssignLevels(below, level + 1));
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
        var unwidened = new int[n];
        for (int b = 0; b < n; b++)
        {
            Measure(b, out naturalWidth[b], out naturalHeight[b]);
            unwidened[b] = naturalWidth[b];
            if (HasWrapping(b) && _naturalShapeInset[b] > 0)
            {
                // The measure's second pass (0x442CA2) wraps a shaped box at its own text width so far, grows its
                // insets again from that height, and widens it by twice the growth: that is the width it shares.
                int natural = _naturalShapeInset[b];
                _width[b] = naturalWidth[b];
                _wrapWidth = TextWidthOf(b);
                Measure(b, out _, out _);
                _wrapWidth = -1;
                naturalWidth[b] += 2 * (_shapeInset[b] - natural);
                _shapeInset[b] = natural;
            }
        }

        var sharedWidth = new int[levels];
        var sharedHeight = new int[levels];
        var widthBelow = new int[levels];
        var subtree = new List<int>(n);
        // The program sizes the trees in one pass, each box taking the sizes found so far; when the chart has levels
        // below its top boxes, the levels' sizes always change in that pass, and it measures every box again with the
        // sizes the pass ended with (0x43F494): so then every box, empty ones with their stored size, gives its width
        // and height to its level across all the trees (docs/rendering/box-size.md).
        bool deep = levels > 1;

        // The widest width another box gives to b's level: from its level or one below, in the chart when it is deep,
        // otherwise in b's tree.
        int OtherWidth(int b)
        {
            int widest = 0;
            foreach (int c in deep ? Enumerable.Range(0, n) : subtree)
            {
                if (c != b && !IsTextList(c) && !IsSilent(c) && _level[c] >= _level[b] && _level[c] < levels
                    && _chart.Boxes[c].Record.SharesWidth)
                {
                    widest = Math.Max(widest, naturalWidth[c]);
                }
            }

            return widest;
        }

        for (int b = 0; deep && b < n; b++)
        {
            if (IsTextList(b) || IsSilent(b) || _level[b] < 0 || _level[b] >= levels)
            {
                continue;
            }

            var record = _chart.Boxes[b].Record;
            if (record.SharesWidth)
            {
                sharedWidth[GivesTo(b)] = Math.Max(sharedWidth[GivesTo(b)], naturalWidth[b]);
            }

            if (SharesLevelHeight(b) && !HasWrapping(b))
            {
                sharedHeight[_level[b]] = Math.Max(sharedHeight[_level[b]], naturalHeight[b]);
            }
        }

        foreach (int top in _chart.Groups[_chart.RootGroup].Boxes)
        {
            subtree.Clear();
            CollectSubtree(top, subtree);
            foreach (int b in subtree)
            {
                var record = _chart.Boxes[b].Record;
                if (IsTextList(b) || IsSilent(b))
                {
                    continue; // a text list's boxes keep their own size; a silent position has none
                }

                if (record.SharesWidth)
                {
                    sharedWidth[GivesTo(b)] = Math.Max(sharedWidth[GivesTo(b)], naturalWidth[b]);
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
                if (IsSilent(b))
                {
                    _width[b] = _height[b] = 0;
                    continue;
                }

                if (IsTextList(b))
                {
                    _width[b] = naturalWidth[b];
                    _height[b] = naturalHeight[b];
                    continue;
                }

                // A box enclosing a group (styles 19 and 33) doesn't take its level's width: it is widened to its stack
                // instead (docs/rendering/box-size.md#stacked-boxes).
                _width[b] = record.SharesWidth && !_chart.Boxes[b].ChildGroups.Exists(IsEnclosed) ? widthBelow[_level[b]] : naturalWidth[b];
                if (!record.SharesWidth && !record.SharesHeight)
                {
                    var stored = _chart.Boxes[b].Layout ?? _chart.DefaultLayout;
                    _width[b] = Math.Max(_width[b], (int)stored.BoxWidth);
                }

                // A box with wrapping fields takes its height from its text wrapped to its final width (docs/rendering/text.md).
                if (HasWrapping(b))
                {
                    // The level table (0x44050A) remembers which box set a level's width. Measured again, a shaped box
                    // that set it itself replaces it with its width before widening, and wraps within that.
                    int final = _width[b];
                    if (record.SharesWidth && naturalWidth[b] > unwidened[b] && naturalWidth[b] > OtherWidth(b))
                    {
                        _width[b] = unwidened[b];
                    }

                    _wrapWidth = _textWrap[b] = TextWidthOf(b); // the text control keeps this layout to draw
                    _width[b] = final;
                    Measure(b, out _, out naturalHeight[b]);
                    _wrapWidth = -1;
                }

                if (SharesLevelHeight(b))
                {
                    sharedHeight[_level[b]] = Math.Max(sharedHeight[_level[b]], naturalHeight[b]);
                }
            }

            foreach (int b in subtree)
            {
                var record = _chart.Boxes[b].Record;
                if (IsSilent(b) || IsTextList(b))
                {
                    continue;
                }

                _height[b] = SharesLevelHeight(b) ? sharedHeight[_level[b]] : naturalHeight[b];
                if (!record.SharesWidth && !record.SharesHeight)
                {
                    var stored = _chart.Boxes[b].Layout ?? _chart.DefaultLayout;
                    _height[b] = Math.Max(_height[b], (int)stored.BoxHeight);
                }
            }
        }
    }

    private bool HasText(int b)
    {
        foreach (var field in _chart.Boxes[b].Fields)
        {
            if (field.Text.Length > 0)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether any of a box's fields wraps.</summary>
    private bool HasWrapping(int b)
    {

        foreach (var field in _chart.Boxes[b].Fields)
        {
            if (field.Style.Wrap)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The template a box's insets come from: the master template (id 0), as its lines do, or its own when the chart
    /// has no master (docs/rendering/box-size.md).
    /// </summary>
    private BoxTemplateRecord? InsetTemplate(int b) =>
        _chart.Templates.TryGetValue(0, out var master) ? master
        : _chart.Templates.TryGetValue(_chart.Boxes[b].Record.TemplateId, out var own) ? own : null;

    /// <summary>The width a box's text has: its width less its left and right insets.</summary>
    private int TextWidthOf(int b)
    {
        var template = InsetTemplate(b);
        int left = template != null ? Inset(template, 1) : 8, right = template != null ? Inset(template, 3) : 8;
        return _width[b] - left - right - 2 * _naturalShapeInset[b]; // wrapped within the insets its natural size gives
    }

    private void CollectSubtree(int box, List<int> into)
    {
        into.Add(box);
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            CollectGroup(g, into);
        }
    }

    private void CollectGroup(int g, List<int> into)
    {
        foreach (int child in _chart.Groups[g].Boxes)
        {
            CollectSubtree(child, into);
        }

        foreach (int below in _chart.Groups[g].CoManagerChildren)
        {
            CollectGroup(below, into);
        }
    }

    /// <summary>Whether a box is in a text list (style 5): drawn as text alone, without an outline (docs/rendering/lists-and-stacks.md).</summary>
    /// <summary>A template's inset: 8 in a chart from another edition, whose insets the program resets.</summary>
    private int Inset(BoxTemplateRecord template, int side) => _chart.FromOtherEdition ? 8 : template.Margins[side];

    private bool IsTextList(int box) => IsTextListStyle(_chart.Groups[_chart.Boxes[box].Group].Style);

    /// <summary>Whether a style draws its boxes as text alone: a text list (5), or the Org Plus mirrored one (18).</summary>
    internal static bool IsTextListStyle(int style) => style is 5 or 18;

    /// <summary>
    /// Whether a box is stacked (style 6): a fill without a border or top and bottom insets, in a frame drawn round the
    /// whole stack (docs/rendering/lists-and-stacks.md).
    /// </summary>
    /// <summary>
    /// Whether a box is drawn as a stacked box, a fill and text: one in a stack (6) or an enclosed stack (19), unless it
    /// encloses a group itself, when it is drawn and spaced as any other box (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
    /// </summary>
    private bool IsStacked(int box) =>
        IsStackStyle(_chart.Groups[_chart.Boxes[box].Group].Style) && !_chart.Boxes[box].ChildGroups.Exists(IsEnclosed);

    /// <summary>
    /// A box's shape: a box enclosing a group is a rectangle whatever its border says
    /// (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
    /// </summary>
    private BorderRecord.BoxShape ShapeOf(int box) =>
        _chart.Boxes[box].ChildGroups.Exists(IsEnclosed) ? BorderRecord.BoxShape.Rectangle : _chart.Boxes[box].Border.Shape;

    /// <summary>Whether a group's boxes are stacked: a stack (6), or the Org Plus style 19 that its parent's box encloses.</summary>
    internal static bool IsStackStyle(int style) => style is 6 or 7 or 9 or 19 or 28 or 33;

    /// <summary>
    /// Whether a group is enclosed in its parent's box: the Org Plus style 19 under a box
    /// (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
    /// </summary>
    /// <summary>
    /// Whether a group is a plain stack: style 6, or a top-level style 19 group, which the program lays out and draws
    /// exactly as style 6 (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
    /// </summary>
    private bool IsPlainStack(int group) => _chart.Groups[group].Style == 6 || _chart.Groups[group].Style == 19 && !IsEnclosed(group);

    /// <summary>
    /// Whether a box shares its level's height: not a stacked box, nor one that encloses a group, which keeps its own
    /// height and gives it to no other (docs/rendering/box-size.md#stacked-boxes).
    /// </summary>
    private bool SharesLevelHeight(int box) =>
        _chart.Boxes[box].Record.SharesHeight && !IsStacked(box) && !_chart.Boxes[box].ChildGroups.Exists(IsEnclosed);

    private bool IsEnclosed(int group) => _chart.Groups[group].Style is 19 or 33 && _chart.Groups[group].ParentBox >= 0;

    /// <summary>Whether a box is a silent position: where an assistants' group's parent's other groups hang from.</summary>
    private bool IsSilent(int box) => _chart.Boxes[box].Type == BoxRecord.BoxType.SilentPosition;

    private readonly List<List<ChartField>> _lines = new();
    private int _lineCount;

    /// <summary>The width wrapping fields are broken to, or −1 while measuring boxes' natural widths.</summary>
    private int _wrapWidth = -1;

    /// <summary>Each line's extra natural width beyond its text: 1 when it holds a wrapping field's last word.</summary>
    private readonly List<int> _lineExtras = new();

    private (string Word, int Extra) WidestWord(ChartField field)
    {
        var size = FontFor(field.Style);
        var words = field.Text.Split(' ');
        string widest = "";
        int best = -1, extra = 0;
        for (int i = 0; i < words.Length; i++)
        {
            bool last = i == words.Length - 1;
            string token = last ? words[i] : words[i] + " ";
            int width = size.TextWidth(token) + (last ? 1 : 0);
            if (width > best)
            {
                (widest, best, extra) = (token, width, last ? 1 : 0);
            }
        }

        return (widest, extra);
    }

    /// <summary>
    /// The lines of text a box shows, into <see cref="_lines"/>[0.._lineCount): each template line's fields that are
    /// shown and not empty, leaving out lines with none. A text list shows only the lines from the template's first
    /// marker (<c>04</c>) to before its second (<c>05</c>).
    /// </summary>
    private void TemplateLines(int b)
    {
        _lineCount = 0;
        var box = _chart.Boxes[b];
        // The lines come from the master template (id 0): a box's own template only lists its non-empty fields, which
        // the master's lines give anyway, but an empty wrapping field still takes a line (docs/rendering/text.md).
        if (!_chart.Templates.TryGetValue(0, out var template) && !_chart.Templates.TryGetValue(box.Record.TemplateId, out template))
        {
            return;
        }

        bool textList = IsTextList(b);
        bool shown = !textList || !template.Instructions.Any(x => x.Opcode == BoxTemplateRecord.Opcode.MarkerA);
        var line = NextLine();
        var instructions = template.Instructions;
        for (int i = 0; i <= instructions.Count; i++)
        {
            bool end = i == instructions.Count || instructions[i].Opcode == BoxTemplateRecord.Opcode.EndOfLine;
            if (!end)
            {
                var instruction = instructions[i];
                if (textList && instruction.Opcode == BoxTemplateRecord.Opcode.MarkerA)
                {
                    shown = true;
                }
                else if (textList && instruction.Opcode == BoxTemplateRecord.Opcode.MarkerB)
                {
                    shown = false;
                    line.Clear();
                }

                bool hidden = i + 1 < instructions.Count && instructions[i + 1].Opcode == BoxTemplateRecord.Opcode.HideField;
                if (shown && instruction.Opcode == BoxTemplateRecord.Opcode.Field && !hidden
                    && TryGetField(box, instruction.Operand, out var field) && (field.Text.Length > 0 || field.Style.Wrap))
                {
                    if (!field.Style.Wrap && field.Runs.Length > 0)
                    {
                        // A field with style runs is drawn piece by piece, each in its run's style (docs/rendering/text.md).
                        int from = 0;
                        var pieceStyle = field.Style;
                        foreach (var (start, runStyle) in field.Runs)
                        {
                            int until = Math.Min(start, field.Text.Length);
                            if (until > from)
                            {
                                line.Add(new ChartField(field.Index, field.Text.Substring(from, until - from), pieceStyle));
                            }

                            from = Math.Max(from, until);
                            pieceStyle = runStyle;
                        }

                        if (from < field.Text.Length)
                        {
                            line.Add(new ChartField(field.Index, field.Text.Substring(from).TrimEnd(' '), pieceStyle));
                        }
                    }
                    else if (!field.Style.Wrap)
                    {
                        // A field is measured and drawn without its trailing spaces (docs/rendering/text.md).
                        line.Add(field.Text.EndsWith(" ") ? new ChartField(field.Index, field.Text.TrimEnd(' '), field.Style) : field);
                    }
                    else if (_wrapWidth < 0)
                    {
                        // Measuring the natural width: a wrapping field counts as its widest word with the space after
                        // it, or one more for the last word (docs/rendering/text.md).
                        var (word, extra) = WidestWord(field);
                        line.Add(new ChartField(field.Index, word, field.Style));
                        _lineExtras[_lineCount] = Math.Max(_lineExtras[_lineCount], extra);
                    }
                    else
                    {
                        // Broken between words to fit the box's text width; an empty field still takes a line.
                        var size = FontFor(field.Style);
                        string current = "";
                        foreach (var word in field.Text.Split(' '))
                        {
                            string tried = current.Length == 0 ? word : current + " " + word;
                            if (current.Length > 0 && size.TextWidth(tried) > _wrapWidth)
                            {
                                line.Add(new ChartField(field.Index, current, field.Style));
                                _lineCount++;
                                line = NextLine();
                                current = word;
                            }
                            else
                            {
                                current = tried;
                            }
                        }

                        line.Add(new ChartField(field.Index, current, field.Style));
                    }
                }

                continue;
            }

            if (line.Count > 0)
            {
                _lineCount++;
                line = NextLine();
            }
        }

        List<ChartField> NextLine()
        {
            if (_lineCount == _lines.Count)
            {
                _lines.Add(new List<ChartField>());
                _lineExtras.Add(0);
            }

            _lines[_lineCount].Clear();
            _lineExtras[_lineCount] = 0;
            return _lines[_lineCount];
        }
    }

    /// <summary>
    /// How many fields a line holds (a field's style-run pieces count once), and the width of the widest: a line of
    /// several fields gives each an equal share that wide, 1 apart (docs/rendering/text.md).
    /// </summary>
    private int FieldShares(List<ChartField> line, out int share, out int fields)
    {
        share = 0;
        fields = 0;
        int width = 0;
        for (int i = 0; i < line.Count; i++)
        {
            if (i > 0 && line[i].Index != line[i - 1].Index)
            {
                share = Math.Max(share, width);
                width = 0;
            }

            if (i == 0 || line[i].Index != line[i - 1].Index)
            {
                fields++;
            }

            width += FontFor(line[i].Style).TextWidth(line[i].Text);
        }

        share = Math.Max(share, width);
        return fields;
    }

    /// <summary>
    /// A box's own size: its text's, or the stored size when it has none. A line is as tall as its tallest font's
    /// cell + 2. A text list's box has no top or bottom inset and is one narrower; a stacked box has no top or bottom
    /// inset (docs/rendering/lists-and-stacks.md).
    /// </summary>
    private void Measure(int b, out int width, out int height)
    {
        var box = _chart.Boxes[b];
        var stored = box.Layout ?? _chart.DefaultLayout;
        var template = InsetTemplate(b);
        int top = 8, left = 8, bottom = 8, right = 8;
        if (template != null)
        {
            top = Inset(template, 0);
            left = Inset(template, 1);
            bottom = Inset(template, 2);
            right = Inset(template, 3);
        }

        if (IsTextList(b) || IsStacked(b))
        {
            top = bottom = 0;
        }

        TemplateLines(b);
        int textWidth = 0, textHeight = 0;
        _firstLine[b] = 0;
        for (int k = 0; k < _lineCount; k++)
        {
            int lineWidth = 0, lineHeight = 0, wider = 0;
            foreach (var field in _lines[k])
            {
                var size = FontFor(field.Style);
                var (extraWidth, extraHeight, _) = ShadowRoom(field.Style);
                lineWidth += size.TextWidth(field.Text);
                lineHeight = Math.Max(lineHeight, size.Height + 2 + extraHeight);
                wider = Math.Max(wider, extraWidth);
            }

            if (FieldShares(_lines[k], out int share, out int fields) > 1)
            {
                lineWidth = fields * share + fields - 1; // each field in an equal share, 1 apart (docs/rendering/text.md)
            }

            lineWidth += wider + _lineExtras[k];

            if (k == 0)
            {
                _firstLine[b] = lineHeight;
            }

            textWidth = Math.Max(textWidth, lineWidth);
            textHeight += lineHeight;
        }

        if (_lineCount > 0)
        {
            // A text list's box is two narrower, with or without text: its insets are one less on each side.
            width = Math.Max(textWidth, MinTextWidth) + left + right - (IsTextList(b) ? 2 : 0);
            height = textHeight + top + bottom;
        }
        else
        {
            width = Math.Max((int)stored.BoxWidth, MinEmptyWidth) - (IsTextList(b) ? 2 : 0);
            height = Math.Max((int)stored.BoxHeight, MinEmptyHeight);
        }

        // A rounded or octagonal box keeps its text clear of the corners: each inset grows (docs/rendering/box-size.md). An empty
        // one grows as wide, but loses as much height, down to the least height grown.
        int extra = IsTextList(b) || IsStacked(b) ? 0 : BoxShapeInset(ShapeOf(b), Math.Min(width, height));
        if (_wrapWidth >= 0 && extra > 0)
        {
            // Wrapped to its final width, a shaped box grows again when its text's height gives a larger share than
            // its natural size did (0x442CA2: the routine's second pass, from the box's height less its insets).
            extra = Math.Max(_shapeInset[b], BoxShapeInset(ShapeOf(b), textHeight));
        }

        if (_wrapWidth < 0)
        {
            _naturalShapeInset[b] = extra;
        }

        _shapeInset[b] = extra;
        width += 2 * extra;
        height = _lineCount > 0 ? height + 2 * extra : Math.Max(height - 2 * extra, MinEmptyHeight + 2 * extra);
    }

    /// <summary>
    /// How much a box's shape adds to each inset (the program's <c>0x440CD6</c>): with the corner factor f (0.25 for a
    /// rounded box, 0.2 for an octagon) and k = 0.3f or 0.5f, ⌊m × k / (1 − 2k)⌋, m the shorter side of the box's
    /// natural size.
    /// </summary>
    internal static int BoxShapeInset(BorderRecord.BoxShape shape, int m)
    {
        double k = shape switch
        {
            BorderRecord.BoxShape.Rounded => 0.25 * 0.3,
            BorderRecord.BoxShape.Octagon => 0.2 * 0.5,
            _ => 0,
        };
        return k == 0 ? 0 : (int)(m * k / (1 - k * 2.0));
    }

    /// <summary>
    /// The room a text shadow takes (docs/rendering/text.md): drop and block shadows (1, 2) add the horizontal offset to a
    /// line's width when it is positive and the vertical offset's size to its height, the 3D kinds (7, 8) the
    /// horizontal offset's size and twice the vertical's. Also how far down the text itself goes: by the vertical
    /// offset's size when the shadow goes up, and always for the 3D kinds.
    /// </summary>
    private static (int Width, int Height, int Down) ShadowRoom(TextStyle style) => style.ShadowType switch
    {
        1 or 2 => (Math.Max(style.ShadowX, 0), Math.Abs(style.ShadowY), Math.Max(-style.ShadowY, 0)),
        7 or 8 => (Math.Abs(style.ShadowX), 2 * Math.Abs(style.ShadowY), Math.Abs(style.ShadowY)),
        _ => (0, 0, 0),
    };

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

        // A face that isn't installed is replaced (docs/rendering/text.md).
        return _fonts.HasFamily(face) ? face : _fonts.Substitute;
    }

    // ----- borders ---------------------------------------------------------------------------------------------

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
        if (IsStacked(box))
        {
            // A stacked box counts as its rectangle shrunk by its border's outer width: by half of it (rounded down)
            // on its left and top and the rest on its right and bottom (docs/rendering/lists-and-stacks.md).
            int o = Outer(box);
            return (-(o / 2), -(o / 2), -(o - o / 2), -(o - o / 2));
        }

        // A box reaches the larger half of its border's outer width beyond its rectangle on every side, though its
        // outline is drawn the smaller half beyond the right and bottom: one more for a hairline (docs/rendering/reach.md).
        var (l, t, r, b) = BoxExtent(box);
        r = l;
        b = t;
        var shadow = _chart.Boxes[box].Shadow;
        if (shadow == null || IsTextList(box) || IsSilent(box))
        {
            return (l, t, r, b);
        }

        var (sl, st, sr, sb) = ShadowRoom(shadow);
        return (l + sl, t + st, r + sr, b + sb);
    }

    /// <summary>
    /// The room a shadow reserves beyond what it shades, on each side (docs/rendering/reach.md): a drop, block or outline
    /// shadow its offsets on the sides they point to; a tapered one only its vertical offset; a flared one its
    /// horizontal offset on both sides and its vertical offset on one; the raised, sunken and frame types both offsets
    /// on every side.
    /// </summary>
    internal static (int Left, int Top, int Right, int Bottom) ShadowRoom(ShadowRecord? shadow)
    {
        if (shadow == null)
        {
            return (0, 0, 0, 0);
        }

        int h = shadow.OffsetX, v = shadow.OffsetY;
        int ah = Math.Abs(h), av = Math.Abs(v);
        switch (shadow.Type)
        {
            case ShadowRecord.ShadowType.Drop:
            case ShadowRecord.ShadowType.Block:
            case ShadowRecord.ShadowType.Outline:
                return (h < 0 ? ah : 0, v < 0 ? av : 0, h > 0 ? ah : 0, v > 0 ? av : 0);
            case ShadowRecord.ShadowType.Tapered:
                return (0, v < 0 ? av : 0, 0, v > 0 ? av : 0);
            case ShadowRecord.ShadowType.Flared:
                return (ah, v < 0 ? av : 0, ah, v > 0 ? av : 0);
            case ShadowRecord.ShadowType.Raised:
            case ShadowRecord.ShadowType.Sunken:
            case ShadowRecord.ShadowType.RaisedFrame:
            case ShadowRecord.ShadowType.SunkenFrame:
                return (ah, av, ah, av);
            default:
                return (0, 0, 0, 0);
        }
    }

    /// <summary>How far a box's drawn outline reaches beyond its rectangle: nothing for a text list's or a stacked box.</summary>
    private (int Left, int Top, int Right, int Bottom) BoxExtent(int box) =>
        IsTextList(box) || IsStacked(box) || IsSilent(box) ? (0, 0, 0, 0) : Extent(_chart.Boxes[box].Border);

    /// <summary>
    /// A box's border's outer width. A text list's box draws no border and is placed as if it had the default one, 2
    /// (docs/rendering/lists-and-stacks.md).
    /// </summary>
    private int Outer(int box) => IsTextList(box) ? 2 : BorderWidths(_chart.Boxes[box].Border.Style).Outer;

    /// <summary>A box's border's whole width: its outer line, the gap and its inner line.</summary>
    private int WholeWidth(int box)
    {
        var (outer, gap, inner) = BorderWidths(_chart.Boxes[box].Border.Style);
        return IsTextList(box) ? 2 : outer + gap + inner;
    }

    /// <summary>The outer width rounded down to even: what boxes are spaced by beyond the horizontal gap.</summary>
    private int EvenOuter(int box) => Outer(box) / 2 * 2;
}
