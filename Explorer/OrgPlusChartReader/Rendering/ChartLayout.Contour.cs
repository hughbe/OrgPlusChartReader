namespace OrgPlusChartReader.Rendering;

public sealed partial class ChartLayout
{
    // ----- contours ------------------------------------------------------------------------------------------------

    /// <summary>
    /// A horizontal band a subtree occupies: from Top to Bottom on the page, Left to Right of its root. A box's band
    /// keeps the smaller half of its border's outer width at each end, ⌊o/2⌋, by which the box's outline reaches past
    /// the band (<see cref="NoHalf"/> for a line or anything else): the program packs boxes outline to outline
    /// (docs/rendering/reach.md#what-it-counts-as-reaching).
    /// </summary>
    private readonly struct Band
    {
        /// <summary>The half of a band that isn't a box's: it counts as the half of the box being packed.</summary>
        public const short NoHalf = -1;

        /// <summary>
        /// A pairs or fours line's right end, which reaches ⌊o/2⌋ − 1 short of x − 1 by its parent's border, but
        /// toward a box packed against it from the right by its own border counts from x − 1 as a box with the
        /// default border, ⌊o/2⌋ = 1 (docs/rendering/columns.md#how-far-a-line-reaches). Its half is
        /// <see cref="LineHalf"/> less how far short it reaches.
        /// </summary>
        public const short LineHalf = -16;

        /// <summary>The half of a line whose end reaches <paramref name="short"/> short of where it is packed from.</summary>
        public static short Line(int @short) => (short)(LineHalf - @short);

        /// <summary>How far a <see cref="Line"/> end is packed against beyond where it reaches, by a box of
        /// ⌊o/2⌋ <paramref name="half"/>; 0 for one that keeps the spacing (half −1), or for any other band's end.</summary>
        public static int LineBeyond(short own, int half) => own > LineHalf || half < 0 ? 0 : LineHalf - own + 1 - half;

        /// <summary>
        /// The right end of a line with its boxes on its left, below a box: what is packed against it from the right
        /// stands off it as from a box with the default border, as from a <see cref="Line"/> end that reaches to it; its
        /// parent's line clears it as any band (docs/rendering/columns.md#how-far-a-line-reaches).
        /// </summary>
        public const short MirroredLine = -2;

        /// <summary>
        /// The left end of a column's or text list's line below a box, which a box packed against it counts
        /// <paramref name="nearer"/> nearer its boxes than the line; a line packed against it counts from the line
        /// itself, each line as a box with the default border (docs/rendering/columns.md#how-far-a-line-reaches).
        /// </summary>
        public static short ColumnLine(int nearer) => (short)(-4 - Math.Min(Math.Max(nearer, -1), 10));

        /// <summary>
        /// The left end of a column's or text list's line below a box without a border: at the line's reach, but a box
        /// packed against it stands a unit further off (docs/rendering/columns.md#how-far-a-line-reaches).
        /// </summary>
        public const short ReachLine = -15;

        /// <summary>How much nearer its boxes a <see cref="ColumnLine"/> or <see cref="ReachLine"/> end counts, or null
        /// for any other end.</summary>
        public static int? ColumnLineNearer(short own) => own == ReachLine ? 0 : own <= -3 && own > LineHalf ? -4 - own : null;

        public Band(int top, int bottom, int left, int right)
            : this(top, bottom, left, right, NoHalf, NoHalf)
        {
        }

        public Band(int top, int bottom, int left, int right, short halfLeft, short halfRight)
        {
            Top = top;
            Bottom = bottom;
            Left = left;
            Right = right;
            HalfLeft = halfLeft;
            HalfRight = halfRight;
        }

        public int Top { get; }
        public int Bottom { get; }
        public int Left { get; }
        public int Right { get; }

        /// <summary>⌊o/2⌋ of the box whose band reaches furthest left, or <see cref="NoHalf"/>.</summary>
        public short HalfLeft { get; }

        /// <summary>⌊o/2⌋ of the box whose band reaches furthest right, or <see cref="NoHalf"/>.</summary>
        public short HalfRight { get; }

        public bool Overlaps(in Band other) => Top < other.Bottom && other.Top < Bottom;

        /// <summary>Whether the band is at any of the heights from <paramref name="top"/> to <paramref name="bottom"/>.</summary>
        public bool Overlaps(int top, int bottom) => Top < bottom && top < Bottom;

        public Band Moved(int dx) => new(Top, Bottom, Left + dx, Right + dx, HalfLeft, HalfRight);
    }

