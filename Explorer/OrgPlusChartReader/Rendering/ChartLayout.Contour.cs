namespace OrgPlusChartReader.Rendering;

public sealed partial class ChartLayout
{
    // ----- contours ------------------------------------------------------------------------------------------------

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

        /// <summary>Whether the band is at any of the heights from <paramref name="top"/> to <paramref name="bottom"/>.</summary>
        public bool Overlaps(int top, int bottom) => Top < bottom && top < Bottom;

        public Band Moved(int dx) => new(Top, Bottom, Left + dx, Right + dx);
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
    /// The space a subtree occupies, relative to its root. It holds the program's two contours:
    /// <list type="bullet">
    /// <item>the <b>packing contour</b>: <see cref="Bands"/> at the heights the subtree's boxes, lines and blocks are,
    /// counted at their reach (docs/rendering/reach.md). Subtrees are packed against each other band by band, so a
    /// column's boxes count at the heights they are, and a row's subtrees, whose levels line up, are packed level by
    /// level (docs/rendering/rows.md#packing). The marks are bands that only some neighbours pack against;</item>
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

        /// <summary>Lines that a line above keeps clear of but packing beside doesn't count: a fours group of three's
        /// second line, when its boxes have groups below (docs/rendering/columns.md#fours-beside-a-neighbour).</summary>
        public BandList LineMarks;

        /// <summary>Bands that only a row packs against, not a frame round the contour.</summary>
        public BandList RowMarks;

        /// <summary>How far a style 16 line to one box with groups below reaches for the <see cref="ParentBands"/>
        /// packed against it: twice as far as for others (docs/rendering/columns.md#how-far-a-line-reaches).</summary>
        public BandList FarMarks;

        /// <summary>The bands of the boxes of pairs, fours and trunks one of whose boxes has a group below, which a
        /// style 16 line's <see cref="FarMarks"/> keep clear.</summary>
        public BandList ParentBands;

        /// <summary>Where a nearer column starts, for a pairs or fours side that stands off as far as what is below its
        /// box starts: its boxes' left less the usual near gap (docs/rendering/columns.md#the-right-side-can-stand-off-further).</summary>
        public BandList StartMarks;

        /// <summary>A style 16 column's overhang at its line's heights, which what is packed beside its parent box
        /// doesn't keep clear of, but everything further up does (docs/rendering/columns.md#overhang).</summary>
        public BandList OverhangMarks;

        /// <summary>The column's own overhang at its line's heights, which joins <see cref="OverhangMarks"/> once the
        /// column's own group is placed.</summary>
        public BandList OwnOverhang;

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

        /// <summary>A box's own band: its outline reaches <paramref name="beyond"/> further each side.</summary>
        public void AddBox(in Band band, int beyond)
        {
            Merge(band, 0);
            GrowOutline(band.Left - beyond, band.Right + beyond, 0);
        }

        /// <summary>A band that is only packed against: the outline doesn't count it.</summary>
        public void Pack(in Band band) => Merge(band, 0);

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
                var b = Bands[i];
                Bands[i] = new Band(b.Top, b.Bottom, Math.Min(b.Left, left), Math.Max(b.Right, right));
                return;
            }

            Bands.Add(new Band(band.Top, band.Bottom, left, right));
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

        // ----- both -----

        /// <summary>Empties the contour, keeping its storage, so that it can be used again.</summary>
        public void Reset()
        {
            Bands.Clear();
            LineMarks.Clear();
            RowMarks.Clear();
            FarMarks.Clear();
            ParentBands.Clear();
            StartMarks.Clear();
            OverhangMarks.Clear();
            OwnOverhang.Clear();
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
            LineMarks.Shift(dx);
            RowMarks.Shift(dx);
            FarMarks.Shift(dx);
            ParentBands.Shift(dx);
            StartMarks.Shift(dx);
            OverhangMarks.Shift(dx);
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

        /// <summary>Takes in another contour, moved across by dx.</summary>
        public void AddAll(Contour other, int dx)
        {
            foreach (var band in other.Bands)
            {
                Merge(band, dx);
            }

            LineMarks.AddMoved(other.LineMarks, dx);
            RowMarks.AddMoved(other.RowMarks, dx);
            FarMarks.AddMoved(other.FarMarks, dx);
            ParentBands.AddMoved(other.ParentBands, dx);
            StartMarks.AddMoved(other.StartMarks, dx);
            OverhangMarks.AddMoved(other.OverhangMarks, dx);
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
