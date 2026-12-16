namespace OrgPlusChartReader.Rendering;

/// <summary>Where a box goes: its rectangle and the outline the program draws around it, in page view units.</summary>
public readonly struct BoxPlacement
{
    public BoxPlacement(int left, int top, int right, int bottom, int outlineLeft, int outlineTop, int outlineRight,
        int outlineBottom, int divider = int.MinValue, int ownBottom = 0, int dividerLeft = 0, int dividerRight = 0)
    {
        DividerLeft = dividerLeft;
        DividerRight = dividerRight;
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

    /// <summary>
    /// For a box that encloses a group, where the divider under its own part reaches left and right
    /// (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
    /// </summary>
    public int DividerLeft { get; }

    /// <inheritdoc cref="DividerLeft"/>
    public int DividerRight { get; }

    /// <summary>Where the box's own rectangle ends: <see cref="Bottom"/>, unless it encloses a group below it.</summary>
    public int OwnBottom { get; }

    /// <summary>The box with its frame's top and bottom moved down by <paramref name="top"/> and <paramref name="bottom"/>.</summary>
    internal BoxPlacement Lowered(int top, int bottom) => top == 0 && bottom == 0 ? this
        : new BoxPlacement(Left, Top + top, Right, Bottom + bottom, OutlineLeft, OutlineTop + top, OutlineRight, OutlineBottom + bottom,
            Divider, OwnBottom + bottom, DividerLeft, DividerRight);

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
/// the pen of its first box's border (docs/rendering/lists-and-stacks.md). Hidden boxes cut it into pieces
/// (docs/rendering/drawing.md#hidden-boxes).
/// </summary>
public readonly struct GroupFrame
{
    public GroupFrame(int group, int left, int top, int right, int bottom, int[]? cuts = null)
    {
        Group = group;
        Left = left;
        Top = top;
        Right = right;
        Bottom = bottom;
        Cuts = cuts;
    }

    /// <summary>
    /// Where hidden boxes cut the frame, or null: pairs of the bottom of the piece above a cut and the top of the piece
    /// below it, each piece drawn as a frame of its own.
    /// </summary>
    public int[]? Cuts { get; }

    /// <summary>The index of the group in <see cref="Chart.Groups"/>.</summary>
    public int Group { get; }

    public int Left { get; }
    public int Top { get; }
    public int Right { get; }
    public int Bottom { get; }
}

/// <summary>
/// A line inside a box between its fields (template opcodes 02 and 03), from (X1, Y1) to (X2, Y2), a pen of 1 in the box's
/// border colour, clipped to the box's outline: (ClipLeft, ClipTop) to (ClipRight, ClipBottom), in page view units
/// (docs/rendering/drawing.md#lines-inside-boxes).
/// </summary>
public readonly struct BoxRule
{
    public BoxRule(int box, int x1, int y1, int x2, int y2, int clipLeft, int clipTop, int clipRight, int clipBottom)
    {
        Box = box;
        X1 = x1;
        Y1 = y1;
        X2 = x2;
        Y2 = y2;
        ClipLeft = clipLeft;
        ClipTop = clipTop;
        ClipRight = clipRight;
        ClipBottom = clipBottom;
    }

    /// <summary>The index of the box in <see cref="Chart.Boxes"/>.</summary>
    public int Box { get; }

    public int X1 { get; }
    public int Y1 { get; }
    public int X2 { get; }
    public int Y2 { get; }
    public int ClipLeft { get; }
    public int ClipTop { get; }
    public int ClipRight { get; }
    public int ClipBottom { get; }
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
    private readonly int _anchorY; // where the chart starts down the page when it isn't centred (0x0022 offset 40)
    private readonly int _pageWidth;
    private readonly int _pageHeight;

    // Per box, in the order of Chart.Boxes.
    private int[] _level = Array.Empty<int>();
    private int[] _width = Array.Empty<int>();
    private int[] _height = Array.Empty<int>();
    private int[] _centre = Array.Empty<int>();
    private int[] _top = Array.Empty<int>();
    private int[] _firstLine = Array.Empty<int>(); // per box: the height of its first line of text, or 0
    private int[] _aboveFrame = Array.Empty<int>(); // per box: how far its frame's top is below its top
    private int[] _belowFrame = Array.Empty<int>(); // per box: how far its frame's bottom is above its bottom
    private int[] _drawnTop = Array.Empty<int>(); // per box: how far below its frame's top the program draws it
    private int[] _drawnBottom = Array.Empty<int>(); // and its bottom
    private int[] _textBelow = Array.Empty<int>(); // per box: which lines from its second marker on show text, 1 even, 2 odd
    private int[] _runBottom = Array.Empty<int>(); // per box: the lowest bottom of the boxes laid out with it, which it is packed down to
    private int[] _stemSide = Array.Empty<int>(); // per group: which of its parent's lines below the frame its line passes, 1 even, 2 odd
    private int[] _joining = Array.Empty<int>(); // per group: the y of its joining line
    private int[][] _rowLines = Array.Empty<int[]>(); // per group hung from a trunk (styles 8, 15): each row's joining line
    private int _rootStem; // the x the top-level boxes' joining line meets, as if they had a parent
    private int[] _shapeInset = Array.Empty<int>(); // what a box's shape adds to each of its insets
    private int[] _naturalShapeInset = Array.Empty<int>(); // the same from its natural size: what its text wraps within
    private int[] _textWrap = Array.Empty<int>(); // per wrapping box: the width its text was last wrapped to, as drawn
    private int[] _divider = Array.Empty<int>(); // per box enclosing a style 19 group: its hairline's y, or int.MinValue
    private int[] _ownBottom = Array.Empty<int>(); // per box enclosing a style 19 group: its own rectangle's bottom
    private int[] _dividerReach = Array.Empty<int>(); // per box enclosing a group: how far the boxes' subtrees reach past the floor
    private int[] _dividerFrame = Array.Empty<int>(); // per box enclosing a group: the enclosure's frame, for its divider
    private int[] _listTop = Array.Empty<int>(); // per text list's box enclosing a group: its top as a text list's box
    private int[] _enclosedWidth = Array.Empty<int>(); // per box enclosing a group: the width the group is centred as
    private int[] _firstWidth = Array.Empty<int>(); // per box enclosing a group: its width before its boxes shared theirs
    private int[] _firstShared = Array.Empty<int>(); // per stacked box: the width its stack gave it in the first pass
    private int[]? _keptShared; // the first pass's stack widths, which the second keeps below the levels it measures again
    private int _floorLevels; // how many levels from the top the second pass measures again
    private int[] _enclosureWidth = Array.Empty<int>(); // per box enclosing a style 33 group: the enclosure's width
    private int _pagesAcross = 1;
    private int _titleLineCount = -1; // the title's lines once wrapped, or -1 before the chart's pages are known

    // What the chart fixes about each box and group, worked out once (see Prepare).
    private BoxTraits[] _traits = Array.Empty<BoxTraits>(); // per box: what kind of box it is and what is below it
    private int[] _outer = Array.Empty<int>(); // per box: the outer width o it is placed by
    private int[] _whole = Array.Empty<int>(); // per box: its border's whole width W
    private bool _mixedOuter; // whether boxes' outer widths differ, which only some spacings need to know
    private (int Left, int Top, int Right, int Bottom)[] _extent = Array.Empty<(int, int, int, int)>(); // per box: its drawn outline beyond its rectangle
    private (int Left, int Top, int Right, int Bottom)[] _reach = Array.Empty<(int, int, int, int)>(); // per box: its reach beyond its rectangle
    private int[] _arrangement = Array.Empty<int>(); // per group: its Arrangement
    private int[] _pen = Array.Empty<int>(); // per group: its lines' pen width, at least 1
    private List<int>[] _placed = Array.Empty<List<int>>(); // per group: its boxes without its silent positions

    /// <summary>What kind of box a box is, and what hangs below it: fixed by the chart's structure.</summary>
    [Flags]
    private enum BoxTraits
    {
        None = 0,
        TextList = 1 << 0, // in a text list (styles 5 and 18)
        Silent = 1 << 1, // a silent position
        Encloses = 1 << 2, // encloses a group below it (styles 19 and 33)
        Stacked = 1 << 3, // drawn as a stacked box
        OverTextLists = 1 << 4, // has groups below, every one a text list (style 5)
        OverMirroredLists = 1 << 8, // has groups below, every one a mirrored text list (style 18)
        OverOnlyStacks = 1 << 5, // has groups below, every one a stack with a frame of its own
        OverColumnLine = 1 << 6, // has a column (style 2) below
        OverLoneLeaf = 1 << 7, // its only group is a column or text list (style 2 or 5) of one childless box
        OverColumn = 1 << 9, // over a column or text list (style 2 or 5), directly or through rows of one box
        OverColumnKnown = 1 << 10, // whether OverColumn has been worked out
        Hidden = 1 << 11, // a hidden box (0x0051 offset 6), which isn't drawn
    }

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

    // Per box, how far below its laid-out frame the program draws it; null when no box's is (most charts).
    private (int Top, int Bottom)[]? _drawn;

    /// <summary>
    /// A box as the program draws it: its frame lower than <see cref="Boxes"/> lays it out by the room under rows of
    /// empty fields, which the program's placing of the lines counts and its measure doesn't. Its fill, border, lines
    /// inside, the lines below its frame, the stem from it and a connector's end follow this frame
    /// (docs/rendering/drawing.md#lines-inside-boxes).
    /// </summary>
    public BoxPlacement DrawnBox(int box) => _drawn is { } drawn ? Boxes[box].Lowered(drawn[box].Top, drawn[box].Bottom) : Boxes[box];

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

    /// <summary>The lines inside boxes, in box order (docs/rendering/drawing.md#lines-inside-boxes).</summary>
    public BoxRule[] Rules { get; private set; } = Array.Empty<BoxRule>();

    private ChartLayout(Chart chart, FontCatalog fonts, int pageWidth, int pageHeight, int anchorY)
    {
        _anchorY = anchorY;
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

        if (chart == null)
        {
            throw new ArgumentNullException(nameof(chart));
        }

        if (fonts == null)
        {
            throw new ArgumentNullException(nameof(fonts));
        }

        // A chart from another edition that was centred down the page keeps the anchor the program saved when it
        // centred the chart as it was before converting it (docs/format/versions.md#opening-a-chart-from-another-edition).
        int anchorY = chart.Unconverted is { } unconverted
            ? Compute(unconverted, fonts, pageWidth, pageHeight).CentredAnchorY
            : (int)chart.PageSetup.AnchorY;
        var layout = new ChartLayout(chart, fonts, pageWidth, pageHeight, anchorY);
        layout.Run();

        // The title wraps to the width of the pages the chart is printed on, which the layout settles only after
        // placing the chart down the page below the title: when wrapping changes its line count, lay out again.
        int lines = layout.TitleLines().Count;
        if (lines != layout.TitleLineCount())
        {
            layout = new ChartLayout(chart, fonts, pageWidth, pageHeight, anchorY) { _titleLineCount = lines };
            layout.Run();
        }

        return layout;
    }

    private void Run()
    {
        _work = Workspace.Rent();
        try
        {
            Place();
            TitleLines(); // wrapped now, while the workspace's font sizes are at hand, for Compute to check
        }
        finally
        {
            _work.Return();
            _work = null!;
        }
    }

    private void Place()
    {
        // The working arrays are the workspace's, zeroed: nothing reads them once the layout has run.
        int n = _chart.Boxes.Length, groups = _chart.Groups.Length;
        _level = _work.Ints(n);
        _width = _work.Ints(n);
        _height = _work.Ints(n);
        _centre = _work.Ints(n);
        _top = _work.Ints(n);
        _firstLine = _work.Ints(n);
        _aboveFrame = _work.Ints(n);
        _belowFrame = _work.Ints(n);
        _drawnTop = _work.Ints(n);
        _drawnBottom = _work.Ints(n);
        _textBelow = _work.Ints(n);
        _runBottom = _work.Ints(n);
        _shapeInset = _work.Ints(n);
        _naturalShapeInset = _work.Ints(n);
        _textWrap = _work.Ints(n);
        _divider = _work.Ints(n);
        _ownBottom = _work.Ints(n);
        _dividerReach = _work.Ints(n);
        _dividerFrame = _work.Ints(n);
        _listTop = _work.Ints(n);
        _enclosedWidth = _work.Ints(n);
        _firstWidth = _work.Ints(n);
        _firstShared = _work.Ints(n);
        _enclosureWidth = _work.Ints(n);
        for (int b = 0; b < n; b++)
        {
            _divider[b] = int.MinValue;
        }

        Prepare();
        _joining = _work.Ints(groups);
        _rowLines = _work.RowLines(groups);
        _frameTop = _work.Ints(groups);
        _secondLine = _work.Ints(groups);
        _frameBottom = _work.Ints(groups);
        Boxes = new BoxPlacement[n];
        if (_chart.RootGroup < 0)
        {
            return;
        }

        int levels = AssignLevels(_chart.RootGroup, 0) + 1;
        MeasureBoxes(levels);

        // Vertically first: the arrangements stack rows by their subtrees' heights, which packing then needs.
        PlaceVertically();
        _lineX = _work.Ints(groups);
        _reachLeft = _work.Ints(groups);
        _hungReach = _work.Ints(groups);
        _reachLeft.AsSpan().Fill(int.MinValue);
        _reachRight = _work.Ints(groups);
        _reachRight.AsSpan().Fill(int.MinValue);
        _lineX2 = _work.Ints(groups);
        _frameLeft = _work.Ints(groups);
        _frameRight = _work.Ints(groups);
        _ownPush = _work.Ints(n);
        _belowLeft = _work.Ints(n);
        _belowRight = _work.Ints(n);
        _belowOutlineLeft = _work.Ints(n);
        _belowOutlineRight = _work.Ints(n);
        _belowPoint = _work.Ints(n);
        var chartShape = PlaceGroup(_chart.RootGroup, -1);
        foreach (int box in BoxesOf(_chart.RootGroup))
        {
            ResolveCentres(box);
        }

        if (_levelFloor == null && EnclosedLevelFloors(levels) is int[] floors)
        {
            // The program measures its boxes again once an enclosed stack has widened a box that gives its width to
            // the levels above, and lays the chart out again (docs/rendering/box-size.md#stacked-boxes).
            _levelFloor = floors;
            _keptShared = (int[])_firstShared.Clone();
            _floorLevels = 0;
            for (int level = 0; level < floors.Length; level++)
            {
                _floorLevels = floors[level] > 0 ? level + 1 : _floorLevels;
            }

            _work.Return();
            _work = Workspace.Rent();
            Place();
            return;
        }

        int shift = CentreOnPage(chartShape);
        _work.Release(chartShape);
        _rootStem += shift;

        _drawn = null;
        for (int b = 0; b < n; b++)
        {
            int left = _centre[b] - _width[b] / 2;
            var (el, et, er, eb) = BoxExtent(b);
            int dividerLeft = 0, dividerRight = 0;
            if (_divider[b] != int.MinValue)
            {
                // The program's frame for the group is its own width and W, or the enclosure's, whichever is wider;
                // the divider runs across it from W − k inside its left, k being how far the boxes' subtrees reach,
                // to W inside its right, each end out to the middle of the border's innermost line
                // (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
                var (outer, _, inner) = BorderWidths(_chart.Boxes[b].Border.Style);
                int k = _dividerReach[b], whole = WholeWidth(b), line = inner > 0 ? inner : outer;
                int frame = _dividerFrame[b];
                int origin = _centre[b] - FloorHalf(frame - k);
                dividerLeft = origin + whole - k - line / 2;
                dividerRight = origin + frame - whole + line - line / 2;
            }

            // A box with lines outside its template's markers is framed round the lines between them only
            // (docs/rendering/text.md#lines-outside-the-markers).
            int top = _top[b] + _aboveFrame[b], bottom = _top[b] + _height[b] - _belowFrame[b];
            Boxes[b] = new BoxPlacement(left, top, left + _width[b], bottom,
                left - el, top - et, left + _width[b] + er, bottom + eb, _divider[b], _ownBottom[b],
                dividerLeft, dividerRight);
            if (_drawnTop[b] != 0 || _drawnBottom[b] != 0)
            {
                _drawn ??= new (int, int)[n];
                _drawn[b] = (_drawnTop[b], _drawnBottom[b]);
            }
        }

        Lines = ConnectLines();
        Frames = PlaceFrames();
        Connectors = PlaceConnectors();
        Texts = PlaceTexts();
    }

    /// <summary>
    /// Works out what the chart fixes about each box and group, which the layout asks for again and again: the kind
    /// of box, its border's widths, its outline and reach (docs/rendering/reach.md), and each group's arrangement,
    /// pen and placed boxes.
    /// </summary>
    private void Prepare()
    {
        int n = _chart.Boxes.Length, groups = _chart.Groups.Length;
        _arrangement = _work.Ints(groups);
        _pen = _work.Ints(groups);
        for (int g = 0; g < groups; g++)
        {
            var group = _chart.Groups[g];
            _arrangement[g] = (int)ArrangementOfStyle(group.LaidOutStyle, group.Boxes.Count);
            _pen[g] = Math.Max(1, new GroupPens(_chart, group).Thickness);
        }

        FindStemSides();

        _traits = _work.Traits(n);
        _outer = _work.Ints(n);
        _whole = _work.Ints(n);
        _extent = _work.Extents(n);
        _reach = _work.Reaches(n);
        _mixedOuter = false;
        for (int b = 0; b < n; b++)
        {
            var box = _chart.Boxes[b];
            var below = box.ChildGroups;
            int style = StyleOf(box.Group);
            var traits = BoxTraits.None;
            bool onlyTextLists = below.Count > 0, onlyMirrored = below.Count > 0, onlyStacks = below.Count > 0;
            foreach (int g in below)
            {
                int belowStyle = StyleOf(g);
                bool enclosed = IsEnclosed(g);
                traits |= enclosed ? BoxTraits.Encloses : 0;
                traits |= belowStyle == 2 ? BoxTraits.OverColumnLine : 0;
                onlyTextLists &= belowStyle == 5;
                onlyMirrored &= belowStyle == 18;
                onlyStacks &= ArrangementOf(g) == Arrangement.Stack && !enclosed;
            }

            if (below.Count == 1 && IsPlainColumn(below[0]) && BoxesOf(below[0]).Count == 1
                && _chart.Boxes[BoxesOf(below[0])[0]].ChildGroups.Count == 0)
            {
                traits |= BoxTraits.OverLoneLeaf;
            }

            // A text list's or stack's box enclosing a group is laid out and drawn as an ordinary box
            // (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
            bool encloses = (traits & BoxTraits.Encloses) != 0;
            bool textList = IsTextListStyle(style) && !encloses, silent = box.Type == BoxRecord.BoxType.SilentPosition;
            bool stacked = IsStackStyle(style) && !encloses;
            traits |= (textList ? BoxTraits.TextList : 0) | (silent ? BoxTraits.Silent : 0) | (stacked ? BoxTraits.Stacked : 0)
                | (onlyTextLists ? BoxTraits.OverTextLists : 0) | (onlyMirrored ? BoxTraits.OverMirroredLists : 0)
                | (onlyStacks ? BoxTraits.OverOnlyStacks : 0)
                | (box.Record.IsHidden && !silent ? BoxTraits.Hidden : 0);
            _traits[b] = traits;

            // A text list's box draws no border and is placed as if it had the default one, 2
            // (docs/rendering/lists-and-stacks.md#place).
            var (outer, gap, inner) = BorderWidths(box.Border.Style);
            int o = _outer[b] = textList ? DefaultOuter : outer;
            _whole[b] = textList ? DefaultOuter : outer + gap + inner;
            _mixedOuter |= b > 0 && o != _outer[0];
            var extent = _extent[b] = textList || stacked || silent ? (0, 0, 0, 0) : Extent(box.Border);
            if (stacked)
            {
                // A stacked box counts as its rectangle shrunk by its border's outer width: by half of it (rounded down)
                // on its left and top and the rest on its right and bottom (docs/rendering/lists-and-stacks.md#the-boxes).
                _reach[b] = (-SmallerHalf(o), -SmallerHalf(o), -LargerHalf(o), -LargerHalf(o));
                continue;
            }

            // A box reaches the larger half of its border's outer width beyond its rectangle on every side, though its
            // outline is drawn the smaller half beyond the right and bottom: one more for a hairline (docs/rendering/reach.md).
            var (sl, st, sr, sb) = textList || silent ? (0, 0, 0, 0) : ShadowOf(b);
            _reach[b] = (extent.Left + sl, extent.Top + st, extent.Left + sr, extent.Top + sb);
        }

        _placed = _work.PlacedBoxes(groups);
        for (int g = 0; g < groups; g++)
        {
            var boxes = BoxesOf(g);
            List<int>? placed = null;
            // An ordinary group's silent positions (OrgPlus 4's, docs/format/records/0x0041-group.md) stand in it
            // as its boxes do (docs/rendering/rows.md#silent-positions).
            for (int i = 0; i < boxes.Count && _chart.Groups[g].IsAssistant; i++)
            {
                if (IsSilent(boxes[i]) && placed == null)
                {
                    placed = boxes.GetRange(0, i);
                }
                else if (!IsSilent(boxes[i]))
                {
                    placed?.Add(boxes[i]);
                }
            }

            _placed[g] = placed ?? boxes;
        }
    }

    /// <summary>
    /// Whether a box gives its width to the levels it shares with: one that shares widths, unless it encloses a group
    /// in a text list, which keeps its width to itself as the list's other boxes do (docs/rendering/box-size.md#stacked-boxes).
    /// </summary>
    private bool GivesWidth(int box) =>
        _chart.Boxes[box].Record.SharesWidth && !(Encloses(box) && IsTextListStyle(StyleOf(GroupOf(box))));

    /// <summary>
    /// The level a box gives its width to: its own, or, for a box enclosing a group (styles 19 and 33), the top level,
    /// so that it widens the top level but neither its own nor those between (docs/rendering/box-size.md#stacked-boxes).
    /// </summary>
    private int GivesTo(int box) =>
        Encloses(box) ? 0 : _level[box];

    /// <summary>
    /// The widths enclosed stacks give the levels above, where they would widen a box that shares its level's width,
    /// or null. A box enclosing a group that is itself a stack's box (styles 6, 7, 9, 19, 28 and 33) gives the width
    /// its stack widened it to every level above it but the top; to the top as well when a box within its enclosure
    /// is such a box too, enclosing a box with groups below it (docs/rendering/box-size.md#stacked-boxes).
    /// </summary>
    private int[]? EnclosedLevelFloors(int levels)
    {
        int[]? floor = null;
        for (int e = 0; e < _chart.Boxes.Length; e++)
        {
            if (_level[e] < 1 || _level[e] >= levels || !GivesEnclosedWidth(e))
            {
                continue;
            }

            // It gives the width it was first measured at, before its boxes shared theirs (docs/rendering/box-size.md#stacked-boxes).
            int given = _firstWidth[e] > 0 ? _firstWidth[e] : _width[e];
            for (int level = EnclosesSuch(e, given) ? 0 : 1; level < _level[e]; level++)
            {
                floor ??= new int[levels];
                floor[level] = Math.Max(floor[level], given);
            }
        }

        for (int b = 0; floor != null && b < _chart.Boxes.Length; b++)
        {
            if (_chart.Boxes[b].Record.SharesWidth && !Encloses(b) && !IsTextList(b) && !IsSilent(b)
                && _level[b] >= 0 && _level[b] < levels && _width[b] < floor[_level[b]])
            {
                return floor;
            }
        }

        return null;
    }

    /// <summary>Whether a box encloses a group and is itself a stack's box.</summary>
    private bool GivesEnclosedWidth(int box) => Encloses(box) && IsStackStyle(StyleOf(GroupOf(box)));

    /// <summary>
    /// Whether any box within the groups a box encloses, at any depth, is a stack's box enclosing a group with a box
    /// that has groups below it, and narrower than the given width.
    /// </summary>
    private bool EnclosesSuch(int box, int width)
    {
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            foreach (int c in BoxesOf(g))
            {
                if (GivesEnclosedWidth(c) && EnclosesParent(c) && _width[c] < width && _enclosedWidth[c] >= _width[c] || EnclosesSuch(c, width))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>Whether a box encloses a group with a box that has groups below it.</summary>
    private bool EnclosesParent(int box)
    {
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            foreach (int c in BoxesOf(g))
            {
                if (HasGroups(c))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private int AssignLevels(int group, int level)
    {
        int deepest = level;
        // The groups below the boxes of a group that allows silent positions anywhere are at its level, and so are
        // those below the silent position ending a group of assistants (docs/rendering/box-size.md#silent-positions).
        var record = _chart.Groups[group];
        foreach (int b in BoxesOf(group))
        {
            _level[b] = level;
            int step = record.AllowsSilentPositionAnywhere || IsSilent(b) && record.IsAssistant ? 0 : 1;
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
        int[] naturalWidth = _work.Ints(n), naturalHeight = _work.Ints(n), unwidened = _work.Ints(n), given = _work.Ints(n);
        for (int b = 0; b < n; b++)
        {
            if (Encloses(b))
            {
                // An enclosing box gives the levels above it the width it would have as an ordinary box, every line
                // shown and those outside its markers outside its frame (docs/rendering/text.md#lines-outside-the-markers).
                _asOrdinary = true;
                Measure(b, out given[b], out _);
                _asOrdinary = false;
            }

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

            if (!Encloses(b))
            {
                given[b] = naturalWidth[b];
            }
        }

        int[] sharedWidth = _work.Ints(levels), sharedHeight = _work.Ints(levels), widthBelow = _work.Ints(levels);
        var subtree = _work.Subtree;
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
            for (int k = 0, count = deep ? n : subtree.Count; k < count; k++)
            {
                int c = deep ? k : subtree[k];
                if (c != b && !IsTextList(c) && !IsSilent(c) && _level[c] >= _level[b] && _level[c] < levels && GivesWidth(c))
                {
                    widest = Math.Max(widest, given[c]);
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

            if (GivesWidth(b))
            {
                sharedWidth[GivesTo(b)] = Math.Max(sharedWidth[GivesTo(b)], given[b]);
            }

            if (SharesLevelHeight(b) && !HasWrapping(b))
            {
                sharedHeight[_level[b]] = Math.Max(sharedHeight[_level[b]], naturalHeight[b] - OutsideFrame(b));
            }
        }

        foreach (int top in BoxesOf(_chart.RootGroup))
        {
            subtree.Clear();
            CollectSubtree(top, subtree);
            if (!deep)
            {
                // Each tree gives its widths in turn (a deep chart's were all given above). A text list's boxes keep
                // their own size; a silent position has none.
                foreach (int b in subtree)
                {
                    if (!IsTextList(b) && !IsSilent(b) && GivesWidth(b))
                    {
                        sharedWidth[GivesTo(b)] = Math.Max(sharedWidth[GivesTo(b)], given[b]);
                    }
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
                _width[b] = record.SharesWidth && !Encloses(b) ? widthBelow[_level[b]] : naturalWidth[b];
                if (_levelFloor != null && record.SharesWidth && !Encloses(b))
                {
                    _width[b] = Math.Max(_width[b], _levelFloor[_level[b]]);
                }

                if (_keptShared != null && _level[b] >= _floorLevels)
                {
                    // Below the levels it measures again, a box keeps the width its stack gave it in the first pass
                    // (docs/rendering/box-size.md#stacked-boxes).
                    _width[b] = Math.Max(_width[b], _keptShared[b]);
                }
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
                    // Boxes share their frames' height; the lines outside a frame come above and below it
                    // (docs/rendering/text.md#lines-outside-the-markers).
                    sharedHeight[_level[b]] = Math.Max(sharedHeight[_level[b]], naturalHeight[b] - OutsideFrame(b));
                }
            }

            foreach (int b in subtree)
            {
                var record = _chart.Boxes[b].Record;
                if (IsSilent(b) || IsTextList(b))
                {
                    continue;
                }

                _height[b] = SharesLevelHeight(b) ? sharedHeight[_level[b]] + OutsideFrame(b) : naturalHeight[b];
                if (!record.SharesWidth && !record.SharesHeight)
                {
                    var stored = _chart.Boxes[b].Layout ?? _chart.DefaultLayout;
                    _height[b] = Math.Max(_height[b], (int)stored.BoxHeight + OutsideFrame(b));
                }
            }
        }
    }

    /// <summary>How much of a box's height its lines outside its frame take (docs/rendering/text.md#lines-outside-the-markers).</summary>
    private int OutsideFrame(int b) => _aboveFrame[b] + _belowFrame[b];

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
        foreach (int child in BoxesOf(g))
        {
            CollectSubtree(child, into);
        }

        foreach (int below in _chart.Groups[g].CoManagerChildren)
        {
            CollectGroup(below, into);
        }
    }

    /// <summary>A template's inset.</summary>
    private static int Inset(BoxTemplateRecord template, int side) => template.Margins[side];

    /// <summary>Whether a box is in a text list (styles 5 and 18): drawn as text alone, without an outline (docs/rendering/lists-and-stacks.md).</summary>
    private bool IsTextList(int box) => (_traits[box] & BoxTraits.TextList) != 0;

    /// <summary>Whether a style draws its boxes as text alone: a text list (5), or the Org Plus mirrored one (18).</summary>
    internal static bool IsTextListStyle(int style) => style is 5 or 18;

    /// <summary>
    /// Whether a box is drawn as a stacked box, a fill and text without a border or top and bottom insets: one in a
    /// stack (6, 7, 9, 28) or an enclosed stack (19, 33), unless it encloses a group itself, when it is drawn and
    /// spaced as any other box (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
    /// </summary>
    private bool IsStacked(int box) => (_traits[box] & BoxTraits.Stacked) != 0;

    /// <summary>Whether a box encloses a group below it (styles 19 and 33) (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).</summary>
    private bool Encloses(int box) => (_traits[box] & BoxTraits.Encloses) != 0;

    /// <summary>
    /// A box's shape: a box enclosing a group is a rectangle whatever its border says
    /// (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
    /// </summary>
    private BorderRecord.BoxShape ShapeOf(int box) =>
        Encloses(box) ? BorderRecord.BoxShape.Rectangle : _chart.Boxes[box].Border.Shape;

    /// <summary>Whether a group's boxes are stacked: a stack (6), or the Org Plus style 19 that its parent's box encloses.</summary>
    internal static bool IsStackStyle(int style) => style is 6 or 7 or 9 or 19 or 28 or 33;

    /// <summary>
    /// Whether a group is a plain stack: style 6, or a top-level style 19 group, which the program lays out and draws
    /// exactly as style 6 (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19).
    /// </summary>
    private bool IsPlainStack(int group) => StyleOf(group) == 6 || StyleOf(group) == 19 && !IsEnclosed(group);

    /// <summary>
    /// Whether a box shares its level's height: not a stacked box, nor one that encloses a group, which keeps its own
    /// height and gives it to no other (docs/rendering/box-size.md#stacked-boxes).
    /// </summary>
    private bool SharesLevelHeight(int box) =>
        (_traits[box] & (BoxTraits.Stacked | BoxTraits.Encloses)) == 0 && _chart.Boxes[box].Record.SharesHeight;

    /// <summary>
    /// Whether a group is enclosed by its parent's box (styles 19 and 33): not at the top, nor below co-managers, which
    /// have no box of their own to enclose it, so it is a plain stack (docs/rendering/assistants-and-co-managers.md#the-groups-below).
    /// </summary>
    private bool IsEnclosed(int group) => StyleOf(group) is 19 or 33 && ParentOf(group) >= 0 && !BelowCoManagers(group);

    /// <summary>A group's layout style (docs/format/layout-styles.md).</summary>
    private int StyleOf(int group) => _chart.Groups[group].LaidOutStyle;

    /// <summary>A group's parent box, or −1 at the top.</summary>
    private int ParentOf(int group) => _chart.Groups[group].ParentBox;

    /// <summary>A group's boxes, silent positions too (<see cref="Placed"/> leaves them out).</summary>
    private List<int> BoxesOf(int group) => _chart.Groups[group].Boxes;

    /// <summary>The group a box is in.</summary>
    private int GroupOf(int box) => _chart.Boxes[box].Group;

    /// <summary>Whether a box has groups below it.</summary>
    private bool HasGroups(int box) => _chart.Boxes[box].ChildGroups.Count > 0;

    /// <summary>
    /// The room a box's shadow reserves on each side (<see cref="ShadowRoom(ShadowRecord?)"/>): none for a box with no
    /// border, whose shadow isn't drawn (docs/rendering/reach.md#the-room-a-shadow-reserves).
    /// </summary>
    private (int Left, int Top, int Right, int Bottom) ShadowOf(int box) =>
        _chart.Boxes[box].Border.Style == BorderRecord.BorderStyle.None ? default : ShadowRoom(_chart.Boxes[box].Shadow);

    /// <summary>The horizontal gap between boxes, <c>0x0054</c>.</summary>
    /// <summary>
    /// A group's spacing, <c>0x0054</c> offsets 10–16: that of the last of its boxes with a record of its own, else the
    /// canvas default (docs/format/records/0x0054-box-layout.md#a-boxs-record-sets-its-groups-spacing).
    /// </summary>
    private BoxLayoutRecord SpacingOf(int group) => _chart.Groups[group].Spacing ?? _chart.DefaultLayout;

    /// <summary>The horizontal gap between a group's boxes, <c>0x0054</c> offset 14.</summary>
    private int GapOf(int group) => SpacingOf(group).HorizontalGap;

    /// <summary>Whether a box is a silent position: where an assistants' group's parent's other groups hang from.</summary>
    private bool IsSilent(int box) => (_traits[box] & BoxTraits.Silent) != 0;

    /// <summary>
    /// Whether a box is hidden (0x0051 offset 6): it keeps its place but isn't drawn, and lines meet it at its border's
    /// outside, as though it had no border (docs/rendering/drawing.md#hidden-boxes).
    /// </summary>
    private bool IsHidden(int box) => (_traits[box] & BoxTraits.Hidden) != 0;

    /// <summary>
    /// How much further out than a drawn box's outline lines meet a hidden box: ⌊o/2⌋ above and left, ⌈o/2⌉ below and
    /// right, o its border's outer width; 0 for any other box (docs/rendering/drawing.md#hidden-boxes).
    /// </summary>
    private (int Left, int Top, int Right, int Bottom) HiddenRoom(int box)
    {
        if (!IsHidden(box))
        {
            return default;
        }

        int o = IsTextList(box) ? OwnOuter(box) : Outer(box); // a text list's box by its own border
        return (SmallerHalf(o), SmallerHalf(o), LargerHalf(o), LargerHalf(o));
    }

    /// <summary>
    /// Whether a box is a silent position in an ordinary group, as OrgPlus 4 writes them, which stands in its row as
    /// a box does (docs/rendering/rows.md#silent-positions).
    /// </summary>
    private bool StandsInRow(int box) => IsSilent(box) && !_chart.Groups[GroupOf(box)].IsAssistant;

    private Workspace _work = null!; // while the layout runs
    private int[]? _levelFloor; // the widths enclosed stacks gave each level, when the layout runs again
    private List<List<ChartField>> _lines => _work.TextLines;
    private int _lineCount;

    /// <summary>The width wrapping fields are broken to, or −1 while measuring boxes' natural widths.</summary>
    private int _wrapWidth = -1;
    private bool _asOrdinary; // measuring an enclosing box as an ordinary box, for the width it gives the levels above

    /// <summary>Each line's extra natural width beyond its text: 1 when it holds a wrapping field's last word.</summary>
    private List<int> _lineExtras => _work.TextLineExtras;

    /// <summary>
    /// Each line's label width, for a labelled field alone on its line: its text is aligned in the room after the
    /// label, on each line it wraps to (docs/rendering/text.md#field-labels).
    /// </summary>
    private List<int> _lineIndents => _work.TextLineIndents;

    /// <summary>Each line's section of the template, between the markers or before or after them.</summary>
    private List<int> _lineSections => _work.TextLineSections;

    /// <summary>The lines inside the box, and the room below each line for one (docs/rendering/drawing.md#lines-inside-boxes).</summary>
    private List<(int Line, int Field, bool Full, int TemplateLine)> _rules => _work.TextRules;

    /// <summary>
    /// The template lines that start and end the frame: the first marker's, or the first; and the last with a field
    /// before the second marker, or overall.
    /// </summary>
    private ref int _frameFirstTemplateLine => ref _work.FrameTemplateLines.First;

    /// <inheritdoc cref="_frameFirstTemplateLine"/>
    private ref int _frameLastTemplateLine => ref _work.FrameTemplateLines.Last;

    /// <inheritdoc cref="_rules"/>
    private List<int> _lineBelow => _work.TextLineBelow;

    /// <summary>The room below line <paramref name="k"/> for a line inside the box under it: none in a box without one.</summary>
    private int Below(int k) => k < _lineBelow.Count ? _lineBelow[k] : 0;

    /// <summary>
    /// For a box drawn with lines outside its template's markers, the line each marker (04, 05) is in or comes
    /// before, or −1 without it (docs/rendering/text.md#lines-outside-the-markers).
    /// </summary>
    private int _firstMark = -1, _secondMark = -1, _secondTemplateLine = -1, _textBelowMarks;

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
    /// <summary>Whether the first template line a box shows has no text, so takes no line.</summary>
    private bool FirstTemplateLineEmpty()
    {
        var texts = _work.TemplateLineTexts;
        int first = Math.Max(0, _frameFirstTemplateLine);
        return first < texts.Count && texts[first] < 0;
    }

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

        // A text list, a stacked box and a box enclosing a group show only the lines between the markers
        // (docs/format/records/0x0023-box-template.md#the-two-markers).
        bool textList = !_asOrdinary && (IsTextList(b) || IsStacked(b) || Encloses(b));
        var instructions = template.Instructions;
        _firstMark = _secondMark = _secondTemplateLine = -1;
        _textBelowMarks = 0;
        _rules.Clear();
        var empty = _work.TextEmptyFields; // the line's empty fields not yet placed on it
        empty.Clear();
        _work.TemplateLineFields.Clear();
        _work.TemplateLineTexts.Clear();
        _frameFirstTemplateLine = 0;
        _frameLastTemplateLine = -1;
        int firstMarkLine = -1, secondMarkLine = -1; // the template lines the markers are on
        bool placed = false; // whether the last field instruction placed a field
        int templateLine = 0;
        bool hasFirst = false;
        for (int i = 0; i < instructions.Count; i++)
        {
            hasFirst |= instructions[i].Opcode == BoxTemplateRecord.Opcode.MarkerA;
        }

        // A text list shows from the first marker. A line outside the markers wraps across the box's rectangle,
        // less 1, rather than within its insets (docs/rendering/text.md#lines-outside-the-markers).
        bool shown = !(textList && hasFirst), seenFirst = false, seenSecond = false, lineStart = true;

        var insets = InsetTemplate(b);
        int outsideWrap = (insets != null ? Inset(insets, 1) + Inset(insets, 3) : 16) + 2 * _naturalShapeInset[b] - 1;
        int lineWrap = _wrapWidth, lineFrom = 0;
        var line = NextLine();
        for (int i = 0; i <= instructions.Count; i++)
        {
            lineFrom = lineStart ? i : lineFrom;
            for (int j = i; textList && lineStart && j < instructions.Count && instructions[j].Opcode != BoxTemplateRecord.Opcode.EndOfLine; j++)
            {
                // A text list shows the whole template line the first marker is in, fields before it too (0x42A5D6's
                // frame starts at the marker's line), but nothing once past the second's, before the first or not.
                shown |= instructions[j].Opcode == BoxTemplateRecord.Opcode.MarkerA && secondMarkLine < 0;
            }

            if (lineStart && !textList && _wrapWidth >= 0)
            {
                for (int j = i; j < instructions.Count && instructions[j].Opcode != BoxTemplateRecord.Opcode.EndOfLine; j++)
                {
                    seenFirst |= instructions[j].Opcode == BoxTemplateRecord.Opcode.MarkerA;
                    seenSecond |= instructions[j].Opcode == BoxTemplateRecord.Opcode.MarkerB;
                }

                lineWrap = seenSecond || hasFirst && !seenFirst ? _wrapWidth + outsideWrap : _wrapWidth;
            }

            bool end = i == instructions.Count || instructions[i].Opcode == BoxTemplateRecord.Opcode.EndOfLine;
            lineStart = end;
            if (!end)
            {
                var instruction = instructions[i];
                if (textList && instruction.Opcode == BoxTemplateRecord.Opcode.MarkerA)
                {
                    // Shown from the start of its template line (below).
                }
                else if (textList && instruction.Opcode == BoxTemplateRecord.Opcode.MarkerB)
                {
                    secondMarkLine = secondMarkLine < 0 ? templateLine : secondMarkLine;
                    _frameLastTemplateLine = Math.Min(_frameLastTemplateLine, templateLine - 1);
                    shown = false;
                    line.Clear();
                    empty.Clear();
                    for (int r = _rules.Count - 1; r >= 0 && _rules[r].Line == _lineCount; r--)
                    {
                        _rules.RemoveAt(r); // the line's lines inside the box go with it
                    }
                }
                else if (instruction.Opcode == BoxTemplateRecord.Opcode.MarkerA && _firstMark < 0)
                {
                    _firstMark = _lineCount; // a marker takes the whole line it is in
                }
                else if (instruction.Opcode == BoxTemplateRecord.Opcode.MarkerB && _secondMark < 0)
                {
                    _secondMark = _lineCount;
                    _secondTemplateLine = secondMarkLine = templateLine;
                    if (firstMarkLine >= 0)
                    {
                        // The frame ends before the second marker's template line, even when a field stands before it
                        // on that line (the template walk at 0x49470F).
                        _frameLastTemplateLine = Math.Min(_frameLastTemplateLine, templateLine - 1);
                    }
                }

                if (shown && placed && (instruction.Opcode == BoxTemplateRecord.Opcode.VerticalLine
                    || instruction.Opcode == BoxTemplateRecord.Opcode.HorizontalLine))
                {
                    // A line inside the box after the field just placed, or under its line
                    // (docs/rendering/drawing.md#lines-inside-boxes).
                    // One under a line lies under the field before it, kept as −1 − its place on the line: under an
                    // empty one, along the line's top (int.MinValue).
                    _rules.Add((_lineCount, instruction.Opcode == BoxTemplateRecord.Opcode.VerticalLine ? FieldsOn(line) + empty.Count - 1
                        : empty.Count > 0 ? int.MinValue : -FieldsOn(line),
                        instruction.Operand == 0, templateLine));
                }

                bool hidden = i + 1 < instructions.Count && instruction.Opcode == BoxTemplateRecord.Opcode.Field
                    && instructions[i + 1].Opcode == BoxTemplateRecord.Opcode.HideField;
                if (instruction.Opcode == BoxTemplateRecord.Opcode.Field)
                {
                    placed = false;
                    if (secondMarkLine < 0 || secondMarkLine < firstMarkLine)
                    {
                        _frameLastTemplateLine = templateLine;
                    }
                }

                if (instruction.Opcode == BoxTemplateRecord.Opcode.MarkerA && firstMarkLine < 0)
                {
                    firstMarkLine = _frameFirstTemplateLine = templateLine;
                }

                var field = default(ChartField);
                bool has = shown && instruction.Opcode == BoxTemplateRecord.Opcode.Field && !hidden
                    && TryGetField(b, instruction.Operand, out field) && (field.Text.Length > 0 || field.Style.Wrap || Labelled(field));
                if (shown && instruction.Opcode == BoxTemplateRecord.Opcode.Field && !hidden && !has)
                {
                    // An empty field still takes its share of the line, but no height
                    // (docs/rendering/text.md#several-fields-on-a-line): held back until the line turns out to need it.
                    empty.Add(instruction.Operand);
                    placed = true;
                }
                else if (has)
                {
                    placed = true;
                    AddEmpty(line);
                    int label = 0;
                    if (Labelled(field))
                    {
                        // The label first, at the line's start; the text in the room after it
                        // (docs/rendering/text.md#field-labels).
                        var piece = LabelPiece(field);
                        line.Add(piece);
                        label = LabelWidth(piece);
                        _lineIndents[_lineCount] = label;
                    }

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
                    else if (TemplateLineFields(instructions, lineFrom) > 1)
                    {
                        // On a line of several it is wrapped within its share, once the shares are known (WrapInShares).
                        line.Add(field);
                    }
                    else
                    {
                        // Broken between words to fit the box's text width; an empty field still takes a line.
                        var size = FontFor(field.Style);
                        var words = field.Text.Split(' ');
                        int w = 0;
                        string piece = NextPiece(size, words, ref w, lineWrap - label);
                        while (w < words.Length)
                        {
                            line.Add(new ChartField(field.Index, piece, field.Style));
                            _lineCount++;
                            line = NextLine();
                            _lineIndents[_lineCount] = label;
                            piece = NextPiece(size, words, ref w, lineWrap - label);
                        }

                        line.Add(new ChartField(field.Index, piece, field.Style));
                    }
                }

                continue;
            }

            if (_secondTemplateLine >= 0 && !IsBlank(line))
            {
                // Which template lines from the second marker's on show text, counting from it: even or odd
                // (docs/rendering/text.md#lines-outside-the-markers).
                _textBelowMarks |= (templateLine - _secondTemplateLine) % 2 == 0 ? 1 : 2;
            }

            templateLine++;
            _work.TemplateLineFields.Add(FieldsOn(line) + empty.Count);
            int texts = _lineCount;
            if (line.Count > 0 || empty.Count > 0 && RuledLine(_lineCount))
            {
                // A line of empty fields takes no room, but keeps its place for a line inside the box
                // (docs/rendering/drawing.md#lines-inside-boxes).
                AddEmpty(line);
                _lineCount++;
                line = NextLine();
            }

            _work.TemplateLineTexts.Add(_lineCount > texts ? _lineCount - 1 : -1);

            empty.Clear();
        }

        RoomOverwrites(instructions);

        // A line is before the markers, between them, or from the second on, whatever order they come in.
        for (int k = 0; k < _lineCount; k++)
        {
            _lineSections[k] = _secondMark >= 0 && k >= _secondMark ? 2 : k >= _firstMark ? 1 : 0;
        }

        FieldGaps();
        if (_wrapWidth >= 0)
        {
            WrapInShares(outsideWrap);
        }

        void AddEmpty(List<ChartField> to)
        {
            foreach (int index in empty)
            {
                to.Add(new ChartField(index, "", default));
            }

            empty.Clear();
        }

        List<ChartField> NextLine()
        {
            if (_lineCount == _lines.Count)
            {
                _lines.Add(new List<ChartField>());
                _lineExtras.Add(0);
                _lineIndents.Add(0);
                _lineSections.Add(1);
            }

            _lines[_lineCount].Clear();
            _lineExtras[_lineCount] = 0;
            _lineIndents[_lineCount] = 0;
            return _lines[_lineCount];
        }
    }

    /// <summary>
    /// The rooms under template lines that the program overwrites (docs/rendering/drawing.md#lines-inside-boxes). For
    /// each template line outside the frame, before the first marker's line or from the second's on, <c>0x42A5D6</c>
    /// sets a word of the line's first field to 1 and of the field after it to 0. Its 20-byte fields are followed by
    /// its 24-byte lines, so where the field after is past the last, the 0 (or for a line holding no field, the 1)
    /// lands in the lines; on a line's first word, its room.
    /// </summary>
    private void RoomOverwrites(IReadOnlyList<BoxTemplateRecord.Instruction> instructions)
    {
        var rooms = _work.TemplateLineRooms;
        rooms.Clear();
        int fields = 0, lines = 0, first = 0, second = -1;
        var firsts = _work.TextEmptyFields; // free here: each template line's first field
        firsts.Clear();
        firsts.Add(0);
        for (int i = 0; i < instructions.Count; i++) // indexed: a foreach would box the list's enumerator
        {
            switch (instructions[i].Opcode)
            {
                case BoxTemplateRecord.Opcode.Field:
                    fields++;
                    break;
                case BoxTemplateRecord.Opcode.MarkerA:
                    first = lines; // the last of each marker counts (0x4946FE, 0x49470C)
                    break;
                case BoxTemplateRecord.Opcode.MarkerB:
                    second = lines;
                    break;
                case BoxTemplateRecord.Opcode.EndOfLine:
                    lines++;
                    firsts.Add(fields);
                    break;
            }
        }

        for (int t = 0; t < lines; t++)
        {
            rooms.Add(-1);
        }

        int end = second >= 0 ? Math.Min(second, lines) : lines;
        for (int t = 0; t < lines; t++)
        {
            if (t < first || t >= end)
            {
                Overwrite(firsts[t], 1);
                Overwrite(firsts[t] + 1, 0);
            }
        }

        firsts.Clear();

        void Overwrite(int field, int value)
        {
            int at = (field - fields) * 20; // into the lines, from their start
            if (at >= 0 && at % 24 == 0 && at / 24 < lines)
            {
                rooms[at / 24] = value;
            }
        }
    }

    /// <summary>How many fields, not hidden, the template line from <paramref name="from"/> holds.</summary>
    private static int TemplateLineFields(IReadOnlyList<BoxTemplateRecord.Instruction> instructions, int from)
    {
        int fields = 0;
        for (int j = from; j < instructions.Count && instructions[j].Opcode != BoxTemplateRecord.Opcode.EndOfLine; j++)
        {
            fields += instructions[j].Opcode == BoxTemplateRecord.Opcode.Field
                && !(j + 1 < instructions.Count && instructions[j + 1].Opcode == BoxTemplateRecord.Opcode.HideField) ? 1 : 0;
        }

        return fields;
    }

    /// <summary>
    /// Wraps each wrapping field on a line of several within its own share of the line, between words, its lines kept
    /// in one field and separated by '\n' (docs/rendering/text.md#several-fields-on-a-line): the field is as tall as
    /// its lines, and the others on its line stand at the line's top.
    /// </summary>
    private void WrapInShares(int outsideWrap)
    {
        for (int k = 0; k < _lineCount; k++)
        {
            var line = _lines[k];
            for (int i = 0; i < line.Count; i++)
            {
                var field = line[i];
                if (!field.Style.Wrap || field.Text.Length == 0 || FieldShares(k, out _, out int fields, out int gaps) < 2)
                {
                    continue;
                }

                int width = (_lineSections[k] == 1 ? _wrapWidth : _wrapWidth + outsideWrap) - gaps;
                int share = width / fields - (i > 0 && line[i - 1].IsLabel ? LabelWidth(line[i - 1]) : 0);
                var size = FontFor(field.Style);
                var words = field.Text.Split(' ');
                int w = 0;
                string wrapped = "", piece = NextPiece(size, words, ref w, share);
                while (w < words.Length)
                {
                    wrapped += piece + "\n";
                    piece = NextPiece(size, words, ref w, share);
                }

                line[i] = new ChartField(field.Index, wrapped + piece, field.Style);
            }
        }
    }

    /// <summary>
    /// The next line of a wrapping field, from word <paramref name="w"/> on: as many words as fit
    /// <paramref name="width"/>, but always one, and an empty word does not start a line (docs/rendering/text.md).
    /// </summary>
    private static string NextPiece(FontSize size, string[] words, ref int w, int width)
    {
        string current = "";
        for (; w < words.Length; w++)
        {
            string tried = current.Length == 0 ? words[w] : current + " " + words[w];
            if (current.Length > 0 && size.TextWidth(tried) > width)
            {
                break;
            }

            current = tried;
        }

        return current;
    }

    /// <summary>The width of a field's text: of its widest line, when wrapped within its share.</summary>
    private static int TextWidth(FontSize size, string text)
    {
        if (text.IndexOf('\n') < 0)
        {
            return size.TextWidth(text);
        }

        int widest = 0;
        foreach (var part in text.Split('\n'))
        {
            widest = Math.Max(widest, size.TextWidth(part));
        }

        return widest;
    }

    /// <summary>How many lines a field's text takes: more than one when wrapped within its share.</summary>
    private static int TextLines(string text)
    {
        int lines = 1;
        for (int at = text.IndexOf('\n'); at >= 0; at = text.IndexOf('\n', at + 1))
        {
            lines++;
        }

        return lines;
    }

    /// <summary>
    /// The gap after each field of the lines <see cref="TemplateLines"/> gathered (the program's <c>0x42A5D6</c>): 1 after
    /// a field with another after it on its line, else 0; but on a line outside the markers, 1 after its first field
    /// and 0 after its second (docs/rendering/text.md#several-fields-on-a-line). A line continuing a wrapped field
    /// shares that field.
    /// </summary>
    private void FieldGaps()
    {
        var gaps = _work.TextFieldGaps;
        var firsts = _work.TextLineFirstFields;
        gaps.Clear();
        firsts.Clear();
        for (int k = 0; k < _lineCount; k++)
        {
            var line = _lines[k];
            bool continues = k > 0 && line[0].Index == _lines[k - 1][_lines[k - 1].Count - 1].Index;
            firsts.Add(continues ? gaps.Count - 1 : gaps.Count);
            for (int i = 0; i < line.Count; i++)
            {
                if (i == 0 ? !continues : line[i].Index != line[i - 1].Index)
                {
                    if (i > 0)
                    {
                        gaps[gaps.Count - 1] = 1;
                    }

                    gaps.Add(0);
                }
            }

            if (_lineSections[k] != 1 && !continues)
            {
                int first = firsts[k];
                gaps[first] = 1;
                if (first + 1 < gaps.Count)
                {
                    gaps[first + 1] = 0;
                }
            }
        }

        RuleRoom();
    }

    /// <summary>
    /// The room the lines inside a box take (docs/rendering/drawing.md#lines-inside-boxes): a line after a field is
    /// drawn only when the frame's lines all hold the same number of fields, more than one, and then that field's
    /// column has a gap of 4 after it on every line in the frame; a line under a line of text leaves 4 below it, but
    /// isn't drawn under the frame's last line. The rules that aren't drawn are dropped.
    /// </summary>
    private void RuleRoom()
    {
        _lineBelow.Clear();
        bool overwritten = false;
        foreach (int room in _work.TemplateLineRooms)
        {
            overwritten |= room > 0;
        }

        if (_rules.Count == 0 && !overwritten)
        {
            return; // no line has room below it
        }

        for (int k = 0; k < _lineCount; k++)
        {
            _lineBelow.Add(0);
        }

        // Lines after fields are drawn when every template line in the frame, empty ones too, holds as many fields
        // (0x42A71F).
        int columns = 0;
        for (int t = _frameFirstTemplateLine; t <= _frameLastTemplateLine && t < _work.TemplateLineFields.Count; t++)
        {
            int fields = _work.TemplateLineFields[t];
            columns = columns == 0 || columns == fields ? fields : -1;
        }

        int kept = 0;
        for (int r = 0; r < _rules.Count; r++)
        {
            var (line, field, _, templateLine) = _rules[r];

            if (field < 0)
            {
                // Its room is kept even under the frame's last template line, where it isn't drawn.
                _lineBelow[line] = 4;
                // It is dropped under the frame's last line, if the frame has more than one (0x42A9BD).
                if (_lineSections[line] != 1 || templateLine != _frameLastTemplateLine || _frameLastTemplateLine == _frameFirstTemplateLine)
                {
                    _rules[kept++] = _rules[r];
                }

                continue;
            }

            // Outside the frame it is drawn whatever the frame holds (0x42A7E6 looks only at the frame's lines), and
            // keeps the gap of 4 the template walk gave its field, but for the line's first two fields, whose gaps
            // 0x42A5D6 overwrites with 1 and 0.
            if (_lineSections[line] != 1)
            {
                _rules[kept++] = _rules[r];
                int at = _work.TextLineFirstFields[line] + field;
                if (field >= 2 && at < _work.TextFieldGaps.Count)
                {
                    _work.TextFieldGaps[at] = 4;
                }

                continue;
            }

            if (columns <= 1)
            {
                continue;
            }

            _rules[kept++] = _rules[r];

            for (int k = 0; k < _lineCount; k++)
            {
                int at = _work.TextLineFirstFields[k] + field;
                if (_lineSections[k] == 1 && at < _work.TextFieldGaps.Count)
                {
                    _work.TextFieldGaps[at] = 4;
                }
            }
        }

        _rules.RemoveRange(kept, _rules.Count - kept);

        // Where the program overwrote a template line's room, the room is what it wrote.
        for (int t = 0; t < _work.TemplateLineRooms.Count && t < _work.TemplateLineTexts.Count; t++)
        {
            int k = _work.TemplateLineTexts[t];
            if (_work.TemplateLineRooms[t] >= 0 && k >= 0)
            {
                _lineBelow[k] = _work.TemplateLineRooms[t];
            }
        }
    }

    /// <summary>How many fields a line holds, a field's style-run pieces counting once.</summary>
    private static int FieldsOn(List<ChartField> line)
    {
        int fields = 0;
        for (int i = 0; i < line.Count; i++)
        {
            fields += i == 0 || line[i].Index != line[i - 1].Index ? 1 : 0;
        }

        return fields;
    }

    /// <summary>Whether a field on a line is an empty one, which takes its share but no height.</summary>
    private static bool IsPlaceholder(in ChartField field) => field.Text.Length == 0 && !field.Style.Wrap;

    /// <summary>Whether a line inside the box was asked for on line <paramref name="k"/>.</summary>
    private bool RuledLine(int k)
    {
        foreach (var rule in _rules)
        {
            if (rule.Line == k)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Whether a line shows no text: it has no fields, or only empty wrapping ones.</summary>
    private static bool IsBlank(List<ChartField> line)
    {
        foreach (var field in line)
        {
            if (field.Text.Length > 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// How many fields a line holds (a field's style-run pieces count once), and the width of the widest: a line of
    /// several fields gives each an equal share that wide, 1 apart (docs/rendering/text.md).
    /// </summary>
    private int FieldShares(int k, out int share, out int fields, out int gaps)
    {
        var line = _lines[k];
        share = 0;
        fields = 0;
        gaps = 0;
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

            width += IsPlaceholder(line[i]) ? 0 : PieceWidth(line[i]);
        }

        share = Math.Max(share, width);
        for (int f = 0; f < fields; f++)
        {
            gaps += _work.TextFieldGaps[_work.TextLineFirstFields[k] + f];
        }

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
        int textWidth = 0, textHeight = 0, frameTextHeight = 0;
        var walk = WalkFrame(b, top, bottom);
        _firstLine[b] = 0;
        bool shows = false; // whether any line shows text: a box without has its stored size
        int emptyAbove = 0, emptyInFrame = 0; // the room under rows of empty fields, above the frame and in it
        for (int k = 0; k < _lineCount; k++)
        {
            int lineWidth = 0, lineHeight = 0, wider = 0;
            foreach (var field in _lines[k])
            {
                if (IsPlaceholder(field))
                {
                    continue;
                }

                if (field.IsLabel)
                {
                    lineWidth += LabelWidth(field); // as wide as it is, but no taller
                    continue;
                }

                var size = FontFor(field.Style);
                var (extraWidth, extraHeight, _) = ShadowRoom(field.Style);
                lineWidth += TextWidth(size, field.Text);
                lineHeight = Math.Max(lineHeight, TextLines(field.Text) * (size.Height + 2) + extraHeight);
                wider = Math.Max(wider, extraWidth);
            }

            // Each field in an equal share as wide as the widest, with the gaps after them
            // (docs/rendering/text.md#several-fields-on-a-line).
            if (FieldShares(k, out int share, out int fields, out int gaps) > 1)
            {
                lineWidth = fields * share;
            }

            lineWidth += gaps + wider + _lineExtras[k] + (_lines[k].Count > 0 && _lines[k][0].IsLabel ? 0 : _lineIndents[k]);

            // A text list's box measures its first line from the template's: none when that shows no text, though the
            // text below it starts as if it weren't there (docs/rendering/lists-and-stacks.md#text-lists).
            if (_firstLine[b] == 0 && !(IsTextList(b) && FirstTemplateLineEmpty()))
            {
                _firstLine[b] = lineHeight;
            }

            // The room under a line is placed under every line, but the box is only measured to hold it under one
            // that shows text (docs/rendering/drawing.md#lines-inside-boxes).
            shows |= lineHeight > 0;
            int section = _lineSections[k];
            emptyAbove += lineHeight == 0 && section == 0 ? Below(k) : 0;
            emptyInFrame += lineHeight == 0 && section == 1 ? Below(k) : 0;
            lineHeight += lineHeight > 0 ? Below(k) : 0;
            textWidth = Math.Max(textWidth, lineWidth);
            textHeight += lineHeight;
            frameTextHeight += section == 1 ? lineHeight : 0;
            walk.Before(k);
            walk.Line(lineHeight, section);
        }

        _aboveFrame[b] = _belowFrame[b] = 0;
        _textBelow[b] = _textBelowMarks;
        // The program places the lines with the room under rows of empty fields, which it doesn't measure, and draws
        // the frame from where the markers' lines fall in that placing: lower by the room above the frame, and at the
        // bottom by that in the frame too, when the second marker stands on one of the template's lines
        // (docs/rendering/drawing.md#lines-inside-boxes).
        _drawnTop[b] = emptyAbove;
        _drawnBottom[b] = _secondTemplateLine >= 0 && _secondTemplateLine < _work.TemplateLineFields.Count ? emptyAbove + emptyInFrame : 0;
        bool swapped = _secondMark >= 0 && _firstMark > _secondMark;
        if (shows)
        {
            // A text list's box is two narrower, with or without text: its insets are one less on each side.
            width = Math.Max(textWidth, MinTextWidth) + left + right - (IsTextList(b) ? 2 : 0);
            height = textHeight + top + bottom;
            if (_firstMark > 0 || _secondMark >= 0)
            {
                // The frame holds the lines between the markers; the lines before and after stand above and below
                // it (docs/rendering/text.md#lines-outside-the-markers).
                walk.Before(_lineCount);
                height = walk.End();
                var (frameTop, frameBottom) = walk.Frame();
                _aboveFrame[b] = frameTop;
                _belowFrame[b] = height - frameBottom;
                if (swapped)
                {
                    // With the second marker's line first, the program draws the frame from where the first's falls
                    // down to where the second's does, which is above it: upside down, between the two lines
                    // (docs/rendering/text.md#lines-outside-the-markers).
                    _drawnTop[b] += walk.Top - frameTop;
                    _drawnBottom[b] += walk.Bottom - frameBottom;
                }
            }
        }
        else
        {
            width = Math.Max((int)stored.BoxWidth, MinEmptyWidth) - (IsTextList(b) ? 2 : 0);
            height = Math.Max((int)stored.BoxHeight, MinEmptyHeight);
        }

        // A rounded or octagonal box keeps its text clear of the corners: each inset grows (docs/rendering/box-size.md). An empty
        // one grows as wide, but loses as much height, down to the least height grown.
        // A box with lines outside its frame counts the frame's height (docs/rendering/text.md#lines-outside-the-markers).
        int extra = IsTextList(b) || IsStacked(b) ? 0 : BoxShapeInset(ShapeOf(b), Math.Min(width, height - OutsideFrame(b)));
        if (_wrapWidth >= 0 && extra > 0)
        {
            // Wrapped to its final width, a shaped box grows again when its text's height gives a larger share than
            // its natural size did (0x442CA2: the routine's second pass, from the box's height less its insets).
            // Only the lines in its frame count (docs/rendering/text.md#lines-outside-the-markers).
            extra = Math.Max(_shapeInset[b], BoxShapeInset(ShapeOf(b), frameTextHeight));
        }

        if (_wrapWidth < 0)
        {
            _naturalShapeInset[b] = extra;
        }

        _shapeInset[b] = extra;
        width += 2 * extra;
        height = shows ? height + 2 * extra : Math.Max(height - 2 * extra, MinEmptyHeight + 2 * extra);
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

    private bool TryGetField(int b, int index, out ChartField field)
    {
        foreach (var f in ShownFields(b))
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

    private FontSize FontFor(in TextStyle style)
    {
        int font = style.FontIndex, points = style.PointSize;
        bool bold = style.Bold, italic = style.Italic;
        for (int i = 0; i < _work.SizeCount; i++)
        {
            ref var known = ref _work.Sizes[i];
            if (known.Font == font && known.Points == points && known.Bold == bold && known.Italic == italic)
            {
                return known.Size;
            }
        }

        var size = _fonts.GetFace(FaceName(style), bold, italic).AtHeight(-2 * points);
        if (_work.SizeCount == _work.Sizes.Length)
        {
            Array.Resize(ref _work.Sizes, 2 * _work.SizeCount);
        }

        _work.Sizes[_work.SizeCount++] = (font, points, bold, italic, size);
        return size;
    }

    /// <summary>The face a text style is drawn in (docs/rendering/text.md).</summary>
    private string FaceName(in TextStyle style)
    {
        int font = style.FontIndex;
        for (int i = 0; i < _work.FaceCount; i++)
        {
            if (_work.Faces[i].Font == font)
            {
                return _work.Faces[i].Face;
            }
        }

        string face = ResolveFaceName(font);
        if (_work.FaceCount == _work.Faces.Length)
        {
            Array.Resize(ref _work.Faces, 2 * _work.FaceCount);
        }

        _work.Faces[_work.FaceCount++] = (font, face);
        return face;
    }

    private string ResolveFaceName(int fontIndex)
    {
        if (!_chart.Fonts.TryGetValue(fontIndex, out string? face))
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
    /// How far a box reaches beyond its rectangle when boxes are packed and levels spaced: the larger half of its
    /// border's outer width on every side, with the rest of a double border, plus the room its shadow reserves; a
    /// stacked box, its rectangle shrunk by its outer width (docs/rendering/reach.md).
    /// </summary>
    private (int Left, int Top, int Right, int Bottom) Reach(int box) => _reach[box];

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
    private (int Left, int Top, int Right, int Bottom) BoxExtent(int box) => _extent[box];

    // ----- border geometry -----------------------------------------------------------------------------------------
    // With o a border's outer width, a box's drawn outline reaches ⌈o/2⌉ outside its rectangle on the left and top
    // and ⌊o/2⌋ on the right and bottom, but the box is packed as reaching ⌈o/2⌉ on every side. The two halves
    // differ only for the hairline, the one odd width (docs/rendering/reach.md).

    /// <summary>The default border's outer width, which a text list's boxes are placed by whatever their own.</summary>
    private const int DefaultOuter = 2;

    /// <summary>⌊o/2⌋: how far a drawn outline reaches right of and below its rectangle.</summary>
    private static int SmallerHalf(int o) => o / 2;

    /// <summary>o − ⌊o/2⌋ (o′ in the docs): how far a box reaches, on every side, when it is packed.</summary>
    private static int LargerHalf(int o) => o - o / 2;

    /// <summary>
    /// The unit by which a hairline's reach is past its drawn outline on the right and bottom, 0 for every other
    /// width: where the program measures an outline, the packing's reach is this much too far (docs/rendering/reach.md).
    /// </summary>
    private static int HairlineUnit(int o) => o % 2;

    /// <summary>
    /// ⌊o/2⌋ − 1: how far the program's outline of a box or frame, which the page is centred on and stacks measure
    /// some things by, lies beyond the reach the packing uses (docs/rendering/page.md#centred). It is 0 for the
    /// default border; so it is also how much nearer a border counts than the default one would.
    /// </summary>
    private static int OutlineBeyondReach(int o) => o / 2 - 1;

    /// <summary>
    /// A box's border's outer width o. A text list's box draws no border and is placed as if it had the default one, 2
    /// (docs/rendering/lists-and-stacks.md#place); <see cref="OwnOuter"/> gives its own.
    /// </summary>
    private int Outer(int box) => _outer[box];

    /// <summary>A box's own border's outer width, also for a text list's box.</summary>
    private int OwnOuter(int box) => BorderWidths(_chart.Boxes[box].Border.Style).Outer;

    /// <summary>A box's own border's whole width, also for a text list's box.</summary>
    private int OwnWholeWidth(int box)
    {
        var (outer, gap, inner) = BorderWidths(_chart.Boxes[box].Border.Style);
        return outer + gap + inner;
    }

    /// <summary>A box's border's whole width W: its outer line, the gap and its inner line.</summary>
    private int WholeWidth(int box) => _whole[box];

    /// <summary>The outer width rounded down to even, 2⌊o/2⌋: what boxes are spaced by beyond the horizontal gap.</summary>
    private int EvenOuter(int box) => 2 * SmallerHalf(_outer[box]);

    /// <summary>
    /// The walk down the lines <see cref="TemplateLines"/> last gathered for box <paramref name="b"/>, with its top and
    /// bottom insets; its outline reaches its border's whole width and its shadow's room above and below it.
    /// </summary>
    private FrameWalk WalkFrame(int b, int top, int bottom)
    {
        var shadow = ShadowOf(b);
        return new FrameWalk(_firstMark, _secondMark, top, bottom, _whole[b] + shadow.Top, _whole[b] + shadow.Bottom);
    }

    /// <summary>
    /// The program's walk down a box's lines when its template has markers (docs/rendering/text.md#lines-outside-the-markers),
    /// in offsets from the box's top, with e and f how far its outline reaches above and below its rectangle: lines
    /// before the first marker start 1 above its outline; at the first marker's line the frame's outline starts 1
    /// below the lines so far and the next line the top inset inside it; at the second's, after the first's when they
    /// share a line, the frame's rectangle ends the bottom inset below the lines so far, 9 more if none came between
    /// the markers, and the next line starts 1 below its outline. Without the second marker the frame ends after the
    /// last line as the second would put it.
    /// </summary>
    private struct FrameWalk
    {
        private const int EmptyMiddle = 9;
        private readonly int _first, _second, _top, _bottom, _above, _below;
        private bool _middle;

        public FrameWalk(int first, int second, int top, int bottom, int above, int below)
        {
            _first = first;
            _second = second;
            _top = top;
            _bottom = bottom;
            _above = above;
            _below = below;
            Y = first > 0 ? -above : top;
            Top = Bottom = 0;
            _middle = false;
        }

        /// <summary>Where the next line starts.</summary>
        public int Y { get; private set; }

        public int Top { get; private set; }

        public int Bottom { get; private set; }

        /// <summary>Takes the markers at a line, or after the last when <paramref name="line"/> is the count.</summary>
        public void Before(int line)
        {
            if (line == _first && line > 0)
            {
                Top = Y + _above;
                Y = Top + _top;
            }

            if (line == _second)
            {
                Bottom = Y + _bottom + (_middle ? 0 : EmptyMiddle);
                Y = Bottom + _below;
            }
        }

        public void Line(int height, int section)
        {
            Y += height;
            _middle |= section == 1 && height > 0; // an empty line kept for a line inside the box doesn't count
        }

        /// <summary>The box's height: to the frame's bottom, or to the last line after the second marker.</summary>
        public int End()
        {
            if (_second >= 0)
            {
                return Y - _below;
            }

            Bottom = Y + _bottom + (_middle ? 0 : EmptyMiddle);
            return Bottom;
        }

        /// <summary>The frame's top and bottom: the other way round when the second marker came before the first.</summary>
        public (int Top, int Bottom) Frame() =>
            Top - _above > Bottom + _below ? (Bottom + _below + _above, Top - _above - _below) : (Top, Bottom);
    }
}