    /// <summary>A growable list of bands, held in its owner with no allocation until a band is added.</summary>
    private struct BandList
    {
        private Band[]? _items;

        public int Count { get; private set; }

        public Band this[int index]
        {
            get => _items![index];
            set => _items![index] = value;
        }

        public void Add(in Band band)
        {
            if (_items == null)
            {
                _items = new Band[4];
            }
            else if (Count == _items.Length)
            {
                Array.Resize(ref _items, 2 * Count);
            }

            _items[Count++] = band;
        }

        public void AddMoved(in BandList other, int dx)
        {
            for (int i = 0; i < other.Count; i++)
            {
                Add(other._items![i].Moved(dx));
            }
        }

        public void Shift(int dx)
        {
            for (int i = 0; i < Count; i++)
            {
                _items![i] = _items[i].Moved(dx);
            }
        }

        public void Clear() => Count = 0;

        public Enumerator GetEnumerator() => new(_items, Count);

        public struct Enumerator
        {
            private readonly Band[]? _items;
            private readonly int _count;
            private int _index;

            public Enumerator(Band[]? items, int count)
            {
                _items = items;
                _count = count;
                _index = -1;
            }

            public Band Current => _items![_index];

            public bool MoveNext() => ++_index < _count;
        }
    }

    /// <summary>
    /// Bands of a packing contour that only some neighbours pack against, each kept for the rule that reads it
    /// (see <see cref="Contour"/>).
    /// </summary>
    private enum Mark
    {
        /// <summary>Lines that a line above keeps clear of but packing beside doesn't count: a fours group of three's
        /// second line, when its boxes have groups below (docs/rendering/columns.md#fours-beside-a-neighbour), and a
        /// hairline frame's unit past its right line (docs/rendering/lists-and-stacks.md#exceptions).</summary>
        Line,

        /// <summary>Bands that only a row packs against, not a frame round the contour nor an assistant chain: a
        /// hairline frame's unit past its right line (docs/rendering/lists-and-stacks.md#exceptions), and the first row
        /// of pairs or fours below a silent position from where the line leaves it
        /// (docs/rendering/columns.md#packing-against-other-columns).</summary>
        Row,

        /// <summary>How far a style 16 line to one box with groups below reaches for the <see cref="Parent"/> bands
        /// packed against it: twice as far as for others (docs/rendering/columns.md#how-far-a-line-reaches).</summary>
        Far,

        /// <summary>The bands of the boxes of pairs, fours and trunks one of whose boxes has a group below, which a
        /// style 16 line's <see cref="Far"/> marks keep clear.</summary>
        Parent,

        /// <summary>Where a nearer column starts, for a pairs or fours side that stands off as far as what is below its
        /// box starts: its boxes' left less the usual near gap (docs/rendering/columns.md#the-right-side-can-stand-off-further).</summary>
        Start,

        /// <summary>Bands that what is packed beside the contour, in a row or beside a line, counts but a frame round
        /// it doesn't: a column's line below its last box (docs/rendering/columns.md#how-far-a-line-reaches).</summary>
        Below,

        /// <summary>A style 16 column's overhang at its line's heights, which what is packed beside its parent box
        /// doesn't keep clear of, but everything further up does (docs/rendering/columns.md#overhang).</summary>
        Overhang,

        /// <summary>The column's own overhang at its line's heights, which joins the <see cref="Overhang"/> marks
        /// once the column's own group is placed.</summary>
        OwnOverhang,
    }

    /// <summary>
    /// The space a subtree occupies, relative to its root. It holds the program's two contours:
    /// <list type="bullet">
    /// <item>the <b>packing contour</b>: <see cref="Bands"/> at the heights the subtree's boxes, lines and blocks are,
    /// counted at their reach (docs/rendering/reach.md). Subtrees are packed against each other band by band, so a
    /// column's boxes count at the heights they are, and a row's subtrees, whose levels line up, are packed level by
    /// level (docs/rendering/rows.md#packing). Its <see cref="Mark"/>s are bands that only some neighbours pack
    /// against, and only its packing rules read them: <see cref="ClearInRow"/>, <see cref="ClearBeside"/>,
    /// <see cref="PastLine"/>, <see cref="StartBelow"/> and <see cref="SettleOverhang"/>;</item>
    /// <item>the <b>outline</b>: how far the program's own outline of the subtree reaches at any height
    /// (<see cref="OutlineLeft"/>, <see cref="OutlineRight"/>), which the chart is centred on the page by and stacks
    /// measure some things against. A box counts in it to its rectangle ± its whole border, ⌊o/2⌋ − 1 beyond its
    /// reach as held here (docs/rendering/page.md#centred).</item>
    /// </list>
    /// </summary>
    private sealed class Contour
    {
        private const int LinearSearch = 32; // up to this many bands, one is found by its heights by looking

