using System.Buffers.Binary;
using System.Globalization;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// The edits of orgharness.mutate, which the sample generator applies to a base sample before the program opens it, so
/// that a test can make the same bytes. A record is selected as <c>ID</c>, <c>ID#N</c> (the Nth in file order) or
/// <c>ID#*</c> (every one). The operations are <c>set=SEL:OFF:TYPE=VALUE</c> (u8, u16, i16, u32, i32 or hex),
/// <c>delete=SEL</c>, <c>insert=SEL:ID:HEX</c> (a record after it) and <c>append=SEL:ID:HEX</c> (a record or, for a
/// section id, an empty section, at the end of the section).
/// </summary>
internal static class Mutate
{
    private sealed class Node(int id, byte[] payload, Node? parent)
    {
        public int Id { get; } = id;
        public byte[] Payload { get; set; } = payload;
        public Node? Parent { get; } = parent;
        public List<Node> Children { get; } = [];
        public bool IsSection => Id is >= 0x4000 and < 0x6000;
    }

    public static byte[] Edit(byte[] data, IEnumerable<string> edits)
    {
        var root = Parse(data);
        foreach (string edit in edits)
        {
            Apply(root, edit);
        }

        return Write(root);
    }

    private static Node Parse(byte[] data)
    {
        var root = new Node(-1, [], null);
        var section = root;
        int at = 4, end = data.Length - 14;
        while (at < end)
        {
            int id = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at));
            if (id is >= 0x4000 and < 0x6000)
            {
                var opened = new Node(id, [], section);
                section.Children.Add(opened);
                section = opened;
                at += 2;
                continue;
            }

            if (id is >= 0x6000 and < 0x8000)
            {
                section = section.Parent!;
                at += 2;
                if (section == root)
                {
                    break; // what follows the root section's end is slack
                }

                continue;
            }

            int length = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(at + 2)), payload = at + 4;
            if (length == 0xFFFF)
            {
                length = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(at + 4));
                payload += 4;
            }

            section.Children.Add(new Node(id, data.AsSpan(payload, length).ToArray(), section));
            at = payload + length;
        }

        return root;
    }

    private static void Apply(Node root, string edit)
    {
        int equals = edit.IndexOf('=');
        string operation = edit[..equals], argument = edit[(equals + 1)..];
        var parts = argument.Split(':');
        switch (operation)
        {
            case "set":
            {
                int offset = Int(parts[1]);
                string[] typed = string.Join(':', parts.Skip(2)).Split('=', 2);
                byte[] bytes = typed[0] switch
                {
                    "hex" => Convert.FromHexString(typed[1]),
                    "u8" => [(byte)Int(typed[1])],
                    "u16" or "i16" => BitConverter.GetBytes((ushort)Int(typed[1])),
                    "u32" or "i32" => BitConverter.GetBytes((uint)Int(typed[1])),
                    _ => throw new ArgumentException($"unknown type in {edit}"),
                };
                foreach (var node in Select(root, parts[0]))
                {
                    bytes.CopyTo(node.Payload, offset);
                }

                break;
            }

            case "delete":
                foreach (var node in Select(root, parts[0]))
                {
                    node.Parent!.Children.Remove(node);
                }

                break;
            case "insert":
                foreach (var node in Select(root, parts[0]))
                {
                    var siblings = node.Parent!.Children;
                    siblings.Insert(siblings.IndexOf(node) + 1, new Node(Int(parts[1]), Convert.FromHexString(parts[2]), node.Parent));
                }

                break;
            case "append":
                foreach (var node in Select(root, parts[0]))
                {
                    node.Children.Add(new Node(Int(parts[1]), Convert.FromHexString(parts[2]), node));
                }

                break;
            default:
                throw new ArgumentException($"unsupported edit {edit}");
        }
    }

    private static List<Node> Select(Node root, string selector)
    {
        var halves = selector.Split('#');
        int id = Int(halves[0]);
        var matches = new List<Node>();
        void Visit(Node node)
        {
            foreach (var child in node.Children)
            {
                if (child.Id == id)
                {
                    matches.Add(child);
                }

                Visit(child);
            }
        }

        Visit(root);
        if (halves.Length > 1 && halves[1] == "*")
        {
            Assert.NotEmpty(matches);
            return matches;
        }

        int which = halves.Length > 1 ? Int(halves[1]) : 0;
        Assert.True(which < matches.Count, $"{selector}: only {matches.Count} found");
        return [matches[which]];
    }

    private static byte[] Write(Node root)
    {
        var output = new List<byte>("UOCF"u8.ToArray());
        void Put(Node node)
        {
            foreach (var child in node.Children)
            {
                if (child.IsSection)
                {
                    output.AddRange(BitConverter.GetBytes((ushort)child.Id));
                    Put(child);
                    output.AddRange(BitConverter.GetBytes((ushort)(child.Id + 0x2000)));
                    continue;
                }

                output.AddRange(BitConverter.GetBytes((ushort)child.Id));
                if (child.Payload.Length >= 0xFFFF)
                {
                    output.AddRange(BitConverter.GetBytes((ushort)0xFFFF));
                    output.AddRange(BitConverter.GetBytes(child.Payload.Length));
                }
                else
                {
                    output.AddRange(BitConverter.GetBytes((ushort)child.Payload.Length));
                }

                output.AddRange(child.Payload);
            }
        }

        Put(root);
        int end = output.Count;
        // The footer: its id and length, then cb, the two checksums and its own offset (docs/format/records/0x0fff-footer.md).
        output.AddRange([0xFF, 0x0F, 10, 0, 10, 0, 0, 0, 0, 0]);
        output.AddRange(BitConverter.GetBytes(end));
        var data = output.ToArray();
        var (sum, rotateXor) = FooterRecord.ComputeChecksums(data, end);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(end + 6), sum);
        BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(end + 8), rotateXor);
        return data;
    }

    private static int Int(string text) => text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
        ? int.Parse(text[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture)
        : int.Parse(text, CultureInfo.InvariantCulture);
}
