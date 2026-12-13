using System.Globalization;
using System.Text;

namespace OrgPlusChartReader;

/// <summary>A field the conversion after a <c>.ORG</c> import keeps (docs/format/versions.md#the-four-fields-kept).</summary>
/// <param name="Field">
/// The <c>.ORG</c> field number it has in the conversion: the field it keeps, or for a new field the lowest number not
/// picked. The four fields' order in the saved chart is the order of these numbers.
/// </param>
/// <param name="Name">The name the conversion gives it: Name, Title, Comment 1 or Comment 2.</param>
/// <param name="IsNew">Whether it is a new, empty field rather than one some record fills.</param>
public readonly record struct OrgPlusKeptField(int Field, string Name, bool IsNew)
{
    public override string ToString() => $"{Name}: {(IsNew ? "new " : "")}field {Field}";
}

/// <summary>
/// The chart Microsoft Organization Chart makes of a <c>.ORG</c> file: what its reader builds, after the conversion every
/// import goes through, written as the OPX file the program saves (docs/format/org.md#importing).
/// </summary>
public static class OrgPlusImport
{
    /// <summary>The names the conversion gives the four fields it keeps, in the order it picks them.</summary>
    private static readonly string[] s_keptNames = ["Name", "Title", "Comment 1", "Comment 2"];

    /// <summary>The chart the program makes of <paramref name="chart"/>, as the OPX file it saves.</summary>
    /// <exception cref="InvalidDataException">The program refuses the chart (docs/format/org.md#the-tree).</exception>
    public static byte[] ToOpx(OrgPlusChart chart) => new Import(chart).Write();

    /// <summary>The chart the program makes of <paramref name="chart"/>, read back as an OPX chart.</summary>
    /// <exception cref="InvalidDataException">The program refuses the chart (docs/format/org.md#the-tree).</exception>
    public static OrganizationChart ToChart(OrgPlusChart chart) => new(ToOpx(chart));

    /// <summary>
    /// The four fields the conversion keeps, in the order it picks them: the fields the top box's template shows, then
    /// fields 0–3 of those the reader made (docs/format/versions.md#the-four-fields-kept).
    /// </summary>
    /// <exception cref="InvalidDataException">The program refuses the chart (docs/format/org.md#the-tree).</exception>
    public static IReadOnlyList<OrgPlusKeptField> GetKeptFields(OrgPlusChart chart)
    {
        var import = new Import(chart);
        var kept = new OrgPlusKeptField[4];
        for (int p = 0; p < 4; p++)
        {
            int field = import.Picks[p];
            kept[p] = new OrgPlusKeptField(field, s_keptNames[p], !import.IsRawField(field));
        }

        return kept;
    }

    /// <summary>An entry of a template: a <c>.ORG</c> field, or -1 for one taken out, and whether it is between the markers.</summary>
    private readonly record struct Slot(int Field, bool InFrame);

    /// <summary>A box as the reader builds it.</summary>
    /// <remarks>It keeps the record fields the import reads often, which the record would parse again at every read.</remarks>
    private sealed class Box(OrgPlusRecord record, int order)
    {
        public OrgPlusRecord Record { get; } = record;

        /// <summary>The record's place in the file.</summary>
        public int Order { get; } = order;

        public int Id { get; } = record.Id;

        public int ManagerId { get; } = record.ManagerId;

        public OrgPlusBoxKind Kind { get; } = record.Kind;

        /// <summary>Fields 12 and 13: the style the box gives its subordinates' group, if it sets one.</summary>
        public OrgPlusGroupStyle? SubordinateStyle { get; } = record.SubordinateStyle;

        /// <summary>Field 9: the box shows its amounts and none of its text lines.</summary>
        public bool ShowsOnlyAmounts { get; } = record.ShowsOnlyAmounts;

        /// <summary>Field 17: the box hides its amounts.</summary>
        public bool HidesAmounts { get; } = record.HidesAmounts;

        /// <summary>Field 7 when field 8 sets it, else null for the chart's style.</summary>
        public OrgPlusBoxStyle? OwnStyle { get; } = record.HasOwnBoxStyle ? record.BoxStyle : null;

        public Box? Manager { get; set; }

        public List<Box> Children { get; } = [];

        /// <summary>How many levels of subordinates the box has, set once the tree is built.</summary>
        public int Height { get; set; }

        /// <summary>The box's level, the top group's being 0, set once the tree is built.</summary>
        public int Depth { get; set; }

        /// <summary>The text of each <c>.ORG</c> field, 0–17, as the reader makes it.</summary>
        public string[] Fields { get; } = new string[18];

        /// <summary>The <c>.ORG</c> fields the box's template shows, in order.</summary>
        public List<Slot> Template { get; } = [];

        /// <summary>Whether the box's border line is dashed: its style is Dashed, or it has no border and the record before
        /// it had a dashed one.</summary>
        public bool HasDashedBorder { get; set; }

        /// <summary>Whether no record has the box's manager id, so it went under the first box without subordinates.</summary>
        public bool IsOrphan { get; set; }

        /// <summary>Whether the box writes no line, whatever its field 6 says.</summary>
        public bool HasNoLine { get; set; }

        /// <summary>Whether the box's template is the top box's own, which the conversion's pick takes whole.</summary>
        public bool KeepsWholeTemplate { get; set; }

        /// <summary>The fields of <see cref="Template"/> the box has text in: what it shows.</summary>
        public List<Slot> Shown { get; } = [];

        /// <summary>Whether the box is in a text list or stack group, or below one.</summary>
        public bool InTextListBranch => BranchStyle != null;

        /// <summary>The style of the text list or stack group the box is in or below, if any.</summary>
        public int? BranchStyle { get; set; }

        /// <summary>The style of the text list or stack branch the box's subordinates' group is in, if any.</summary>
        public int? SubordinateBranch { get; set; }

        /// <summary>While the branches are found: whether the reader has read the box, and made its subordinates' group.</summary>
        public bool IsRead { get; set; }

        public bool HasSubordinateGroup { get; set; }

        public int StyleOfGroup { get; set; }

        /// <summary>Which of the four kept fields (by pick position) the box shows: its template id after the conversion.</summary>
        public int Mask { get; set; }

        /// <summary>Whether the record has a marker line (docs/format/org.md#marker-lines).</summary>
        public bool HasMarkerLine { get; set; }

        /// <summary>The fields, as bits, whose text a <c>^</c> line emptied.</summary>
        public int EmptiedFields { get; set; }

        /// <summary>The fields, as bits, whose text an <c>@</c> line gave a font size of 1.</summary>
        public int SmallFields { get; set; }

        /// <summary>For a box a <c>&gt;</c> line made, the box the line was in; null for a record's box.</summary>
        public Box? MadeBy { get; set; }

        /// <summary>For a box a <c>&gt;</c> line made, the field the line filled in <see cref="MadeBy"/>.</summary>
        public int SourceField { get; set; } = -1;

        /// <summary>The boxes the box's <c>&gt;</c> lines made, which form a text list below it.</summary>
        public List<Box> Made { get; } = [];

        public bool IsAssistant => MadeBy == null && Kind == OrgPlusBoxKind.Assistant;

        public bool IsHidden => MadeBy == null && Kind == OrgPlusBoxKind.Hidden;

        /// <summary>The group the box is written in, once the groups are linked.</summary>
        public Group? Group { get; set; }

        /// <summary>The box's place in <see cref="Group"/>, once the groups are linked.</summary>
        public int Place { get; set; }

        /// <summary>The box's number in the saved chart, once written.</summary>
        public int Number { get; set; }

        /// <summary>The index of <paramref name="field"/> in <paramref name="slots"/>, or -1.</summary>
        public static int IndexOf(List<Slot> slots, int field)
        {
            for (int i = 0; i < slots.Count; i++)
            {
                if (slots[i].Field == field)
                {
                    return i;
                }
            }

            return -1;
        }
    }

    /// <summary>A group as the program saves it.</summary>
    private sealed class Group
    {
        public int Id { get; set; }

        public Group? Parent { get; set; }

        /// <summary>The box the group hangs from: a box, or an assistant group's silent position (null with <see cref="FromSilent"/>).</summary>
        public Box? ParentBox { get; set; }

        public Group? FromSilent { get; set; }

        public List<Box> Boxes { get; } = [];

        /// <summary>The boxes whose lines the group writes, by position; null for <see cref="Boxes"/>.</summary>
        public List<Box?>? LineBoxes { get; set; }

        public bool IsAssistantGroup { get; set; }

        // Whether the group's box count has changed since the program last laid it out, so that it counts all its
        // segments as laid out (docs/format/org.md#moving-lines): the group the split leaves below the silent position.
        public bool CountsAll { get; set; }

        public int Style { get; set; }

        public List<Group> Children { get; } = [];

        /// <summary>Where the group goes among its parent's subordinate groups: its parent box's place, or last.</summary>
        public int SortKey { get; set; }
    }

    private sealed class Import
    {
        private readonly OrgPlusChart _chart;
        private readonly List<Box> _boxes;
        private readonly Box? _top;

        // The boxes of the top group: the top box and every box with the same manager id.
        private readonly List<Box> _roots = [];

        // The records' boxes, then the boxes > lines made.
        private readonly List<Box> _allBoxes;

        // Header items the writer reads for every text, read once.
        private readonly bool _sidedFields;
        private readonly int _textAlignment;
        private readonly bool _amountsRight;
        private readonly int[] _fontStyles = new int[3];
        private readonly OrgPlusBoxStyle _defaultBoxStyle;

        // Items 0x41-0x46 and 0x75-0x7A for each amount.
        private readonly bool[] _showsAmount = new bool[6];
        private readonly OrgPlusAmountLevel[] _amountHiddenAt = new OrgPlusAmountLevel[6];

