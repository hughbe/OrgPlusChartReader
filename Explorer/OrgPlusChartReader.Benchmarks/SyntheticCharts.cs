using System.Buffers.Binary;

namespace OrgPlusChartReader.Benchmarks;

/// <summary>
/// Builds large charts record by record, as <c>Harness/orgharness/trees.py</c> does: every record is copied from a
/// chart the 1995 build wrote (<c>Samples/Generated/Structure/SubordinateOfSubordinate.opx</c>), and only the tree
/// is new. Only plain subordinates (box type 0) in layout style 0 with empty fields are made, which is all the
/// performance charts in <c>docs/library.md</c> need. For the same tree the bytes equal <c>trees.build(tree)</c>'s.
/// </summary>
internal static class SyntheticCharts
{
    /// <summary>A box and its subordinates.</summary>
    internal sealed class Tree
    {
        public List<Tree> Children { get; } = new();

        /// <summary>A box with <paramref name="width"/> subordinates at each of <paramref name="depth"/> levels below it.</summary>
        public static Tree Full(int width, int depth)
        {
            var tree = new Tree();
            if (depth > 0)
            {
                for (int i = 0; i < width; i++) tree.Children.Add(Full(width, depth - 1));
            }

            return tree;
        }

        /// <summary>A chain of <paramref name="boxes"/> boxes, each the only subordinate of the one above.</summary>
        public static Tree Chain(int boxes)
        {
            var tree = new Tree();
            for (int i = 1; i < boxes; i++)
            {
                var parent = new Tree();
                parent.Children.Add(tree);
                tree = parent;
            }

            return tree;
        }

        public int Count => 1 + Children.Sum(c => c.Count);
    }

    /// <summary>1,111 boxes: a root with 10 subordinates, each with 10, each with 10.</summary>
    public static byte[] Wide(string repo) => Build(repo, Tree.Full(10, 3));

    /// <summary>3,001 boxes: a root with 3,000 subordinates in one row.</summary>
    public static byte[] Row(string repo) => Build(repo, Tree.Full(3000, 1));

    /// <summary>A chain 402 boxes deep.</summary>
    public static byte[] Chain(string repo) => Build(repo, Tree.Chain(402));

    private const int GroupsSection = 0x4006;

