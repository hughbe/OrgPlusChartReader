using System.Buffers;
using static OrgPlusChartReader.ImportWriter;

namespace OrgPlusChartReader;

/// <summary>
/// The chart Microsoft Organization Chart makes of a text file: what its text importer builds, after the conversion every
/// import goes through, written as the OPX file the program saves (docs/format/text.md#the-chart).
/// </summary>
/// <remarks>
/// The columns given are what the program's "Match Information" dialog makes of the columns dragged up to "Employee's
/// name" and "Manager's name", in order (docs/format/text.md#matching-columns). With both, each record's box goes below
/// the box whose employee's name is its manager's name; with either missing, as when the program is told that the
/// records don't name their managers, the boxes fill the chart a level at a time.
/// </remarks>
public static class OrgPlusTextImport
{
    /// <summary>The chart the program makes of <paramref name="text"/>, as the OPX file it saves.</summary>
    /// <param name="text">The file.</param>
    /// <param name="employee">The columns that make an employee's name, in order.</param>
    /// <param name="manager">The columns that make the name of an employee's manager, in order.</param>
    /// <exception cref="ArgumentException">A column is out of range, or given twice.</exception>
    /// <exception cref="InvalidDataException">The program refuses the file: its managers make a loop
    /// (docs/format/text.md#the-tree).</exception>
    public static byte[] ToOpx(OrgPlusText text, IReadOnlyList<int>? employee = null, IReadOnlyList<int>? manager = null)
    {
        if (text == null)
        {
            throw new ArgumentNullException(nameof(text));
        }

        var import = new Import(text, employee ?? [], manager ?? [], buildTree: false);
        try
        {
            import.Build();
            return import.Write();
        }
        finally
        {
            import.Return();
        }
    }

    /// <summary>The chart the program makes of <paramref name="text"/>.</summary>
    /// <inheritdoc cref="ToOpx"/>
    public static OrganizationChart ToChart(OrgPlusText text, IReadOnlyList<int>? employee = null, IReadOnlyList<int>? manager = null) =>
        new(ToOpx(text, employee, manager));

    /// <summary>The fields the conversion keeps, in the order it picks them (docs/format/text.md#the-fields).</summary>
    /// <inheritdoc cref="ToOpx"/>
    public static IReadOnlyList<OrgPlusKeptField> GetKeptFields(OrgPlusText text, IReadOnlyList<int>? employee = null, IReadOnlyList<int>? manager = null)
    {
        var import = new Import(text ?? throw new ArgumentNullException(nameof(text)), employee ?? [], manager ?? [], buildTree: false);
        var kept = new OrgPlusKeptField[4];
        for (int p = 0; p < 4; p++)
        {
            kept[p] = new OrgPlusKeptField(import.Picks[p], KeptNames[p], !import.IsDefined(import.Picks[p]));
        }

        return kept;
    }

    // The most boxes a group takes as records join it with their manager's name; with no names, the first group takes
    // one and the others ten (docs/format/text.md#the-tree).
    private const int GroupSize = 100, FirstGroupSizeUnnamed = 1, GroupSizeUnnamed = 10;

    // The most characters of a name that are compared.
    private const int NameLength = 30;

    private sealed class Import
    {
        private readonly OrgPlusText _text;
        private readonly int _records;

        // The columns each field is made of (docs/format/text.md#the-fields), and whether it is defined.
        private readonly int[][] _rows = new int[OrgPlusText.MaxColumns][];
        private readonly bool[] _defined = new bool[OrgPlusText.MaxColumns];
        private readonly int[] _manager;

        // The four fields the conversion keeps, in pick order, the place of each after the conversion, and the pick at
        // each place.
        public readonly int[] Picks = new int[4];
        private readonly int[] _finalIndex = new int[4];
        private readonly int[] _pickOfPart = new int[4];

        // Each box's text for each pick: start and length in _boxText, and which picks have text.
        private byte[] _boxText = [];
        private int[] _textAt = [];
        private int[] _mask = [];