        public Import(OrgPlusChart chart)
        {
            _chart = chart ?? throw new ArgumentNullException(nameof(chart));
            _sidedFields = chart.ShowsFieldsSixToNine;
            // docs/format/org.md#the-header-items: item 0x28 (0 left, 2 right, else centred).
            _textAlignment = chart.GetItemNumber(0x28) switch
            {
                0 => 0,
                2 => 2,
                _ => 1,
            };
            _amountsRight = chart.GetItemNumber(0x48) != 0;
            // docs/format/org.md#font-styles; the conversion drops underline.
            int underline = (int)TextStyleRecord.FontStyleFlags.Underline;
            _fontStyles[0] = (int)chart.NameFontStyle & ~underline;
            _fontStyles[1] = (int)chart.TitleFontStyle & ~underline;
            _fontStyles[2] = (int)chart.OtherFontStyle & ~underline;
            _defaultBoxStyle = chart.DefaultBoxStyle;
            for (int a = 0; a < 6; a++)
            {
                _showsAmount[a] = chart.ShowsAmount(a);
                _amountHiddenAt[a] = chart.GetAmountHiddenAt(a);
            }

            // docs/format/org.md#box-styles: a box with no border keeps the line of the record before it.
            _boxes = new List<Box>(chart.Records.Count);
            bool dashed = false;
            for (int i = 0; i < chart.Records.Count; i++)
            {
                var box = new Box(chart.Records[i], i);
                ReadFields(box);
                var style = StyleOfBox(box);
                if (style != OrgPlusBoxStyle.NoBorder)
                {
                    dashed = style == OrgPlusBoxStyle.Dashed;
                }

                box.HasDashedBorder = dashed;
                _boxes.Add(box);
            }

            // docs/format/org.md#records: managers by id. The first box whose manager no record has is the top box, and
            // every box with the same manager id joins it in the top group; any other box whose manager no record has goes
            // under the first box without subordinates (FirstLeaf). Where records share an id, a manager id names the
            // first of them in the reader's groups: the boxes by manager id, in the order each manager id first comes,
            // and in record order within each.
            var groupOrder = new Dictionary<int, int>();
            var byId = new Dictionary<int, Box>(_boxes.Count);
            foreach (var box in _boxes)
            {
                if (!groupOrder.TryGetValue(box.ManagerId, out int group))
                {
                    group = groupOrder.Count;
                    groupOrder[box.ManagerId] = group;
                }

                // Taking the records in order, a later one names the id only from an earlier group.
                if (!byId.TryGetValue(box.Id, out var named) || group < groupOrder[named.ManagerId])
                {
                    byId[box.Id] = box;
                }
            }

            var orphans = new List<Box>();
            foreach (var box in _boxes)
            {
                if (byId.TryGetValue(box.ManagerId, out var manager) && manager != box)
                {
                    box.Manager = manager;
                    manager.Children.Add(box);
                }
                else if (_top == null || box.ManagerId == _top.ManagerId)
                {
                    _top ??= box;
                    _roots.Add(box);
                }
                else
                {
                    orphans.Add(box);
                }
            }

            if (orphans.Count > 0)
            {
                PlaceOrphans(orphans, groupOrder);
            }

            foreach (var root in _roots)
            {
                SetLevels(root, 0);
                _deepest = Math.Max(_deepest, root.Height);
            }

            foreach (var root in _roots)
            {
                SetGroupStyles(root);
            }

            FindBranches();
            foreach (var root in _roots)
            {
                SetTextListBranches(root, null);
            }

            // docs/format/org.md#importing: a field no record fills is deleted.
            foreach (var box in _boxes)
            {
                for (int f = 0; f < 18; f++)
                {
                    if (box.Fields[f].Length > 0)
                    {
                        _rawFieldMask |= 1 << f;
                    }
                }
            }

            for (int f = 0; f < 18; f++)
            {
                if (IsRawField(f))
                {
                    RawFields.Add(f);
                }
            }

            var slots = SlotTemplates();
            foreach (var box in _boxes)
            {
                SetTemplate(box, slots);
            }

            // docs/format/org.md#marker-lines: the program goes through the groups, each after the groups below its boxes.
            if (_top != null && _boxes.Exists(static b => b.HasMarkerLine))
            {
                foreach (var box in _boxes)
                {
                    int key = UsedKey(box);
                    _used.TryGetValue(key, out int used);
                    for (int f = 0; f < 18; f++)
                    {
                        if (box.Fields[f].Length > 0 && box.Fields[f][0] != '^')
                        {
                            used |= 1 << f;
                        }
                    }

                    _used[key] = used;
                }

                ApplyMarkers(_roots);
            }

            _allBoxes = new List<Box>(_boxes);
            foreach (var maker in _makers)
            {
                _allBoxes.AddRange(maker.Made);
            }

            foreach (var box in _allBoxes)
            {
                box.Shown.Clear();
                box.Shown.Capacity = box.Template.Count;
                foreach (var slot in box.Template)
                {
                    if (slot.Field >= 0 && box.Fields[slot.Field].Length > 0)
                    {
                        box.Shown.Add(slot);
                    }
                }
            }

            Picks = PickFields(slots);
            foreach (var box in _allBoxes)
            {
                int mask = 0;
                for (int p = 0; p < 4; p++)
                {
                    if (Box.IndexOf(box.Shown, Picks[p]) >= 0)
                    {
                        mask |= 1 << p;
                    }
                }

                box.Mask = mask;
            }

            // The fields' places after the conversion: in order of their .ORG field numbers.
            for (int p = 0; p < 4; p++)
            {
                int index = 0;
                for (int q = 0; q < 4; q++)
                {
                    if (Picks[q] < Picks[p])
                    {
                        index++;
                    }
                }

                _finalIndex[p] = index;
                _pickOfPart[index] = p;
            }
        }

        /// <summary>The <c>.ORG</c> fields the reader keeps: those some record fills.</summary>
        public List<int> RawFields { get; } = [];

        // RawFields as bits.
        private readonly int _rawFieldMask;

        public bool IsRawField(int field) => field is >= 0 and < 18 && (_rawFieldMask & (1 << field)) != 0;

        /// <summary>The <c>.ORG</c> field numbers the conversion keeps, in pick order; a number no record fills is a new, empty field.</summary>
        public int[] Picks { get; }

        // The index of each pick after the conversion, and the pick at each index.
        private readonly int[] _finalIndex = new int[4];
        private readonly int[] _pickOfPart = new int[4];

        private void ReadFields(Box box)
        {
            box.HasMarkerLine = ReadLines(box);
            for (int amount = 0; amount < OrgPlusRecord.AmountCount; amount++)
            {
                string text = box.Record.GetAmount(amount);
                box.Fields[12 + amount] = text.Length == 0 ? "" : FormatAmount(text, amount, _showsAmount[amount]);
            }
        }

        // docs/format/org.md#text-lines: the record's lines into the box's fields; whether any is a marker line.
        private static bool ReadLines(Box box)
        {
            var record = box.Record;
            bool previousClose = false;
            bool marked = false;
            for (int i = 0; i < OrgPlusRecord.LineCount; i++)
            {
                string line = record.GetLine(i);
                bool close = line.Length > 0 && line[0] == ')';
                marked |= line.Length > 0 && line[0] is '@' or '^' or ']' or '>' or ')';
                if (line.Length > 0 && line[0] == '#' && (line.Length == 1 || line[1] is ':' or 'S' or 's'))
                {
                    marked = true;
                    line = "";
                }
                else if (close && !previousClose)
                {
                    line = "";
                }

                previousClose = close;
                box.Fields[OrgPlusRecord.FieldOfLine(i)] = line;
            }

            for (int i = 0; i < OrgPlusRecord.LineCount; i++)
            {
                // The last line's next field is amount 0, as it is stored.
                string line = box.Fields[OrgPlusRecord.FieldOfLine(i)];
                if (line.Length == 0 || line[line.Length - 1] != '[')
                {
                    continue;
                }

                string next = i + 1 < OrgPlusRecord.LineCount ? box.Fields[OrgPlusRecord.FieldOfLine(i + 1)] : record.GetAmount(0);
                if (next.Length > 0)
                {
                    box.Fields[OrgPlusRecord.FieldOfLine(i)] = line.Substring(0, line.Length - 1) + next;
                }
            }

            return marked;
        }

        // docs/format/org.md#amounts: the program formats the amount's text as text, not as a number. It copies every
        // character but the point (so a sign or a letter stays where it is), rounds by adding one to the last digit kept
        // without carrying, and empties an amount the chart doesn't show if it has no character but spaces and zeros.
        private string FormatAmount(string text, int amount, bool shown)
        {
            int places = _chart.GetDecimalPlaces(amount);
            int size = text.Length + Math.Max(0, places) + 2;
            Span<char> digits = size <= 128 ? stackalloc char[size] : new char[size];
            int count = 0;
            int point = -1;
            bool nonZero = false;
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (c == '.')
                {
                    if (count == 0)
                    {
                        digits[count++] = '0';
                    }

                    point = count;
                }
                else if (c == 'E')
                {
                    if (point == -1)
                    {
                        point = count - 1;
                    }

                    point += i + 1 < text.Length ? Atoi(text, i + 1) : 0;
                    break;
                }
                else
                {
                    nonZero |= c != ' ' && c != '0';
                    digits[count++] = c;
                }
            }

            if (!nonZero && !shown)
            {
                return "";
            }

            if (point == -1)
            {
                point = count;
            }

            if (count - point > places)
            {
                // An exponent can put the point before the start; the program then reads outside its buffer.
                count = Math.Max(0, point + places);
                if (count > 0 && digits[count] >= '5')
                {
                    digits[count - 1]++;
                }
            }

            while (places + point > count && count < digits.Length)
            {
                digits[count++] = '0';
            }

            // A sign, then each digit with a point or comma before it.
            Span<char> result = count <= 64 ? stackalloc char[2 * count + 1] : new char[2 * count + 1];
            int length = 0;
            if (_chart.HasCurrencySign(amount))
            {
                result[length++] = '$';
            }

            bool thousands = _chart.UsesThousandsSeparators;
            for (int i = 0; i < count; i++)
            {
                if (i == 0 && digits[0] == '0' && point > 1)
                {
                    continue;
                }

                if (i == point)
                {
                    if (places != 0)
                    {
                        result[length++] = '.';
                    }
                }
                else if (i < point && (point - i) % 3 == 0 && thousands && length > 0 && !(length == 1 && result[0] == '$'))
                {
                    result[length++] = ',';
                }

                result[length++] = digits[i];
            }

            return result.Slice(0, length).ToString();
        }

        // C atoi: leading white space, a sign and digits.
        private static int Atoi(string text, int start)
        {
            int i = start;
            while (i < text.Length && (text[i] == ' ' || (text[i] >= '\t' && text[i] <= '\r')))
            {
                i++;
            }

            bool negative = false;
            if (i < text.Length && (text[i] == '-' || text[i] == '+'))
            {
                negative = text[i++] == '-';
            }

            int value = 0;
            while (i < text.Length && text[i] >= '0' && text[i] <= '9')
            {
                value = unchecked(value * 10 + (text[i++] - '0'));
            }

            return negative ? -value : value;
        }

        // docs/format/org.md#group-styles: the subordinates of a box take its field 12 when field 13 is set, else the
        // style item 0xF gives their level.
        private void SetGroupStyles(Box box)
        {
            var levels = _chart.LowestLevelStyles;
            // Levels count up from the bottom of the box's own branch.
            int fromBottom = box.Height - 1;
            foreach (var child in box.Children)
            {
                // An orphan's group is a row: it takes neither its new manager's style nor item 0x0F's.
                var style = child.IsOrphan ? OrgPlusGroupStyle.Row : box.SubordinateStyle;
                if (style == null)
                {
                    style = fromBottom < levels.Count ? levels[levels.Count - 1 - fromBottom] : OrgPlusGroupStyle.Row;
                }

                child.StyleOfGroup = (int)style;
                SetGroupStyles(child);
            }
        }