        // ----- the packing contour -----

        /// <summary>The bands neighbours are packed against, one for each top and bottom.</summary>
        public BandList Bands;

        private readonly BandList[] _marks = new BandList[MarkKinds]; // by Mark
        private const int MarkKinds = (int)Mark.OwnOverhang + 1;

        private Dictionary<long, int>? _byHeight; // a band's index by its top and bottom, once there are many
        private int _bandsLeft = int.MaxValue, _bandsRight = int.MinValue; // how far the bands reach
        private int _unpackedLeft = int.MaxValue, _unpackedRight = int.MinValue; // drawn, but not packed against

        /// <summary>How far left the contour reaches: its bands and what is drawn but not packed against.</summary>
        public int Left => Math.Min(_bandsLeft, _unpackedLeft);

        /// <summary>How far right the contour reaches.</summary>
        public int Right => Math.Max(_bandsRight, _unpackedRight);

        /// <summary>The bottom of the lowest band, or <see cref="int.MinValue"/>.</summary>
        public int Bottom
        {
            get
            {
                int bottom = int.MinValue;
                foreach (var band in Bands)
                {
                    bottom = Math.Max(bottom, band.Bottom);
                }

                return bottom;
            }
        }

        /// <summary>A band that is packed against, and counts in the outline as it is.</summary>
        public void Add(in Band band)
        {
            Merge(band, 0);
            GrowOutline(band.Left, band.Right, 0);
        }

        /// <summary>
        /// A box's or frame's own band, drawn with a border of outer width <paramref name="o"/>: the program's outline
        /// of it reaches ⌊o/2⌋ − 1 further each side (docs/rendering/page.md#centred).
        /// </summary>
        public void AddBox(in Band band, int o)
        {
            short half = (short)SmallerHalf(o);
            Merge(new Band(band.Top, band.Bottom, band.Left, band.Right, half, half), 0);
            int beyond = OutlineBeyondReach(o);
            GrowOutline(band.Left - beyond, band.Right + beyond, 0);
        }

        /// <summary>A band that is only packed against: the outline doesn't count it.</summary>
        public void Pack(in Band band) => Merge(band, 0);

        /// <summary>A band that only some neighbours pack against, and the outline doesn't count.</summary>
        public void AddMark(Mark kind, in Band band) => _marks[(int)kind].Add(band);

        /// <summary>Something drawn from <paramref name="left"/> to <paramref name="right"/> that counts in how far the
        /// contour reaches (<see cref="Left"/> and <see cref="Right"/>) and in the outline, but isn't packed against.</summary>
        public void AddUnpacked(int left, int right)
        {
            if (left <= right)
            {
                _unpackedLeft = Math.Min(_unpackedLeft, left);
                _unpackedRight = Math.Max(_unpackedRight, right);
                GrowOutline(left, right, 0);
            }
        }

        private void Merge(in Band band, int dx)
        {
            int left = band.Left + dx, right = band.Right + dx;
            _bandsLeft = Math.Min(_bandsLeft, left);
            _bandsRight = Math.Max(_bandsRight, right);
            long key = ((long)band.Top << 32) | (uint)band.Bottom;
            int i = -1;
            if (_byHeight != null)
            {
                if (!_byHeight.TryGetValue(key, out i))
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
                // The end boxes' borders go with the ends: the wider one where both reach as far.
                var b = Bands[i];
                short halfLeft = left < b.Left ? band.HalfLeft : left > b.Left ? b.HalfLeft : Math.Max(b.HalfLeft, band.HalfLeft);
                short halfRight = right > b.Right ? band.HalfRight : right < b.Right ? b.HalfRight : Math.Max(b.HalfRight, band.HalfRight);
                Bands[i] = new Band(b.Top, b.Bottom, Math.Min(b.Left, left), Math.Max(b.Right, right), halfLeft, halfRight);
                return;
            }

            Bands.Add(new Band(band.Top, band.Bottom, left, right, band.HalfLeft, band.HalfRight));
            if (_byHeight != null)
            {
                _byHeight[key] = Bands.Count - 1;
            }
            else if (Bands.Count > LinearSearch)
            {
                _byHeight = new Dictionary<long, int>(2 * Bands.Count, HeightKey.Instance);
                for (int k = 0; k < Bands.Count; k++)
                {
                    _byHeight[((long)Bands[k].Top << 32) | (uint)Bands[k].Bottom] = k;
                }
            }
        }

