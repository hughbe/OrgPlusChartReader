using System.Globalization;
using System.Text;

namespace OrgPlusChartReader;

/// <summary>A field the conversion after a <c>.ORG</c> import keeps (docs/format/versions.md#the-four-fields-kept).</summary>
public readonly struct OrgPlusKeptField
{
    public OrgPlusKeptField(int field, string name, bool isNew)
    {
        Field = field;
        Name = name;
        IsNew = isNew;
    }

    /// <summary>
    /// The <c>.ORG</c> field number it has in the conversion: the field it keeps, or for a new field the lowest number not
    /// picked. The four fields' order in the saved chart is the order of these numbers.
    /// </summary>
    public int Field { get; }

    /// <summary>The name the conversion gives it: Name, Title, Comment 1 or Comment 2.</summary>
    public string Name { get; }

    /// <summary>Whether it is a new, empty field rather than one some record fills.</summary>
    public bool IsNew { get; }

    public override string ToString() => $"{Name}: {(IsNew ? "new " : "")}field {Field}";
}

/// <summary>
/// The chart Microsoft Organization Chart makes of a <c>.ORG</c> file: what its reader builds, after the conversion every
/// import goes through, written as the OPX file the program saves (docs/format/org.md#importing).
/// </summary>
public static class OrgPlusImport
{
    /// <summary>The names the conversion gives the four fields it keeps, in the order it picks them.</summary>
    private static readonly string[] s_keptNames = { "Name", "Title", "Comment 1", "Comment 2" };

    /// <summary>The chart the program makes of <paramref name="chart"/>, as the OPX file it saves.</summary>
    public static byte[] ToOpx(OrgPlusChart chart) => new Import(chart).Write();

    /// <summary>The chart the program makes of <paramref name="chart"/>, read back as an OPX chart.</summary>
    public static OrganizationChart ToChart(OrgPlusChart chart) => new(ToOpx(chart));

    /// <summary>
    /// The four fields the conversion keeps, in the order it picks them: the fields the top box's template shows, then
    /// fields 0–3 of those the reader made (docs/format/versions.md#the-four-fields-kept).
    /// </summary>
    public static IReadOnlyList<OrgPlusKeptField> GetKeptFields(OrgPlusChart chart)
    {
        var import = new Import(chart);
        var kept = new OrgPlusKeptField[4];
        for (int p = 0; p < 4; p++)
        {
            int field = import.Picks[p];
            kept[p] = new OrgPlusKeptField(field, s_keptNames[p], !import.RawFields.Contains(field));
        }

        return kept;
    }

    /// <summary>A box as the reader builds it.</summary>
    private sealed class Box
    {
        public Box(OrgPlusRecord record, int order)
        {
            Record = record;
            Order = order;
        }

        public OrgPlusRecord Record { get; }

        /// <summary>The record's place in the file.</summary>
        public int Order { get; }

        public Box? Manager { get; set; }

        public List<Box> Children { get; } = new();

        /// <summary>The text of each <c>.ORG</c> field, 0–17, as the reader makes it.</summary>
        public string[] Fields { get; } = new string[18];

        /// <summary>The <c>.ORG</c> fields the box's template shows, in order, and whether each is between its markers.</summary>
        public List<(int Field, bool InFrame)> Template { get; } = new();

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
        public List<(int Field, bool InFrame)> Shown { get; } = new();

        /// <summary>Whether the box is in a text list or stack group, or below one.</summary>
        public bool InTextListBranch => BranchStyle != null;

        /// <summary>The style of the text list or stack group the box is in or below, if any.</summary>
        public int? BranchStyle { get; set; }

        public int StyleOfGroup { get; set; }

        /// <summary>Which of the four kept fields (by pick position) the box shows: its template id after the conversion.</summary>
        public int Mask { get; set; }

        public bool IsAssistant => Record.Kind == OrgPlusBoxKind.Assistant;

        public bool IsHidden => Record.Kind == OrgPlusBoxKind.Hidden;
    }

    /// <summary>A group as the program saves it.</summary>
    private sealed class Group
    {
        public int Id { get; set; }

        public Group? Parent { get; set; }

        /// <summary>The box the group hangs from: a box, or an assistant group's silent position (null with <see cref="FromSilent"/>).</summary>
        public Box? ParentBox { get; set; }

        public Group? FromSilent { get; set; }

        public List<Box> Boxes { get; } = new();

        /// <summary>The boxes whose lines the group writes, by position; null for <see cref="Boxes"/>.</summary>
        public List<Box?>? LineBoxes { get; set; }

        public bool IsAssistantGroup { get; set; }

        public int Style { get; set; }

        public List<Group> Children { get; } = new();
    }

    private sealed class Import
    {
        private readonly OrgPlusChart _chart;
        private readonly List<Box> _boxes = new();
        private readonly Box? _top;

        // The boxes of the top group: the top box and every box with the same manager id.
        private readonly List<Box> _roots = new();

