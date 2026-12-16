namespace OrgPlusChartReader.Rendering;

public sealed partial class ChartLayout
{
    /// <summary>
    /// The working storage a layout borrows while it runs: the lists its results are gathered in and the contours its
    /// subtrees are packed with. One is kept per thread from one layout to the next, so that laying a chart out
    /// allocates little beyond its results (docs/library.md#performance).
    /// </summary>
    private sealed class Workspace
    {
        private const int MostKept = 4096; // a list or pool that grew past this isn't kept for the next layout

        [ThreadStatic]
        private static Workspace? t_spare;

        public List<TextPlacement> Texts = new();
        public List<ConnectingLine> Lines = new();
        public List<BoxRule> Rules = new();

        /// <summary>A box's lines of text, as <see cref="TemplateLines"/> last gathered them.</summary>
        public List<List<ChartField>> TextLines = new();

        /// <summary>Each of those lines' extra natural width beyond its text: 1 when it holds a wrapping field's last word.</summary>
        public List<int> TextLineExtras = new();

        /// <summary>Each line's label width: the room a labelled field's label takes before its text, on each of its lines.</summary>
        public List<int> TextLineIndents = new();

        /// <summary>
        /// Each of those lines' section of the template: 0 before the first marker, 1 between the markers, 2 from the
        /// second on (docs/format/records/0x0023-box-template.md#the-two-markers).
        /// </summary>
        public List<int> TextLineSections = new();

        /// <summary>
        /// The gap after each field of those lines, in order, and the number of each line's first field
        /// (docs/rendering/text.md#several-fields-on-a-line).
        /// </summary>
        public List<int> TextFieldGaps = new(), TextLineFirstFields = new();

        /// <summary>
        /// The lines inside the box those lines' template asks for (opcodes 02 and 03): each one's line; the field it
        /// follows on it, or −1 for one under the line and −2 for one along its top (after an empty field); whether it
        /// runs to the border; and its template line. And the room each line has below it for one
        /// (docs/rendering/drawing.md#lines-inside-boxes).
        /// </summary>
        public List<(int Line, int Field, bool Full, int TemplateLine)> TextRules = new();

        /// <inheritdoc cref="TextRules"/>
        public List<int> TextLineBelow = new();

        /// <summary>The template lines that start and end the box's frame, as <see cref="TemplateLines"/> found them.</summary>
        public (int First, int Last) FrameTemplateLines;

        /// <summary>The empty fields of the line <see cref="TemplateLines"/> is gathering, until it needs them.</summary>
        public List<int> TextEmptyFields = new();

        /// <summary>How many fields each of the box's template lines holds, empty ones included.</summary>
        public List<int> TemplateLineFields = new();

        /// <summary>The last text line each template line ends on, or −1 when it shows none.</summary>
        public List<int> TemplateLineTexts = new();

        /// <summary>
        /// The room the program leaves under template lines whose room it overwrites (0 or 1), by template line; −1
        /// where it leaves the room alone.
        /// </summary>
        public List<int> TemplateLineRooms = new();

        /// <summary>Subtrees already placed in a group and where, while the rest are packed against them.</summary>
        public readonly List<(Contour Contour, int Centre)> Placed = new();

        /// <summary>A second such list, for the side or column a group packs against separately.</summary>
        public readonly List<(Contour Contour, int Centre)> PlacedBeside = new();

        /// <summary>The font sizes and faces resolved so far: a chart uses few, so each is found by looking through them.</summary>
        public (int Font, int Points, bool Bold, bool Italic, FontSize Size)[] Sizes = new (int, int, bool, bool, FontSize)[4];
        public int SizeCount;
        public (int Font, string Face)[] Faces = new (int, string)[4];
        public int FaceCount;

        /// <summary>The boxes of the tree being sized.</summary>
        public readonly List<int> Subtree = new();

        private int[][] _ints = new int[64][];
        private int _intsUsed;
        private BoxTraits[] _traits = Array.Empty<BoxTraits>();
        private (int, int, int, int)[] _extents = Array.Empty<(int, int, int, int)>(), _reaches = Array.Empty<(int, int, int, int)>();
        private List<int>[] _placedBoxes = Array.Empty<List<int>>();
        private int[][] _rowLines = Array.Empty<int[]>();
        private StackedSubtree[] _stacked = Array.Empty<StackedSubtree>();

        private Contour[] _contours = new Contour[16];
        private int _contourCount;

        /// <summary>The subtrees' contours of the groups being placed, each array as long as its group.</summary>
        public readonly ExactPool<Contour> ShapeArrays = new();

        /// <summary>The centres of the boxes of the group being placed.</summary>
        public readonly ExactPool<int> CentreArrays = new();

        /// <summary>The thread's spare workspace, or a new one.</summary>
        public static Workspace Rent()
        {
            var workspace = t_spare ?? new Workspace();
            t_spare = null; // a layout started while this one runs gets its own
            return workspace;
        }