        // The first box without subordinates, taking the groups in the order the reader makes them (the top group, then
        // each manager's group at its first subordinate's record) and each group's boxes in order.
        // docs/format/org.md#the-tree: the orphans whose manager no record has, a group for each manager id, in the order
        // the reader makes the groups. Each group in turn goes under the first box without subordinates, which can be an
        // orphan placed before it. The program refuses the chart when that box is one of the group's own boxes or below
        // them, and when a group with any box but assistants ends up with subordinates.
        private void PlaceOrphans(List<Box> orphans, Dictionary<int, int> groupOrder)
        {
            var groupsOf = new Dictionary<int, List<Box>>();
            foreach (var orphan in orphans)
            {
                if (!groupsOf.TryGetValue(orphan.ManagerId, out var group))
                {
                    groupsOf[orphan.ManagerId] = group = [];
                }

                group.Add(orphan);
            }

            var groups = new List<List<Box>>(groupsOf.Values);
            groups.Sort((a, b) => groupOrder[a[0].ManagerId].CompareTo(groupOrder[b[0].ManagerId]));
            foreach (var group in groups)
            {
                var leaf = FirstLeaf(groupsOf);
                for (var above = leaf; above != null; above = above.Manager)
                {
                    if (above.Manager == null && groupsOf.TryGetValue(above.ManagerId, out var own) && own == group)
                    {
                        throw new InvalidDataException(
                            $"The program refuses this chart: the first box without subordinates for the orphan in record {group[0].Order + 1} (manager id {group[0].ManagerId}) is the orphan or below it.");
                    }
                }

                foreach (var orphan in group)
                {
                    orphan.Manager = leaf;
                    leaf.Children.Add(orphan);
                    orphan.IsOrphan = true;
                }

                groupsOf.Remove(group[0].ManagerId);
            }

            foreach (var group in groups)
            {
                if (group.Exists(static b => b.Children.Count > 0) && !group.TrueForAll(static b => b.IsAssistant))
                {
                    var parent = group.Find(static b => b.Children.Count > 0)!;
                    throw new InvalidDataException(
                        $"The program refuses this chart: record {parent.Order + 1} (id {parent.Id}) has subordinates, but no record has its manager id {parent.ManagerId} and its group isn't all assistants.");
                }
            }
        }

        // The first box without subordinates: the top group's boxes, then each group's in the order the reader makes the
        // groups, a group of orphans not yet placed included.
        private Box FirstLeaf(Dictionary<int, List<Box>> unplaced)
        {
            static Box? Leaf(List<Box> group) => group.Find(static b => b.Children.Count == 0);

            if (Leaf(_roots) is { } leaf)
            {
                return leaf;
            }

            var seen = new HashSet<List<Box>>();
            foreach (var box in _boxes)
            {
                var group = box.Manager?.Children
                    ?? (box.Manager == null && unplaced.TryGetValue(box.ManagerId, out var orphans) && orphans.Contains(box) ? orphans : null);
                if (group != null && seen.Add(group) && Leaf(group) is { } found)
                {
                    return found;
                }
            }

            return _roots[_roots.Count - 1];
        }

        // docs/format/org.md#assistants: a group's line segments, as the program moves them when it takes boxes out
        // (0x426956, from 0x4294D2). A group of n boxes has a segment from above and one per box, then the segments its
        // layout adds (a row's or a column's joining lines, the lines between pairs' rows), then spare ones up to
        // 4n + n / 2 + 4. Taking out a run of boxes resets the segments past the laid-out ones, then shifts the box
        // segments, and the layout's, down over the run, but only as far as the laid-out count. The group isn't laid out
        // again until the program is done with it, so after the first run that count is every segment; lines left past
        // the boxes stay where they are. A stack's segments never move. An assistant group's silent position counts as
        // its last box, and its assistants are laid out as pairs.
        private sealed class MovedSegments
        {
            private readonly bool _moves;
            private Box?[] _segments;
            private int _boxes, _total, _laidOut;

            public MovedSegments(int style, List<Box> boxes, List<Box?>? lines, bool assistants = false, bool countsAll = false)
            {
                _moves = assistants || Moves(style);
                _boxes = boxes.Count + (assistants ? 1 : 0);
                _total = Count(_boxes);
                _laidOut = countsAll ? _total : assistants ? LaidOut(3, boxes.Count) : LaidOut(style, _boxes);
                _segments = new Box?[_total];
                if (lines != null)
                {
                    lines.CopyTo(0, _segments, 1, Math.Min(lines.Count, _total - 1));
                }
                else
                {
                    boxes.CopyTo(_segments!, 1);
                }
            }

            public static bool Moves(int style) => style != 6;

            public void Remove(int at, int run)
            {
                if (_moves)
                {
                    Array.Clear(_segments, _laidOut, _total - _laidOut);
                    Shift(at + 1, at + 1 + run);
                    Shift(at + _boxes + 1, at + _boxes + 1 + run);
                }

                _boxes -= run;
                if (Count(_boxes) != _total)
                {
                    _total = _laidOut = Count(_boxes);
                }
            }

            // Puts `count` boxes in at `at` (0x426956 with a source group, from 0x4194BA). In each area the segments from
            // there up to the laid-out count move up, and the new boxes' segments are default unless the source group's
            // layout gave its first boxes theirs. In the first area the program tests the new segment's own place against
            // the source's laid-out count, in the second the source segment's. A stack's segments are never taken. The
            // group then grows by default segments, and its layout uses them all.
            public void Insert(int at, int count, MovedSegments? source)
            {
                var segments = new Box?[_total + count];
                Array.Copy(_segments, segments, _total);
                _boxes += count;
                if (_moves)
                {
                    Open(segments, at + 1, count);
                    Open(segments, at + _boxes + 1, count);
                }

                if (_moves && source is { _moves: true })
                {
                    for (int i = 0; i < count && at + 1 + i < source._laidOut; i++)
                    {
                        segments[at + 1 + i] = source._segments[1 + i];
                    }

                    for (int i = 0; i < count && source._boxes + 1 + i < source._laidOut; i++)
                    {
                        segments[at + _boxes + 1 + i] = source._segments[source._boxes + 1 + i];
                    }
                }

                _total = _laidOut = Count(_boxes);
                _segments = new Box?[_total];
                Array.Copy(segments, _segments, Math.Min(_total, segments.Length));
            }

            private void Open(Box?[] segments, int at, int count)
            {
                if (_laidOut > at)
                {
                    Array.Copy(segments, at, segments, at + count, _laidOut - at);
                }

                Array.Clear(segments, at, count);
            }

            public List<Box?> Lines()
            {
                var lines = new List<Box?>(_total - 1);
                for (int i = 1; i < _total; i++)
                {
                    lines.Add(_segments[i]);
                }

                return lines;
            }

            private static int Count(int boxes) => 4 * boxes + boxes / 2 + 4;

            // The segments a layout uses (docs/format/org.md#assistants), by the group's style.
            private static int LaidOut(int style, int boxes) => style switch
            {
                6 => 1,
                2 or 5 => 2 * boxes,
                3 => 1 + boxes + (boxes - 1) / 2,
                4 => boxes == 1 ? 2 : boxes == 2 ? 6 : boxes + 3 + 2 * ((boxes + 3) / 4),
                _ => boxes == 1 ? 1 : 2 * boxes + 1,
            };

            // Moves the segments from `from` up to the laid-out count down to `to`, as memmove does.
            private void Shift(int to, int from)
            {
                if (_laidOut > from)
                {
                    Array.Copy(_segments, from, _segments, to, _laidOut - from);
                }
            }
        }

        // The group below a group's assistants is a copy of the whole group that loses them run by run, from the first.
        private static List<Box?> LinesAfterRemovingAssistants(int style, List<Box> all)
        {
            var segments = new MovedSegments(style, all, null);
            var boxes = new List<Box>(all);
            for (int at = 0; at < boxes.Count;)
            {
                int run = 0;
                while (at + run < boxes.Count && boxes[at + run].IsAssistant)
                {
                    run++;
                }

                if (run == 0)
                {
                    at++;
                    continue;
                }

                segments.Remove(at, run);
                boxes.RemoveRange(at, run);
            }

            return segments.Lines();
        }

        // A group loses its hidden boxes run by run, from the last (0x40C548).
        private static void RemoveHidden(Group group, MovedSegments segments, List<Box> leaves)
        {
            var boxes = group.Boxes;
            for (int end = boxes.Count; end > 0;)
            {
                int last = end - 1;
                while (last >= 0 && !leaves.Contains(boxes[last]))
                {
                    last--;
                }

                if (last < 0)
                {
                    break;
                }

                int start = last;
                while (start > 0 && leaves.Contains(boxes[start - 1]))
                {
                    start--;
                }

                segments.Remove(start, last + 1 - start);
                boxes.RemoveRange(start, last + 1 - start);
                end = start;
            }

            group.LineBoxes = segments.Lines();
        }

        /// <summary>The level of the chart's deepest boxes, the top group's being 0.</summary>
        private int _deepest;

        // Sets the level of each box of a branch and how many levels of subordinates it has.
        private static void SetLevels(Box box, int depth)
        {
            box.Depth = depth;
            int height = 0;
            foreach (var child in box.Children)
            {
                SetLevels(child, depth + 1);
                height = Math.Max(height, 1 + child.Height);
            }

            box.Height = height;
        }

        // A text list or stack group makes every group below it the same, through assistants too.
        // docs/format/org.md#group-styles: the reader decides whether a box's subordinates' group is in a text list or stack
        // branch once, when it has both read the box and made the group (at the box's first subordinate): the group is in
        // the branch the box's group is in by then. A box that sets its subordinates' style (fields 12 and 13) takes them
        // out of the branch, and starts one of its own only if the reader read the box before it made the group.
        private void FindBranches()
        {
            foreach (var box in _boxes)
            {
                if (box.Manager is { } manager && !box.IsOrphan && !manager.HasSubordinateGroup)
                {
                    manager.HasSubordinateGroup = true;
                    if (manager.IsRead)
                    {
                        FindBranch(manager, own: true);
                    }
                }

                box.IsRead = true;
                if (box.HasSubordinateGroup)
                {
                    FindBranch(box, own: false);
                }
            }
        }

        private static void FindBranch(Box box, bool own)
        {
            if (box.SubordinateStyle is { } style)
            {
                box.SubordinateBranch = own && style is OrgPlusGroupStyle.TextList or OrgPlusGroupStyle.Stack ? (int)style : null;
                return;
            }

            // Item 0x0F makes text lists and stacks only at the lowest level, whose boxes have no subordinates.
            box.SubordinateBranch = box.IsOrphan ? null : box.Manager?.SubordinateBranch;
        }