        // ----- the program's outline -----

        // Held one unit inside the program's outline on each side (docs/rendering/page.md#centred).
        private int _outlineLeft = int.MaxValue, _outlineRight = int.MinValue;

        // How far left a staggered row's outline point reaches (docs/rendering/rows.md#the-outline).
        private int _pointLeft = int.MaxValue;

        // How far right a stack's frame reaches: a frame round it measures it at its line, not as a box's outline.
        private int _frameRight = int.MinValue;

        /// <summary>How far left the program's outline of the subtree reaches, less one, which the chart is centred
        /// on.</summary>
        public int OutlineLeft => _outlineLeft;

        /// <summary>How far right the program's outline reaches, less one.</summary>
        public int OutlineRight => _outlineRight;

        /// <summary>A staggered row's outline point, or <see cref="int.MaxValue"/>.</summary>
        public int PointLeft => _pointLeft;

        /// <summary>A stack frame's right side, or <see cref="int.MinValue"/>.</summary>
        public int FrameRight => _frameRight;

        /// <summary>Something that only the program's outline reaches. <see cref="int.MaxValue"/> for no left, and
        /// <see cref="int.MinValue"/> for no right.</summary>
        public void AddOutline(int left, int right) => GrowOutline(left, right, 0);

        /// <summary>A staggered row's outline point, which only the program's outline reaches.</summary>
        public void AddOutlinePoint(int left)
        {
            _pointLeft = Math.Min(_pointLeft, left);
            GrowOutline(left, int.MinValue, 0);
        }

        /// <summary>A stack frame's right side.</summary>
        public void AddFrameRight(int right) => _frameRight = Math.Max(_frameRight, right);

        private void GrowOutline(int left, int right, int dx)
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

        // ----- the packing rules -----

        /// <summary>
        /// The least centre at which <paramref name="next"/>, the next subtree in a row, stands
        /// <paramref name="spacing"/> right of this contour, band by band, the <see cref="Mark.Row"/> marks on either
        /// side counting; <see cref="int.MinValue"/> when nothing is at the same heights (docs/rendering/rows.md#packing).
        /// The spacing counts <paramref name="half"/> as each side's ⌊o/2⌋; a box's band counts its own instead.
        /// </summary>
        public int ClearInRow(Contour next, int spacing, int half)
        {
            ref var rows = ref _marks[(int)Mark.Row];
            ref var nextRows = ref next._marks[(int)Mark.Row];
            int centre = RowClear(Bands, next.Bands, spacing, half);
            centre = Math.Max(centre, RowClear(Bands, nextRows, spacing, half));
            centre = Math.Max(centre, RowClear(rows, next.Bands, spacing, half));
            centre = Math.Max(centre, RowClear(rows, nextRows, spacing, half));
            return Math.Max(centre, ClearBelow(next, spacing, half));
        }

        /// <summary>
        /// The least centre at which <paramref name="next"/> stands <paramref name="spacing"/> right of this contour
        /// where the <see cref="Mark.Below"/> marks of either count; <see cref="int.MinValue"/> when it has none.
        /// </summary>
        private int ClearBelow(Contour next, int spacing, int half)
        {
            ref var below = ref _marks[(int)Mark.Below];
            ref var nextBelow = ref next._marks[(int)Mark.Below];
            if (below.Count == 0 && nextBelow.Count == 0)
            {
                return int.MinValue;
            }

            int centre = RowClear(below, next.Bands, spacing, half);
            centre = Math.Max(centre, RowClear(Bands, nextBelow, spacing, half));
            return Math.Max(centre, RowClear(below, nextBelow, spacing, half));
        }

