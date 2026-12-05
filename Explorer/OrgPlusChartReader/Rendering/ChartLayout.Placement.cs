namespace OrgPlusChartReader.Rendering;

public sealed partial class ChartLayout
{
    // How a group is arranged, by its file style code (docs/format/layout-styles.md, docs/rendering/rows.md and docs/rendering/columns.md).
    private enum Arrangement
    {
        Row,        // 0: side by side under a joining line
        Column,     // 2: one column to the right of a line from the parent
        Pairs,      // 3: two columns either side of a line down from the parent's centre
        Fours,      // 4: two lines, each with a column either side, hung from a joining line
        Stack,      // 6: one column of borderless boxes in a frame, hung from a single line
        SplitRows,  // 8: rows of four, two either side of a trunk down from the parent's centre
    }

    private Arrangement ArrangementOf(int group)
    {
        int count = _chart.Groups[group].Boxes.Count;
        return _chart.Groups[group].Style switch
        {
            2 or 5 or 12 or 16 or 18 or 22 => Arrangement.Column, // a text list (5, 18) is a column of boxes drawn without outlines
            3 or 15 or 25 => Arrangement.Pairs, // assistants (25) are pairs, with the silent position on the line; 15 hangs pairs from a trunk
            4 => count == 1 ? Arrangement.Pairs : Arrangement.Fours, // a group of one is laid out as style 3
            6 => Arrangement.Stack,
            8 => Arrangement.SplitRows,
            _ => Arrangement.Row,
        };
    }

    /// <summary>Whether a column's boxes hang left of its line: the Org Plus styles 16, 18 and 22.</summary>
    private bool BoxesLeftOfLine(int group) => _chart.Groups[group].Style is 16 or 18 or 22;

    /// <summary>Whether a column's line hangs from a horizontal under the parent's centre: the Org Plus styles 12 and 22.</summary>
    private bool HangsFromStem(int group) => _chart.Groups[group].Style is 12 or 22;

    /// <summary>
    /// Whether a group hangs its rows from joining lines across a trunk down from the parent's centre: the Org Plus
    /// styles 8 (four a row) and 15 (two), placed as pairs (docs/rendering/columns.md#trunks).
    /// </summary>
    private bool HangsFromTrunk(int group) => _chart.Groups[group].Style is 8 or 15;

    /// <summary>
    /// Whether a row is staggered, its second, fourth… boxes a level lower: the Org Plus style 1
    /// (docs/rendering/rows.md#staggered-rows).
    /// </summary>
    private bool IsStaggered(int group) => _chart.Groups[group].Style == 1 && _chart.Groups[group].Boxes.Count > 1;

    /// <summary>The lowest reach of a staggered row's lower boxes themselves.</summary>
    private int LowerRowBottom(int group)
    {
        var boxes = Placed(group);
        int bottom = int.MinValue;
        for (int i = 1; i < boxes.Count; i += 2)
        {
            var (_, _, _, eb) = Reach(boxes[i]);
            bottom = Math.Max(bottom, _top[boxes[i]] + _height[boxes[i]] + eb);
        }

        return bottom;
    }

    /// <summary>Whether a group hangs from one of a staggered row's upper boxes (its first, third…).</summary>
    private bool UnderUpperBox(int group)
    {
        int parent = _chart.Groups[group].ParentBox;
        return parent >= 0 && IsStaggered(_chart.Boxes[parent].Group) && Placed(_chart.Boxes[parent].Group).IndexOf(parent) % 2 == 0;
    }

    /// <summary>Whether a group is a column or text list of Microsoft's edition (style 2 or 5).</summary>
    private bool IsPlainColumn(int group) => _chart.Groups[group].Style is 2 or 5;

    /// <summary>How many boxes a row of the arrangement holds.</summary>
    private static int PerRow(Arrangement arrangement, int count) => arrangement switch
    {
        Arrangement.Row => Math.Max(1, count),
        Arrangement.Column or Arrangement.Stack => 1,
        Arrangement.Pairs => 2,
        _ => 4, // fours and split rows
    };

    // ----- vertical placement ------------------------------------------------------------------------------------

    private int[] _subtreeBottom = Array.Empty<int>(); // per box: the lowest reach of its subtree
    private int[] _secondLine = Array.Empty<int>(); // per co-manager group: the y of its second joining line
    private int[] _frameTop = Array.Empty<int>(); // per stacked group: the y of its frame's top and bottom lines
    private int[] _frameBottom = Array.Empty<int>();

    /// <summary>
    /// Places every box vertically, top down (docs/rendering/page.md, docs/rendering/rows.md and docs/rendering/columns.md). A row hangs its boxes from the group's
    /// joining line; the column arrangements put their first row where a row would go, and each further row the
    /// vertical gap (<c>0x0054</c> offset 16) + the box's outline width below the lowest reach of the row above's
    /// subtrees.
    /// </summary>
    private void PlaceVertically()
    {
        _subtreeBottom = new int[_chart.Boxes.Length];
        var spacing = _chart.DefaultLayout;
        var root = _chart.Groups[_chart.RootGroup];
        int drop = (int)(root.Layout?.ExtraDrop ?? 0);
        // The anchor is a position on the page, but the chart never starts above the title's block.
        int anchor = Math.Max((int)_chart.PageSetup.AnchorY, TitleBottom());
        int line = anchor + spacing.ParentToLineGap + drop;
        _joining[_chart.RootGroup] = line;
        int bottom = PlaceGroupVertically(_chart.RootGroup, line);
        if (_chart.PageSetup.CenterVertically)
        {
            CentreVertically(bottom, spacing.ParentToLineGap + drop + spacing.LineToBoxGap - 5);
        }
    }

    /// <summary>
    /// Centres the chart down the page (<c>0x0022</c> offset 8): midway between the bottom of the title's block and
    /// the bottom margin, as if it started <paramref name="above"/> above its top boxes' outlines (offset 10 + the
    /// root group's drop + offset 12 − 5), rounding down the page (docs/rendering/page.md).
    /// </summary>
    private void CentreVertically(int bottom, int above)
    {
        int top = int.MaxValue;
        foreach (int b in _chart.Groups[_chart.RootGroup].Boxes)
        {
            top = Math.Min(top, _top[b] - BoxExtent(b).Top);
        }

        int area = TitleBottom() + _pageHeight - (int)_chart.PageSetup.BottomMargin;
        int wanted = area + above - (bottom - top);
        int shift = (wanted + 1 >> 1) - top; // halves round down the page
        for (int b = 0; b < _top.Length; b++)
        {
            _top[b] += shift;
            _subtreeBottom[b] += shift;
        }

        for (int g = 0; g < _joining.Length; g++)
        {
            _joining[g] += shift;
            _frameTop[g] += shift;
            _frameBottom[g] += shift;
        }
    }