        private static void SetTextListBranches(Box box, int? branch)
        {
            box.BranchStyle = branch;
            foreach (var child in box.Children)
            {
                // An orphan starts a branch of its own.
                var branchOfChild = child.IsOrphan ? null : box.SubordinateBranch;
                if (branchOfChild != null && !child.IsAssistant)
                {
                    child.StyleOfGroup = branchOfChild.Value;
                }

                bool textList = (OrgPlusGroupStyle)child.StyleOfGroup is OrgPlusGroupStyle.TextList or OrgPlusGroupStyle.Stack;
                SetTextListBranches(child, branchOfChild ?? (textList ? child.StyleOfGroup : null));
            }
        }

        // docs/format/org.md#templates: the templates the reader makes, in the order it makes them. Each lists the
        // fields it shows in order, and whether each is between the markers (a field outside them is still shown).
        private List<Slot>[] SlotTemplates()
        {
            var amounts = new List<int>(6);
            for (int a = 0; a < 6; a++)
            {
                if (_showsAmount[a])
                {
                    amounts.Add(12 + a);
                }
            }

            List<int> odd = [6, 7, 8, 9, 10, 11];
            if (_chart.ShowsNameLast)
            {
                odd.RemoveAt(0);
                odd.Add(6);
            }

            static List<Slot> Framed(List<int> fields, List<int>? more = null)
            {
                var template = new List<Slot>(fields.Count + (more?.Count ?? 0));
                foreach (int field in fields)
                {
                    template.Add(new Slot(field, true));
                }

                foreach (int field in more ?? [])
                {
                    template.Add(new Slot(field, true));
                }

                return template;
            }

            List<Slot> Set(OrgPlusTemplateSet set, bool withAmounts)
            {
                var text = new List<int>(8);
                for (int f = 0; f < 6; f++)
                {
                    if (_chart.ShowsField(set, f))
                    {
                        text.Add(f);
                    }
                }

                if (_chart.ShowsFieldTen)
                {
                    text.Add(10);
                }

                if (_chart.ShowsFieldEleven)
                {
                    text.Add(11);
                }

                if (_chart.ShowsNameLast && text.Remove(0))
                {
                    text.Add(0);
                }

                var template = new List<Slot>(text.Count + amounts.Count + 4);
                if (_sidedFields)
                {
                    template.Add(new Slot(6, false));
                    template.Add(new Slot(7, false));
                }

                template.AddRange(Framed(text, withAmounts ? amounts : null));
                if (_sidedFields)
                {
                    template.Add(new Slot(8, false));
                    template.Add(new Slot(9, false));
                }

                return template;
            }

            return
            [
                Framed([0, 1, 2, 3]), // the chart's first template
                Framed([0]),
                Framed(odd, amounts), // field 9's boxes
                Framed(odd), // field 9's boxes with field 17
                Set(OrgPlusTemplateSet.Ordinary, true),
                Set(OrgPlusTemplateSet.Ordinary, false),
                Set(OrgPlusTemplateSet.Grouped, true),
                Set(OrgPlusTemplateSet.Grouped, false),
                Framed([0]), // text list and stack branches
                Set(OrgPlusTemplateSet.Assistant, true),
                Set(OrgPlusTemplateSet.Assistant, false),
            ];
        }

        // docs/format/org.md#templates: the reader keeps the amount settings as bits: 2 << i for each amount shown, 0x80 << i
        // for each currency sign, 1 for thousands separators and 0x2000 for labels. A level's templates are new ones only
        // when clearing the amounts hidden there leaves bits that are neither all of them nor none.
        private bool MakesOwnTemplate(OrgPlusAmountLevel level)
        {
            int all = 0, left = 0;
            for (int a = 0; a < 6; a++)
            {
                int shown = _showsAmount[a] ? 2 << a : 0;
                int sign = _chart.HasCurrencySign(a) ? 0x80 << a : 0;
                all |= shown | sign;
                left |= (_amountHiddenAt[a] == level ? 0 : shown) | sign;
            }

            int flags = (_chart.UsesThousandsSeparators ? 1 : 0) | (_chart.ShowsAmountLabels ? 0x2000 : 0);
            return left != all && (left | flags) != 0;
        }

        private void SetTemplate(Box box, List<Slot>[] slots)
        {
            // The top box's template goes to every record with id 1, wherever it is in the tree.
            bool isTop = box.Id == 1;

            // docs/format/org.md#templates: the top box's template is one of its own when hiding amounts at the top
            // leaves the amount settings neither unchanged nor empty. The conversion's pick takes it whole, unless the
            // templates for the lowest level come after it.
            box.KeepsWholeTemplate = isTop && !box.IsAssistant && !box.ShowsOnlyAmounts &&
                MakesOwnTemplate(OrgPlusAmountLevel.TopBox) && !MakesOwnTemplate(OrgPlusAmountLevel.LowestLevel);
            // The lowest level's templates go to the boxes at the chart's deepest level, counted before assistants are
            // split off. The top box, and the boxes of a group whose style its manager's field 13 sets, have their
            // templates chosen as they are read, and only a column, pairs or fours group takes the lowest level's again.
            bool grouped = (OrgPlusGroupStyle)box.StyleOfGroup is OrgPlusGroupStyle.Column or OrgPlusGroupStyle.Pairs or OrgPlusGroupStyle.Fours;
            bool styled = isTop || (box.Manager != null && !box.IsOrphan && box.Manager.SubordinateStyle != null);
            bool lowest = box.Depth == _deepest && (grouped || !styled);
            List<Slot> slot;
            bool hideAmounts = box.HidesAmounts && !isTop && !lowest;
            if (box.IsAssistant)
            {
                // Field 17 hides an assistant's amounts at any level.
                slot = slots[box.HidesAmounts ? 10 : 9];
            }
            else if (box.ShowsOnlyAmounts)
            {
                slot = slots[box.HidesAmounts ? 3 : 2];
                hideAmounts = false;
            }
            else if (isTop)
            {
                slot = slots[4];
            }
            else if (box.InTextListBranch)
            {
                slot = slots[8];
            }
            else if (grouped)
            {
                slot = slots[hideAmounts ? 7 : 6];
            }
            else
            {
                slot = slots[hideAmounts ? 5 : 4];
            }

            bool fieldNine = box.ShowsOnlyAmounts && !box.IsAssistant;
            if (box.Template.Capacity < slot.Count)
            {
                box.Template.Capacity = slot.Count;
            }

            foreach (var (field, inFrame) in slot)
            {
                if (field >= 12 && !fieldNine)
                {
                    // Items 0x75-0x7A leave an amount out of the top box (1) or the lowest level and assistants (2).
                    var level = _amountHiddenAt[field - 12];
                    if ((level == OrgPlusAmountLevel.TopBox && isTop) ||
                        (level == OrgPlusAmountLevel.LowestLevel && (lowest || box.IsAssistant)))
                    {
                        continue;
                    }
                }

                if (Box.IndexOf(box.Template, field) < 0)
                {
                    box.Template.Add(new Slot(field, inFrame));
                }
            }
        }

        /// <summary>
        /// The fields, as bits, that some box at a level uses: has text that doesn't start with <c>^</c>. Assistants count
        /// apart from the other boxes at their level (<see cref="UsedKey"/>).
        /// </summary>
        private readonly Dictionary<int, int> _used = new();

        private static int UsedKey(Box box) => 2 * box.Depth + (box.IsAssistant ? 1 : 0);

        /// <summary>The boxes whose <c>&gt;</c> lines made boxes, in the order the program met them.</summary>
        private readonly List<Box> _makers = [];

        // docs/format/org.md#marker-lines: each group after the groups below its boxes, in the order of their boxes.
        private void ApplyMarkers(List<Box> group)
        {
            foreach (var box in group)
            {
                if (box.Children.Count > 0)
                {
                    ApplyMarkers(box.Children);
                }
            }

            foreach (var box in group)
            {
                if (box.HasMarkerLine)
                {
                    ApplyMarkers(box);
                }
            }
        }

        private void ApplyMarkers(Box box)
        {
            // A field of its template whose text starts with ^ loses it.
            foreach (var (field, _) in box.Template)
            {
                if (field >= 0 && box.Fields[field] is { Length: > 0 } text && text[0] == '^')
                {
                    box.Fields[field] = "";
                    box.EmptiedFields |= 1 << field;
                }
            }

            // Then every field in turn, by its first character.
            for (int i = 0; i < RawFields.Count; i++)
            {
                int field = RawFields[i];
                string text = box.Fields[field];
                if (text.Length == 0)
                {
                    continue;
                }

                switch (text[0])
                {
                    case '>':
                        // A box without subordinates gets a text list below it, of a box for this line and each later one
                        // that starts with >, and the box's later fields are left as they are.
                        if (box.Children.Count == 0)
                        {
                            MakeBoxes(box, i);
                            i = RawFields.Count;
                        }

                        break;
                    case '@':
                        Drop(box, field, true);
                        break;
                    case ']':
                        Drop(box, field, false);
                        break;
                }
            }
        }

        // An @ line on the first line of the frame keeps its text with the @ (or @@) made spaces, at a font size of 1. Any
        // other @ line, and every ] line, takes its field out of the box's template and loses its text.
        private void Drop(Box box, int field, bool at)
        {
            int entry = Box.IndexOf(box.Template, field);
            if (entry >= 0)
            {
                if (at && entry == FirstFrameLine(box))
                {
                    string text = box.Fields[field];
                    int marks = text.Length > 1 && text[1] == '@' ? 2 : 1;
                    box.Fields[field] = new string(' ', marks) + text.Substring(marks);
                    box.SmallFields |= 1 << field;
                    return;
                }

                box.Template[entry] = box.Template[entry] with { Field = -1 };
            }

            box.Fields[field] = "";
        }

        // The frame's first line is its first entry for a field some box at its level uses (a line dropped before was one).
        private int FirstFrameLine(Box box)
        {
            int used = _used[UsedKey(box)];
            for (int i = 0; i < box.Template.Count; i++)
            {
                var slot = box.Template[i];
                if (slot.InFrame && (slot.Field < 0 || (used & (1 << slot.Field)) != 0))
                {
                    return i;
                }
            }

            return -1;
        }

        // The boxes of a > line (field index `first`) and of each later line that starts with >, among the first 12 fields:
        // each shows its line's text, the > moved to its end, in the chart's first field.
        private void MakeBoxes(Box box, int first)
        {
            for (int i = first; i < Math.Min(12, RawFields.Count); i++)
            {
                int field = RawFields[i];
                string text = box.Fields[field];
                if (text.Length == 0 || (i != first && text[0] != '>'))
                {
                    continue;
                }

                var made = new Box(box.Record, box.Order) { MadeBy = box, SourceField = field, HasNoLine = true };
                for (int f = 0; f < made.Fields.Length; f++)
                {
                    made.Fields[f] = "";
                }

                made.Fields[RawFields[0]] = text.Substring(1) + " ";
                made.Template.Add(new Slot(RawFields[0], true));
                box.Made.Add(made);
                Drop(box, field, false);
            }

            _makers.Add(box);
        }