        public Import(OrgPlusChart chart)
        {
            _chart = chart ?? throw new ArgumentNullException(nameof(chart));

            // docs/format/org.md#box-styles: a box with no border keeps the line of the record before it.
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
            // under the first box without subordinates (FirstLeaf).
            var byId = new Dictionary<int, Box>();
            foreach (var box in _boxes)
            {
                if (!byId.ContainsKey(box.Record.Id))
                {
                    byId[box.Record.Id] = box;
                }
            }

            var orphans = new List<Box>();
            foreach (var box in _boxes)
            {
                if (byId.TryGetValue(box.Record.ManagerId, out var manager) && manager != box)
                {
                    box.Manager = manager;
                    manager.Children.Add(box);
                }
                else if (_top == null || box.Record.ManagerId == _top.Record.ManagerId)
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
                var leaf = FirstLeaf();
                foreach (var orphan in orphans)
                {
                    orphan.Manager = leaf;
                    leaf.Children.Add(orphan);
                    orphan.IsOrphan = true;
                }
            }

            foreach (var root in _roots)
            {
                SetGroupStyles(root);
                SetTextListBranches(root, null);
            }

            // docs/format/org.md#importing: a field no record fills is deleted.
            for (int f = 0; f < 18; f++)
            {
                if (_boxes.Any(b => b.Fields[f].Length > 0))
                {
                    RawFields.Add(f);
                }
            }

            var slots = SlotTemplates();
            foreach (var box in _boxes)
            {
                SetTemplate(box, slots);
            }

            Picks = PickFields(slots);
            foreach (var box in _boxes)
            {
                int mask = 0;
                for (int p = 0; p < 4; p++)
                {
                    int field = Picks[p];
                    if (box.Shown.Exists(s => s.Field == field))
                    {
                        mask |= 1 << p;
                    }
                }

                box.Mask = mask;
            }

            // The fields' places after the conversion: in order of their .ORG field numbers.
            FinalIndex = new int[4];
            var order = Enumerable.Range(0, 4).OrderBy(p => Picks[p]).ToArray();
            for (int i = 0; i < 4; i++)
            {
                FinalIndex[order[i]] = i;
            }
        }

        /// <summary>The <c>.ORG</c> fields the reader keeps: those some record fills.</summary>
        public List<int> RawFields { get; } = new();

        /// <summary>The <c>.ORG</c> field numbers the conversion keeps, in pick order; a number no record fills is a new, empty field.</summary>
        public int[] Picks { get; }

        /// <summary>The index of each pick after the conversion.</summary>
        private int[] FinalIndex { get; }

        private void ReadFields(Box box)
        {
            string[] lines = ReadLines(box.Record);
            for (int line = 0; line < OrgPlusRecord.LineCount; line++)
            {
                box.Fields[OrgPlusRecord.FieldOfLine(line)] = lines[line];
            }

            for (int amount = 0; amount < OrgPlusRecord.AmountCount; amount++)
            {
                string text = box.Record.GetAmount(amount);
                box.Fields[12 + amount] = text.Length == 0 ? "" : FormatAmount(text, amount, _chart.ShowsAmount(amount));
            }
        }

        // docs/format/org.md#text-lines
        private static string[] ReadLines(OrgPlusRecord record)
        {
            var lines = new string[OrgPlusRecord.LineCount];
            bool previousClose = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = record.GetLine(i);
                bool close = line.Length > 0 && line[0] == ')';
                if (line.Length > 0 && line[0] == '#' && (line.Length == 1 || line[1] is ':' or 'S' or 's'))
                {
                    line = "";
                }
                else if (close && !previousClose)
                {
                    line = "";
                }

                previousClose = close;
                lines[i] = line;
            }

            for (int i = 0; i < lines.Length; i++)
            {
                // The last line's next field is amount 0, as it is stored.
                string next = i + 1 < lines.Length ? lines[i + 1] : record.GetAmount(0);
                if (lines[i].EndsWith("[", StringComparison.Ordinal) && next.Length > 0)
                {
                    lines[i] = lines[i].Substring(0, lines[i].Length - 1) + next;
                }
            }

            return lines;
        }

        // docs/format/org.md#amounts: the program formats the amount's text as text, not as a number. It copies every
        // character but the point (so a sign or a letter stays where it is), rounds by adding one to the last digit kept
        // without carrying, and empties an amount the chart doesn't show if it has no character but spaces and zeros.
        private string FormatAmount(string text, int amount, bool shown)
        {
            int places = _chart.GetDecimalPlaces(amount);
            var digits = new char[text.Length + Math.Max(0, places) + 2];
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

            var result = new StringBuilder(count * 2 + 1);
            if (_chart.HasCurrencySign(amount))
            {
                result.Append('$');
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
                        result.Append('.');
                    }
                }
                else if (i < point && (point - i) % 3 == 0 && thousands && result.Length > 0 &&
                         !(result.Length == 1 && result[0] == '$'))
                {
                    result.Append(',');
                }