    private int PlaceGroupVertically(int group, int line)
    {
        var spacing = _chart.DefaultLayout;
        var boxes = Placed(group);
        var arrangement = ArrangementOf(group);
        if (arrangement == Arrangement.Stack)
        {
            return PlaceStackVertically(group, line);
        }

        if (IsStaggered(group))
        {
            return PlaceStaggeredVertically(group, line);
        }

        int perRow = PerRow(arrangement, boxes.Count);
        int bottom = int.MinValue, rowBottom = 0;
        bool trunk = HangsFromTrunk(group);
        var rowLines = new List<int>();
        for (int start = 0; start < boxes.Count; start += perRow)
        {
            int lowest = int.MinValue;
            if (trunk)
            {
                // Each row hangs from a joining line of its own, the vertical gap + half the outer width of the row
                // above's boxes below their subtrees (docs/rendering/columns.md#trunks).
                line = start == 0 ? line : rowBottom + spacing.VerticalGap + Outer(boxes[start - perRow]) / 2;
                rowLines.Add(line);
            }

            for (int i = start; i < Math.Min(boxes.Count, start + perRow); i++)
            {
                int b = boxes[i];
                var (_, et, _, _) = Reach(b);
                // A text list's rows are the vertical gap apart, and its first row one above a row's outlines;
                // other rows also leave room for their outlines.
                _top[b] = trunk ? line + spacing.LineToBoxGap + Outer(b) / 2 + et
                    : IsTextList(b)
                    ? (start == 0 ? line + spacing.LineToBoxGap + Outer(b) / 2 - 2 : rowBottom + spacing.VerticalGap)
                    : (start == 0 ? line + spacing.LineToBoxGap + Outer(b) / 2 + et : rowBottom + spacing.VerticalGap + EvenOuter(b) + et);
                lowest = Math.Max(lowest, PlaceBoxSubtree(b));
            }

            rowBottom = lowest;
            bottom = Math.Max(bottom, lowest);
        }

        if (trunk)
        {
            _rowLines[group] = rowLines.ToArray();
        }

        // Below co-managers, a second joining line; the groups below them hang from it (docs/rendering/assistants-and-co-managers.md).
        if (_chart.Groups[group].IsCoManager && boxes.Count > 0)
        {
            int low = int.MinValue;
            foreach (int b in boxes)
            {
                low = Math.Max(low, _top[b] + _height[b] + BoxExtent(b).Bottom);
            }

            _secondLine[group] = low + spacing.LineToBoxGap + Outer(boxes[0]) / 2;
            foreach (int below in _chart.Groups[group].CoManagerChildren)
            {
                int drop = (int)(_chart.Groups[below].Layout?.ExtraDrop ?? 0);
                int joining = _secondLine[group] + GapAbove(below) + drop;
                _joining[below] = joining;
                bottom = Math.Max(bottom, PlaceGroupVertically(below, joining));
            }
        }

        // A silent position stands on the line from the last box's middle down to the lowest reach of the boxes'
        // subtrees; the parent's other groups hang from it (docs/rendering/assistants-and-co-managers.md).
        foreach (int b in _chart.Groups[group].Boxes)
        {
            if (IsSilent(b))
            {
                _top[b] = boxes.Count > 0 ? Middle(boxes[boxes.Count - 1]) : line;
                _height[b] = Math.Max(0, bottom - _top[b]);
                bottom = Math.Max(bottom, PlaceBoxSubtree(b));
            }
        }

        return bottom;
    }

    /// <summary>
    /// A stack (style 6): its frame's top line is where a row's outlines would start, but with the larger half of the
    /// border's outer width; each box's rectangle starts that much below the frame or, after the first, the vertical
    /// gap + that much below the lowest reach of the subtree above; the frame's bottom line is the outer width below
    /// the last subtree's. Returns the frame's bottom (docs/rendering/lists-and-stacks.md).
    /// </summary>
    private int PlaceStackVertically(int group, int line)
    {
        var boxes = _chart.Groups[group].Boxes;
        int o = Outer(boxes[0]), larger = o - o / 2;
        int frame = line + _chart.DefaultLayout.LineToBoxGap + o / 2;
        int bottom = 0, after = larger;
        for (int i = 0; i < boxes.Count; i++)
        {
            int b = boxes[i];
            // Below a subtree, the smaller half; below a childless stacked box, the larger (they differ for a hairline).
            _top[b] = i == 0 ? frame + larger : bottom + _chart.DefaultLayout.VerticalGap + after;
            bottom = PlaceBoxSubtree(b);
            after = _chart.Boxes[b].ChildGroups.Count > 0 ? o / 2 : larger;
        }

        _frameTop[group] = frame;
        _frameBottom[group] = bottom + o;
        return _frameBottom[group];
    }

    /// <summary>
    /// A staggered row (style 1): the first, third… boxes hang from the joining line as a row's do; the others a
    /// second row lower, the vertical gap + their outline width below the first row's boxes. Every box's groups hang
    /// from below the lower row (docs/rendering/rows.md#staggered-rows).
    /// </summary>
    private int PlaceStaggeredVertically(int group, int line)
    {
        var spacing = _chart.DefaultLayout;
        var boxes = Placed(group);
        int upper = int.MinValue, lower = int.MinValue;
        for (int i = 0; i < boxes.Count; i += 2)
        {
            int b = boxes[i];
            var (_, et, _, eb) = Reach(b);
            _top[b] = line + spacing.LineToBoxGap + Outer(b) / 2 + et;
            upper = Math.Max(upper, _top[b] + _height[b] + eb);
        }

        for (int i = 1; i < boxes.Count; i += 2)
        {
            int b = boxes[i];
            var (_, et, _, eb) = Reach(b);
            _top[b] = upper + spacing.VerticalGap + EvenOuter(b) + et;
            lower = Math.Max(lower, _top[b] + _height[b] + eb);
        }

        int bottom = int.MinValue;
        foreach (int b in boxes)
        {
            bottom = Math.Max(bottom, PlaceBoxSubtree(b, lower));
        }

        return bottom;
    }

    /// <summary>
    /// Places a box's groups below it, or below <paramref name="from"/> when that is lower, and returns the lowest
    /// reach of its subtree.
    /// </summary>
    private int PlaceBoxSubtree(int box, int from = int.MinValue)
    {
        var spacing = _chart.DefaultLayout;
        var (_, _, _, eb) = Reach(box);
        int bottom = Math.Max(from, _top[box] + _height[box] + eb);
        int lowest = bottom;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            int drop = (int)(_chart.Groups[g].Layout?.ExtraDrop ?? 0);
            int gap = GapAbove(g);
            // A stacked box's groups hang from its rectangle's bottom.
            int line = IsStacked(box)
                ? _top[box] + _height[box] + gap + drop
                : bottom + gap + drop + Outer(box) / 2;
            _joining[g] = line;
            lowest = Math.Max(lowest, PlaceGroupVertically(g, line));
        }

        _subtreeBottom[box] = lowest;
        return lowest;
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

    // ----- horizontal placement ----------------------------------------------------------------------------------

    /// <summary>A horizontal band a subtree occupies: from Top to Bottom on the page, Left to Right of its root.</summary>
    private readonly struct Band
    {
        public Band(int top, int bottom, int left, int right)
        {
            Top = top;
            Bottom = bottom;
            Left = left;
            Right = right;
        }

        public int Top { get; }
        public int Bottom { get; }
        public int Left { get; }
        public int Right { get; }

        public bool Overlaps(in Band other) => Top < other.Bottom && other.Top < Bottom;
    }

    /// <summary>
    /// The space a subtree occupies, as bands at the heights its boxes and lines are. Subtrees are packed against
    /// each other band by band, so a column's boxes count at the heights they are, and a row's subtrees, whose levels
    /// line up, are packed level by level (docs/rendering/rows.md).
    /// </summary>
    private sealed class Shape
    {
        public readonly List<Band> Bands = new();
        private Dictionary<long, int>? _byHeight; // a band's index by its top and bottom, once there are many
        private int _reachLeft = int.MaxValue, _reachRight = int.MinValue; // drawn, but not packed against

        // How far the program's own outline of the shape reaches, which the chart is centred on: boxes count to their
        // rectangle ± their whole border, the rest as their bands, one less each side (docs/rendering/page.md).
        private int _outlineLeft = int.MaxValue, _outlineRight = int.MinValue;

        /// <summary>Something drawn from <paramref name="left"/> to <paramref name="right"/> that counts towards the
        /// shape's reach (its <see cref="Left"/> and <see cref="Right"/>) but not when packing against it.</summary>
        public void AddReach(int left, int right, int dx)
        {
            if (left <= right)
            {
                _reachLeft = Math.Min(_reachLeft, left + dx);
                _reachRight = Math.Max(_reachRight, right + dx);
                AddOutline(left, right, dx);
            }
        }

        /// <summary>A band, which counts towards the outline as it is.</summary>
        public void Add(Band band, int dx)
        {
            Merge(band, dx);
            AddOutline(band.Left, band.Right, dx);
        }

        /// <summary>A box's own band: its outline reaches <paramref name="further"/> beyond the band each side.</summary>
        public void AddBox(Band band, int further)
        {
            Merge(band, 0);
            AddOutline(band.Left - further, band.Right + further, 0);
        }

        /// <summary>A band packed against that doesn't reach beyond what the shape already holds.</summary>
        public void AddBlock(Band band) => Merge(band, 0);

        /// <summary>Something that only the program's outline of the shape reaches.</summary>
        public void AddOutlineOnly(int left, int right) => AddOutline(left, right, 0);

        private void AddOutline(int left, int right, int dx)
        {
            if (left != int.MaxValue)
            {
                _outlineLeft = Math.Min(_outlineLeft, left + dx);
            }

            if (right != int.MinValue)
            {
                _outlineRight = Math.Max(_outlineRight, right + dx);
            }
        }