        // docs/format/versions.md#the-four-fields-kept: the fields between the markers of the top box's template, then
        // of every template in turn, then the fields on any line of them, then new fields with the lowest numbers left.
        private int[] PickFields(List<Slot>[] slots)
        {
            var picks = new int[4];
            int count = 0, picked = 0;
            void Add(int field)
            {
                if (count < 4 && IsRawField(field) && (picked & (1 << field)) == 0)
                {
                    picks[count++] = field;
                    picked |= 1 << field;
                }
            }

            if (_top != null)
            {
                // A field a ^ line emptied still counts as one the top box shows.
                foreach (var (field, inFrame) in _top.Template)
                {
                    if (inFrame && (_top.KeepsWholeTemplate ||
                        (field >= 0 && (_top.Fields[field].Length > 0 || (_top.EmptiedFields & (1 << field)) != 0))))
                    {
                        Add(field);
                    }
                }
            }

            for (int pass = 0; pass < 2; pass++)
            {
                bool frameOnly = pass == 0;
                foreach (var template in slots)
                {
                    foreach (var (field, inFrame) in template)
                    {
                        if (inFrame || !frameOnly)
                        {
                            Add(field);
                        }
                    }
                }
            }

            // New fields take the lowest numbers not picked.
            for (int field = 0; count < 4; field++)
            {
                if ((picked & (1 << field)) == 0)
                {
                    picks[count++] = field;
                    picked |= 1 << field;
                }
            }

            return picks;
        }

        // The tree as the program saves it (docs/format/org.md#importing): one group per manager, numbered in record order;
        // then each group holding assistants keeps them, ends with a silent position, and its other boxes move to a new
        // group below it; then the conversion takes the hidden boxes out.
        private List<Group> BuildGroups(out Group? root)
        {
            var groups = new List<Group>();
            root = null;
            if (_top == null)
            {
                return groups;
            }

            var top = new Group { Id = 1 };
            root = top;
            top.Boxes.AddRange(_roots);
            groups.Add(top);
            var below = new Dictionary<Box, Group>(_boxes.Count);
            foreach (var box in _boxes)
            {
                if (box.Manager == null)
                {
                    continue;
                }

                if (!below.TryGetValue(box.Manager, out var group))
                {
                    // An assistant first in a text list's branch still makes its group a text list.
                    group = new Group { Id = groups.Count + 1, ParentBox = box.Manager, Style = InternalStyle(box.BranchStyle ?? box.StyleOfGroup) };
                    below[box.Manager] = group;
                    groups.Add(group);
                }

                group.Boxes.Add(box);
            }

            // The text lists > lines made, numbered in the order the program made them (docs/format/org.md#marker-lines).
            foreach (var maker in _makers)
            {
                var group = new Group { Id = groups.Count + 1, ParentBox = maker, Style = 5 };
                group.Boxes.AddRange(maker.Made);
                below[maker] = group;
                groups.Add(group);
            }

            // Groups with assistants are split depth first, a group after the groups below its boxes.
            void Split(Group group)
            {
                foreach (var box in group.Boxes)
                {
                    if (below.TryGetValue(box, out var subordinates))
                    {
                        Split(subordinates);
                    }
                }

                if (group == top || !group.Boxes.Exists(static b => b.IsAssistant))
                {
                    return;
                }

                var others = group.Boxes.FindAll(static b => !b.IsAssistant);

                // Hidden boxes are still in the group, and leave it after the split (below).
                var all = new List<Box>(group.Boxes);
                group.Boxes.RemoveAll(static b => !b.IsAssistant);
                group.IsAssistantGroup = true;
                if (others.Count > 0)
                {
                    // A group's lines are kept by place, not by box. A stack's are never moved: the group below keeps
                    // the lines of the whole group as it was, and the assistants the first of them, one per assistant.
                    var lower = new Group { Id = groups.Count + 1, FromSilent = group, Style = group.Style };
                    lower.Boxes.AddRange(others);
                    if (group.Style == 6)
                    {
                        lower.LineBoxes = all!;
                        group.LineBoxes = all.GetRange(0, group.Boxes.Count)!;
                    }
                    else if (MovedSegments.Moves(group.Style))
                    {
                        lower.LineBoxes = LinesAfterRemovingAssistants(group.Style, all);
                    }

                    groups.Add(lower);
                }

                group.Style = 25;
            }

            Split(top);

            // A hidden box's subordinates take its place in its group; when it was alone there, their group takes the
            // place of its group. The hidden boxes go a branch at a time, each after the boxes below it.
            // The program goes through a group's boxes, finishing each one's branch first and putting a hidden box's
            // subordinates in its place, then deletes the hidden boxes, then moves the assistants of hidden boxes
            // (0x40C548, 0x408ED3); in a group whose boxes are all hidden it takes them all in order. So a box's hidden
            // subordinates come after all their branches, those below the assistants' silent position first, and in each
            // group those with assistants last unless all are hidden.
            var hiddenBoxes = new List<Box>();
            void AddHidden(Box box, bool assistants)
            {
                bool all = true;
                foreach (var child in box.Children)
                {
                    all &= child.IsAssistant != assistants || child.IsHidden;
                }

                for (int pass = 0; pass < 2; pass++)
                {
                    foreach (var child in box.Children)
                    {
                        if (child.IsAssistant == assistants && child.IsHidden &&
                            (all ? pass == 0 : EndsWithAssistants(child) == (pass == 1)))
                        {
                            hiddenBoxes.Add(child);
                        }
                    }
                }
            }

            // Whether a box's subordinates are assistants once the boxes below it are done with: its own assistants, or
            // a hidden subordinate's that take its group's place (the first with subordinates when they are all hidden).
            static bool EndsWithAssistants(Box box)
            {
                if (box.Children.Exists(static c => c.IsAssistant))
                {
                    return true;
                }

                bool all = box.Children.TrueForAll(static c => c.IsHidden);
                foreach (var child in box.Children)
                {
                    if (child.IsHidden && child.Children.Count > 0)
                    {
                        if (EndsWithAssistants(child))
                        {
                            return true;
                        }

                        if (all)
                        {
                            return false;
                        }
                    }
                }

                return false;
            }

            void PostOrder(Box box)
            {
                foreach (var child in box.Children)
                {
                    PostOrder(child);
                }

                AddHidden(box, assistants: false);
                AddHidden(box, assistants: true);
            }

            _roots.ForEach(PostOrder);

            if (hiddenBoxes.Count > 0)
            {
                // A group's segments as the program moves them in this pass, and the hidden boxes it takes out of a group
                // once it has been through the group's boxes, a run at a time from the last (0x40C548).
                var segmentsOf = new Dictionary<Group, MovedSegments>();
                var leaving = new Dictionary<Group, List<Box>>();
                var replacing = new Dictionary<Group, Group>();
                Box? aborted = null;
                var droppedAssistants = new HashSet<Group>();

                // Whether all of a group's boxes were hidden when the pass reached it (0x40C548 looks once, before it changes
                // the group).
                var allHidden = new Dictionary<Group, bool>();
                bool AllHidden(Group group)
                {
                    if (!allHidden.TryGetValue(group, out bool all))
                    {
                        allHidden[group] = all = group.Boxes.TrueForAll(static b => b.IsHidden);
                    }

                    return all;
                }
                MovedSegments SegmentsOf(Group group)
                {
                    if (!segmentsOf.TryGetValue(group, out var segments))
                    {
                        segmentsOf[group] = segments = new MovedSegments(group.Style, group.Boxes, group.LineBoxes, group.IsAssistantGroup, group.CountsAll);
                    }

                    return segments;
                }

                void Leave(Group group, Box hidden)
                {
                    if (!leaving.TryGetValue(group, out var boxes))
                    {
                        leaving[group] = boxes = [];
                    }

                    boxes.Add(hidden);
                }

                // A group, and every group below it, leaves the chart.
                void Drop(Group group)
                {
                    groups.Remove(group);
                    foreach (var below in groups.FindAll(g => g.FromSilent == group || (g.ParentBox != null && group.Boxes.Contains(g.ParentBox))))
                    {
                        Drop(below);
                    }
                }

                // A group's boxes go in at the end of another's, taking lines as any inserted boxes do.
                void Append(Group target, Group group)
                {
                    var segments = SegmentsOf(target);
                    segments.Insert(target.Boxes.Count, group.Boxes.Count, SegmentsOf(group));
                    target.Boxes.AddRange(group.Boxes);
                    target.LineBoxes = segments.Lines();
                }

                // The boxes left in a hidden box's group go in ahead of those below a silent position, taking lines as any
                // inserted boxes do (0x4191F5, from 0x408ED3).
                void JoinAhead(Group group, Group lower)
                {
                    var segments = SegmentsOf(lower);
                    segments.Insert(0, group.Boxes.Count, SegmentsOf(group));
                    lower.Boxes.InsertRange(0, group.Boxes);
                    lower.LineBoxes = segments.Lines();
                }

                void TakeOut(Group group)
                {
                    if (!leaving.TryGetValue(group, out var boxes))
                    {
                        return;
                    }

                    leaving.Remove(group);
                    var segments = SegmentsOf(group);
                    RemoveHidden(group, segments, boxes);
                    group.LineBoxes = segments.Lines();
                    if (group.Boxes.Count == 0 && !group.IsAssistantGroup)
                    {
                        groups.Remove(group);
                    }
                }

                // A group's assistants join those above them, after the others; the boxes below their silent position join
                // the others below theirs. They take lines as any inserted boxes do.
                void JoinAssistants(Group group, Group above)
                {
                    var aboveSegments = SegmentsOf(above);
                    aboveSegments.Insert(above.Boxes.Count, group.Boxes.Count, SegmentsOf(group));
                    above.Boxes.AddRange(group.Boxes);
                    above.LineBoxes = aboveSegments.Lines();
                    groups.Remove(group);
                    MoveBelowSilent(groups, group, above);
                }

                (Group Group, Group? Above)? joining = null;
                void Join()
                {
                    if (joining is not { } join)
                    {
                        return;
                    }

                    joining = null;
                    var group = join.Group;
                    if (!replacing.TryGetValue(group, out var target) || !groups.Contains(target))
                    {
                        return;
                    }

                    TakeOut(group);
                    if (join.Above is { } above)
                    {
                        // The target's assistants go in after those above, and the group's other boxes ahead of those
                        // below the target's silent position.
                        var lowerOfTarget = BelowSilent(groups, target, null);
                        JoinAssistants(target, above);
                        if (lowerOfTarget != null && group.Boxes.Count > 0)
                        {
                            JoinAhead(group, lowerOfTarget);
                            group.Boxes.Clear();
                            MoveBelowSilent(groups, group, lowerOfTarget);
                        }

                        if (group.Boxes.Count == 0)
                        {
                            groups.Remove(group);
                        }
                    }
                    else
                    {
                        // The target takes the group's place, and the group's other boxes go below its silent position,
                        // ahead of the boxes already there.
                        target.ParentBox = group.ParentBox;
                        target.FromSilent = group.FromSilent;
                        MoveBelowSilent(groups, group, target);
                        var lower = BelowSilent(groups, target, group);
                        if (group.Boxes.Count == 0)
                        {
                            groups.Remove(group);
                        }
                        else if (lower != null)
                        {
                            JoinAhead(group, lower);
                            groups.Remove(group);
                        }
                        else
                        {
                            group.ParentBox = null;
                            group.FromSilent = target;
                        }
                    }
                }

                foreach (var hidden in hiddenBoxes)
                {
                    var group = Containing(groups, hidden);
                    if (joining is { } pending && pending.Group != group)
                    {
                        Join();
                        group = Containing(groups, hidden);
                    }

                    if (group == null || group == root)
                    {
                        continue;
                    }

                    // The program has finished with the groups below the hidden box, its subordinates' group and the one
                    // below their silent position, before it comes back to the box.
                    var subordinates = Below(groups, hidden);
                    if (subordinates != null && leaving.Count > 0)
                    {
                        foreach (var lower in groups.FindAll(g => g.FromSilent == subordinates && leaving.ContainsKey(g)))
                        {
                            TakeOut(lower);
                        }

                        if (leaving.ContainsKey(subordinates))
                        {
                            TakeOut(subordinates);
                            subordinates = Below(groups, hidden);
                        }
                    }

                    if (subordinates == null)
                    {
                        // A stack keeps the hidden box's line, and the others' places.
                        if (group.Style == 6)
                        {
                            group.LineBoxes ??= new List<Box?>(group.Boxes);
                            group.Boxes.Remove(hidden);
                            if (group.Boxes.Count == 0 && !group.IsAssistantGroup)
                            {
                                groups.Remove(group);
                            }
                        }
                        else
                        {
                            Leave(group, hidden);
                        }
                    }
                    else if (subordinates.IsAssistantGroup && !group.IsAssistantGroup && !replacing.ContainsKey(group) &&
                             (group.FromSilent is { IsAssistantGroup: true } || !AllHidden(group)))
                    {
                        // The first hidden box with assistants makes its subordinates the target for the later ones' (as in a
                        // group whose boxes are all hidden, below; 0x40CAD4 when [ebp-0xc] is set). Once the program is done
                        // with the group's boxes and has deleted its hidden ones, the target takes the group's place, or joins
                        // the assistants above when the group is below an assistant group's silent position (Join, below).
                        replacing[group] = subordinates;
                        joining = (group, group.FromSilent is { IsAssistantGroup: true } above ? above : null);
                        subordinates.ParentBox = null;
                        subordinates.FromSilent = null;
                        Leave(group, hidden);
                    }
                    else if (!group.IsAssistantGroup && (AllHidden(group) || replacing.ContainsKey(group)))
                    {
                        // In a group whose boxes are all hidden, the first hidden box's subordinates' group takes the group's
                        // place with its own lines, and the later ones' subordinates go in at its end (0x4191F5, from
                        // 0x40CAD4). When it is an assistant group, assistants join its assistants and other boxes go at the
                        // end of those below its silent position. When it is not, the program loses the later hidden
                        // boxes' assistants. When the first of them to have assistants has other subordinates too, it loses
                        // the whole branch: the target, what joined it, and the later hidden boxes' subordinates, so the
                        // group goes; when its manager isn't hidden, the pass then stops (below). Once it has lost
                        // assistants alone, a later hidden box's other subordinates join the target.
                        if (replacing.TryGetValue(group, out var target))
                        {
                            if (!target.IsAssistantGroup)
                            {
                                if (subordinates.IsAssistantGroup)
                                {
                                    var others = BelowSilent(groups, subordinates, null);
                                    if (others != null && !droppedAssistants.Contains(group))
                                    {
                                        Drop(subordinates);
                                        Drop(target);
                                        Drop(group);
                                        // A silent position is never hidden: below one, the pass stops at the group above.
                                        var above = group;
                                        while (above.ParentBox == null && above.FromSilent != null)
                                        {
                                            above = above.FromSilent;
                                        }

                                        if (above != group || above.ParentBox is { IsHidden: false })
                                        {
                                            aborted = above.ParentBox;
                                            break;
                                        }

                                        continue;
                                    }
                                    else
                                    {
                                        if (others != null)
                                        {
                                            groups.Remove(others);
                                            Append(target, others);
                                            MoveBelowSilent(groups, others, target);
                                        }

                                        Drop(subordinates);
                                        droppedAssistants.Add(group);
                                    }
                                }
                                else
                                {
                                    groups.Remove(subordinates);
                                    Append(target, subordinates);
                                    MoveBelowSilent(groups, subordinates, target);
                                }
                            }
                            else
                            {
                                var others = subordinates;
                                if (subordinates.IsAssistantGroup)
                                {
                                    groups.Remove(subordinates);
                                    Append(target, subordinates);
                                    others = BelowSilent(groups, subordinates, null);
                                }

                                if (others != null && BelowSilent(groups, target, others) is { } lower)
                                {
                                    groups.Remove(others);
                                    Append(lower, others);
                                    MoveBelowSilent(groups, others, lower);
                                }
                                else if (others != null)
                                {
                                    others.ParentBox = null;
                                    others.FromSilent = target;
                                }
                            }
                        }
                        else
                        {
                            replacing[group] = subordinates;
                            subordinates.ParentBox = group.ParentBox;
                            subordinates.FromSilent = group.FromSilent;
                        }

                        Leave(group, hidden);
                    }
                    else
                    {
                        // The subordinates go in after the hidden box, which leaves with the group's other hidden boxes. They
                        // take the lines their own group's layout gave them, so an only subordinate in a row, and every box
                        // from a stack, has no line of its own.
                        int at = group.Boxes.IndexOf(hidden);
                        var segments = SegmentsOf(group);
                        segments.Insert(at + 1, subordinates.Boxes.Count, SegmentsOf(subordinates));
                        group.Boxes.InsertRange(at + 1, subordinates.Boxes);
                        group.LineBoxes = segments.Lines();
                        Leave(group, hidden);
                        groups.Remove(subordinates);
                        MoveBelowSilent(groups, subordinates, group);
                    }
                }

                // When a box that isn't hidden has lost its subordinates' group that way, looking the group up fails
                // (0x476B89 from 0x40CC22) and every group the pass is in returns at once, without its deletes
                // (0x40C548 checks [ebp-0x34] after each call). The program refuses the chart if one of those groups had
                // come to a hidden box, and otherwise leaves the hidden boxes it hasn't come to where they are.
                if (aborted != null)
                {
                    for (var box = aborted; box != null; box = box.Manager)
                    {
                        foreach (var before in box.Manager?.Children ?? _roots)
                        {
                            if (before == box)
                            {
                                break;
                            }

                            if (before.IsHidden && !box.IsAssistant)
                            {
                                throw new InvalidDataException(
                                    $"The program refuses this chart: taking out the hidden boxes stops at record {aborted.Order + 1} (id {aborted.Id}), after the hidden box in record {before.Order + 1}.");
                            }
                        }
                    }
                }

                Join();
                foreach (var group in new List<Group>(leaving.Keys))
                {
                    TakeOut(group);
                }
            }

            // Link each group under its parent box's group.
            foreach (var group in groups)
            {
                for (int i = 0; i < group.Boxes.Count; i++)
                {
                    group.Boxes[i].Group = group;
                    group.Boxes[i].Place = i;
                }
            }

            foreach (var group in groups)
            {
                if (group == root)
                {
                    continue;
                }

                group.Parent = group.FromSilent ?? group.ParentBox!.Group!;
                group.Parent.Children.Add(group);
                // A group's subordinate groups follow its boxes, the one below its silent position last.
                group.SortKey = group.FromSilent != null ? int.MaxValue : group.ParentBox!.Place;
            }

            foreach (var group in groups)
            {
                group.Children.Sort(static (x, y) => x.SortKey.CompareTo(y.SortKey));
            }

            return groups;
        }