        /// <summary>Gives the workspace back for the thread's next layout.</summary>
        public void Return()
        {
            Texts = Emptied(Texts);
            Lines = Emptied(Lines);
            Rules = Emptied(Rules);
            Placed.Clear();
            PlacedBeside.Clear();
            Subtree.Clear();
            Array.Clear(Sizes, 0, SizeCount);
            Array.Clear(Faces, 0, FaceCount);
            SizeCount = FaceCount = 0;
            for (int i = 0; i < _intsUsed; i++)
            {
                if (_ints[i].Length > MostKept)
                {
                    _ints[i] = null!;
                }
            }

            _intsUsed = 0;
            _traits = Kept(_traits);
            _extents = Kept(_extents);
            _reaches = Kept(_reaches);
            _placedBoxes = Kept(_placedBoxes);
            _rowLines = Kept(_rowLines);
            if (TextLines.Count > MostKept)
            {
                TextLines = new List<List<ChartField>>();
                TextLineExtras = new List<int>();
                TextLineIndents = new List<int>();
                TextLineSections = new List<int>();
                TextFieldGaps = new List<int>();
                TextLineFirstFields = new List<int>();
                TextRules = new List<(int, int, bool, int)>();
                TextLineBelow = new List<int>();
                TextEmptyFields = new List<int>();
                TemplateLineFields = new List<int>();
                TemplateLineTexts = new List<int>();
                TemplateLineRooms = new List<int>();
            }

            foreach (var line in TextLines)
            {
                line.Clear();
            }

            t_spare = this;
        }

        /// <summary>The buffer, holding nothing of the chart's, unless it grew too large to keep.</summary>
        private static T[] Kept<T>(T[] buffer)
        {
            if (buffer.Length > MostKept)
            {
                return Array.Empty<T>();
            }

            Array.Clear(buffer, 0, buffer.Length);
            return buffer;
        }

        private static List<T> Emptied<T>(List<T> list)
        {
            if (list.Capacity > MostKept)
            {
                return new List<T>();
            }

            list.Clear();
            return list;
        }

        /// <summary>
        /// A zeroed array of at least <paramref name="count"/> integers, the layout's until it returns the workspace.
        /// </summary>
        public int[] Ints(int count)
        {
            if (_intsUsed == _ints.Length)
            {
                Array.Resize(ref _ints, 2 * _intsUsed);
            }

            ref int[] buffer = ref _ints[_intsUsed++];
            return Sized(ref buffer!, count);
        }

        public BoxTraits[] Traits(int count) => Sized(ref _traits, count);

        public StackedSubtree[] StackedSubtrees(int count) => Sized(ref _stacked, count);

        public (int, int, int, int)[] Extents(int count) => Sized(ref _extents, count);

        public (int, int, int, int)[] Reaches(int count) => Sized(ref _reaches, count);

        public List<int>[] PlacedBoxes(int count) => Sized(ref _placedBoxes, count);

        public int[][] RowLines(int count) => Sized(ref _rowLines, count);

        /// <summary>The buffer, zeroed, made larger if it holds fewer than <paramref name="count"/>.</summary>
        private static T[] Sized<T>(ref T[] buffer, int count)
        {
            if (buffer == null || buffer.Length < count)
            {
                buffer = new T[Math.Max(count, 16)];
            }
            else
            {
                Array.Clear(buffer, 0, count);
            }

            return buffer;
        }

        /// <summary>
        /// Arrays of exactly the length asked for, lent while a group is placed and given back when it is: groups are
        /// placed within each other, so several are out at once. A short one is kept for the next group that long.
        /// </summary>
        public sealed class ExactPool<T>
        {
            private const int MostKeptLength = 64;
            private readonly Stack<T[]>?[] _free = new Stack<T[]>?[MostKeptLength];

            /// <summary>An array of <paramref name="length"/> default values.</summary>
            public T[] Rent(int length) =>
                length < MostKeptLength && _free[length] is { Count: > 0 } free ? free.Pop() : new T[length];

            /// <summary>Takes back an array nothing holds any more.</summary>
            public void Return(T[] array)
            {
                if (array.Length < MostKeptLength)
                {
                    Array.Clear(array, 0, array.Length);
                    (_free[array.Length] ??= new Stack<T[]>()).Push(array);
                }
            }
        }

        /// <summary>An empty contour: a spare one when there is one.</summary>
        public Contour NewContour() => _contourCount > 0 ? _contours[--_contourCount] : new Contour();

        /// <summary>Takes back a contour that nothing holds any more, to be used again.</summary>
        public void Release(Contour contour)
        {
            if (_contourCount == _contours.Length)
            {
                if (_contourCount >= MostKept)
                {
                    return;
                }

                Array.Resize(ref _contours, 2 * _contourCount);
            }

            contour.Reset();
            _contours[_contourCount++] = contour;
        }
    }
}
