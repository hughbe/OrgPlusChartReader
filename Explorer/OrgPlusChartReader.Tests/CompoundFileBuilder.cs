using System.Buffers.Binary;
using System.Text;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Writes small OLE compound files ([MS-CFB], version 3) for the embedding tests: streams under 4096 bytes in the mini
/// stream, the rest in ordinary sectors, siblings chained to the right. Only what the tests need, and written
/// independently of the library's reader.
/// </summary>
internal sealed class CompoundFileBuilder
{
    private const int Sector = 512, MiniSector = 64, Cutoff = 4096;
    private const uint Free = 0xFFFFFFFF, End = 0xFFFFFFFE, FatSect = 0xFFFFFFFD, NoStream = 0xFFFFFFFF;

    public sealed class Node
    {
        public Node(string name, byte[]? data = null, Guid clsid = default, params Node[] children)
        {
            Name = name;
            Data = data;
            Class = clsid;
            Children = children;
        }

        public string Name { get; }

        public byte[]? Data { get; }

        public Guid Class { get; }

        public Node[] Children { get; }

        public bool IsStream => Data != null;
    }

    public static Node Stream(string name, byte[] data) => new(name, data);

    public static Node Storage(string name, Guid clsid, params Node[] children) => new(name, null, clsid, children);

    /// <summary>A compound file whose root storage has class <paramref name="clsid"/> and holds <paramref name="children"/>.</summary>
    public static byte[] Build(Guid clsid, params Node[] children)
    {
        var entries = new List<(Node Node, int Type)> { (new Node("Root Entry", null, clsid, children), 5) };
        var childOf = new List<uint> { NoStream };
        var rightOf = new List<uint> { NoStream };
        Add(entries, childOf, rightOf, 0);

        // The mini stream: every small stream, each in whole mini sectors.
        var mini = new MemoryStream();
        var miniFat = new List<uint>();
        var start = new uint[entries.Count];
        var big = new List<(int Entry, byte[] Data)>();
        for (int e = 1; e < entries.Count; e++)
        {
            var data = entries[e].Node.Data;
            if (data == null)
            {
                continue;
            }

            if (data.Length >= Cutoff)
            {
                big.Add((e, data));
                continue;
            }

            int sectors = (data.Length + MiniSector - 1) / MiniSector;
            start[e] = sectors == 0 ? End : (uint)miniFat.Count;
            for (int i = 0; i < sectors; i++)
            {
                miniFat.Add(i == sectors - 1 ? End : (uint)(miniFat.Count + 1));
            }

            mini.Write(data, 0, data.Length);
            mini.Write(new byte[sectors * MiniSector - data.Length], 0, sectors * MiniSector - data.Length);
        }

        // Lay out the sectors: the FAT, the directory, the mini FAT, the mini stream, then the big streams.
        var sectorsOf = new List<byte[]>();
        int dirSectors = (entries.Count * 128 + Sector - 1) / Sector;
        byte[] miniFatBytes = Pad(U32s(miniFat), Sector);
        byte[] miniBytes = Pad(mini.ToArray(), Sector);
        int dataSectors = dirSectors + miniFatBytes.Length / Sector + miniBytes.Length / Sector + big.Sum(b => (b.Data.Length + Sector - 1) / Sector);
        int fatSectors = 1;
        while (fatSectors * (Sector / 4) < fatSectors + dataSectors)
        {
            fatSectors++;
        }

        var fat = new List<uint>();
        for (int i = 0; i < fatSectors; i++)
        {
            fat.Add(FatSect);
        }

        uint Chain(int sectors)
        {
            if (sectors == 0)
            {
                return End;
            }

            uint first = (uint)fat.Count;
            for (int i = 0; i < sectors; i++)
            {
                fat.Add(i == sectors - 1 ? End : (uint)(fat.Count + 1));
            }

            return first;
        }

        uint dirStart = Chain(dirSectors);
        uint miniFatStart = Chain(miniFatBytes.Length / Sector);
        uint miniStart = Chain(miniBytes.Length / Sector);
        foreach (var (e, data) in big)
        {
            start[e] = Chain((data.Length + Sector - 1) / Sector);
        }

        start[0] = mini.Length == 0 ? End : miniStart;
        while (fat.Count % (Sector / 4) != 0)
        {
            fat.Add(Free);
        }

        var directory = new byte[dirSectors * Sector];
        for (int e = 0; e < entries.Count; e++)
        {
            var span = directory.AsSpan(e * 128, 128);
            var (node, type) = entries[e];
            byte[] name = Encoding.Unicode.GetBytes(node.Name + "\0");
            name.CopyTo(span);
            BinaryPrimitives.WriteUInt16LittleEndian(span.Slice(64), (ushort)name.Length);
            span[66] = (byte)type;
            span[67] = 1; // black
            BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(68), NoStream);
            BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(72), rightOf[e]);
            BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(76), childOf[e]);
            node.Class.ToByteArray().CopyTo(span.Slice(80));
            BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(116), node.IsStream || e == 0 ? start[e] : 0);
            BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(120), (uint)(e == 0 ? mini.Length : node.Data?.Length ?? 0));
        }

        for (int e = entries.Count; e < dirSectors * Sector / 128; e++)
        {
            // unused entries: empty, with no siblings or child
            var span = directory.AsSpan(e * 128, 128);
            BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(68), NoStream);
            BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(72), NoStream);
            BinaryPrimitives.WriteUInt32LittleEndian(span.Slice(76), NoStream);
        }

        var header = new byte[Sector];
        new byte[] { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 }.CopyTo(header, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(0x18), 0x3E);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(0x1A), 3);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(0x1C), 0xFFFE);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(0x1E), 9);
        BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(0x20), 6);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x2C), (uint)fatSectors);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x30), dirStart);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x38), Cutoff);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x3C), miniFatStart);
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x40), (uint)(miniFatBytes.Length / Sector));
        BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x44), End);
        for (int i = 0; i < 109; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(header.AsSpan(0x4C + 4 * i), i < fatSectors ? (uint)i : Free);
        }

        var file = new MemoryStream();
        file.Write(header, 0, header.Length);
        byte[] fatBytes = U32s(fat);
        file.Write(fatBytes, 0, fatSectors * Sector);
        file.Write(directory, 0, directory.Length);
        file.Write(miniFatBytes, 0, miniFatBytes.Length);
        file.Write(miniBytes, 0, miniBytes.Length);
        foreach (var (_, data) in big)
        {
            byte[] padded = Pad(data, Sector);
            file.Write(padded, 0, padded.Length);
        }

        return file.ToArray();
    }

    private static void Add(List<(Node Node, int Type)> entries, List<uint> childOf, List<uint> rightOf, int parent)
    {
        uint previous = NoStream;
        foreach (var child in entries[parent].Node.Children)
        {
            int e = entries.Count;
            entries.Add((child, child.IsStream ? 2 : 1));
            childOf.Add(NoStream);
            rightOf.Add(NoStream);
            if (previous == NoStream)
            {
                childOf[parent] = (uint)e;
            }
            else
            {
                rightOf[(int)previous] = (uint)e;
            }

            previous = (uint)e;
            if (!child.IsStream)
            {
                Add(entries, childOf, rightOf, e);
            }
        }
    }

    private static byte[] U32s(List<uint> values)
    {
        var bytes = new byte[values.Count * 4];
        for (int i = 0; i < values.Count; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4 * i), values[i]);
        }

        return bytes;
    }

    private static byte[] Pad(byte[] data, int size)
    {
        var padded = new byte[(data.Length + size - 1) / size * size];
        data.CopyTo(padded, 0);
        return padded;
    }
}