        // The first group holding the box.
        private static Group? Containing(List<Group> groups, Box box)
        {
            foreach (var group in groups)
            {
                if (group.Boxes.Contains(box))
                {
                    return group;
                }
            }

            return null;
        }

        // The first group below the box.
        private static Group? Below(List<Group> groups, Box box)
        {
            foreach (var group in groups)
            {
                if (group.ParentBox == box)
                {
                    return group;
                }
            }

            return null;
        }

        // The first group below a group's silent position, other than `except`.
        private static Group? BelowSilent(List<Group> groups, Group silent, Group? except)
        {
            foreach (var group in groups)
            {
                if (group.FromSilent == silent && group != except)
                {
                    return group;
                }
            }

            return null;
        }

        // Moves the groups below one group's silent position to below another's.
        private static void MoveBelowSilent(List<Group> groups, Group from, Group to)
        {
            foreach (var group in groups)
            {
                if (group.FromSilent == from)
                {
                    group.FromSilent = to;
                }
            }
        }

        private static int InternalStyle(int style) => (OrgPlusGroupStyle)style switch
        {
            OrgPlusGroupStyle.TextList => 5,
            OrgPlusGroupStyle.Stack => 6,
            OrgPlusGroupStyle.Column => 2,
            OrgPlusGroupStyle.Pairs => 3,
            OrgPlusGroupStyle.Fours => 4,
            _ => 0, // the conversion makes a staggered row a plain row
        };

        public byte[] Write()
        {
            // About 300 bytes a box, most of them its four texts' styles.
            var w = new OpxWriter(4096 + 320 * _allBoxes.Count);
            w.Record(OrganizationChartRecordId.Copyright, s_banner);
            w.Start();
            w.U16(0x90);
            w.U16(0);
            w.Bytes(s_banner.AsSpan(4, 140));
            w.Close(OrganizationChartRecordId.Password);
            w.Record(OrganizationChartRecordId.VersionA, [8, 0, 0xE9, 3, 26, 12, 92, 0]);
            w.Record(OrganizationChartRecordId.VersionB, [10, 0, 4, 0, 0xF2, 3, 26, 12, 92, 0]);

            w.Begin(OrganizationChartRecordId.ParentSection);
            w.Begin(OrganizationChartRecordId.ContainerSection);
            WriteGlobalInfo(w);
            var groups = BuildGroups(out var root);
            int boxCount = 0;
            foreach (var group in groups)
            {
                boxCount += group.Boxes.Count + (group.IsAssistantGroup ? 1 : 0);
            }

            WriteCanvas(w, root, boxCount);
            w.End(OrganizationChartRecordId.ContainerSection);
            w.End(OrganizationChartRecordId.ParentSection);
            return w.Finish();
        }