        private void Merge(Band band, int dx)
        {
            var moved = new Band(band.Top, band.Bottom, band.Left + dx, band.Right + dx);
            long key = ((long)band.Top << 32) | (uint)band.Bottom;
            int i = -1;
            if (_byHeight != null)
            {
                _byHeight.TryGetValue(key, out i);
                if (!_byHeight.ContainsKey(key))
                {
                    i = -1;
                }
            }
            else
            {
                for (int k = 0; k < Bands.Count; k++)
                {
                    if (Bands[k].Top == band.Top && Bands[k].Bottom == band.Bottom)
                    {
                        i = k;
                        break;
                    }
                }
            }

            if (i >= 0)
            {
                var b = Bands[i];
                Bands[i] = new Band(b.Top, b.Bottom, Math.Min(b.Left, moved.Left), Math.Max(b.Right, moved.Right));
                return;
            }

            Bands.Add(moved);
            if (_byHeight != null)
            {
                _byHeight[key] = Bands.Count - 1;
            }
            else if (Bands.Count > 8)
            {
                _byHeight = new Dictionary<long, int>();
                for (int k = 0; k < Bands.Count; k++)
                {
                    _byHeight[((long)Bands[k].Top << 32) | (uint)Bands[k].Bottom] = k;
                }
            }
        }

        /// <summary>Moves the whole shape across by dx, in place.</summary>
        public void Shift(int dx)
        {
            if (dx == 0)
            {
                return;
            }

            for (int i = 0; i < Bands.Count; i++)
            {
                var b = Bands[i];
                Bands[i] = new Band(b.Top, b.Bottom, b.Left + dx, b.Right + dx);
            }

            if (_reachLeft <= _reachRight)
            {
                _reachLeft += dx;
                _reachRight += dx;
            }

            if (_outlineLeft <= _outlineRight)
            {
                _outlineLeft += dx;
                _outlineRight += dx;
            }
        }

        public void AddAll(Shape other, int dx)
        {
            foreach (var band in other.Bands)
            {
                Merge(band, dx);
            }

            if (other._reachLeft <= other._reachRight)
            {
                _reachLeft = Math.Min(_reachLeft, other._reachLeft + dx);
                _reachRight = Math.Max(_reachRight, other._reachRight + dx);
            }

            AddOutline(other._outlineLeft, other._outlineRight, dx);
        }

        public int Left
        {
            get
            {
                int left = _reachLeft;
                foreach (var b in Bands)
                {
                    left = Math.Min(left, b.Left);
                }

                return left;
            }
        }

        public int Right
        {
            get
            {
                int right = _reachRight;
                foreach (var b in Bands)
                {
                    right = Math.Max(right, b.Right);
                }

                return right;
            }
        }

        /// <summary>How far the program's outline of the shape reaches, one less each side, which the chart is centred
        /// on.</summary>
        public int OutlineLeft => _outlineLeft;

        public int OutlineRight => _outlineRight;
    }

    private int[] _lineX = Array.Empty<int>(); // per group: its first vertical line, relative to the parent's centre
    private int[] _lineX2 = Array.Empty<int>(); // per group: a style 4 group's second line (or int.MinValue)
    private int[] _frameLeft = Array.Empty<int>(); // per group: a stack's frame's left and right lines (or int.MinValue)
    private int[] _frameRight = Array.Empty<int>();
    private int[] _ownPush = Array.Empty<int>(); // per box: how far past its side a pairs group's last box stands

    /// <summary>A box's own band: its reach, relative to its centre.</summary>
    private Band OwnBand(int box)
    {
        var (el, et, er, eb) = Reach(box);
        int half = _width[box] / 2;
        int right = _width[box] - half + er;
        return new Band(_top[box] - et, _top[box] + _height[box] + eb, -half - el, right);
    }

    /// <summary>Lays out a box's subtree around it: its groups' boxes get centres relative to its own.</summary>
    private Shape Subtree(int box)
    {
        // The first group's shape is taken over as it is, so a deep chain doesn't copy its bands at every level.
        Shape? shape = null;
        foreach (int g in _chart.Boxes[box].ChildGroups)
        {
            var below = PlaceGroup(g, box);
            if (shape == null)
            {
                shape = below;
            }
            else
            {
                shape.AddAll(below, 0);
            }
        }

        shape ??= new Shape();
        // The program's outline of a box is its rectangle ± its whole border (docs/rendering/page.md): ⌊o/2⌋ beyond its
        // own band, which reaches o − ⌊o/2⌋ + gap + inner.
        shape.AddBox(OwnBand(box), Outer(box) / 2 - 1);
        return shape;
    }

    /// <summary>
    /// Places a group's boxes relative to its parent's centre (or, for the root group, to where a parent would be),
    /// and returns the group's shape relative to the same point.
    /// </summary>
    private Shape PlaceGroup(int group, int parent)
    {
        var boxes = _chart.Groups[group].Boxes;
        var shapes = new Shape[boxes.Count];
        for (int i = 0; i < boxes.Count; i++)
        {
            shapes[i] = Subtree(boxes[i]);
        }

        _lineX[group] = _lineX2[group] = _frameLeft[group] = _frameRight[group] = int.MinValue;
        if (_chart.Groups[group].IsCoManager)
        {
            // The groups below co-managers hang under the parent's stem, below the co-managers (docs/rendering/assistants-and-co-managers.md).
            var row = PlaceRow(group, parent, shapes);
            foreach (int below in _chart.Groups[group].CoManagerChildren)
            {
                row.AddAll(PlaceGroup(below, parent), 0);
            }

            return row;
        }

        return ArrangementOf(group) switch
        {
            Arrangement.Stack => PlaceStack(group, shapes),
            Arrangement.Column => PlaceColumn(group, parent, shapes),
            Arrangement.Pairs => PlacePairsAndSilent(group, parent, shapes),
            Arrangement.Fours => PlaceFours(group, parent, shapes),
            Arrangement.SplitRows => PlaceSplitRows(group, parent, shapes),
            _ => PlaceRow(group, parent, shapes),
        };
    }

    // A row (style 0): each subtree packed band by band against its left neighbours, the parent centred over them.
    private Shape PlaceRow(int group, int parent, Shape[] shapes)
    {
        var boxes = _chart.Groups[group].Boxes;
        var centres = new int[boxes.Count];
        var combined = shapes[0]; // the first subtree is the start of the row, at centre 0
        int gap = _chart.DefaultLayout.HorizontalGap;
        if (IsStaggered(group))
        {
            // A lower box's drop counts where it runs beside the upper boxes, so that they stand its near gap from
            // it: as x ± (⌊o/2⌋ − the even outer width), against which they are packed by the usual spacing
            // (docs/rendering/rows.md#staggered-rows).
            for (int i = 1; i < boxes.Count; i += 2)
            {
                int b = boxes[i], o = Outer(b);
                var (_, et, _, _) = Reach(b);
                shapes[i].AddBlock(new Band(_joining[group], _top[b] - et, EvenOuter(b) - o / 2, o / 2 - EvenOuter(b)));
            }

            // So does an upper box's stem, down past the lower boxes to its groups' joining line. A column's own line
            // is already in its shape.
            for (int i = 0; i < boxes.Count; i += 2)
            {
                int b = boxes[i], o = Outer(b);
                var groups = _chart.Boxes[b].ChildGroups;
                if (groups.Count == 0 || (ArrangementOf(groups[0]) == Arrangement.Column && !HangsFromStem(groups[0])))
                {
                    continue;
                }

                var (_, _, _, eb) = Reach(b);
                shapes[i].AddBlock(new Band(_top[b] + _height[b] + eb, _joining[groups[0]], EvenOuter(b) - o / 2, o / 2 - EvenOuter(b)));
            }
        }

        for (int i = 0; i < boxes.Count; i++)
        {
            int centre = 0;
            if (i > 0)
            {
                int spacing = gap + EvenOuter(boxes[i]);
                centre = int.MinValue;
                foreach (var b in shapes[i].Bands)
                {
                    foreach (var a in combined.Bands)
                    {
                        if (a.Overlaps(b))
                        {
                            centre = Math.Max(centre, a.Right - b.Left + spacing);
                        }
                    }
                }

                if (centre == int.MinValue)
                {
                    centre = combined.Right - shapes[i].Left + spacing; // nothing at the same heights
                }

                centre += (int)_chart.Boxes[boxes[i]].Record.SpaceBefore; // 0x0051 offset 20: not before the first
            }

            centres[i] = centre;
            if (i > 0)
            {
                combined.AddAll(shapes[i], centre);
            }
        }

        // A group below co-managers is centred on the stem by its own row, even under a top-level box.
        var parentGroup = _chart.Groups[group].ParentGroup;
        bool belowCoManagers = parentGroup >= 0 && _chart.Groups[parentGroup].IsCoManager;
        bool wholeSpan = !belowCoManagers && parent >= 0 && _chart.Boxes[parent].Group == _chart.RootGroup;
        int middle = RowParentCentre(group, centres, combined, wholeSpan);
        if (parent < 0)
        {
            _rootStem = 0; // where a parent would be: the boxes are placed around it
        }

        for (int i = 0; i < boxes.Count; i++)
        {
            _centre[boxes[i]] = centres[i] - middle;
        }

        if (IsStaggered(group) && _chart.Boxes[boxes[0]].ChildGroups.Count > 0)
        {
            // When a staggered row's first box has groups below it, the program's outline reaches a box's width left of
            // the stem's mirror image about its centre: the width of its reach, less 2 and plus twice the larger half of
            // its border's outer width; the near gap further when the boxes below stand right of their line (styles 2,
            // 5 and 12). That moves the chart on the page but packs nothing (docs/rendering/rows.md#staggered-rows).
            int first = boxes[0], o = Outer(first), below = _chart.Boxes[first].ChildGroups[0];
            var own = OwnBand(first);
            int stem = ArrangementOf(below) == Arrangement.Column && !HangsFromStem(below) ? _lineX[below] : 0;
            combined.AddOutlineOnly(centres[0] - stem + 2 * own.Left + 1 - EvenOuter(first), int.MinValue);
        }

        combined.Shift(-middle);
        return combined;
    }