        /// <summary>
        /// The least centre at which <paramref name="next"/> stands <paramref name="spacing"/> right of this contour,
        /// band by band, as subtrees beside a column's line are packed; with <paramref name="far"/>, a style 16 line's
        /// <see cref="Mark.Far"/> marks keep <paramref name="next"/>'s <see cref="Mark.Parent"/> bands clear too
        /// (docs/rendering/columns.md#how-far-a-line-reaches). <see cref="int.MinValue"/> when nothing is at the same
        /// heights. As for <see cref="ClearInRow"/>, a box's band counts its own half for <paramref name="half"/>.
        /// </summary>
        public int ClearBeside(Contour next, int spacing, int half, bool far)
        {
            int centre = Math.Max(RowClear(Bands, next.Bands, spacing, half), ClearBelow(next, spacing, half));
            return far ? Math.Max(centre, RowClear(_marks[(int)Mark.Far], next._marks[(int)Mark.Parent], spacing, half)) : centre;
        }

        /// <summary>
        /// How far the contour, at the heights from <paramref name="lineTop"/> to <paramref name="lineBottom"/>, reaches
        /// past <paramref name="own"/>'s edge toward a line on its left (<paramref name="rightOfLine"/>) or right, the
        /// <see cref="Mark.Line"/> marks counting; with <paramref name="belowOnly"/> only what starts below
        /// <paramref name="own"/>; not the bands from <paramref name="skipTop"/> down to its bottom. <see cref="int.MinValue"/>
        /// when nothing is beside the line (docs/rendering/columns.md#subtrees-and-the-line).
        /// </summary>
        public int PastLine(in Band own, int ownHalf, bool rightOfLine, int lineTop, int lineBottom, bool belowOnly, int skipTop) =>
            Math.Max(Past(Bands, own, ownHalf, rightOfLine, lineTop, lineBottom, belowOnly, skipTop),
                Past(_marks[(int)Mark.Line], own, ownHalf, rightOfLine, lineTop, lineBottom, belowOnly, skipTop));

        /// <summary>
        /// How far the contour reaches left of <paramref name="own"/>, at any height, each box counted by its own
        /// border as <see cref="PastLine"/> counts it (docs/rendering/columns.md#subtrees-and-the-line).
        /// </summary>
        public int ReachLeftOf(in Band own, int ownHalf) =>
            Math.Max(Past(Bands, own, ownHalf, true, int.MinValue, int.MaxValue, false, int.MaxValue),
                _unpackedLeft == int.MaxValue ? int.MinValue : own.Left - _unpackedLeft);

        private static int Past(in BandList bands, in Band own, int ownHalf, bool rightOfLine, int lineTop, int lineBottom,
            bool belowOnly, int skipTop)
        {
            // A box counts its border's whole width, its reach and the smaller half of its outer width, as the box
            // whose edge it is measured from does (docs/rendering/columns.md#subtrees-and-the-line).
            int extra = int.MinValue;
            foreach (var b in bands)
            {
                if (b.Overlaps(lineTop, lineBottom) && (!belowOnly || b.Top >= own.Bottom) && !(b.Top >= skipTop && b.Bottom <= own.Bottom))
                {
                    int half = rightOfLine ? b.HalfLeft : b.HalfRight;
                    int more = half >= 0 && ownHalf >= 0 ? half - ownHalf : Band.LineBeyond((short)half, ownHalf);
                    extra = Math.Max(extra, (rightOfLine ? own.Left - b.Left : b.Right - own.Right) + more);
                }
            }

            return extra;
        }

        /// <summary>
        /// Where what is below <paramref name="bottom"/> starts on the left, a nearer column's <see cref="Mark.Start"/>
        /// marks counting, for a side that stands off that far
        /// (docs/rendering/columns.md#the-right-side-can-stand-off-further); <see cref="int.MaxValue"/> when nothing is.
        /// </summary>
        public int StartBelow(int bottom)
        {
            int below = int.MaxValue;
            foreach (var band in Bands)
            {
                below = band.Top >= bottom ? Math.Min(below, band.Left) : below;
            }

            foreach (var band in _marks[(int)Mark.Start])
            {
                below = band.Top >= bottom ? Math.Min(below, band.Left) : below;
            }

            return below;
        }