        private void WriteGlobalInfo(OpxWriter w)
        {
            w.Begin(OrganizationChartRecordId.GlobalInfoSection);
            w.Record16(OrganizationChartRecordId.BoxTextPartCount, 4);
            w.Begin(OrganizationChartRecordId.BoxTextPartsSection);
            for (int i = 0; i < 4; i++)
            {
                w.Record16(OrganizationChartRecordId.BoxTextPartIndex, i);
                w.Record16(OrganizationChartRecordId.BoxTextPartType, 2);
                w.Text(OrganizationChartRecordId.Text, s_keptNames[_pickOfPart[i]]);
            }

            w.End(OrganizationChartRecordId.BoxTextPartsSection);
            w.Record(OrganizationChartRecordId.GlobalInfo, s_globalInfo);
            w.End(OrganizationChartRecordId.GlobalInfoSection);
        }

        private void WriteCanvas(OpxWriter w, Group? root, int boxCount)
        {
            w.Begin(OrganizationChartRecordId.CanvasSection);
            w.Record(OrganizationChartRecordId.ViewUnits, [8, 0, 0, 0, 0x90, 0, 100, 0]);
            w.Start();
            w.Bytes(s_bodyInfo.AsSpan(0, 2));
            w.U16(boxCount);
            w.Bytes(s_bodyInfo.AsSpan(4));
            w.Close(OrganizationChartRecordId.BodyInfo);
            w.Record(OrganizationChartRecordId.Recalculation, [4, 0, 1, 0]);
            w.Start();
            w.Bytes(s_pageSetup.AsSpan(0, 28));
            w.U8(_chart.HasPrinterEdgeAllowance ? 36 : s_pageSetup[28]);
            w.Bytes(s_pageSetup.AsSpan(29));
            w.Close(OrganizationChartRecordId.PageSetup);
            w.Record(OrganizationChartRecordId.DevMode, s_devMode);
            w.Record(OrganizationChartRecordId.FitToPages, [10, 0, 0, 0, 0, 0, 1, 0, 1, 0]);

            // The templates the boxes use, as bits of their ids (0 to 15), in order.
            int templates = 1;
            foreach (var box in _allBoxes)
            {
                if (!box.IsHidden)
                {
                    templates |= 1 << TemplateOf(box);
                }
            }

            w.Begin((OrganizationChartRecordId)0x400A);
            for (int id = 0; id < 16; id++)
            {
                if ((templates & (1 << id)) != 0)
                {
                    WriteTemplate(w, id);
                }
            }

            w.End((OrganizationChartRecordId)0x400A);

            w.Begin(OrganizationChartRecordId.FontSection);
            w.Record(OrganizationChartRecordId.FontIndex, [0, 0, 0, 0]);
            w.Start();
            w.U16(0);
            w.Bytes("Arial\0"u8);
            w.Close(OrganizationChartRecordId.FontName);
            w.End(OrganizationChartRecordId.FontSection);

            _default = DefaultStyle(root);
            w.Begin(OrganizationChartRecordId.TextStyleSection);
            Style(w, 6, 1);
            Style(w, 8, 0);
            Style(w, 7, 6);
            Style(w, 5, 0);
            Style(w, 2, 0);
            Style(w, 9, _default.Size);
            WriteFill(w, _default.Fill);
            Style(w, 1, _default.Font);
            Style(w, 3, 0);
            w.End(OrganizationChartRecordId.TextStyleSection);

            WriteTitle(w);

            w.Record16(OrganizationChartRecordId.RootGroup, 1);
            WriteTemplate(w, _top == null ? 0 : TemplateOf(_top));
            w.Record16(OrganizationChartRecordId.StartGroupStyle, 0);
            // The chart's default border and shadow are the first box's (docs/format/org.md#importing).
            var first = root is { Boxes.Count: > 0 } ? root.Boxes[0] : null;
            WriteBoxStyle(w, first == null ? _defaultBoxStyle : StyleOfBox(first), first?.HasDashedBorder ?? false);
            w.Record(OrganizationChartRecordId.BoxLayout, s_boxLayout);
            w.Record(OrganizationChartRecordId.Line, [14, 0, 1, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
            w.Record(OrganizationChartRecordId.LineShadow, s_noShadow);
            w.Record(OrganizationChartRecordId.ChartFrameBorder, [16, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0]);
            w.Record(OrganizationChartRecordId.ChartFrameShadow, s_noShadow);

            w.Begin(OrganizationChartRecordId.GroupsSection);
            int number = 0;
            if (root != null)
            {
                WriteGroup(w, root, -1, 0, ref number);
            }

            w.End(OrganizationChartRecordId.GroupsSection);
            w.Begin(OrganizationChartRecordId.ConnectorsSection);
            w.End(OrganizationChartRecordId.ConnectorsSection);
            w.Begin(OrganizationChartRecordId.ShapesSection);
            w.End(OrganizationChartRecordId.ShapesSection);
            w.End(OrganizationChartRecordId.CanvasSection);
        }

        private OrgPlusBoxStyle StyleOfBox(Box box) => box.OwnStyle ?? _defaultBoxStyle;

        // A box that shows none of the kept fields gets template 1, with its texts emptied.
        private static int TemplateOf(Box box) => box.Mask == 0 ? 1 : box.Mask;

        // Template `id` shows the kept fields whose pick positions are its bits, in the order they were picked; template
        // 0 shows all four.
        private void WriteTemplate(OpxWriter w, int id)
        {
            int fields = id == 0 ? 0xF : id;
            w.Start();
            w.U16(id);
            for (int i = 0; i < 4; i++)
            {
                w.U16(8);
            }

            w.U8(4);
            for (int p = 0; p < 4; p++)
            {
                if ((fields & (1 << p)) != 0)
                {
                    w.U8(1);
                    w.U8(_finalIndex[p]);
                    w.U8(6);
                }
            }

            w.U8(0);
            w.Close(OrganizationChartRecordId.BoxTemplate);
        }

        // A text's style as the conversion leaves it: what the program writes is how it differs from the chart's default.
        private readonly record struct TextLook(int Align, int Size, int Fill, int Font);

        private TextLook _default;

        // The chart's default text takes the size, fill and font style of the first box's first text that has any, in
        // the order of its template before the conversion, or an empty text's when it has none
        // (docs/format/org.md#importing).
        private TextLook DefaultStyle(Group? root)
        {
            if (root is { Boxes.Count: > 0 })
            {
                var first = root.Boxes[0];
                for (int p = 0; p < 4; p++)
                {
                    string text = TextOf(first, _finalIndex[p], out int field, out bool inFrame);
                    if (text.Length > 0)
                    {
                        return Look(field, text, inFrame, 0, 0, (first.SmallFields & (1 << field)) != 0);
                    }
                }
            }

            return EmptyLook(0);
        }

        private static TextLook EmptyLook(int groupStyle) => new TextLook(groupStyle == 5 ? 2 : 1, 14, 0xFFFFFF, 0);

        // An empty text goes by the group the box is written in. Outside the template's markers fields 6 and 8 start their
        // lines on the left and fields 7 and 9 end them on the right; text in a stack is left-aligned whatever item 0x28
        // or 0x48 says, an assistant going by its group's style before the assistants were split off (unsplit).
        private TextLook Look(int field, string text, bool inFrame, int groupStyle, int unsplit, bool small = false) =>
            text.Length == 0 ? EmptyLook(groupStyle) : new TextLook(
                !inFrame ? (field is 7 or 9 ? 2 : 0) : unsplit == 6 ? 0 : field >= 12 && _amountsRight ? 2 : _textAlignment,
                small ? 1 : 14, 0, _fontStyles[field is 0 or 1 ? field : 2]);

        // A box a > line made has the text, alignment and font style of the line's field in the box it came from.
        private TextLook LookOfMade(Box box, string text)
        {
            var maker = box.MadeBy!;
            bool sided = _sidedFields && box.SourceField is >= 6 and <= 9;
            int unsplit = (OrgPlusGroupStyle)maker.StyleOfGroup == OrgPlusGroupStyle.Stack && maker.Manager != null ? 6 : 0;
            return Look(box.SourceField, text, !sided, 5, unsplit);
        }

        // A box's text in part `part`, with the .ORG field it came from (-1 for a new field) and whether it is between the
        // markers.
        private string TextOf(Box box, int part, out int field, out bool inFrame)
        {
            int p = _pickOfPart[part];
            field = IsRawField(Picks[p]) ? Picks[p] : -1;
            int shown = Box.IndexOf(box.Shown, field);
            inFrame = shown < 0 || box.Shown[shown].InFrame;
            return (box.Mask & (1 << p)) != 0 && field >= 0 ? box.Fields[field] : "";
        }

        // Whether any of a box's four texts has text.
        private bool ShowsText(Box box)
        {
            for (int part = 0; part < 4; part++)
            {
                if (TextOf(box, part, out _, out _).Length > 0)
                {
                    return true;
                }
            }

            return false;
        }

        // The style records of a text: alignment always, then the size, fill and font style where they differ from the
        // chart's default.
        private void WriteLook(OpxWriter w, TextLook look, bool box)
        {
            if (box)
            {
                Style(w, 6, 0);
            }

            Style(w, 7, look.Align);
            if (look.Size != _default.Size)
            {
                Style(w, 9, look.Size);
            }

            if (look.Fill != _default.Fill)
            {
                WriteFill(w, look.Fill);
            }

            if (look.Font != _default.Font)
            {
                Style(w, 1, look.Font);
            }
        }

        // Properties 0x0E, 0x0A-0x0D go together.
        private static void WriteFill(OpxWriter w, int fill)
        {
            Style(w, 0x0E, 0);
            Style(w, 0x0A, 0);
            Style(w, 0x0B, fill);
            Style(w, 0x0C, 0);
            Style(w, 0x0D, 0);
        }

        private static void Style(OpxWriter w, int property, int value)
        {
            w.Start();
            w.U16(property);
            w.U32(value);
            w.U16(0);
            w.Close(OrganizationChartRecordId.TextStyle);
        }

        private void WriteTitle(OpxWriter w)
        {
            w.Begin(OrganizationChartRecordId.TitleSection);
            int font = _chart.GetItemNumber(0x4C);
            for (int part = 0; part < 6; part++)
            {
                w.Record16(OrganizationChartRecordId.TitlePartIndex, part);
                string text = "";
                if (part == 1)
                {
                    // The title's lines, without the empty ones at its end.
                    string[] lines = [_chart.GetTitleLine(0), _chart.GetTitleLine(1), _chart.GetTitleLine(2)];
                    int count = lines.Length;
                    while (count > 0 && lines[count - 1].Length == 0)
                    {
                        count--;
                    }

                    text = string.Join("\r", lines, 0, count);
                }

                w.Text(OrganizationChartRecordId.Text, text);
                w.Begin(OrganizationChartRecordId.TextStyleSection);
                int align = part is 1 or 4 ? 1 : part == 2 ? 2 : 0;
                WriteLook(w, part == 1
                    ? new TextLook(align, font == 2 ? 18 : 14, 0, font is 1 or 2 ? 1 : 0)
                    : new TextLook(align, 14, 0, 0), box: false);
                w.End(OrganizationChartRecordId.TextStyleSection);
            }

            w.End(OrganizationChartRecordId.TitleSection);
        }

        private void WriteGroup(OpxWriter w, Group group, int parentId, int parentBox, ref int number)
        {
            int assistants = group.IsAssistantGroup ? group.Boxes.Count + 1 : 0;
            int count = group.Boxes.Count + (group.IsAssistantGroup ? 1 : 0);
            w.Start();
            w.U16(17);
            w.U16(group.Id);
            w.U16(group.Id);
            w.U16(parentId);
            w.U16(parentBox);
            w.U16(count);
            w.U16(assistants);
            w.Bytes(new byte[] { 0, 0, 0 });
            w.Close(OrganizationChartRecordId.Group);

            w.Start();
            w.U16(18);
            w.U16(0);
            w.U16(0);
            w.U16(0);
            w.U16(0);
            w.U16(parentId < 0 ? 0 : 3 + 5 * count);
            w.U16(group.Style);
            w.U16(group.Style);
            w.U16(0);
            w.Close(OrganizationChartRecordId.GroupLayout);

            int silent = 0;
            w.Begin(OrganizationChartRecordId.BoxesSection);
            foreach (var box in group.Boxes)
            {
                box.Number = ++number;
                WriteBox(w, box, number, group.Style);
            }

            if (group.IsAssistantGroup)
            {
                silent = ++number;
                WriteSilentPosition(w, silent);
            }

            w.End(OrganizationChartRecordId.BoxesSection);

            w.Begin(OrganizationChartRecordId.LinesSection);
            var lineBoxes = group.LineBoxes ?? group.Boxes!;
            for (int i = 0; i < lineBoxes.Count; i++)
            {
                var lineBox = lineBoxes[i];
                int drop = lineBox == null || lineBox.HasNoLine ? 1 : (int)lineBox.Record.LineStyle;
                if (drop != 1 && parentId >= 0)
                {
                    w.Start();
                    w.U16(14);
                    w.U16(drop == 2 ? 3 : 0);
                    w.U16(2);
                    w.U16(i + 1);
                    w.Bytes([0, 0, 0, 0, 0, 0]);
                    w.Close(OrganizationChartRecordId.Line);
                }
            }

            w.End(OrganizationChartRecordId.LinesSection);

            foreach (var child in group.Children)
            {
                int from = child.FromSilent != null ? silent : child.ParentBox!.Number;
                WriteGroup(w, child, group.Id, from, ref number);
            }
        }

        private void WriteBox(OpxWriter w, Box box, int number, int groupStyle)
        {
            w.Record16(OrganizationChartRecordId.BoxIndex, number);
            w.Start();
            w.U16(36);
            w.U16(box.IsAssistant ? 2 : 0);
            w.U16(0);
            w.U16(box.IsHidden ? 1 : 0); // a hidden box the pass never took out (docs/format/org.md#a-lost-branch)
            w.U16(0);
            w.U16(1);
            w.U16(1);
            for (int i = 0; i < 7; i++)
            {
                w.U16(0);
            }

            w.Bytes([0xFF, 0xFF, 0xFF, 0]);
            w.U16(TemplateOf(box));
            w.U16(0);
            w.Close(OrganizationChartRecordId.Box);
            if (number == 1)
            {
                w.Record16(OrganizationChartRecordId.Selected, 0x24);
            }

            // A box a > line made has the plain border, and spacing of its own only when the conversion puts back gaps
            // that item 0x0C halved.
            if (box.MadeBy != null)
            {
                WriteBoxStyle(w, OrgPlusBoxStyle.Plain, false);
            }
            else
            {
                WriteBoxStyle(w, StyleOfBox(box), box.HasDashedBorder);
            }

            if (groupStyle is 5 or 6 && (box.MadeBy == null || _chart.HalvesGaps))
            {
                // A text list's boxes carry the group's spacing, with no gap between boxes.
                w.Start();
                w.Bytes(s_boxLayout.AsSpan(0, 16));
                w.U16(0);
                w.Bytes(s_boxLayout.AsSpan(18));
                w.Close(OrganizationChartRecordId.BoxLayout);
            }

            // An empty text goes by the group the box is written in, except that in an assistant that shows none of the
            // fields kept, beside another assistant that shows text, the empty text of a field its template shows goes by
            // the group it was read into, before the assistants were split off. In a chart with marker lines its template
            // has lost the fields no assistant at its level uses (docs/format/org.md#marker-lines).
            int unsplit = box.Manager == null ? 0 : InternalStyle(box.BranchStyle ?? box.StyleOfGroup);
            bool besideText = false;
            int usedHere = -1;
            if (box.IsAssistant && box.Mask == 0)
            {
                foreach (var other in box.Manager!.Children)
                {
                    besideText |= other != box && other.IsAssistant && ShowsText(other);
                }

                if (_used.TryGetValue(UsedKey(box), out int used))
                {
                    usedHere = used;
                }
            }

            // A box showing only amounts lays out fields 6 to 9 by side too, though its template frames them.
            bool sidedFields = _sidedFields && box.MadeBy == null && box.ShowsOnlyAmounts && !box.IsAssistant;
            w.Begin(OrganizationChartRecordId.BoxTextPartsSection);
            for (int part = 0; part < 4; part++)
            {
                string text = TextOf(box, part, out int field, out bool inFrame);
                w.Record16(OrganizationChartRecordId.BoxTextPartIndex, part);
                w.Text(OrganizationChartRecordId.Text, text);
                w.Begin(OrganizationChartRecordId.TextStyleSection);
                bool sided = !inFrame || (sidedFields && field is >= 6 and <= 9);
                int entry = field >= 0 ? Box.IndexOf(box.Template, field) : -1;
                bool templated = besideText && entry >= 0 && box.Template[entry].InFrame && (usedHere & (1 << field)) != 0;
                var look = box.MadeBy != null && text.Length > 0 ? LookOfMade(box, text)
                    : Look(field, text, !sided, templated ? unsplit : groupStyle, unsplit, field >= 0 && (box.SmallFields & (1 << field)) != 0);
                WriteLook(w, look, box: true);
                w.End(OrganizationChartRecordId.TextStyleSection);
            }

            w.End(OrganizationChartRecordId.BoxTextPartsSection);
        }

        private void WriteSilentPosition(OpxWriter w, int number)
        {
            w.Record16(OrganizationChartRecordId.BoxIndex, number);
            w.Start();
            w.U16(36);
            w.U16(4);
            for (int i = 0; i < 12; i++)
            {
                w.U16(0);
            }

            w.Bytes([0xFF, 0xFF, 0xFF, 0]);
            w.U16(0);
            w.U16(0);
            w.Close(OrganizationChartRecordId.Box);
            // A silent position has the plain border whatever the chart's default.
            WriteBoxStyle(w, OrgPlusBoxStyle.Plain, false);
            w.Record(OrganizationChartRecordId.BoxLayout, [20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 22, 0, 22, 0, 22, 0, 14, 0, 22, 0]);
        }

        // docs/format/org.md#box-styles: a box's border and shadow records.
        private static void WriteBoxStyle(OpxWriter w, OrgPlusBoxStyle style, bool dashed)
        {
            byte borderStyle = 1, edges = 0, line = dashed ? (byte)4 : (byte)1, shadowType = 0, offset = 0;
            switch (style)
            {
                case OrgPlusBoxStyle.Dashed:
                    break;
                case OrgPlusBoxStyle.Double:
                case OrgPlusBoxStyle.Double4:
                    borderStyle = 0x1F;
                    break;
                case OrgPlusBoxStyle.BlockShadow:
                    edges = 0x65;
                    shadowType = 2;
                    offset = 4;
                    break;
                case OrgPlusBoxStyle.DropShadow:
                    edges = 0x66;
                    shadowType = 1;
                    offset = 4;
                    break;
                case OrgPlusBoxStyle.NoBorder:
                    borderStyle = 0;
                    break;
            }

            w.Start();
            w.U16(16);
            w.U16(borderStyle);
            w.U16(0);
            w.U16(edges);
            w.U16(line);
            w.Bytes([0, 0, 0, 0, 0, 0]);
            w.Close(OrganizationChartRecordId.Border);
            w.Start();
            w.U16(16);
            w.U16(shadowType);
            w.U16(offset);
            w.U16(offset);
            w.Bytes([0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0]);
            w.Close(OrganizationChartRecordId.Shadow);
        }
    }

    private static readonly byte[] s_banner = Banner();

    private static byte[] Banner()
    {
        const string text = "(c) Copyright 1992 Banner Blue Software Incorporated.\r\nAll rights reserved.\r\n" +
            "The OPX file format is the confidential and proprietary property of\r\n" +
            "Banner Blue.  Banner Blue requires prior written consent and advanced\r\n" +
            "royalty payment to use this format.  A violation of these rights is\r\n" +
            "against the law and Banner Blue will aggressively pursue prosecution.\r\n\x1A";
        var bytes = new byte[text.Length + 3];
        bytes[0] = 8;
        bytes[1] = 8;
        Encoding.ASCII.GetBytes(text, 0, text.Length, bytes, 2);
        return bytes;
    }

    private static byte[] Hex(string hex)
    {
        var bytes = new byte[hex.Length / 2];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = byte.Parse(hex.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        return bytes;
    }

    // What the 1995 build writes after an import; offsets 26-29 of the global info hold leftover bytes.
    private static readonly byte[] s_globalInfo = Hex("04000000000000000100010000000000000019000100000001007220426c00000000");

    private static readonly byte[] s_bodyInfo = Hex("22000600240000002e2c010002000100ffffff01160000000000000000000000ff00");

    private static readonly byte[] s_pageSetup = Hex("2c0000000100000000000100000000000000000000000000000000000000000001000100640200005702000000");

    private static readonly byte[] s_devMode = Hex(
        "000000000000000000000000000000000000000000000000000000000000000000040000940000001307000002000100" +
        "ea0a6f08640001000800fcff010001000000000000000000000000000000000000000000000000000000000000000000" +
        "000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "00000000");

    private static readonly byte[] s_boxLayout = Hex("140000000000b40024001600160016000e001600");

    private static readonly byte[] s_noShadow = Hex("100000000000000000000000ffffff00");
}