        // Groups ("entries") in the order they were made, each a linked list of boxes; a box's group, its subordinates'
        // group, and its number in the file.
        private int _groups;
        private int[] _first = [], _last = [], _count = [], _parentBox = [];
        private int[] _next = [], _below = [], _number = [], _groupOf = [];
        private int _root = -1;

        private readonly int[] _employee;
        private readonly bool _named;

        public Import(OrgPlusText text, IReadOnlyList<int> employee, IReadOnlyList<int> manager, bool buildTree = true)
        {
            _text = text;
            _records = text.RecordCount;
            int columns = text.ColumnCount;
            var used = new bool[OrgPlusText.MaxColumns];
            int[] Columns(IReadOnlyList<int> list, string name)
            {
                var result = new int[list.Count];
                for (int i = 0; i < result.Length; i++)
                {
                    int column = list[i];
                    if ((uint)column >= (uint)columns || used[column])
                    {
                        throw new ArgumentException($"Column {column} is out of range or given twice.", name);
                    }

                    used[column] = true;
                    result[i] = column;
                }

                return result;
            }

            int[] employeeColumns = Columns(employee, nameof(employee));
            _manager = Columns(manager, nameof(manager));

            // Field r is column r, except that the employee's columns make the field of the first of them.
            for (int r = 0; r < OrgPlusText.MaxColumns; r++)
            {
                _rows[r] = [r];
            }

            if (employeeColumns.Length > 0)
            {
                _rows[employeeColumns[0]] = employeeColumns;
                for (int k = 1; k < employeeColumns.Length; k++)
                {
                    _rows[employeeColumns[k]] = [];
                }
            }

            // When the records name their managers, the manager's columns make no field; otherwise they make fields with no
            // text.
            _employee = employeeColumns;
            _named = employeeColumns.Length > 0 && _manager.Length > 0;
            for (int r = 0; r < columns; r++)
            {
                _defined[r] = _rows[r].Length > 0 && (!_named || Array.IndexOf(_manager, r) < 0);
            }

            PickFields();
            if (buildTree)
            {
                Build();
            }
        }

        // The arrays below are rented, and given back by Return once the chart is written.
        public void Build()
        {
            ReadTexts();
            if (_named)
            {
                BuildNamedTree(_employee);
            }
            else
            {
                BuildUnnamedTree();
            }
        }

        public void Return()
        {
            Give(_textAt);
            Give(_mask);
            Give(_first);
            Give(_last);
            Give(_count);
            Give(_parentBox);
            Give(_next);
            Give(_below);
            Give(_number);
            Give(_groupOf);
            if (_boxText.Length > 0)
            {
                ArrayPool<byte>.Shared.Return(_boxText);
            }

            _textAt = _mask = _first = _last = _count = _parentBox = _next = _below = _number = _groupOf = [];
            _boxText = [];
        }

        private static void Give(int[] array)
        {
            if (array.Length > 0)
            {
                ArrayPool<int>.Shared.Return(array);
            }
        }

        private static int[] Rent(int length, bool clear = false)
        {
            var array = ArrayPool<int>.Shared.Rent(Math.Max(length, 1));
            if (clear)
            {
                Array.Clear(array, 0, length);
            }

            return array;
        }

        public bool IsDefined(int field) => field < OrgPlusText.MaxColumns && _defined[field];

