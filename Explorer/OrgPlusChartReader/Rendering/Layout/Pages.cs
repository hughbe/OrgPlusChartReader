using System.Diagnostics.CodeAnalysis;

namespace OrgPlusChartReader.Rendering.Layout;

/// <summary>
/// The pages a laid-out chart is printed on and where it sits on them, as the program's open settles them
/// (docs/rendering/page.md): the pagination across (<c>0x4D23C0</c>), the title layout (<c>0x4D3558</c>), which ends
/// with the pagination down, then both again (<c>0x4D440A</c>). Its fields are the document's, at the offsets given.
/// </summary>
[Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
public sealed class Pages
{
    /// <summary>The page the printer gives, and the strips along its edges it can't print (<c>+0x66</c>,
    /// <c>+0x6A</c>; <c>+0x8A</c> to <c>+0x96</c>). The harness's printer gives a Letter page with no strips.</summary>
    public int PageWidth = 1224, PageHeight = 1584;

    public int PrinterLeft, PrinterTop, PrinterRight, PrinterBottom;

    /// <summary>The margins (<c>0x0022</c> offsets 12 to 27; <c>+0x7A</c> to <c>+0x86</c>), at least the printer's
    /// strips.</summary>
    public int MarginLeft, MarginTop, MarginRight, MarginBottom;

    /// <summary>The printer edge allowance (<c>0x0022</c> offset 28, <c>+0xA2</c>): pages side by side overlap by
    /// twice it.</summary>
    public int Edge;

    /// <summary>Centre the chart across and down its pages (<c>0x0022</c> offsets 10 and 8).</summary>
    public bool CentreAcross, CentreDown;

    /// <summary>
    /// Where the top group's origin goes on the pages (<c>0x0022</c> offsets 36 and 40, <c>+0x6E</c> and
    /// <c>+0x72</c>): where the walk starts. Read from the file, and settled by the pagination.
    /// </summary>
    public int AnchorX, AnchorY;

    /// <summary>How wide the side parts of the title's top and bottom rows may be (<c>0x0020</c> offsets 24 and 28,
    /// <c>+0xA6</c> and <c>+0xAA</c>). The title layout narrows them to leave the centre part its text's width.</summary>
    public int TopSide, BottomSide;

    /// <summary>The chart's outline: its width and height, and its stem from its left (<c>+0x4E</c>, <c>+0x52</c>,
    /// <c>+0x76</c>, from the top group's rectangle, <c>0x41A77F</c>).</summary>
    public int Width, Height, Stem;

    /// <summary>Fit the chart to <see cref="FitAcross"/> by <see cref="FitDown"/> pages (<c>0x009B</c>; the
    /// document's <c>+0x2A</c> flag 4, <c>+0x3A</c> and <c>+0x26E</c>).</summary>
    public bool Fit;

    /// <remarks>A new chart's are 1 by 1, which a chart without <c>0x009B</c> keeps.</remarks>
    public int FitAcross = 1, FitDown = 1;

    /// <summary>The scale the chart is printed at to fit its pages, in thousandths, or 0 at its own size
    /// (<c>0x009B</c> offset 4, <c>+0x1F2</c>).</summary>
    public int Scale;

    /// <summary>The pages' span across and down (<c>+0x56</c>, <c>+0x5A</c>): 5,000 as the file is read
    /// (<c>0x48BA35</c>).</summary>
    public int SpanWidth = 5000, SpanHeight = 5000;

    /// <summary>What each page after the first two adds to the span: the printable width and height
    /// (<c>+0x5E</c>, <c>+0x62</c>).</summary>
    public int StepWidth, StepHeight;

    /// <summary>How many pages across and down (<c>+0x9A</c>, <c>+0x9E</c>): 10 as the file is read.</summary>
    public int Across = 10, Down = 10;

    /// <summary>The title's six parts' rectangles, the top row then the bottom (the <c>+0xBE</c> block's entries).</summary>
    public readonly Bounds[] Parts = new Bounds[6];

    // The insets each part's text is laid out within (0x4D3558 gives every part 4, 4, 4 and 0).
    private const int Inset = 4, InsetBottom = 0;

    private readonly TextCollection _title;
    private readonly TextControl _control;
    private readonly Group? _top;

    /// <summary>Settles the pages of a chart laid out from its top group <paramref name="top"/>, measuring the title's
    /// parts (<paramref name="title"/>, which are measured again in place) with <paramref name="control"/>.</summary>
    private Pages(TextCollection title, TextControl control, Group? top)
    {
        _title = title;
        _control = control;
        _top = top;
    }

    /// <summary>
    /// The pages of the chart <paramref name="read"/>, laid out by <paramref name="layout"/> from its top group: the
    /// page setup's margins, centring and anchor, then the open's passes (<c>0x41A77F</c>, then <c>0x4D440A</c>).
    /// A chart from another edition is given <paramref name="opened"/>, the pages the open settled before converting
    /// it: the conversion keeps them and runs <c>0x41A77F</c>'s pass once more
    /// (docs/format/versions.md#opening-a-chart-from-another-edition).
    /// </summary>
    public static Pages Settle(OrganizationChart file, ChartGroups read, GroupLayout layout, int pageWidth = 1224,
        int pageHeight = 1584, Pages? opened = null)
    {
        var top = (uint)read.Root < (uint)read.Groups.Length ? read.Groups[read.Root] : null;
        var pages = new Pages(read.Title, layout.Control ?? throw new InvalidOperationException("The layout has no text control."), top)
        {
            PageWidth = pageWidth,
            PageHeight = pageHeight,
        };
        pages.Read(file.Records);
        if (opened is not null)
            pages.Reopen(opened);
        if (top is not null)
        {
            pages.Width = top.Rect.Right - top.Rect.Left;
            pages.Height = top.Rect.Bottom - top.Rect.Top;
            pages.Stem = top.StemX - top.Rect.Left;
        }

        pages.Paginate(down: false);
        pages.LayOutTitle();
        if (opened is null)
        {
            pages.Paginate(down: false);
            pages.LayOutTitle();
        }

        return pages;
    }

    /// <summary>
    /// What the document keeps from the pages the open settled: the anchor, the pages and their span, and the margins
    /// and scale, which fitting to pages has enlarged when it was on.
    /// </summary>
    private void Reopen(Pages opened)
    {
        (AnchorX, AnchorY) = (opened.AnchorX, opened.AnchorY);
        (MarginLeft, MarginTop, MarginRight, MarginBottom) = (opened.MarginLeft, opened.MarginTop, opened.MarginRight, opened.MarginBottom);
        Scale = opened.Scale;
        (SpanWidth, SpanHeight, Across, Down) = (opened.SpanWidth, opened.SpanHeight, opened.Across, opened.Down);
    }

    // Reads the page setup and the title's side widths, each in view units as the reader keeps them (0x495134).
    private int _viewUnits = 144;

    private int Units(uint value) => (int)((uint)((int)value * 0x90) / (uint)_viewUnits);

    private void Read(IReadOnlyList<OrganizationChartRecord> records)
    {
        // Every record of the file passes through here, so the id picks the few this wants before any type test.
        foreach (var record in records.AsSpan())
        {
            switch (record.Id)
            {
                case OrganizationChartRecordId.ViewUnits when record is ViewUnitsRecord units
                                                              && units.BaseUnits * units.Scale / 100 != 0:
                    _viewUnits = units.BaseUnits * units.Scale / 100;
                    break;
                case OrganizationChartRecordId.PageSetup when record is PageSetupRecord setup:
                    CentreDown = setup.CenterVertically;
                    CentreAcross = setup.CenterHorizontally;
                    MarginLeft = Units(setup.LeftMargin);
                    MarginRight = Units(setup.RightMargin);
                    MarginTop = Units(setup.TopMargin);
                    MarginBottom = Units(setup.BottomMargin);
                    Edge = Units(setup.PrinterEdgeAllowance);
                    AnchorX = Units(setup.AnchorX);
                    AnchorY = Units(setup.AnchorY);
                    break;
                case OrganizationChartRecordId.FitToPages when record is FitToPagesRecord fit:
                    Fit = fit.Enabled;
                    Scale = fit.Scale;
                    FitAcross = fit.PagesAcross;
                    FitDown = fit.PagesDown;
                    break;
                case OrganizationChartRecordId.BodyInfo when record is BodyInfoRecord body:
                    TopSide = Units(body.TitleSideWidth);
                    BottomSide = Units(body.FooterSideWidth);
                    break;
                case >= (OrganizationChartRecordId)0x4000 when record is OrganizationChartSubstream section:
                    Read(section.Records);
                    break;
            }
        }
    }

    /// <summary>
    /// The title layout (<c>0x4D3558</c>, docs/rendering/drawing.md#the-title): each part laid out in its own width,
    /// in a text control with insets of 4, 4, 4 and 0, the top row at the top margin and the bottom row at the
    /// bottom of the pages; then the pagination down.
    /// </summary>
    private void LayOutTitle()
    {
        // The control is made centred and wrapping, in the document's format; a chart with no centre title is given
        // "Chart Title" (string 720) in it.
        var format = GroupLayout.DocumentFormat;
        _control.Create(format, 0, 6);
        _control.Left = _control.Top = _control.Right = Inset;
        _control.Bottom = InsetBottom;
        _control.Flags = TextFlags.Wraps;
        if (!_title.Has(1))
        {
            // The program gives the control the text as it creates it (0x4D37AD), in one run.
            _control.Flags |= (TextFlags)1;
            var placeholder = "Chart Title"u8;
            _control.Load(placeholder, [_control.Runs[0] with { Start = 0, Length = placeholder.Length }]);
            _control.Read(_title, 1, out _);
            _control.Load((TextObject?)null);
        }

        int left = MarginLeft, top = MarginTop;
        int across = SpanWidth - MarginLeft - MarginRight;

        // The side parts are no wider than leaves the centre part its text's width and 10, and at least 72.
        TopSide = Math.Min(TopSide, SideRoom(1, across));
        BottomSide = Math.Min(BottomSide, SideRoom(4, across));
        int down = SpanHeight - MarginTop - MarginBottom;
        int tallest = SpanHeight == 0 ? 1000 : down / 3;

        // The top row: the side parts take no room down, the centre part its text's height and 4.
        int side = TopSide;
        _control.Align(0);
        PartHeight(0, side);
        Parts[0] = new Bounds(left, top, left + side, top + 4);
        _control.Align(6);
        int height = Math.Min(PartHeight(1, across - 2 * side), tallest);
        Parts[1] = new Bounds(left + side, top, left + across - side, top + height + 4);
        _control.Align(2);
        PartHeight(2, side);
        Parts[2] = new Bounds(left + across - side, top, left + across, top);

        // The bottom row, at the bottom of the pages: the centre part takes no room.
        side = BottomSide;
        _control.Align(0);
        PartHeight(3, side);
        Parts[3] = new Bounds(left, top + down - 4, left + side, top + down);
        _control.Align(6);
        PartHeight(4, across - 2 * side);
        Parts[4] = new Bounds(left + side, top + down, left + across - side, top + down);
        _control.Align(2);
        PartHeight(5, side);
        Parts[5] = new Bounds(left + across - side, top + down - 4, left + across, top + down);
        Paginate(down: true);
    }

    /// <summary>How wide a row's side parts may be: half what the centre part's text and 10 leave, at least 72, or
    /// half of what 72 leaves when the part has no text.</summary>
    private int SideRoom(int part, int across)
    {
        if (Text(part) is not { } text)
            return (across - 72) / 2;
        return Math.Max((across - (text.Width + 10)) / 2, 72);
    }

    private TextObject? Text(int part) => _title[part];

    /// <summary>
    /// A part's height laid out <paramref name="width"/> wide (<c>0x470629</c>): its text's height with the control's
    /// insets above and below. The text is laid out again unless it was last laid out at this width, and kept.
    /// </summary>
    private int PartHeight(int part, int width)
    {
        var kept = Text(part);
        if (kept is not { } text || text.MeasuredAt != width - 2 * Inset)
        {
            _control.SetWidth((width & 0xFFFF) | 0x7D00 << 16);
            _control.Load(kept);
            // A measure that isn't stored leaves the part its text as it was (0x47074D, 0x4707A7); with none, the
            // program's height is a value it never set.
            text = _control.Read(_title, part, out var measured) == Stored.Stored ? measured
                : kept ?? throw new InvalidDataException("A title part's measure didn't fit in the title, which had no text for it.");
        }

        return text.Bottom + text.Height + text.Top;
    }

    /// <summary>
    /// The pagination (<c>0x4D23C0</c>), across or <paramref name="down"/>: first, when the chart is fitted to pages,
    /// the scale that fits it; then the fewest pages that hold the chart's outline between the margins, below the
    /// title's top row and above its bottom row when down, pages side by side overlapping by twice the edge allowance;
    /// then the chart is centred between the margins, or its anchor kept so its outline is within them, the left or
    /// top winning. Moving the pages' bottom moves the title's bottom row with it. True when anything changed.
    /// </summary>
    private bool Paginate(bool down)
    {
        // The margins are at least the printer's strips.
        MarginLeft = Math.Max(MarginLeft, PrinterLeft);
        MarginTop = Math.Max(MarginTop, PrinterTop);
        MarginRight = Math.Max(MarginRight, PrinterRight);
        MarginBottom = Math.Max(MarginBottom, PrinterBottom);
        int pageWidth = PageWidth, pageHeight = PageHeight, edge = Edge;
        int left = PrinterLeft, top = PrinterTop, right = PrinterRight, bottom = PrinterBottom;
        if (Fit)
            FitToPages(ref pageWidth, ref pageHeight, ref edge, ref left, ref top, ref right, ref bottom);

        int printableWidth = pageWidth - right - left - 2 * edge;
        int printableHeight = pageHeight - bottom - top - 2 * edge;
        bool changed = false;
        if (!down)
        {
            bool same = printableWidth == StepWidth && printableHeight == StepHeight;
            if (!same)
                StepWidth = printableWidth;
            int room = SpanWidth - MarginLeft - MarginRight;
            changed = room < Width || !same;
            int two = (pageWidth - edge) * 2 - right - left;

            // Fewer pages may do.
            if (Across > 1 && Width <= room - (Across < 3 ? two - pageWidth : printableWidth))
                changed = true;
            if (changed)
            {
                (Across, SpanWidth) = Count(MarginLeft + Width + MarginRight, pageWidth, two, StepWidth, Across);
                room = SpanWidth - MarginLeft - MarginRight;
            }

            int was = AnchorX;
            if (CentreAcross)
            {
                AnchorX = Stem + (room - Width) / 2 + MarginLeft;
            }
            else
            {
                int over = AnchorX - Stem + Width - (MarginLeft + room);
                if (over > 0)
                    AnchorX -= over;
                int under = MarginLeft - (AnchorX - Stem);
                if (under > 0)
                    AnchorX += under;
            }

            return changed || AnchorX != was;
        }
        else
        {
            int was = AnchorY;
            if (printableWidth != StepWidth || printableHeight != StepHeight)
            {
                StepHeight = printableHeight;
                changed = true;
            }

            int above = TitleAbove(), below = TitleBelow();
            int room = SpanHeight - MarginTop - MarginBottom - (below + above);
            if (room < Height)
                changed = true;
            int two = (pageHeight - edge) * 2 - bottom - top;
            if (Down > 1 && Height <= room - (Down < 3 ? two - pageHeight : printableHeight))
                changed = true;
            if (changed)
            {
                int span = SpanHeight;
                (Down, SpanHeight) = Count(Height + MarginBottom + MarginTop + below + above, pageHeight, two, StepHeight, Down);
                for (int p = 3; p < 6; p++)
                    Parts[p].Offset(0, SpanHeight - span);
                room = SpanHeight - MarginTop - MarginBottom - (below + above);
            }

            if (CentreDown)
            {
                AnchorY = (room - Height) / 2 + MarginTop + above;
            }
            else
            {
                int over = AnchorY + Height - (room + MarginTop + above);
                if (over > 0)
                    AnchorY -= over;
                int under = MarginTop + above - AnchorY;
                if (under > 0)
                    AnchorY += under;
            }

            return changed || AnchorY != was;
        }
    }

    /// <summary>
    /// How many pages a length needs and what they span: one page, two (the page twice less the overlap), or two and
    /// as many steps more as cover the rest. With no step the count is kept.
    /// </summary>
    private static (int Pages, int Span) Count(int needed, int page, int two, int step, int pages)
    {
        if (needed <= page)
            return (1, page);
        if (needed <= two)
            return (2, two);
        needed -= two;
        if (step != 0)
            pages = needed / step + (needed % step != 0 ? 1 : 0);
        return (pages + 2, pages * step + two);
    }

    /// <summary>
    /// Fits the chart to <see cref="FitAcross"/> by <see cref="FitDown"/> pages (<c>0x009B</c>, the start of
    /// <c>0x4D23C0</c>): the margins, taken at the last <see cref="Scale"/>, and the room the pages give less the
    /// overlaps give the largest scale under 1 at which the outline, the title's rows and 36 more each way fit. The
    /// page, its strips and the edge allowance are enlarged by its inverse for this pagination, the margins kept so
    /// (rounded half up), and the scale kept in thousandths; at 1 or more it is 0, none.
    /// </summary>
    private void FitToPages(ref int pageWidth, ref int pageHeight, ref int edge, ref int left, ref int top, ref int right,
        ref int bottom)
    {
        double marginLeft = MarginLeft, marginRight = MarginRight, marginTop = MarginTop, marginBottom = MarginBottom;
        if (Scale != 0)
        {
            marginLeft = Scale * marginLeft / 1000.0;
            marginTop = Scale * marginTop / 1000.0;
            marginRight = Scale * marginRight / 1000.0;
            marginBottom = Scale * marginBottom / 1000.0;
        }

        int above = TitleAbove(), below = TitleBelow();
        int across = FitAcross * pageWidth - (edge * 2 + left + right) * (FitAcross - 1);
        int down = FitDown * pageHeight - (edge * 2 + bottom + top) * (FitDown - 1);
        across -= (int)(marginRight + marginLeft);
        down -= (int)(marginBottom + marginTop);
        double scaleAcross = across / (double)(Width + 36);
        double scale = down / (double)(Height + below + above + 36);
        if (scaleAcross < scale)
            scale = scaleAcross;
        if (scale >= 1.0 || scale == 0.0)
        {
            Scale = 0;
        }
        else
        {
            marginLeft /= scale;
            marginTop /= scale;
            marginRight /= scale;
            marginBottom /= scale;
            pageWidth = (int)(pageWidth / scale);
            pageHeight = (int)(pageHeight / scale);
            Scale = (int)(scale * 1000.0);
            left = (int)(left / scale);
            top = (int)(top / scale);
            right = (int)(right / scale);
            bottom = (int)(bottom / scale);
            edge = (int)(edge / scale);
        }

        MarginLeft = HalfUp(marginLeft);
        MarginTop = HalfUp(marginTop);
        MarginRight = HalfUp(marginRight);
        MarginBottom = HalfUp(marginBottom);

        static int HalfUp(double value)
        {
            int whole = (int)value;
            return value - whole >= 0.5 ? whole + 1 : whole;
        }
    }

    /// <summary>How far the title's bottom row reaches up: its tallest part.</summary>
    private int TitleBelow()
    {
        int below = 0;
        for (int p = 3; p < 6; p++)
            below = Math.Max(below, Parts[p].Height);
        return below;
    }

    /// <summary>How far the title's top row reaches down over the chart: the tallest part over the chart's span
    /// across, from its anchor, or the centre part's height when the chart has no top group.</summary>
    private int TitleAbove()
    {
        if (_top is null)
            return Parts[1].Height;
        int left = AnchorX - _top.StemX, right = left + _top.RowRight, above = 0;
        for (int p = 0; p < 3; p++)
        {
            if (left < Parts[p].Right && Parts[p].Left <= right && Parts[p].Height > above)
                above = Parts[p].Height;
        }

        return above;
    }
}