                result.Append(digits[i]);
            }

            return result.ToString();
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
            foreach (var child in box.Children)
            {
                // An orphan's group doesn't take its new manager's style.
                var style = child.IsOrphan ? null : box.Record.SubordinateStyle;
                if (style == null)
                {
                    style = OrgPlusGroupStyle.Row;
                    // Levels count up from the bottom of the box's own branch.
                    int fromBottom = box.Children.Max(Height);
                    if (fromBottom < levels.Count)
                    {
                        style = levels[levels.Count - 1 - fromBottom];
                    }
                }

                child.StyleOfGroup = (int)style;
                SetGroupStyles(child);
            }
        }

        // The first box without subordinates, taking the groups in the order the reader makes them (the top group, then
        // each manager's group at its first subordinate's record) and each group's boxes in order.
        private Box FirstLeaf()
        {
            var seen = new HashSet<Box>();
            foreach (var group in new[] { _roots }.Concat(_boxes.Where(b => b.Manager != null && seen.Add(b.Manager)).Select(b => b.Manager!.Children)))
            {
                foreach (var box in group)
                {
                    if (box.Children.Count == 0)
                    {
                        return box;
                    }
                }
            }

            return _roots[_roots.Count - 1];
        }

        // How many levels of groups a box has below it once assistants are split off: the boxes below a group's silent
        // position are a level further down.
        private static int SplitHeight(Box box)
        {
            int height = 0;
            bool assistants = box.Children.Any(c => c.IsAssistant), others = box.Children.Any(c => !c.IsAssistant);
            foreach (var child in box.Children)
            {
                height = Math.Max(height, 1 + SplitHeight(child) + (assistants && others && !child.IsAssistant ? 1 : 0));
            }

            return height;
        }

        // How many levels of subordinates a box has.
        private static int Height(Box box) => box.Children.Count == 0 ? 0 : 1 + box.Children.Max(Height);

        // A text list or stack group makes every group below it the same, through assistants too.
        private static void SetTextListBranches(Box box, int? branch)
        {
            box.BranchStyle = branch;

            // A box that sets its subordinates' style (fields 12 and 13) takes them out of the branch.
            int? inherited = box.Record.SubordinateStyle == null ? branch : null;
            foreach (var child in box.Children)
            {
                // An orphan starts a branch of its own.
                var branchOfChild = child.IsOrphan ? null : inherited;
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
        private List<(int Field, bool InFrame)>[] SlotTemplates()
        {
            var amounts = Enumerable.Range(0, 6).Where(_chart.ShowsAmount).Select(i => 12 + i).ToList();
            var odd = new List<int> { 6, 7, 8, 9, 10, 11 };
            if (_chart.ShowsNameLast)
            {
                odd.RemoveAt(0);
                odd.Add(6);
            }

            List<(int, bool)> Framed(IEnumerable<int> fields) => fields.Select(f => (f, true)).ToList();

            List<(int, bool)> Set(OrgPlusTemplateSet set, bool withAmounts)
            {
                var text = new List<int>();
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

                var template = new List<(int, bool)>();
                bool outside = _chart.ShowsFieldsSixToNine;
                if (outside)
                {
                    template.Add((6, false));
                    template.Add((7, false));
                }

                template.AddRange(Framed(text));
                if (withAmounts)
                {
                    template.AddRange(Framed(amounts));
                }

                if (outside)
                {
                    template.Add((8, false));
                    template.Add((9, false));
                }

                return template;
            }

            return new[]
            {
                Framed(new[] { 0, 1, 2, 3 }), // the chart's first template
                Framed(new[] { 0 }),
                Framed(odd.Concat(amounts)), // field 9's boxes
                Framed(odd), // field 9's boxes with field 17
                Set(OrgPlusTemplateSet.Ordinary, true),
                Set(OrgPlusTemplateSet.Ordinary, false),
                Set(OrgPlusTemplateSet.Grouped, true),
                Set(OrgPlusTemplateSet.Grouped, false),
                Framed(new[] { 0 }), // text list and stack branches
                Set(OrgPlusTemplateSet.Assistant, true),
                Set(OrgPlusTemplateSet.Assistant, false),
            };
        }

        private void SetTemplate(Box box, List<(int Field, bool InFrame)>[] slots)
        {
            // The top box's template goes to every record with id 1, wherever it is in the tree.
            bool isTop = box.Record.Id == 1;

            // When amounts are hidden at the top but others remain, the top box's template is one of its own (the
            // ordinary one less those amounts), which the conversion's pick takes whole.
            box.KeepsWholeTemplate = isTop && !box.IsAssistant && !box.Record.ShowsOnlyAmounts &&
                Enumerable.Range(0, 6).Any(a => _chart.ShowsAmount(a) && _chart.GetAmountHiddenAt(a) == OrgPlusAmountLevel.TopBox) &&
                Enumerable.Range(0, 6).Any(a => _chart.ShowsAmount(a) && _chart.GetAmountHiddenAt(a) != OrgPlusAmountLevel.TopBox);
            bool lowest = box.Manager != null && box.Manager.Children.Max(Height) == 0;
            List<(int Field, bool InFrame)> slot;
            bool hideAmounts = box.Record.HidesAmounts && !isTop && !lowest;
            if (box.IsAssistant)
            {
                // Field 17 hides an assistant's amounts at any level.
                slot = slots[box.Record.HidesAmounts ? 10 : 9];
            }
            else if (box.Record.ShowsOnlyAmounts)
            {
                slot = slots[box.Record.HidesAmounts ? 3 : 2];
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
            else if ((OrgPlusGroupStyle)box.StyleOfGroup is OrgPlusGroupStyle.Column or OrgPlusGroupStyle.Pairs or OrgPlusGroupStyle.Fours)
            {
                slot = slots[hideAmounts ? 7 : 6];
            }
            else
            {
                slot = slots[hideAmounts ? 5 : 4];
            }

            bool fieldNine = box.Record.ShowsOnlyAmounts && !box.IsAssistant;
            foreach (var (field, inFrame) in slot)
            {
                if (field >= 12 && !fieldNine)
                {
                    // Items 0x75-0x7A leave an amount out of the top box (1) or the lowest level and assistants (2).
                    var level = _chart.GetAmountHiddenAt(field - 12);
                    if ((level == OrgPlusAmountLevel.TopBox && isTop) ||
                        (level == OrgPlusAmountLevel.LowestLevel && (lowest || box.IsAssistant)))
                    {
                        continue;
                    }
                }

                if (!box.Template.Exists(s => s.Field == field))
                {
                    box.Template.Add((field, inFrame));

                    // A box's own template lists only the fields it has text in.
                    if (box.Fields[field].Length > 0)
                    {
                        box.Shown.Add((field, inFrame));
                    }
                }
            }
        }

        // docs/format/versions.md#the-four-fields-kept: the fields between the markers of the top box's template, then
        // of every template in turn, then the fields on any line of them, then new fields with the lowest numbers left.
        private int[] PickFields(List<(int Field, bool InFrame)>[] slots)
        {
            var picks = new List<int>(4);
            void Add(IEnumerable<(int Field, bool InFrame)> template, bool frameOnly)
            {
                foreach (var (field, inFrame) in template)
                {
                    if (picks.Count < 4 && RawFields.Contains(field) && (inFrame || !frameOnly) && !picks.Contains(field))
                    {
                        picks.Add(field);
                    }
                }
            }

            if (_top != null)
            {
                Add(_top.KeepsWholeTemplate ? _top.Template : _top.Shown, true);
            }

            foreach (bool frameOnly in new[] { true, false })
            {
                foreach (var template in slots)
                {
                    Add(template, frameOnly);
                }
            }

            // New fields take the lowest numbers not picked.
            for (int field = 0; picks.Count < 4; field++)
            {
                if (!picks.Contains(field))
                {
                    picks.Add(field);
                }
            }

            return picks.ToArray();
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
            var below = new Dictionary<Box, Group>();
            foreach (var box in _boxes)
            {
                if (box.Manager == null)
                {
                    continue;
                }

                if (!below.TryGetValue(box.Manager, out var group))
                {
                    group = new Group { Id = groups.Count + 1, ParentBox = box.Manager, Style = InternalStyle(box.StyleOfGroup) };
                    below[box.Manager] = group;
                    groups.Add(group);
                }

                group.Boxes.Add(box);
            }

            // Groups with assistants are split depth first, a group after the groups below its boxes.
            void Split(Group group)
            {
                foreach (var box in group.Boxes.ToArray())
                {
                    if (below.TryGetValue(box, out var subordinates))
                    {
                        Split(subordinates);
                    }
                }

                if (group == top || !group.Boxes.Any(b => b.IsAssistant))
                {
                    return;
                }

                var others = group.Boxes.Where(b => !b.IsAssistant).ToList();

                // A hidden box without subordinates has left a group that isn't a stack already.
                var all = group.Boxes.Where(b => group.Style == 6 || !b.IsHidden || b.Children.Count > 0).ToList();
                group.Boxes.RemoveAll(b => !b.IsAssistant);
                group.IsAssistantGroup = true;
                if (others.Count > 0)
                {
                    // A group's lines are kept by place, not by box. A stack's are never moved: the group below keeps
                    // the lines of the whole group as it was, and the assistants the first of them, one per assistant.
                    // Otherwise, when only assistants have subordinates, the group below keeps the whole group's lines;
                    // when only the other boxes have, the assistants keep the first of them.
                    var lower = new Group { Id = groups.Count + 1, FromSilent = group, Style = group.Style };
                    lower.Boxes.AddRange(others);
                    int assistantsReach = all.Where(b => b.IsAssistant).Max(SplitHeight);
                    int othersReach = others.Max(SplitHeight);
                    if (group.Style == 6)
                    {
                        lower.LineBoxes = all!;
                        group.LineBoxes = all.Take(group.Boxes.Count).ToList()!;
                    }
                    else if (group.Style == 3 && assistantsReach == 0 && othersReach == 0)
                    {
                        // Pairs keep, past the group's own boxes, the line of each place an assistant didn't hold.
                        lower.LineBoxes = others.Concat(all.Skip(others.Count).Select(b => b.IsAssistant ? null : b)).ToList();
                    }
                    else if (assistantsReach > othersReach)
                    {
                        lower.LineBoxes = all!;
                    }
                    else if (othersReach > assistantsReach)
                    {
                        group.LineBoxes = all.Take(group.Boxes.Count).ToList()!;
                    }

                    groups.Add(lower);
                }

                group.Style = 25;
            }

            Split(top);

            // A hidden box's subordinates take its place in its group; when it was alone there, their group takes the
            // place of its group.
            foreach (var hidden in _boxes.Where(b => !IsKept(b)))
            {
                var group = groups.FirstOrDefault(g => g.Boxes.Contains(hidden));
                if (group == null || group == root)
                {
                    continue;
                }

                var subordinates = groups.FirstOrDefault(g => g.ParentBox == hidden);
                if (subordinates == null)
                {
                    // A stack keeps the hidden box's line, and the others' places.
                    if (group.Style == 6)
                    {
                        group.LineBoxes ??= group.Boxes.ToList()!;
                    }

                    group.Boxes.Remove(hidden);
                    if (group.Boxes.Count == 0 && !group.IsAssistantGroup)
                    {
                        groups.Remove(group);
                    }
                }
                else if (subordinates.IsAssistantGroup && group.FromSilent is { IsAssistantGroup: true } above)
                {
                    // The assistants of a hidden box below assistants join them, and the boxes below the hidden box's
                    // silent position join the others below theirs. An only subordinate has no line of its own.
                    if (hidden.Children.Count == 1)
                    {
                        subordinates.Boxes[0].HasNoLine = true;
                    }

                    if (above.LineBoxes != null)
                    {
                        above.LineBoxes.AddRange(subordinates.LineBoxes ?? subordinates.Boxes!);
                    }

                    above.Boxes.AddRange(subordinates.Boxes);
                    groups.Remove(subordinates);
                    group.Boxes.Remove(hidden);
                    var lowerOfHidden = groups.FirstOrDefault(g => g.FromSilent == subordinates);
                    if (lowerOfHidden != null && group.Boxes.Count > 0)
                    {
                        lowerOfHidden.LineBoxes = (group.LineBoxes ?? group.Boxes!).Concat(lowerOfHidden.Boxes!).ToList();
                        lowerOfHidden.Boxes.InsertRange(0, group.Boxes);
                        group.Boxes.Clear();
                        foreach (var g in groups.Where(g => g.FromSilent == group))
                        {
                            g.FromSilent = lowerOfHidden;
                        }
                    }

                    if (group.Boxes.Count == 0)
                    {
                        groups.Remove(group);
                    }

                    foreach (var g in groups.Where(g => g.FromSilent == subordinates))
                    {
                        g.FromSilent = above;
                    }
                }
                else if (subordinates.IsAssistantGroup && !group.IsAssistantGroup)
                {
                    // Assistants take the hidden box's group's place, and its other boxes go below their silent position,
                    // ahead of the boxes already there.
                    subordinates.ParentBox = group.ParentBox;
                    subordinates.FromSilent = group.FromSilent;
                    foreach (var g in groups.Where(g => g.FromSilent == group))
                    {
                        g.FromSilent = subordinates;
                    }

                    group.Boxes.Remove(hidden);
                    var lower = groups.FirstOrDefault(g => g.FromSilent == subordinates && g != group);
                    if (lower != null)
                    {
                        lower.Boxes.InsertRange(0, group.Boxes);
                        groups.Remove(group);
                    }
                    else if (group.Boxes.Count > 0)
                    {
                        group.ParentBox = null;
                        group.FromSilent = subordinates;
                    }
                    else
                    {
                        groups.Remove(group);
                    }
                }
                else if (group.Boxes.Count > 1 || group.IsAssistantGroup)
                {
                    int at = group.Boxes.IndexOf(hidden);
                    group.Boxes.RemoveAt(at);

                    // A hidden box's only subordinate takes its place without a line of its own.
                    if (subordinates.Boxes.Count == 1)
                    {
                        subordinates.Boxes[0].HasNoLine = true;
                    }

                    group.Boxes.InsertRange(at, subordinates.Boxes);
                    groups.Remove(subordinates);
                    foreach (var g in groups.Where(g => g.FromSilent == subordinates))
                    {
                        g.FromSilent = group;
                    }
                }
                else
                {
                    subordinates.ParentBox = group.ParentBox;
                    subordinates.FromSilent = group.FromSilent;
                    groups.Remove(group);
                }
            }

            // Link each group under its parent box's group.
            var containing = new Dictionary<Box, Group>();
            foreach (var group in groups)
            {
                foreach (var box in group.Boxes)
                {
                    containing[box] = group;
                }
            }

            foreach (var group in groups)
            {
                if (group == root)
                {
                    continue;
                }

                group.Parent = group.FromSilent ?? containing[group.ParentBox!];
                group.Parent.Children.Add(group);
            }

            // A group's subordinate groups follow its boxes, the one below its silent position last.
            foreach (var group in groups)
            {
                group.Children.Sort((x, y) => Place(group, x).CompareTo(Place(group, y)));
            }

            return groups;
        }

        private static int Place(Group parent, Group child) =>
            child.FromSilent == parent ? int.MaxValue : parent.Boxes.IndexOf(child.ParentBox!);

        private static bool IsKept(Box box) => box.Record.Kind != OrgPlusBoxKind.Hidden;

        private static Box? KeptManager(Box box)
        {
            var manager = box.Manager;
            while (manager != null && !IsKept(manager))
            {
                manager = manager.Manager;
            }

            return manager;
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
            var w = new OpxWriter();
            byte[] banner = Banner();
            w.Record(OrganizationChartRecordId.Copyright, banner);
            w.Start();
            w.U16(0x90);
            w.U16(0);
            w.Bytes(banner.AsSpan(4, 140));
            w.Close(OrganizationChartRecordId.Password);
            w.Record(OrganizationChartRecordId.VersionA, new byte[] { 8, 0, 0xE9, 3, 26, 12, 92, 0 });
            w.Record(OrganizationChartRecordId.VersionB, new byte[] { 10, 0, 4, 0, 0xF2, 3, 26, 12, 92, 0 });

            w.Begin(OrganizationChartRecordId.ParentSection);
            w.Begin(OrganizationChartRecordId.ContainerSection);
            WriteGlobalInfo(w);
            var groups = BuildGroups(out var root);
            int boxCount = groups.Sum(g => g.Boxes.Count + (g.IsAssistantGroup ? 1 : 0));
            WriteCanvas(w, root, boxCount);
            w.End(OrganizationChartRecordId.ContainerSection);
            w.End(OrganizationChartRecordId.ParentSection);
            return w.Finish();
        }

        private void WriteGlobalInfo(OpxWriter w)
        {
            w.Begin(OrganizationChartRecordId.GlobalInfoSection);
            w.Record(OrganizationChartRecordId.BoxTextPartCount, new byte[] { 4, 0 });
            w.Begin(OrganizationChartRecordId.BoxTextPartsSection);
            var names = new string[4];
            for (int p = 0; p < 4; p++)
            {
                names[FinalIndex[p]] = s_keptNames[p];
            }

            for (int i = 0; i < 4; i++)
            {
                w.Record(OrganizationChartRecordId.BoxTextPartIndex, new byte[] { (byte)i, 0 });
                w.Record(OrganizationChartRecordId.BoxTextPartType, new byte[] { 2, 0 });
                w.Text(OrganizationChartRecordId.Text, names[i]);
            }

            w.End(OrganizationChartRecordId.BoxTextPartsSection);
            w.Record(OrganizationChartRecordId.GlobalInfo, s_globalInfo);
            w.End(OrganizationChartRecordId.GlobalInfoSection);
        }

        private void WriteCanvas(OpxWriter w, Group? root, int boxCount)
        {
            w.Begin(OrganizationChartRecordId.CanvasSection);
            w.Record(OrganizationChartRecordId.ViewUnits, new byte[] { 8, 0, 0, 0, 0x90, 0, 100, 0 });
            var body = (byte[])s_bodyInfo.Clone();
            body[2] = (byte)boxCount;
            body[3] = (byte)(boxCount >> 8);
            w.Record(OrganizationChartRecordId.BodyInfo, body);
            w.Record(OrganizationChartRecordId.Recalculation, new byte[] { 4, 0, 1, 0 });
            var page = (byte[])s_pageSetup.Clone();
            if (_chart.HasPrinterEdgeAllowance)
            {
                page[28] = 36;
            }

            w.Record(OrganizationChartRecordId.PageSetup, page);
            w.Record(OrganizationChartRecordId.DevMode, s_devMode);
            w.Record(OrganizationChartRecordId.FitToPages, new byte[] { 10, 0, 0, 0, 0, 0, 1, 0, 1, 0 });

            var masks = new SortedSet<int> { 0 };
            foreach (var box in _boxes.Where(b => IsKept(b)))
            {
                masks.Add(TemplateOf(box));
            }

            w.Begin((OrganizationChartRecordId)0x400A);
            foreach (int mask in masks)
            {
                WriteTemplate(w, mask);
            }

            w.End((OrganizationChartRecordId)0x400A);

            w.Begin(OrganizationChartRecordId.FontSection);
            w.Record(OrganizationChartRecordId.FontIndex, new byte[] { 0, 0, 0, 0 });
            w.Start();
            w.U16(0);
            w.Bytes(Encoding.ASCII.GetBytes("Arial\0"));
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

            w.Record(OrganizationChartRecordId.RootGroup, new byte[] { 1, 0 });
            WriteTemplate(w, _top == null ? 0 : TemplateOf(_top));
            w.Record(OrganizationChartRecordId.StartGroupStyle, new byte[] { 0, 0 });
            // The chart's default border and shadow are the first box's (docs/format/org.md#importing).
            var first = root?.Boxes.FirstOrDefault();
            var (border, shadow) = first == null ? BoxStyle(_chart.DefaultBoxStyle, false) : BoxStyle(StyleOfBox(first), first.HasDashedBorder);
            w.Record(OrganizationChartRecordId.Border, border);
            w.Record(OrganizationChartRecordId.Shadow, shadow);
            w.Record(OrganizationChartRecordId.BoxLayout, s_boxLayout);
            w.Record(OrganizationChartRecordId.Line, new byte[] { 14, 0, 1, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
            w.Record(OrganizationChartRecordId.LineShadow, s_noShadow);
            w.Record(OrganizationChartRecordId.ChartFrameBorder, new byte[] { 16, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0 });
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

        private OrgPlusBoxStyle StyleOfBox(Box box) => box.Record.HasOwnBoxStyle ? box.Record.BoxStyle : _chart.DefaultBoxStyle;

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

            w.Bytes(new byte[] { 4 });
            for (int p = 0; p < 4; p++)
            {
                if ((fields & (1 << p)) != 0)
                {
                    w.Bytes(new byte[] { 1, (byte)FinalIndex[p], 6 });
                }
            }

            w.Bytes(new byte[] { 0 });
            w.Close(OrganizationChartRecordId.BoxTemplate);
        }

        // A text's style as the conversion leaves it: what the program writes is how it differs from the chart's default.
        private readonly struct TextLook
        {
            public TextLook(int align, int size, int fill, int font)
            {
                Align = align;
                Size = size;
                Fill = fill;
                Font = font;
            }

            public int Align { get; }

            public int Size { get; }

            public int Fill { get; }

            public int Font { get; }
        }

        private TextLook _default;

        // The chart's default text takes the size, fill and font style of the first box's first text that has any, or
        // an empty text's when it has none (docs/format/org.md#importing).
        private TextLook DefaultStyle(Group? root)
        {
            var first = root?.Boxes.FirstOrDefault();
            if (first != null)
            {
                foreach (var (text, field, inFrame) in TextsOf(first))
                {
                    if (text.Length > 0)
                    {
                        return Look(field, text, inFrame, 0, 0);
                    }
                }
            }

            return EmptyLook(0);
        }

        private static TextLook EmptyLook(int groupStyle) => new TextLook(groupStyle == 5 ? 2 : 1, 14, 0xFFFFFF, 0);

        // An empty text goes by the group the box is written in. Outside the template's markers fields 6 and 8 start their
        // lines on the left and fields 7 and 9 end them on the right; text in a stack is left-aligned whatever item 0x28
        // or 0x48 says, an assistant going by its group's style before the assistants were split off (unsplit).
        private TextLook Look(int field, string text, bool inFrame, int groupStyle, int unsplit) =>
            text.Length == 0 ? EmptyLook(groupStyle) : new TextLook(
                !inFrame ? (field is 7 or 9 ? 2 : 0) : unsplit == 6 ? 0 : field >= 12 && _chart.GetItemNumber(0x48) != 0 ? 2 : TextAlignment,
                14, 0, FontStyleOf(field));

        // A box's four texts in part order, with the .ORG field each came from and whether it is between the markers.
        private IEnumerable<(string Text, int Field, bool InFrame)> TextsOf(Box box)
        {
            var byIndex = new int[4];
            for (int p = 0; p < 4; p++)
            {
                byIndex[FinalIndex[p]] = p;
            }

            for (int i = 0; i < 4; i++)
            {
                int p = byIndex[i];
                int field = RawFields.Contains(Picks[p]) ? Picks[p] : -1;
                int shown = box.Shown.FindIndex(s => s.Field == field);
                yield return ((box.Mask & (1 << p)) != 0 && field >= 0 ? box.Fields[field] : "", field, shown < 0 || box.Shown[shown].InFrame);
            }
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

        // docs/format/org.md#font-styles; the conversion drops underline.
        private int FontStyleOf(int field)
        {
            var style = field == 0 ? _chart.NameFontStyle : field == 1 ? _chart.TitleFontStyle : _chart.OtherFontStyle;
            return (int)style & ~(int)TextStyleRecord.FontStyleFlags.Underline;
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
            for (int part = 0; part < 6; part++)
            {
                w.Record(OrganizationChartRecordId.TitlePartIndex, new byte[] { (byte)part, 0 });
                string text = "";
                if (part == 1)
                {
                    var lines = Enumerable.Range(0, 3).Select(_chart.GetTitleLine).ToList();
                    while (lines.Count > 0 && lines[lines.Count - 1].Length == 0)
                    {
                        lines.RemoveAt(lines.Count - 1);
                    }

                    text = string.Join("\r", lines);
                }

                w.Text(OrganizationChartRecordId.Text, text);
                w.Begin(OrganizationChartRecordId.TextStyleSection);
                int align = part is 1 or 4 ? 1 : part == 2 ? 2 : 0;
                int font = _chart.GetItemNumber(0x4C);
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

            var numbers = new Dictionary<Box, int>();
            int silent = 0;
            w.Begin(OrganizationChartRecordId.BoxesSection);
            foreach (var box in group.Boxes)
            {
                numbers[box] = ++number;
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
                    w.Record(OrganizationChartRecordId.Line, new byte[] { 14, 0, (byte)(drop == 2 ? 3 : 0), 0, 2, 0, (byte)(i + 1), 0, 0, 0, 0, 0, 0, 0 });
                }
            }

            w.End(OrganizationChartRecordId.LinesSection);

            foreach (var child in group.Children)
            {
                int from = child.FromSilent != null ? silent : numbers[child.ParentBox!];
                WriteGroup(w, child, group.Id, from, ref number);
            }
        }

        private void WriteBox(OpxWriter w, Box box, int number, int groupStyle)
        {
            w.Record(OrganizationChartRecordId.BoxIndex, new byte[] { (byte)number, (byte)(number >> 8) });
            w.Start();
            w.U16(36);
            w.U16(box.IsAssistant ? 2 : 0);
            w.U16(0);
            w.U16(0);
            w.U16(0);
            w.U16(1);
            w.U16(1);
            for (int i = 0; i < 7; i++)
            {
                w.U16(0);
            }

            w.Bytes(new byte[] { 0xFF, 0xFF, 0xFF, 0 });
            w.U16(TemplateOf(box));
            w.U16(0);
            w.Close(OrganizationChartRecordId.Box);
            if (number == 1)
            {
                w.Record(OrganizationChartRecordId.Selected, new byte[] { 0x24, 0 });
            }

            var (border, shadow) = BoxStyle(StyleOfBox(box), box.HasDashedBorder);
            w.Record(OrganizationChartRecordId.Border, border);
            w.Record(OrganizationChartRecordId.Shadow, shadow);
            if (groupStyle is 5 or 6)
            {
                // A text list's boxes carry the group's spacing, with no gap between boxes.
                var layout = (byte[])s_boxLayout.Clone();
                layout[16] = 0;
                w.Record(OrganizationChartRecordId.BoxLayout, layout);
            }

            w.Begin(OrganizationChartRecordId.BoxTextPartsSection);
            int part = 0;
            foreach (var (text, field, inFrame) in TextsOf(box))
            {
                w.Record(OrganizationChartRecordId.BoxTextPartIndex, new byte[] { (byte)part++, 0 });
                w.Text(OrganizationChartRecordId.Text, text);
                w.Begin(OrganizationChartRecordId.TextStyleSection);
                // A box showing only amounts lays out fields 6 to 9 by side too, though its template frames them.
                bool sided = !inFrame || (_chart.ShowsFieldsSixToNine && box.Record.ShowsOnlyAmounts && !box.IsAssistant && field is >= 6 and <= 9);
                WriteLook(w, Look(field, text, !sided, groupStyle, groupStyle == 25 ? InternalStyle(box.BranchStyle ?? box.StyleOfGroup) : groupStyle), box: true);
                w.End(OrganizationChartRecordId.TextStyleSection);
            }

            w.End(OrganizationChartRecordId.BoxTextPartsSection);
        }

        // docs/format/org.md#the-header-items: item 0x28 (0 left, 2 right, else centred).
        private int TextAlignment => _chart.GetItemNumber(0x28) switch
        {
            0 => 0,
            2 => 2,
            _ => 1,
        };

        private void WriteSilentPosition(OpxWriter w, int number)
        {
            w.Record(OrganizationChartRecordId.BoxIndex, new byte[] { (byte)number, (byte)(number >> 8) });
            w.Start();
            w.U16(36);
            w.U16(4);
            for (int i = 0; i < 12; i++)
            {
                w.U16(0);
            }

            w.Bytes(new byte[] { 0xFF, 0xFF, 0xFF, 0 });
            w.U16(0);
            w.U16(0);
            w.Close(OrganizationChartRecordId.Box);
            // A silent position has the plain border whatever the chart's default.
            var (border, shadow) = BoxStyle(OrgPlusBoxStyle.Plain, false);
            w.Record(OrganizationChartRecordId.Border, border);
            w.Record(OrganizationChartRecordId.Shadow, shadow);
            w.Record(OrganizationChartRecordId.BoxLayout, new byte[] { 20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 22, 0, 22, 0, 22, 0, 14, 0, 22, 0 });
        }

        // docs/format/org.md#box-styles
        private static (byte[] Border, byte[] Shadow) BoxStyle(OrgPlusBoxStyle style, bool dashed)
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

            var border = new byte[] { 16, 0, borderStyle, 0, 0, 0, edges, 0, line, 0, 0, 0, 0, 0, 0, 0 };
            var shadow = new byte[] { 16, 0, shadowType, 0, offset, 0, offset, 0, 0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0 };
            return (border, shadow);
        }
    }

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