        // docs/format/versions.md#the-four-fields-kept: the first four fields defined, then new fields with the lowest
        // numbers not taken. They keep their places by number.
        private void PickFields()
        {
            int count = 0;
            for (int r = 0; r < OrgPlusText.MaxColumns && count < 4; r++)
            {
                if (_defined[r])
                {
                    Picks[count++] = r;
                }
            }

            for (int r = 0; count < 4; r++)
            {
                if (!IsDefined(r))
                {
                    Picks[count++] = r;
                }
            }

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

        // docs/format/text.md#the-fields: a field's text is its columns' text, each after the first preceded by a space,
        // a column the record lost left out; at most 3000 characters.
        private int Compose(int record, int[] columns, Span<byte> into)
        {
            int length = 0;
            for (int k = 0; k < columns.Length; k++)
            {
                if (!_text.HasField(record, columns[k]))
                {
                    continue;
                }

                if (k > 0 && length < into.Length)
                {
                    into[length++] = (byte)' ';
                }

                var field = _text.GetFieldBytes(record, columns[k]);
                int take = Math.Min(field.Length, into.Length - length);
                field.Slice(0, take).CopyTo(into.Slice(length));
                length += take;
            }

            return length;
        }

        private void ReadTexts()
        {
            _textAt = Rent(_records * 8);
            _mask = Rent(_records, clear: true);
            _boxText = ArrayPool<byte>.Shared.Rent(Math.Max(1024, 16 * _records));
            int length = 0;
            Span<byte> scratch = stackalloc byte[OrgPlusText.RecordSize];
            for (int record = 0; record < _records; record++)
            {
                for (int p = 0; p < 4; p++)
                {
                    int field = Picks[p];
                    int n = IsDefined(field) && Array.IndexOf(_manager, field) < 0 ? Compose(record, _rows[field], scratch) : 0;
                    if (n > 0)
                    {
                        if (length + n > _boxText.Length)
                        {
                            var larger = ArrayPool<byte>.Shared.Rent(Math.Max(2 * _boxText.Length, length + n));
                            Buffer.BlockCopy(_boxText, 0, larger, 0, length);
                            ArrayPool<byte>.Shared.Return(_boxText);
                            _boxText = larger;
                        }

                        scratch.Slice(0, n).CopyTo(_boxText.AsSpan(length));
                        _mask[record] |= 1 << p;
                    }

                    _textAt[8 * record + 2 * p] = length;
                    _textAt[8 * record + 2 * p + 1] = n;
                    length += n;
                }
            }
        }

        private ReadOnlySpan<byte> TextOf(int record, int pick) =>
            _boxText.AsSpan(_textAt[8 * record + 2 * pick], _textAt[8 * record + 2 * pick + 1]);

        private void AllocateGroups()
        {
            _first = Rent(_records);
            _last = Rent(_records);
            _count = Rent(_records, clear: true);
            _parentBox = Rent(_records);
            _next = Rent(_records);
            _below = Rent(_records);
            _number = Rent(_records);
            _groupOf = Rent(_records);
            _below.AsSpan().Fill(-1);
            _parentBox.AsSpan().Fill(-1);
        }

        private int NewGroup()
        {
            _first[_groups] = -1;
            return _groups++;
        }

        private void Join(int group, int record)
        {
            if (_first[group] < 0)
            {
                _first[group] = record;
            }
            else
            {
                _next[_last[group]] = record;
            }

            _last[group] = record;
            _next[record] = -1;
            _groupOf[record] = group;
            _count[group]++;
        }

        // docs/format/text.md#the-tree: each record joins the first group made for its manager's name that has room, or
        // makes one. Then each box, group by group, takes the first group of its own name not yet placed.
        private void BuildNamedTree(int[] employeeColumns)
        {
            AllocateGroups();

            // Names, at most 30 characters, compared as lstrcmpiA compares them: by their sort keys, packed one after
            // another. Record r's employee's name is key 2r, its manager's 2r + 1.
            var keys = ArrayPool<byte>.Shared.Rent(Math.Max(1024, 2 * _records * 24));
            var starts = Rent(2 * _records);
            var lengths = Rent(2 * _records);
            var groupName = Rent(_records);
            var nextOfName = Rent(_records);
            try
            {
                Span<byte> name = stackalloc byte[NameLength];
                Span<byte> key = stackalloc byte[WindowsCollation.MaxKeyLength(NameLength)];
                int used = 0;
                for (int record = 0; record < _records; record++)
                {
                    for (int which = 0; which < 2; which++)
                    {
                        int n = Compose(record, which == 0 ? employeeColumns : _manager, name);
                        int k = WindowsCollation.SortKey(name.Slice(0, n), ignoreCase: true, key);
                        if (used + k > keys.Length)
                        {
                            var larger = ArrayPool<byte>.Shared.Rent(Math.Max(2 * keys.Length, used + k));
                            Buffer.BlockCopy(keys, 0, larger, 0, used);
                            ArrayPool<byte>.Shared.Return(keys);
                            keys = larger;
                        }

                        key.Slice(0, k).CopyTo(keys.AsSpan(used));
                        starts[2 * record + which] = used;
                        lengths[2 * record + which] = k;
                        used += k;
                    }
                }

                BuildNamedTree(new NameComparer(keys, starts, lengths), groupName, nextOfName);
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(keys);
                ArrayPool<int>.Shared.Return(starts);
                ArrayPool<int>.Shared.Return(lengths);
                ArrayPool<int>.Shared.Return(groupName);
                ArrayPool<int>.Shared.Return(nextOfName);
            }
        }

        private void BuildNamedTree(NameComparer comparer, int[] groupName, int[] nextOfName)
        {
            // The group with room for each manager's name: only the last group made for a name can have room.
            var open = new Dictionary<int, int>(comparer);
            for (int record = 0; record < _records; record++)
            {
                int key = 2 * record + 1;
                if (!open.TryGetValue(key, out int group) || _count[group] >= GroupSize)
                {
                    group = NewGroup();
                    groupName[group] = key;
                    open[key] = group;
                }

                Join(group, record);
            }

            // The groups of each name in the order they were made, and the next of them not yet placed.
            var waiting = new Dictionary<int, (int First, int Last)>(comparer);
            for (int group = 0; group < _groups; group++)
            {
                nextOfName[group] = -1;
                int key = groupName[group];
                if (waiting.TryGetValue(key, out var list))
                {
                    nextOfName[list.Last] = group;
                    waiting[key] = (list.First, group);
                }
                else
                {
                    waiting[key] = (group, group);
                }
            }

            for (int group = 0; group < _groups; group++)
            {
                for (int box = _first[group]; box >= 0; box = _next[box])
                {
                    int key = 2 * box;
                    if (waiting.TryGetValue(key, out var list))
                    {
                        Attach(list.First, box);
                        if (nextOfName[list.First] < 0)
                        {
                            waiting.Remove(key);
                        }
                        else
                        {
                            waiting[key] = (nextOfName[list.First], list.Last);
                        }
                    }
                }
            }

            PlaceRest();
        }

        // docs/format/text.md#the-tree: with no names the first group takes one box and the others ten, each placed below
        // the first box with no subordinates, which fills the chart a level at a time.
        private void BuildUnnamedTree()
        {
            AllocateGroups();
            int group = -1;
            for (int record = 0; record < _records; record++)
            {
                if (group < 0 || _count[group] >= (group == 0 ? FirstGroupSizeUnnamed : GroupSizeUnnamed))
                {
                    group = NewGroup();
                }

                Join(group, record);
            }

            PlaceRest();
        }

        private void Attach(int group, int box)
        {
            _parentBox[group] = box;
            _below[box] = group;
        }

        // The first group not placed is the top; each other goes below the first box, in the groups in the order they
        // were made, that has no subordinates. A group placed below itself, or any loop, makes the program refuse the file.
        private void PlaceRest()
        {
            int group = 0, box = _first[0];
            for (int g = 0; g < _groups; g++)
            {
                if (_parentBox[g] >= 0)
                {
                    continue;
                }

                if (_root < 0)
                {
                    _root = g;
                    continue;
                }

                while (_below[box] >= 0)
                {
                    box = _next[box];
                    while (box < 0)
                    {
                        box = _first[++group];
                    }
                }

                Attach(g, box);
            }

            int reached = 0;
            if (_root >= 0)
            {
                var stack = new Stack<int>();
                stack.Push(_root);
                while (stack.Count > 0)
                {
                    int g = stack.Pop();
                    reached++;
                    for (int b = _first[g]; b >= 0; b = _next[b])
                    {
                        if (_below[b] >= 0)
                        {
                            stack.Push(_below[b]);
                        }
                    }
                }
            }

            if (reached < _groups)
            {
                throw new InvalidDataException("The managers named in the file make a loop.");
            }
        }

        // Names by their sort keys (docs/format/text.md#with-names): equal keys are names lstrcmpiA finds equal.
        private sealed class NameComparer(byte[] keys, int[] starts, int[] lengths) : IEqualityComparer<int>
        {
            private ReadOnlySpan<byte> Name(int key) => keys.AsSpan(starts[key], lengths[key]);

            public bool Equals(int x, int y) => Name(x).SequenceEqual(Name(y));

            public int GetHashCode(int key)
            {
                uint hash = 2166136261;
                foreach (byte b in Name(key))
                {
                    hash = (hash ^ b) * 16777619;
                }

                return (int)hash;
            }
        }

        private static int TemplateOf(int mask) => mask == 0 ? 1 : mask;

        private static readonly TextLook s_textLook = new(1, 14, 0, 0);
        private static readonly TextLook s_emptyLook = new(1, 14, 0xFFFFFF, 0);

        public byte[] Write()
        {
            var w = new OpxWriter(4096 + 400 * _records);
            WriteHeader(w);
            w.Begin(OrganizationChartRecordId.ParentSection);
            w.Begin(OrganizationChartRecordId.ContainerSection);
            WriteGlobalInfo(w, _pickOfPart, _root + 1);
            w.Begin(OrganizationChartRecordId.CanvasSection);
            WriteCanvasStart(w, _records, printerEdgeAllowance: false);

            int templates = 1;
            for (int record = 0; record < _records; record++)
            {
                templates |= 1 << TemplateOf(_mask[record]);
            }

            w.Begin(OrganizationChartRecordId.BoxTemplateSection);
            for (int id = 0; id < 16; id++)
            {
                if ((templates & (1 << id)) != 0)
                {
                    WriteTemplate(w, id, _finalIndex);
                }
            }

            w.End(OrganizationChartRecordId.BoxTemplateSection);
            WriteFonts(w);

            // The chart's default text is the top box's first text, or an empty text's when it has none.
            int top = _first[_root];
            var chartDefault = _mask[top] != 0 ? s_textLook : s_emptyLook;
            WriteDefaultTextStyle(w, chartDefault);
            WriteTitle(w, chartDefault);
            w.Record16(OrganizationChartRecordId.RootGroup, _root + 1);
            WriteTemplate(w, TemplateOf(_mask[top]), _finalIndex);
            w.Record16(OrganizationChartRecordId.StartGroupStyle, 0);
            WriteBoxStyle(w, OrgPlusBoxStyle.Plain, false);
            WriteChartLines(w);

            w.Begin(OrganizationChartRecordId.GroupsSection);
            WriteGroups(w, chartDefault);
            w.End(OrganizationChartRecordId.GroupsSection);
            w.Begin(OrganizationChartRecordId.ConnectorsSection);
            w.End(OrganizationChartRecordId.ConnectorsSection);
            w.Begin(OrganizationChartRecordId.ShapesSection);
            w.End(OrganizationChartRecordId.ShapesSection);
            w.End(OrganizationChartRecordId.CanvasSection);
            w.End(OrganizationChartRecordId.ContainerSection);
            w.End(OrganizationChartRecordId.ParentSection);
            return w.Finish();
        }

        // The title is part 1, "Chart Title"; every part has an empty text's fill.
        private static void WriteTitle(OpxWriter w, TextLook chartDefault)
        {
            w.Begin(OrganizationChartRecordId.TitleSection);
            for (int part = 0; part < 6; part++)
            {
                w.Record16(OrganizationChartRecordId.TitlePartIndex, part);
                w.Text(OrganizationChartRecordId.Text, part == 1 ? "Chart Title"u8 : default);
                w.Begin(OrganizationChartRecordId.TextStyleSection);
                int align = part is 1 or 4 ? 1 : part is 2 or 5 ? 2 : 0;
                WriteLook(w, s_emptyLook with { Align = align }, chartDefault, box: false);
                w.End(OrganizationChartRecordId.TextStyleSection);
            }

            w.End(OrganizationChartRecordId.TitleSection);
        }

        // docs/format/text.md#the-chart: the groups depth first, each followed by those below its boxes in their order;
        // boxes are numbered in the order they are written. A group's style goes by its depth.
        private void WriteGroups(OpxWriter w, TextLook chartDefault)
        {
            var depth = Rent(_groups);
            try
            {
                WriteGroups(w, chartDefault, depth);
            }
            finally
            {
                ArrayPool<int>.Shared.Return(depth);
            }
        }

        private void WriteGroups(OpxWriter w, TextLook chartDefault, int[] depth)
        {
            depth[_root] = 0;
            var stack = new Stack<int>();
            stack.Push(_root);
            int number = 0;
            while (stack.Count > 0)
            {
                int group = stack.Pop();
                int parentBox = _parentBox[group];
                int parentGroup = -1;
                if (parentBox >= 0)
                {
                    parentGroup = _groupOf[parentBox];
                    depth[group] = depth[parentGroup] + 1;
                }

                int style = depth[group] switch { <= 1 => 0, 2 => 3, _ => 2 };
                w.Start();
                w.U16(17);
                w.U16(group + 1);
                w.U16(group + 1);
                w.U16(parentGroup < 0 ? -1 : parentGroup + 1);
                w.U16(parentBox < 0 ? 0 : _number[parentBox]);
                w.U16(_count[group]);
                w.U16(0);
                w.Bytes([0, 0, 0]);
                w.Close(OrganizationChartRecordId.Group);

                w.Start();
                w.U16(18);
                w.U16(0);
                w.U16(0);
                w.U16(0);
                w.U16(0);
                w.U16(parentBox < 0 ? 0 : 3 + 5 * _count[group]);
                w.U16(style);
                w.U16(style);
                w.U16(0);
                w.Close(OrganizationChartRecordId.GroupLayout);

                w.Begin(OrganizationChartRecordId.BoxesSection);
                for (int box = _first[group]; box >= 0; box = _next[box])
                {
                    _number[box] = ++number;
                    WriteBox(w, box, number, chartDefault);
                }

                w.End(OrganizationChartRecordId.BoxesSection);
                w.Begin(OrganizationChartRecordId.LinesSection);
                w.End(OrganizationChartRecordId.LinesSection);

                // The groups below this one's boxes, the first box's first.
                int below = 0;
                for (int box = _first[group]; box >= 0; box = _next[box])
                {
                    if (_below[box] >= 0)
                    {
                        stack.Push(_below[box]);
                        below++;
                    }
                }

                Reverse(stack, below);
            }
        }

        private static void Reverse(Stack<int> stack, int count)
        {
            if (count < 2)
            {
                return;
            }

            Span<int> top = count <= 64 ? stackalloc int[count] : new int[count];
            for (int i = 0; i < count; i++)
            {
                top[i] = stack.Pop();
            }

            foreach (int group in top)
            {
                stack.Push(group);
            }
        }

        private void WriteBox(OpxWriter w, int box, int number, TextLook chartDefault)
        {
            w.Record16(OrganizationChartRecordId.BoxIndex, number);
            w.Start();
            w.U16(36);
            for (int i = 0; i < 4; i++)
            {
                w.U16(0);
            }

            w.U16(1);
            w.U16(1);
            for (int i = 0; i < 7; i++)
            {
                w.U16(0);
            }

            w.Bytes([0xFF, 0xFF, 0xFF, 0]);
            w.U16(TemplateOf(_mask[box]));
            w.U16(0);
            w.Close(OrganizationChartRecordId.Box);
            if (number == 1)
            {
                w.Record16(OrganizationChartRecordId.Selected, 0x24);
            }

            WriteBoxStyle(w, OrgPlusBoxStyle.Plain, false);
            w.Begin(OrganizationChartRecordId.BoxTextPartsSection);
            for (int part = 0; part < 4; part++)
            {
                var text = TextOf(box, _pickOfPart[part]);
                w.Record16(OrganizationChartRecordId.BoxTextPartIndex, part);
                w.Text(OrganizationChartRecordId.Text, text);
                w.Begin(OrganizationChartRecordId.TextStyleSection);
                WriteLook(w, text.IsEmpty ? s_emptyLook : s_textLook, chartDefault, box: true);
                w.End(OrganizationChartRecordId.TextStyleSection);
            }

            w.End(OrganizationChartRecordId.BoxTextPartsSection);
        }
    }
}