    /// <summary>
    /// Where the parent goes over a row, relative to its first box's centre: midway across the children's own boxes,
    /// or, for a top-level box, across all of their subtrees; kept 10 inside the end boxes' centres (docs/rendering/rows.md).
    /// </summary>
    private int RowParentCentre(int group, int[] centres, Shape combined, bool wholeSpan)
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

        int min, max;
        if (wholeSpan)
        {
            min = combined.Left;
            max = combined.Right;
        }
        else
        {
            min = int.MaxValue;
            max = int.MinValue;
            var boxes = _chart.Groups[group].Boxes;
            for (int i = 0; i < boxes.Count; i++)
            {
                var own = OwnBand(boxes[i]);
                min = Math.Min(min, centres[i] + own.Left);
                max = Math.Max(max, centres[i] + own.Right);
            }
        }

        int centre = FloorHalf(min + max);
        return Math.Max(first + EndInset, Math.Min(last - EndInset, centre));
    }

    /// <summary>
    /// How far a box's nearest edge is from its line in a column arrangement: the horizontal gap + half its outline
    /// width (a column's boxes can be one nearer, see <see cref="PlaceColumn"/>).
    /// </summary>
    private int Near(int box, int count, Arrangement arrangement) =>
        _chart.DefaultLayout.HorizontalGap + Outer(box) / 2;

    /// <summary>
    /// How much further from its line a box must go so that nothing in its subtree crosses the line, counting only
    /// what is at the heights the line runs: a subtree may spread under a neighbour lower down.
    /// </summary>
    private static int Clearance(Shape shape, Band own, bool rightOfLine, int lineTop, int lineBottom)
    {
        var line = new Band(lineTop, lineBottom, 0, 0);
        int extra = 0;
        foreach (var b in shape.Bands)
        {
            if (b.Overlaps(line))
            {
                extra = Math.Max(extra, rightOfLine ? own.Left - b.Left : b.Right - own.Right);
            }
        }

        return extra;
    }

    /// <summary>Where a column's line starts: the parent's outline bottom, or for the root group its first box's middle.</summary>
    private int LineTop(int group, int parent) =>
        parent >= 0 ? StemTop(parent) : Middle(Placed(group)[0]);

    /// <summary>The gap above a group's joining line, <c>0x0054</c> offset 10: the group's first box's own value.</summary>
    private int GapAbove(int group)
    {
        var boxes = _chart.Groups[group].Boxes;
        var layout = boxes.Count > 0 ? _chart.Boxes[boxes[0]].Layout : null;
        return (int)(layout ?? _chart.DefaultLayout).ParentToLineGap;
    }

    /// <summary>A group's boxes without its silent positions, which aren't drawn or arranged with the others.</summary>
    private List<int> Placed(int group)
    {
        var boxes = _chart.Groups[group].Boxes;
        bool any = false;
        foreach (int b in boxes)
        {
            any |= IsSilent(b);
        }

        return any ? boxes.FindAll(b => !IsSilent(b)) : boxes;
    }

    /// <summary>
    /// Where the lines down from a box start: its outline's bottom; for a stacked box, its rectangle's bottom less the
    /// larger half of its border's outer width.
    /// </summary>
    private int StemTop(int box)
    {
        if (IsSilent(box))
        {
            return _top[box]; // it continues the line from the last box's middle
        }

        if (IsStacked(box))
        {
            int o = Outer(box);
            return _top[box] + _height[box] - (o - o / 2);
        }

        if (IsTextList(box))
        {
            // As its branch does, a text list's stem starts ⌈o/2⌉ − 1 above its box's bottom (docs/rendering/lists-and-stacks.md).
            int o = BorderWidths(_chart.Boxes[box].Border.Style).Outer;
            return _top[box] + _height[box] - (o - o / 2) + 1;
        }

        return _top[box] + _height[box] + BoxExtent(box).Bottom;
    }

    /// <summary>
    /// A column (style 2): the line comes down from the parent's rectangle left + ⌊(width − 6<i>t</i>) / 8⌋, with
    /// <i>t</i> its border's whole width (outer + gap + inner), and the boxes
    /// stack to its right with their left edges lined up, far enough right that no subtree crosses the line.
    /// </summary>
    /// <summary>
    /// Where a column's line leaves a rounded or octagonal parent (the program at <c>0x423619</c>), in the parent's
    /// own terms: from the left of its outline grown by half its outer width, rounded up, each side, that rectangle's
    /// width / 8, or, when the shape's corner for that rectangle is larger, the corner + 3.
    /// </summary>
    private int ShapedColumnLine(int parent, int left, BorderRecord.BoxShape shape)
    {
        var (el, et, er, eb) = BoxExtent(parent);
        int grow = Outer(parent) - Outer(parent) / 2;
        int width = _width[parent] + el + er + 2 * grow, height = _height[parent] + et + eb + 2 * grow;
        int offset = width / 8;
        int corner = ChartDrawing.Corner(width, height, shape == BorderRecord.BoxShape.Rounded ? 0.25 : 0.2);
        return left - el - grow + (corner > offset ? corner + 3 : offset);
    }

    /// <summary>
    /// Where a line with its boxes on its left (style 16) leaves a rounded or octagonal parent, in the parent's own
    /// terms: in from the right of the same grown rectangle by its width / 8 when the corner is at least that, and
    /// otherwise by the corner + 3, the other way round from <see cref="ShapedColumnLine"/>
    /// (docs/rendering/columns.md#style-16).
    /// </summary>
    private int MirroredShapedColumnLine(int parent, int left, BorderRecord.BoxShape shape)
    {
        var (el, et, er, eb) = BoxExtent(parent);
        int grow = Outer(parent) - Outer(parent) / 2;
        int width = _width[parent] + el + er + 2 * grow, height = _height[parent] + et + eb + 2 * grow;
        int corner = ChartDrawing.Corner(width, height, shape == BorderRecord.BoxShape.Rounded ? 0.25 : 0.2);
        int offset = width / 8;
        return left - el - grow + width - (corner >= offset ? offset : corner + 3);
    }

    private Shape PlaceColumn(int group, int parent, Shape[] shapes)
    {
        var boxes = _chart.Groups[group].Boxes;
        // The Org Plus styles 16 and 22 hang the boxes left of the line, as mirror images of 2 and 12; 12 and 22 hang
        // the line from a short horizontal under the parent's centre, with the boxes lined up under the parent
        // (docs/rendering/columns.md#the-org-plus-columns).
        bool leftOfLine = BoxesLeftOfLine(group), hung = parent >= 0 && HangsFromStem(group);
        int side = leftOfLine ? -1 : 1;
        int line = 0;
        if (parent >= 0 && !hung)
        {
            int width = _width[parent], left = -(width / 2);
            var (outer, gap, inner) = BorderWidths(_chart.Boxes[parent].Border.Style);
            var parentShape = _chart.Boxes[parent].Border.Shape;
            int offset = IsTextList(parent) ? (width - 7) / 8 // a text list's box: its text's width / 8, rounded up
                : IsStacked(parent) ? width / 8 // a stacked box: whatever its border
                : parentShape != BorderRecord.BoxShape.Rectangle ? ShapedColumnLine(parent, left, parentShape) - left
                : FloorDiv(width - 6 * (outer + gap + inner), 8);
            // Boxes left of the line mirror it under a bordered parent; under one without a border it stays where
            // style 2 has it (docs/rendering/columns.md#the-org-plus-columns).
            line = !leftOfLine || outer + gap + inner == 0 || IsTextList(parent) ? left + offset
                : parentShape != BorderRecord.BoxShape.Rectangle && !IsTextList(parent) && !IsStacked(parent)
                    ? MirroredShapedColumnLine(parent, left, parentShape)
                    : left + width - offset;
        }

        int top = hung ? _joining[group] : LineTop(group, parent), bottom = Middle(boxes[boxes.Count - 1]);
        int need = 0, overhang = 0;
        int below = int.MinValue; // how far what is below the boxes reaches behind them
        for (int i = 0; i < boxes.Count; i++)
        {
            var own = OwnBand(boxes[i]);
            need = Math.Max(need, Clearance(shapes[i], own, !leftOfLine, top, bottom));
            overhang = Math.Max(overhang, leftOfLine ? shapes[i].Right - own.Right : own.Left - shapes[i].Left);
            foreach (var b in shapes[i].Bands)
            {
                if (b.Top >= own.Bottom)
                {
                    below = Math.Max(below, leftOfLine ? b.Right - own.Right : own.Left - b.Left);
                }
            }
        }

        // The boxes are half the line's pen width nearer the line when every box but the last has a column or text
        // list (style 2 or 5) below it, so always for a column of one box. Boxes left of their line are nearer only
        // then (docs/rendering/columns.md).
        int pen = Math.Max(1, new GroupPens(_chart, _chart.Groups[group]).Thickness);
        bool nearer = true;
        for (int i = 0; i < boxes.Count - 1; i++)
        {
            nearer &= !leftOfLine && _chart.Boxes[boxes[i]].ChildGroups.Exists(IsPlainColumn);
        }

        // A hung line (styles 12 and 22) clears what is below its boxes by the gap + 1, whatever their borders, rather
        // than by their near gap (docs/rendering/columns.md#the-org-plus-columns).
        int horizontalGap = _chart.DefaultLayout.HorizontalGap;
        int Distance(int box) => hung
            ? Math.Max(Near(box, boxes.Count, Arrangement.Column) - (nearer ? pen / 2 : 0), need > 0 ? horizontalGap + 1 + need : 0)
            : Near(box, boxes.Count, Arrangement.Column) + need - (nearer ? pen / 2 : 0);
        if (hung)
        {
            // The boxes' near edges line up with the parent's, and the line stands off from them.
            var own = OwnBand(parent);
            line = leftOfLine ? own.Right - _width[parent] % 2 + Distance(boxes[0]) : own.Left - Distance(boxes[0]);
        }

        var shape = new Shape();
        int reach = leftOfLine ? int.MinValue : int.MaxValue;
        for (int i = 0; i < boxes.Count; i++)
        {
            int edge = line + side * Distance(boxes[i]);
            int centre = edge - (leftOfLine ? OwnBand(boxes[i]).Right : OwnBand(boxes[i]).Left);
            _centre[boxes[i]] = centre;
            shape.AddAll(shapes[i], centre);
            reach = leftOfLine ? Math.Max(reach, centre + shapes[i].OutlineRight) : Math.Min(reach, centre + shapes[i].OutlineLeft);
        }

        _lineX[group] = line;
        if (parent < 0 && HangsFromStem(group))
        {
            // The stem of top-level boxes hung from one (styles 12 and 22) is the first box's centre, where its parent
            // would be; for the other columns it is the line (docs/rendering/page.md#the-saved-anchor).
            _rootStem = _centre[boxes[0]];
        }

        // A column's or text list's line reaches half its pen width left, less one, beside packed boxes; twice that for
        // the line to a single box with nothing below, and for a style 22 line whose boxes are nearer (measured with
        // pens 1 to 8, docs/rendering/columns.md#how-far-a-line-reaches).
        bool single = boxes.Count == 1 && _chart.Boxes[boxes[0]].ChildGroups.Count == 0;
        AddLine(shape, group, top, bottom, line, single || (hung && leftOfLine && nearer) ? 2 : 1, leftOfLine);
        if (hung)
        {
            // The horizontal from under the parent's centre to the line.
            shape.Add(new Band(top, top, line < 0 ? line + 1 : 0, line > 0 ? line - 1 : 0), 0);
        }

        // To what is beside it, the column counts as a block as far out as its subtrees reach at the heights its line
        // runs (the column routine's needs, docs/rendering/columns.md).
        AddBlock(shape, boxes, shapes, leftOfLine ? 0 : 1, top, bottom, 1);

        // When what is below a box reaches behind it at least as far as the box itself, and as far as moving the column
        // out has cleared, the program keeps that clear on the other side of the line instead, the gap and half the
        // line's pen further (docs/rendering/columns.md#overhang).
        if (overhang > need || (below >= 0 && below >= need))
        {
            shape.Add(leftOfLine ? new Band(top, Math.Max(top, bottom), line, reach + horizontalGap + pen / 2)
                : new Band(top, Math.Max(top, bottom), reach - horizontalGap - pen / 2, line), 0);
        }

        return shape;
    }

    /// <summary>
    /// The least centre at which a subtree clears others already placed, band by band, the horizontal gap + its
    /// outline width apart, as subtrees in a row are packed. Subtrees on the two sides of a column's line are packed
    /// against each other this way where they are at the same heights; a box right of a line also clears the whole
    /// subtree left of it in its row.
    /// </summary>
    private int Spacing(int box) => _chart.DefaultLayout.HorizontalGap + EvenOuter(box);

    private int Clear(List<(Shape Shape, int Centre)> placed, Shape shape, int box, int centre, int spacing = -1)
    {
        spacing = spacing < 0 ? Spacing(box) : spacing;
        foreach (var (other, at) in placed)
        {
            foreach (var b in shape.Bands)
            {
                foreach (var a in other.Bands)
                {
                    if (a.Overlaps(b))
                    {
                        centre = Math.Max(centre, at + a.Right - b.Left + spacing);
                    }
                }
            }
        }

        return centre;
    }

    /// <summary>
    /// Pairs (style 3): the line comes down from the parent's centre, with the first, third… boxes to its left and
    /// the second, fourth… to its right, each side's edges lined up against the line. The right side moves out as
    /// far as its subtrees need to clear the left side's.
    /// </summary>
    /// <summary>Pairs, with any silent position on the line and its subtree below the others.</summary>
    private Shape PlacePairsAndSilent(int group, int parent, Shape[] shapes)
    {
        var all = _chart.Groups[group].Boxes;
        var boxes = Placed(group);
        if (ReferenceEquals(boxes, all))
        {
            return PlacePairs(group, parent, boxes, shapes, int.MinValue);
        }

        var placedShapes = new Shape[boxes.Count];
        for (int i = 0, k = 0; i < all.Count; i++)
        {
            if (!IsSilent(all[i]))
            {
                placedShapes[k++] = shapes[i];
            }
        }

        // The line runs on through the silent position to the groups below it, so the boxes' subtrees clear it down
        // to there.
        int lineBottom = int.MinValue;
        foreach (int b in all)
        {
            if (IsSilent(b) && _chart.Boxes[b].ChildGroups.Count > 0)
            {
                lineBottom = Math.Max(lineBottom, _top[b] + _height[b]);
            }
        }

        var shape = PlacePairs(group, parent, boxes, placedShapes, lineBottom);
        for (int i = 0; i < all.Count; i++)
        {
            if (IsSilent(all[i]))
            {
                _centre[all[i]] = _lineX[group];
                shape.AddAll(shapes[i], _lineX[group]);
            }
        }

        return shape;
    }

    private Shape PlacePairs(int group, int parent, List<int> boxes, Shape[] shapes, int lineBottom)
    {
        int top = LineTop(group, parent), bottom = Math.Max(Middle(boxes[boxes.Count - 1]), lineBottom);
        int needLeft = 0, needRight = 0;
        for (int i = 0; i < boxes.Count; i++)
        {
            bool right = i % 2 == 1;
            int need = Clearance(shapes[i], OwnBand(boxes[i]), right, top, bottom);
            if (right)
            {
                needRight = Math.Max(needRight, need);
            }
            else
            {
                needLeft = Math.Max(needLeft, need);
            }
        }

        var shape = new Shape();
        var left = new List<(Shape, int)>();
        for (int i = 0; i < boxes.Count; i += 2)
        {
            int centre = -Near(boxes[i], boxes.Count, Arrangement.Pairs) - needLeft - OwnBand(boxes[i]).Right;
            _centre[boxes[i]] = centre;
            left.Add((shapes[i], centre));
            shape.AddAll(shapes[i], centre);
        }

        // The right side stands as far from the line as the group's last box's subtree below starts right of the
        // box's own left, + 1, when that box is on the right and that is more than the near gap (docs/rendering/columns.md).
        for (int i = boxes.Count - 1; i == boxes.Count - 1 && i % 2 == 1; i++)
        {
            var own = OwnBand(boxes[i]);
            int below = int.MaxValue;
            foreach (var band in shapes[i].Bands)
            {
                if (band.Top >= own.Bottom)
                {
                    below = Math.Min(below, band.Left);
                }
            }

            if (below != int.MaxValue)
            {
                needRight = Math.Max(needRight, below - own.Left + 1 - Near(boxes[i], boxes.Count, Arrangement.Pairs));
            }
        }

        // The program's column routine (0x41D011) also keeps the right side as far beyond the near gap as any right
        // subtree but the last row's reaches left of its box, and, when the last box is on the right, as the gap its
        // subtree leaves when packed against the left side (the horizontal gap apart) less twice that gap: measured
        // from the left box, but added beyond the left side's push (docs/rendering/columns.md).
        int gap = _chart.DefaultLayout.HorizontalGap;
        for (int i = 1; i < boxes.Count - 2 + boxes.Count % 2; i += 2)
        {
            needRight = Math.Max(needRight, OwnBand(boxes[i]).Left - shapes[i].Left);
        }

        if (boxes.Count % 2 == 0)
        {
            int last = boxes.Count - 1;
            var own = OwnBand(boxes[last]);
            int packed = Clear(left, shapes[last], boxes[last], int.MinValue, gap);
            if (packed != int.MinValue)
            {
                int leftEdge = left[last / 2].Item2 + OwnBand(boxes[last - 1]).Right;
                int reach = own.Left - shapes[last].Left;
                needRight = Math.Max(needRight, packed + own.Left - reach - leftEdge - 2 * gap);
            }
        }

        // Each right box pushes the side out as far as it needs to clear what is left of the line. But the group's
        // last box, on the right, keeps the push its subtree's packing gives it: the side stays where the rest put it,
        // and that box alone stands further out (docs/rendering/columns.md).
        int lastPush = 0;
        for (int i = 1; i < boxes.Count; i += 2)
        {
            var own = OwnBand(boxes[i]);
            int centre = Near(boxes[i], boxes.Count, Arrangement.Pairs) + needRight - own.Left;
            int packed = Clear(left, shapes[i], boxes[i], centre);
            int cleared = centre;
            if (_chart.Boxes[boxes[i]].ChildGroups.Count > 0)
            {
                // A box with groups below clears the whole subtree beside it in its row, as a bounding box
                // (docs/rendering/columns.md); a childless one only what is at its own height.
                var (beside, at) = left[i / 2];
                cleared = Math.Max(cleared, at + beside.Right + Spacing(boxes[i]) - own.Left);
            }

            if (i == boxes.Count - 1 && boxes.Count > 2)
            {
                needRight += cleared - centre;
                lastPush = Math.Max(0, packed - cleared);
            }
            else
            {
                needRight += Math.Max(packed, cleared) - centre;
            }
        }

        for (int i = 1; i < boxes.Count; i += 2)
        {
            int centre = Near(boxes[i], boxes.Count, Arrangement.Pairs) + needRight - OwnBand(boxes[i]).Left
                + (i == boxes.Count - 1 ? lastPush : 0);
            _centre[boxes[i]] = centre;
            _ownPush[boxes[i]] = i == boxes.Count - 1 ? lastPush : 0;
            shape.AddAll(shapes[i], centre);
        }

        // To what is beside the group, each side counts as a block as far out as its subtrees reach at the heights
        // the line runs, from its first box's top down (the column routine's needs, docs/rendering/columns.md).
        AddBlock(shape, boxes, shapes, 0, top, bottom);
        AddBlock(shape, boxes, shapes, 1, top, bottom);

        _lineX[group] = 0;
        AddLine(shape, group, top, bottom, 0);
        return shape;
    }

    /// <summary>
    /// Split rows (style 8): rows of four hung from a trunk down from the parent's centre, two boxes either side. The
    /// columns nearest the trunk stand as a pairs group's sides do; the outer two are packed against them as a row's
    /// boxes are. A half with only one column has it nearest the trunk (docs/rendering/columns.md#trunks).
    /// </summary>
    private Shape PlaceSplitRows(int group, int parent, Shape[] shapes)
    {
        var boxes = _chart.Groups[group].Boxes;
        int top = LineTop(group, parent), bottom = Middle(boxes[boxes.Count - 1]);
        int columns = Math.Min(4, boxes.Count), leftColumns = Math.Min(2, columns);
        // Each half's columns, nearest the trunk first.
        var halves = new[] { new List<int>(), new List<int>() };
        for (int c = leftColumns - 1; c >= 0; c--)
        {
            halves[0].Add(c);
        }

        for (int c = 2; c < columns; c++)
        {
            halves[1].Add(c);
        }

        var shape = new Shape();
        var placed = new List<(Shape, int)>();
        for (int side = 0; side < 2; side++)
        {
            bool right = side == 1;
            foreach (int column in halves[side])
            {
                bool nearest = column == halves[side][0];
                int edge = right ? int.MinValue : int.MaxValue; // the column's edge nearest the trunk
                for (int i = column; i < boxes.Count; i += 4)
                {
                    var own = OwnBand(boxes[i]);
                    int at;
                    if (nearest)
                    {
                        int near = Near(boxes[i], boxes.Count, Arrangement.Pairs) + Clearance(shapes[i], own, right, top, bottom);
                        if (right && i == boxes.Count - 1)
                        {
                            // As in pairs, the group's last box stands further out when what is below it starts well
                            // right of its own left (docs/rendering/columns.md#the-right-side-can-stand-off-further).
                            int below = int.MaxValue;
                            foreach (var band in shapes[i].Bands)
                            {
                                if (band.Top >= own.Bottom)
                                {
                                    below = Math.Min(below, band.Left);
                                }
                            }

                            if (below != int.MaxValue)
                            {
                                near = Math.Max(near, below - own.Left + 1);
                            }
                        }

                        // The right half's also clears the left half's subtrees, as a pairs group's right side does.
                        int packed = right ? Clear(placed, shapes[i], boxes[i], int.MinValue) : int.MinValue;
                        at = right ? (packed == int.MinValue ? near : Math.Max(near, packed + own.Left)) : -near;
                        int beside = i - column + leftColumns - 1; // the box left of the trunk in its row
                        if (right && _chart.Boxes[boxes[i]].ChildGroups.Count > 0 && beside >= 0)
                        {
                            // A box with groups below clears the whole subtree beside it in its row, as in pairs.
                            at = Math.Max(at, _centre[boxes[beside]] + shapes[beside].Right + Spacing(boxes[i]));
                        }
                    }
                    else
                    {
                        // Packed against the columns placed so far, as a row's boxes are.
                        int centre = right ? Clear(placed, shapes[i], boxes[i], int.MinValue) : ClearMirrored(placed, shapes[i], boxes[i]);
                        if (centre == (right ? int.MinValue : int.MaxValue))
                        {
                            continue; // nothing placed at its heights
                        }

                        at = right ? centre + own.Left : centre + own.Right;
                    }

                    edge = right ? Math.Max(edge, at) : Math.Min(edge, at);
                }

                if (edge == (right ? int.MinValue : int.MaxValue))
                {
                    // Nothing placed beside any of the column's boxes: past everything placed.
                    edge = right ? shape.Right + Spacing(boxes[column]) : shape.Left - Spacing(boxes[column]);
                }

                for (int i = column; i < boxes.Count; i += 4)
                {
                    var own = OwnBand(boxes[i]);
                    int centre = right ? edge - own.Left : edge - own.Right;
                    _centre[boxes[i]] = centre;
                    placed.Add((shapes[i], centre));
                    shape.AddAll(shapes[i], centre);
                }
            }
        }

        _lineX[group] = 0;
        AddLine(shape, group, top, bottom, 0);
        return shape;
    }

    /// <summary>
    /// The greatest centre at which a subtree clears others already placed, as <see cref="Clear"/> does rightwards;
    /// int.MaxValue when nothing placed is at its heights.
    /// </summary>
    private int ClearMirrored(List<(Shape Shape, int Centre)> placed, Shape shape, int box)
    {
        int spacing = Spacing(box), centre = int.MaxValue;
        foreach (var (other, at) in placed)
        {
            foreach (var b in shape.Bands)
            {
                foreach (var a in other.Bands)
                {
                    if (a.Overlaps(b))
                    {
                        centre = Math.Min(centre, at + a.Left - b.Right - spacing);
                    }
                }
            }
        }

        return centre;
    }

    /// <summary>A pairs side's block: the boxes from <paramref name="first"/> on, every other one.</summary>
    private void AddBlock(Shape shape, List<int> boxes, Shape[] shapes, int first, int top, int bottom, int step = 2)
    {
        var line = new Band(top, bottom, 0, 0);
        int blockTop = int.MaxValue, blockBottom = int.MinValue, left = int.MaxValue, right = int.MinValue;
        for (int i = step == 1 ? 0 : first; i < boxes.Count; i += step)
        {
            blockTop = Math.Min(blockTop, OwnBand(boxes[i]).Top);
            foreach (var band in shapes[i].Bands)
            {
                if (band.Overlaps(line))
                {
                    blockBottom = Math.Max(blockBottom, band.Bottom);
                    left = Math.Min(left, _centre[boxes[i]] + band.Left);
                    right = Math.Max(right, _centre[boxes[i]] + band.Right);
                }
            }
        }

        if (blockBottom != int.MinValue)
        {
            shape.AddBlock(first == 0 ? new Band(blockTop, blockBottom, left, left + 1) : new Band(blockTop, blockBottom, right - 1, right));
        }
    }

    /// <summary>
    /// Fours (style 4): two lines hung from a joining line under the parent, each with a column either side, the
    /// boxes going left of the first line, right of it, left of the second, right of it, then the next row. The two
    /// middle columns' boxes are the horizontal gap + an outline width apart, each column moves out as far as its
    /// subtrees need to clear the column before it, and the parent is midway between the lines; with only two boxes,
    /// it is where the second line would be, a near gap right of the second box.
    /// </summary>
    private Shape PlaceFours(int group, int parent, Shape[] shapes)
    {
        var boxes = _chart.Groups[group].Boxes;
        int top = _joining[group];
        var lineBottom = new[] { top, top };
        for (int i = 0; i < boxes.Count; i++)
        {
            int line = i % 4 < 2 ? 0 : 1;
            lineBottom[line] = Math.Max(lineBottom[line], Middle(boxes[i]));
        }

        var need = new int[4];
        var width = new int[4];
        for (int i = 0; i < boxes.Count; i++)
        {
            int slot = i % 4;
            var own = OwnBand(boxes[i]);
            need[slot] = Math.Max(need[slot], Clearance(shapes[i], own, slot % 2 == 1, top, lineBottom[slot / 2]));
            width[slot] = Math.Max(width[slot], own.Right - own.Left);
        }

        int near = Near(boxes[0], boxes.Count, Arrangement.Fours);
        int half = (_chart.DefaultLayout.HorizontalGap + Outer(boxes[0])) / 2;
        var centres = new int[boxes.Count];
        var placed = new List<(Shape, int)>();
        var firstColumn = new List<(Shape, int)>();

        // Working from the first line at 0, each column in turn: its boxes lined up against their line, moved out
        // as far as their subtrees need to clear the columns placed before.
        int line1 = 0, line2 = 0;
        for (int slot = 0; slot < 4; slot++)
        {
            int line = slot < 2 ? line1 : line2;
            if (slot == 2)
            {
                // The middle: slot 2's widest box the gap + an outline width right of slot 1's widest.
                line2 = line1 + near + need[1] + width[1] + 2 * half + width[2] + need[2] + near;
                line = line2;
            }

            int extra = 0;
            for (int i = slot; i < boxes.Count; i += 4)
            {
                var own = OwnBand(boxes[i]);
                int centre = slot % 2 == 0 ? line - near - need[slot] - own.Right : line + near + need[slot] - own.Left;
                int cleared = Clear(placed, shapes[i], boxes[i], centre);
                if (slot == 2)
                {
                    // The program packs the middle columns against the first with the boxes the horizontal gap apart,
                    // then sets them the near gaps apart: the first column counts 22 further right (docs/rendering/columns.md).
                    cleared = Math.Max(cleared, Clear(firstColumn, shapes[i], boxes[i], centre));
                }

                if (slot % 2 == 1 && _chart.Boxes[boxes[i]].ChildGroups.Count > 0)
                {
                    // A box with groups below right of its line clears the whole subtree left of the line in its row,
                    // as a bounding box; a childless one only what is at its own height (docs/rendering/columns.md).
                    int beside = i - 1;
                    cleared = Math.Max(cleared, centres[beside] + shapes[beside].Right + Spacing(boxes[i]) - own.Left);
                }

                extra = Math.Max(extra, cleared - centre);
            }

            if (slot == 2)
            {
                line2 += extra; // the second line moves out with its left column
                line = line2;
                extra = 0;
            }

            need[slot] += slot % 2 == 1 ? extra : 0;
            for (int i = slot; i < boxes.Count; i += 4)
            {
                var own = OwnBand(boxes[i]);
                centres[i] = slot % 2 == 0 ? line - near - need[slot] - own.Right : line + near + need[slot] - own.Left;
                placed.Add((shapes[i], centres[i]));
                if (slot == 0)
                {
                    firstColumn.Add((shapes[i], centres[i] + _chart.DefaultLayout.HorizontalGap));
                }
            }
        }

        // The parent goes midway between the lines; with two boxes, a near gap right of the second.
        int middle = boxes.Count == 2
            ? line1 + near + need[1] + width[1] + near
            : FloorHalf(line1 + line2);
        var shape = new Shape();
        for (int i = 0; i < boxes.Count; i++)
        {
            _centre[boxes[i]] = centres[i] - middle;
            shape.AddAll(shapes[i], centres[i] - middle);
        }

        _lineX[group] = line1 - middle;
        AddLine(shape, group, top, lineBottom[0], line1 - middle);
        // A group with groups below is packed against what is beside it by the column routine's needs, which stop at
        // the boxes and their subtrees: a second line with nothing right of it then only counts towards the chart's
        // reach. Without groups below, its lines count, even the second line a group of two doesn't draw, where the
        // parent is (docs/rendering/columns.md).
        bool byNeeds = boxes.Exists(b => _chart.Boxes[b].ChildGroups.Count > 0);
        if (boxes.Count > 3 || boxes.Count == 3 && !byNeeds)
        {
            _lineX2[group] = line2 - middle;
            AddLine(shape, group, top, lineBottom[1], line2 - middle);
        }
        else if (boxes.Count == 3)
        {
            _lineX2[group] = line2 - middle;
            shape.AddReach(line2 - middle - 1, line2 - middle - 1, 0);
        }
        else if (boxes.Count == 2 && !byNeeds)
        {
            AddLine(shape, group, top, lineBottom[0], 0);
        }

        return shape;
    }

    /// <summary>
    /// A stack (style 6): each box's subtree is centred within the widest of them (halves to the left), the parent is
    /// over the middle of that width (halves to the left), and the frame is drawn the boxes' border's outer width
    /// outside it. Boxes beside the stack are packed against its frame's lines (docs/rendering/lists-and-stacks.md).
    /// </summary>
    private Shape PlaceStack(int group, Shape[] shapes)
    {
        var boxes = _chart.Groups[group].Boxes;

        // The program sizes the frame with the boxes' rectangles lined up on the left: the furthest any subtree
        // reaches left of its box's rectangle plus the furthest any reaches right of it. Each subtree is centred in
        // that width, so the frame is wider than the widest subtree when one reaches furthest left and another
        // furthest right (docs/rendering/lists-and-stacks.md).
        int reachLeft = int.MinValue, reachRight = int.MinValue;
        bool rightFromSubtree = false;
        for (int i = 0; i < boxes.Count; i++)
        {
            int rectLeft = -(_width[boxes[i]] / 2);
            reachLeft = Math.Max(reachLeft, rectLeft - shapes[i].Left);
            if (shapes[i].Right - rectLeft > reachRight)
            {
                reachRight = shapes[i].Right - rectLeft;
                rightFromSubtree = _chart.Boxes[boxes[i]].ChildGroups.Count > 0;
            }
        }

        int o = Outer(boxes[0]);
        // The program measures the subtrees' right side at their outlines, which for a hairline is one short of the
        // reach the packing uses (docs/rendering/reach.md).
        int span = reachLeft + reachRight - (rightFromSubtree ? o % 2 : 0);
        int left = -((reachLeft + reachRight) / 2); // the parent goes over the middle of the reaches
        var shape = new Shape();
        for (int i = 0; i < boxes.Count; i++)
        {
            int centre = left + (span - (shapes[i].Right - shapes[i].Left)) / 2 - shapes[i].Left;
            _centre[boxes[i]] = centre;
            shape.AddAll(shapes[i], centre);
        }

        // The frame is the outer width outside that; half of it less when every box has a column or text list below.
        bool allColumns = boxes.TrueForAll(b => _chart.Boxes[b].ChildGroups.Exists(IsPlainColumn));
        int margin = allColumns ? o - o / 2 : o;
        _frameLeft[group] = left - margin;
        _frameRight[group] = left + span + margin;
        shape.Add(new Band(_frameTop[group], _frameBottom[group], _frameLeft[group], _frameRight[group]), 0);
        return shape;
    }

    /// <summary>The frames round the stacked groups.</summary>
    private GroupFrame[] PlaceFrames()
    {
        List<GroupFrame>? frames = null;
        for (int g = 0; g < _chart.Groups.Length; g++)
        {
            if (_frameLeft[g] != int.MinValue && Outer(_chart.Groups[g].Boxes[0]) > 0)
            {
                (frames ??= new List<GroupFrame>()).Add(new GroupFrame(g, _frameLeft[g], _frameTop[g], _frameRight[g], _frameBottom[g]));
            }
        }

        return frames?.ToArray() ?? Array.Empty<GroupFrame>();
    }

    /// <summary>
    /// A group's line, as a band down from where it starts. A pairs or fours line reaches to x − 1 whatever its pen;
    /// a column's or text list's reaches x + 1 less <paramref name="halves"/> half pen widths; a top-level group's line
    /// reaches x + 1 less half its pen on its left. A line with its boxes on its left is the mirror image, and a
    /// top-level one reaches x − 1 + two half pen widths on its right (docs/rendering/columns.md#how-far-a-line-reaches).
    /// </summary>
    private void AddLine(Shape shape, int group, int top, int bottom, int x, int halves = -1, bool mirrored = false)
    {
        int width = Math.Max(1, new GroupPens(_chart, _chart.Groups[group]).Thickness);
        int left, right;
        if (mirrored)
        {
            left = x - 1 + halves * (width / 2);
            right = group == _chart.RootGroup ? x - 1 + 2 * (width / 2) : left;
        }
        else
        {
            // A trunk below a parent (styles 8 and 15) counts as x − ⌊o/2⌋, so that a box packed against it stands its
            // near gap from it (docs/rendering/columns.md#trunks).
            right = halves >= 0 ? x + 1 - halves * (width / 2)
                : HangsFromTrunk(group) && group != _chart.RootGroup ? x - Outer(_chart.Groups[group].Boxes[0]) / 2 : x - 1;
            // A top-level group's line counts on its left as a column's does, x + 1 − ⌊w/2⌋ (docs/rendering/columns.md).
            left = group == _chart.RootGroup ? x + 1 - width / 2 : right;
        }

        bottom = Math.Max(top, bottom);
        if (UnderUpperBox(group))
        {
            // Beside a staggered row's lower boxes, a line under an upper box keeps them only their near gap away, as
            // its stem does, whatever is below it; further down it counts as usual, and it still reaches as far as
            // usual for centring its parent and the chart (docs/rendering/rows.md#staggered-rows).
            int parent = _chart.Groups[group].ParentBox, o = Outer(parent);
            int split = Math.Min(bottom, Math.Max(top, LowerRowBottom(_chart.Boxes[parent].Group)));
            shape.AddBlock(new Band(top, split, x + EvenOuter(parent) - o / 2, x + o / 2 - EvenOuter(parent)));
            if (split < bottom)
            {
                shape.AddBlock(new Band(split, bottom, left, right));
            }

            shape.AddReach(left, right, 0);
            return;
        }

        shape.Add(new Band(top, bottom, left, right), 0);
    }

    /// <summary>
    /// The height of a box's middle, where a column's line joins it: the middle of its outline; for a text list's box,
    /// the middle of its first line (halves down the page), or where its text would start when it has none.
    /// </summary>
    private int Middle(int box)
    {
        if (IsTextList(box))
        {
            return _top[box] + 1 + (_firstLine[box] + 1) / 2; // its text starts one below its top
        }

        // The middle of what the box reaches: the larger half of its border above and below (docs/rendering/reach.md).
        var (_, et, _, _) = BoxExtent(box);
        return FloorHalf(_top[box] - et + _top[box] + _height[box] + et);
    }

    private static int FloorHalf(int value) => value >= 0 ? value / 2 : -((-value + 1) / 2);

    private static int FloorDiv(int value, int divisor) => value >= 0 ? value / divisor : -((-value + divisor - 1) / divisor);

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

        foreach (int child in _chart.Groups[g].Boxes)
        {
            _centre[child] += dx;
            ResolveCentres(child);
        }
    }

    // ----- the page ------------------------------------------------------------------------------------------------

    /// <summary>Moves the chart across the page (docs/rendering/page.md), and returns how far.</summary>
    private int CentreOnPage(Shape chart)
    {
        var page = _chart.PageSetup;
        int offset;
        if (page.CenterHorizontally)
        {
            int min = chart.OutlineLeft, max = chart.OutlineRight;

            // A chart wider than the space between the margins is centred across as many pages as it needs: between
            // the left margin and that many pages less the right margin. The outline is one wider each side than min
            // and max, which centres the same but counts towards the pages.
            int usable = Math.Max(1, _pageWidth - (int)page.LeftMargin - (int)page.RightMargin);
            int extent = max - min;
            int pages = Math.Max(1, (extent + 2 + usable - 1) / usable);
            _pagesAcross = pages;
            offset = FloorHalf((int)page.LeftMargin + pages * _pageWidth - (int)page.RightMargin - extent) - min;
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

        for (int b = 0; b < _centre.Length; b++)
        {
            _centre[b] += offset;
        }

        for (int g = 0; g < _lineX.Length; g++)
        {
            if (_lineX[g] != int.MinValue)
            {
                _lineX[g] += offset;
            }

            if (_lineX2[g] != int.MinValue)
            {
                _lineX2[g] += offset;
            }

            if (_frameLeft[g] != int.MinValue)
            {
                _frameLeft[g] += offset;
                _frameRight[g] += offset;
            }
        }

        return offset;
    }
}