        /// <summary>
        /// Settles the <see cref="Mark.Overhang"/> marks once the contour's group is placed: a group the program's
        /// column routine places (<paramref name="byColumnRoutine"/>) keeps them as bands; any other passes them up. The
        /// group's own column's overhang then joins them, for what is placed beside the group
        /// (docs/rendering/columns.md#overhang).
        /// </summary>
        public void SettleOverhang(bool byColumnRoutine)
        {
            ref var overhang = ref _marks[(int)Mark.Overhang];
            if (byColumnRoutine)
            {
                foreach (var b in overhang)
                {
                    Merge(b, 0);
                }

                overhang.Clear();
            }

            overhang.AddMoved(_marks[(int)Mark.OwnOverhang], 0);
            _marks[(int)Mark.OwnOverhang].Clear();
        }

        // ----- both -----

        /// <summary>Empties the contour, keeping its storage, so that it can be used again.</summary>
        public void Reset()
        {
            Bands.Clear();
            for (int m = 0; m < MarkKinds; m++)
            {
                _marks[m].Clear();
            }

            _byHeight = null;
            _bandsLeft = _unpackedLeft = _outlineLeft = _pointLeft = int.MaxValue;
            _bandsRight = _unpackedRight = _outlineRight = _frameRight = int.MinValue;
        }

        /// <summary>Moves the whole contour across by dx, in place.</summary>
        public void Shift(int dx)
        {
            if (dx == 0)
            {
                return;
            }

            Bands.Shift(dx);
            for (int m = 0; m < (int)Mark.OwnOverhang; m++) // a column's own overhang is shifted with it once settled
            {
                _marks[m].Shift(dx);
            }

            if (Bands.Count > 0)
            {
                _bandsLeft += dx;
                _bandsRight += dx;
            }

            if (_unpackedLeft <= _unpackedRight)
            {
                _unpackedLeft += dx;
                _unpackedRight += dx;
            }

            if (_outlineLeft <= _outlineRight)
            {
                _outlineLeft += dx;
                _outlineRight += dx;
            }

            _pointLeft += _pointLeft != int.MaxValue ? dx : 0;
            _frameRight += _frameRight != int.MinValue ? dx : 0;
        }

        /// <summary>Takes in the bands and marks of another contour that start at or below <paramref name="top"/>,
        /// moved across by dx, for packing only.</summary>
        public void AddBelow(Contour other, int top, int dx)
        {
            foreach (var band in other.Bands)
            {
                if (band.Top >= top)
                {
                    Merge(band, dx);
                }
            }

            for (int m = 0; m < (int)Mark.OwnOverhang; m++)
            {
                foreach (var band in other._marks[m])
                {
                    if (band.Top >= top)
                    {
                        _marks[m].Add(band.Moved(dx));
                    }
                }
            }
        }

        /// <summary>Takes in another contour, moved across by dx.</summary>
        public void AddAll(Contour other, int dx)
        {
            foreach (var band in other.Bands)
            {
                Merge(band, dx);
            }

            for (int m = 0; m < (int)Mark.OwnOverhang; m++) // a column's own overhang stays with its column's contour
            {
                _marks[m].AddMoved(other._marks[m], dx);
            }

            if (other._unpackedLeft <= other._unpackedRight)
            {
                _unpackedLeft = Math.Min(_unpackedLeft, other._unpackedLeft + dx);
                _unpackedRight = Math.Max(_unpackedRight, other._unpackedRight + dx);
            }

            GrowOutline(other._outlineLeft, other._outlineRight, dx);
            if (other._pointLeft != int.MaxValue)
            {
                _pointLeft = Math.Min(_pointLeft, other._pointLeft + dx);
            }

            if (other._frameRight != int.MinValue)
            {
                _frameRight = Math.Max(_frameRight, other._frameRight + dx);
            }
        }
    }

    /// <summary>
    /// Hashes a band's top and bottom, packed into a long, by mixing all its bits: the default hash, top ^ bottom,
    /// gives bands of one height few distinct values, and a deep chain's bands then share buckets.
    /// </summary>
    private sealed class HeightKey : IEqualityComparer<long>
    {
        public static readonly HeightKey Instance = new();

        public bool Equals(long x, long y) => x == y;

        public int GetHashCode(long key) => (int)((ulong)(key * -7046029254386353131L) >> 32);
    }
}