    public static byte[] Build(string repo, Tree root)
    {
        string source = Path.Combine(repo, "Samples", "Generated", "Structure", "SubordinateOfSubordinate.opx");
        var file = Container.Parse(File.ReadAllBytes(source));
        var groups = file.Top.Walk().First(i => i.IsSection && i.Id == GroupsSection);

        var starts = groups.Children.Select((c, k) => (c, k)).Where(x => x.c.Id == 0x0041).Select(x => x.k).ToList();
        var rootGroup = groups.Children.Take(starts[1]).ToList();
        var group41 = groups.Children[starts[1]];
        var group42 = groups.Children[starts[1] + 1];
        var boxes = groups.Children[starts[1] + 2];
        var lines = groups.Children[starts[1] + 3];
        var templateBox = boxes.Children.Where(c => c.Id != 0x0088).ToList(); // one empty box, not selected

        var output = rootGroup.Select(i => i.Clone()).ToList();
        int boxCount = 1, groupCount = 0;

        void Emit(Tree parent, int parentGroup, int parentBox)
        {
            if (parent.Children.Count == 0) return;

            int gid = ++groupCount;
            var g41 = group41.Clone();
            var p = g41.Payload;
            BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(2), (ushort)gid);
            BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(4), (ushort)gid);
            BinaryPrimitives.WriteInt16LittleEndian(p.AsSpan(6), (short)parentGroup);
            BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(8), (ushort)parentBox);
            BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(10), (ushort)parent.Children.Count);
            BinaryPrimitives.WriteUInt16LittleEndian(p.AsSpan(12), 0); // no assistants
            p[16] = 0; // not a co-manager group
            var g42 = group42.Clone();
            BinaryPrimitives.WriteUInt16LittleEndian(g42.Payload.AsSpan(12), 0); // layout style 0
            BinaryPrimitives.WriteUInt16LittleEndian(g42.Payload.AsSpan(14), 0);

            var section = new Item(boxes.Id, Array.Empty<byte>());
            var numbers = new List<int>();
            foreach (var _ in parent.Children)
            {
                numbers.Add(++boxCount);
                foreach (var template in templateBox)
                {
                    var item = template.Clone();
                    if (item.Id == 0x0050)
                    {
                        item.Payload = new byte[2];
                        BinaryPrimitives.WriteUInt16LittleEndian(item.Payload, (ushort)boxCount);
                    }
                    else if (item.Id == 0x0051)
                    {
                        BinaryPrimitives.WriteUInt16LittleEndian(item.Payload.AsSpan(2), 0); // a plain subordinate
                    }

                    section.Children.Add(item);
                }
            }

            output.Add(g41);
            output.Add(g42);
            output.Add(section);
            output.Add(lines.Clone());
            for (int k = 0; k < parent.Children.Count; k++)
            {
                Emit(parent.Children[k], gid, numbers[k]);
            }
        }

        Emit(root, 0, 1);
        groups.Children.Clear();
        groups.Children.AddRange(output);
        return file.Serialize();
    }

    /// <summary>The container alone (docs/format/container.md): items, nested sections, slack and footer.</summary>
    private sealed class Container
    {
        public Item Top { get; } = new(0, Array.Empty<byte>());
        public byte[] Slack { get; private set; } = Array.Empty<byte>();

        public static Container Parse(byte[] data)
        {
            var file = new Container();
            int end = data.Length - 14, pos = 4;
            var stack = new Stack<Item>();
            stack.Push(file.Top);
            while (pos < end)
            {
                int id = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos));
                if ((id & 0x4000) != 0)
                {
                    pos += 2;
                    if (id >= 0x6000)
                    {
                        var closed = stack.Pop();
                        if (closed.Id + 0x2000 != id) throw new InvalidDataException($"unbalanced end marker 0x{id:X4}");
                        if (id == 0x6001) break;
                        continue;
                    }

                    var section = new Item(id, Array.Empty<byte>());
                    stack.Peek().Children.Add(section);
                    stack.Push(section);
                    continue;
                }

                int length = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(pos + 2)), header = 4;
                if (length == 0xFFFF)
                {
                    length = checked((int)BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(pos + 4)));
                    header = 8;
                }

                stack.Peek().Children.Add(new Item(id, data.AsSpan(pos + header, length).ToArray()) { Extended = header == 8 });
                pos += header + length;
            }

            file.Slack = data.AsSpan(pos, end - pos).ToArray();
            return file;
        }

        public byte[] Serialize()
        {
            using var output = new MemoryStream();
            output.Write("UOCF"u8);
            foreach (var child in Top.Children) child.Write(output);
            output.Write(Slack);
            var body = output.ToArray();

            ushort total = 0, rotxor = 0;
            foreach (byte b in body)
            {
                total += b;
                rotxor ^= b;
                rotxor = (ushort)((rotxor << 1) | (rotxor >> 15));
            }

            var footer = new byte[14];
            BinaryPrimitives.WriteUInt16LittleEndian(footer.AsSpan(0), 0x0FFF);
            BinaryPrimitives.WriteUInt16LittleEndian(footer.AsSpan(2), 10);
            BinaryPrimitives.WriteUInt16LittleEndian(footer.AsSpan(4), 10);
            BinaryPrimitives.WriteUInt16LittleEndian(footer.AsSpan(6), total);
            BinaryPrimitives.WriteUInt16LittleEndian(footer.AsSpan(8), rotxor);
            BinaryPrimitives.WriteUInt32LittleEndian(footer.AsSpan(10), (uint)body.Length);
            return [.. body, .. footer];
        }
    }

    private sealed class Item(int id, byte[] payload)
    {
        public int Id { get; } = id;
        public byte[] Payload { get; set; } = payload;
        public bool Extended { get; init; }
        public List<Item> Children { get; } = new();
        public bool IsSection => Id >= 0x4000 && Id < 0x6000;

        public Item Clone()
        {
            var copy = new Item(Id, (byte[])Payload.Clone()) { Extended = Extended };
            foreach (var child in Children) copy.Children.Add(child.Clone());
            return copy;
        }

        public IEnumerable<Item> Walk()
        {
            yield return this;
            foreach (var child in Children)
            {
                foreach (var item in child.Walk()) yield return item;
            }
        }

        public void Write(Stream output)
        {
            Span<byte> header = stackalloc byte[8];
            if (IsSection)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(header, (ushort)Id);
                output.Write(header[..2]);
                foreach (var child in Children) child.Write(output);
                BinaryPrimitives.WriteUInt16LittleEndian(header, (ushort)(Id + 0x2000));
                output.Write(header[..2]);
                return;
            }

            BinaryPrimitives.WriteUInt16LittleEndian(header, (ushort)Id);
            if (Extended || Payload.Length >= 0xFFFF)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(header[2..], 0xFFFF);
                BinaryPrimitives.WriteUInt32LittleEndian(header[4..], (uint)Payload.Length);
                output.Write(header);
            }
            else
            {
                BinaryPrimitives.WriteUInt16LittleEndian(header[2..], (ushort)Payload.Length);
                output.Write(header[..4]);
            }

            output.Write(Payload);
        }
    }
}
