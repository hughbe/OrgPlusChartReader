namespace OrgPlusChartReader.Rendering;

public sealed partial class ChartLayout
{
    /// <summary>
    /// Turns the centres below a box, each held relative to its parent's while the subtrees are packed, into
    /// positions: one pass down the tree, so placing a deep chart stays linear.
    /// </summary>
    private void ResolveCentres(int box)
    {
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            ResolveGroup(g, _centre[box]);
            foreach (int below in _chart.Groups[g].CoManagerChildren)
            {
                ResolveGroup(below, _centre[box]); // held relative to the co-managers' parent too
            }
        }
    }

    private void ResolveGroup(int g, int dx)
    {
        MoveGroupAcross(g, dx);
        foreach (int child in BoxesOf(g))
        {
            _centre[child] += dx;
            ResolveCentres(child);
        }
    }

    // ----- the page ------------------------------------------------------------------------------------------------

    /// <summary>Moves the chart across the page (docs/rendering/page.md), and returns how far.</summary>
    private int CentreOnPage(Contour chart)
    {
        var page = _chart.PageSetup;
        int offset;
        if (page.CenterHorizontally)
        {
            int min = chart.OutlineLeft, max = chart.OutlineRight;
            // When nothing, not even the line's own left half, reaches left of a top-level text list's line, the outline
            // starts at the line, whatever its pen. With more than one box, the program counts each box's reach, which
            // takes in the line's left half, and the outline a unit further right; with one, the box's own rectangle, and
            // the outline starts a unit right of the line, unless that box encloses a group: centred the same, but a unit
            // narrower each side towards the pages (docs/rendering/page.md#centred).
            var root = _chart.Groups[_chart.RootGroup];
            int half = root.LaidOutStyle == 5 && root.Boxes.Count > 1 ? Pen(_chart.RootGroup) / 2 : 0;
            if (root.LaidOutStyle == 5 && min >= -half)
            {
                min = -half;
                if (root.Boxes.Count > 1)
                {
                    max++;
                }
                else if (!Encloses(root.Boxes[0]))
                {
                    min++;
                }
            }

            // A chart wider than the space between the margins is centred across as many pages as it needs: between
            // the left margin and that many pages less the right margin. The outline is one wider each side than min
            // and max, which centres the same but counts towards the pages.
            // Pages overlap by twice the printer edge allowance (0x0022 offset 28), so n pages span n page widths less
            // that for each page after the first.
            int extent = max - min, pages = 1;
            while (extent + 2 + (int)page.LeftMargin + (int)page.RightMargin > PagesSpan(pages))
            {
                pages++;
            }

            _pagesAcross = pages;
            offset = FloorHalf((int)page.LeftMargin + PagesSpan(pages) - (int)page.RightMargin - extent) - min;
        }
        else
        {
            // Not centred: the top-level boxes' stem goes at the anchor x, which is a position on the page (the
            // margins aren't added), but the chart's reach is kept one inside the right margin of the first page and
            // then one inside the left margin, which wins; it is printed on as many pages as its reach then needs
            // (docs/rendering/page.md).
            offset = (int)page.AnchorX - _rootStem;
            int maxRight = _pageWidth - (int)page.RightMargin - 1;
            if (chart.OutlineRight + offset > maxRight)
            {
                offset = maxRight - chart.OutlineRight;
            }

            offset = Math.Max(offset, (int)page.LeftMargin + 1 - chart.OutlineLeft);
            _pagesAcross = Math.Max(1, (chart.OutlineRight + offset + (int)page.RightMargin + 1 + _pageWidth - 1) / _pageWidth);
        }

        for (int b = 0; b < _chart.Boxes.Length; b++)
        {
            _centre[b] += offset;
        }

        for (int g = 0; g < _chart.Groups.Length; g++)
        {
            MoveGroupAcross(g, offset);
        }

        return offset;
    }

    /// <summary>
    /// How wide <paramref name="pages"/> pages side by side are: each page after the first overlaps the one before by
    /// twice the printer edge allowance (docs/rendering/page.md#centred).
    /// </summary>
    private int PagesSpan(int pages) => pages * _pageWidth - 2 * (int)_chart.PageSetup.PrinterEdgeAllowance * (pages - 1);

    /// <summary>Moves a group's lines and frame across by dx, those it has.</summary>
    private void MoveGroupAcross(int g, int dx)
    {
        if (_lineX[g] != int.MinValue)
        {
            _lineX[g] += dx;
        }

        if (_lineX2[g] != int.MinValue)
        {
            _lineX2[g] += dx;
        }

        if (_frameLeft[g] != int.MinValue)
        {
            _frameLeft[g] += dx;
            _frameRight[g] += dx;
        }
    }
}
