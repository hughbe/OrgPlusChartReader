using System.Buffers.Binary;
using System.Text;

namespace OrgPlusChartReader.Embedding;

/// <summary>
/// A read-only OLE compound file ([MS-CFB]): the structured storage Word, Excel and PowerPoint documents, and every
/// embedded object's own storage, are kept in (docs/format/embedding.md). It reads the header, the sector tables and
/// the directory once, and a stream's bytes only when asked for them.
/// </summary>
internal sealed class CompoundFile
{
    private static readonly byte[] Signature = { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 };
    private const uint EndOfChain = 0xFFFFFFFE, NoStream = 0xFFFFFFFF;
    private const int DirectoryEntrySize = 128;

    private readonly byte[] _data;
    private readonly int _sectorSize, _miniSectorSize, _miniCutoff;
    private readonly uint[] _fat, _miniFat;
    private readonly Entry[] _entries;
    private byte[]? _miniStream;

    private CompoundFile(byte[] data)
    {
        _data = data;
        if (data.Length < 512)
        {
            throw new InvalidDataException("A compound file is at least 512 bytes.");
        }

        int sectorShift = U16(0x1E), miniShift = U16(0x20);
        if (sectorShift is not (9 or 12) || miniShift != 6)
        {
            throw new InvalidDataException($"Unexpected compound file sector sizes ({sectorShift}, {miniShift}).");
        }

        _sectorSize = 1 << sectorShift;
        _miniSectorSize = 1 << miniShift;
        _miniCutoff = (int)U32(0x38);

        // The FAT's sectors: 109 listed in the header, the rest in the DIFAT chain.
        int fatSectors = (int)U32(0x2C);
        var fatList = new List<uint>(Math.Min(fatSectors, 1 << 16));
        for (int i = 0; i < 109 && fatList.Count < fatSectors; i++)
        {
            fatList.Add(U32(0x4C + 4 * i));
        }

        uint difat = U32(0x44);
        for (int guard = 0; fatList.Count < fatSectors && difat < EndOfChain - 3 && guard < 1 << 20; guard++)
        {
            int at = Offset(difat);
            int perSector = _sectorSize / 4 - 1;
            for (int i = 0; i < perSector && fatList.Count < fatSectors; i++)
            {
                fatList.Add(U32(at + 4 * i));
            }

            difat = U32(at + 4 * perSector);
        }

        _fat = new uint[fatList.Count * (_sectorSize / 4)];
        for (int s = 0; s < fatList.Count; s++)
        {
            int at = Offset(fatList[s]);
            for (int i = 0; i < _sectorSize / 4; i++)
            {
                _fat[s * (_sectorSize / 4) + i] = U32(at + 4 * i);
            }
        }

        byte[] miniFat = ReadChain(U32(0x3C), -1);
        _miniFat = new uint[miniFat.Length / 4];
        for (int i = 0; i < _miniFat.Length; i++)
        {
            _miniFat[i] = BinaryPrimitives.ReadUInt32LittleEndian(miniFat.AsSpan(4 * i));
        }

        byte[] directory = ReadChain(U32(0x30), -1);
        _entries = new Entry[directory.Length / DirectoryEntrySize];
        for (int i = 0; i < _entries.Length; i++)
        {
            _entries[i] = new Entry(directory.AsSpan(i * DirectoryEntrySize, DirectoryEntrySize));
        }

        if (_entries.Length == 0 || _entries[0].Type != EntryType.Root)
        {
            throw new InvalidDataException("A compound file's first directory entry is its root storage.");
        }
    }

    /// <summary>Whether the data starts with a compound file's signature.</summary>
    public static bool IsCompoundFile(ReadOnlySpan<byte> data) => data.Length >= 8 && data.Slice(0, 8).SequenceEqual(Signature);

    /// <summary>Reads a compound file's tables and directory.</summary>
    /// <exception cref="InvalidDataException">The data isn't a well-formed compound file.</exception>
    public static CompoundFile Open(byte[] data)
    {
        if (!IsCompoundFile(data))
        {
            throw new InvalidDataException("The data doesn't start with a compound file's signature.");
        }

        try
        {
            return new CompoundFile(data);
        }
        catch (ArgumentOutOfRangeException e)
        {
            throw new InvalidDataException("The compound file refers past its end.", e);
        }
        catch (IndexOutOfRangeException e)
        {
            throw new InvalidDataException("The compound file refers past its end.", e);
        }
    }

    /// <summary>The root storage's directory entry number.</summary>
    public const int Root = 0;

    public string NameOf(int entry) => _entries[entry].Name;

    public EntryType TypeOf(int entry) => _entries[entry].Type;

    /// <summary>A storage's class id, as <see cref="Guid"/> reads its 16 bytes.</summary>
    public Guid ClassOf(int entry) => _entries[entry].Class;

    /// <summary>The entries directly in a storage, in the order [MS-CFB] sorts siblings.</summary>
    public List<int> ChildrenOf(int storage)
    {
        var children = new List<int>();
        var pending = new Stack<int>();
        var seen = new HashSet<int>();
        uint top = _entries[storage].Child;
        if (top != NoStream)
        {
            pending.Push((int)top);
        }

        while (pending.Count > 0)
        {
            int e = pending.Pop();
            if (e < 0 || e >= _entries.Length || !seen.Add(e))
            {
                continue; // a malformed tree: an entry out of range or met twice
            }

            children.Add(e);
            if (_entries[e].Left != NoStream)
            {
                pending.Push((int)_entries[e].Left);
            }

            if (_entries[e].Right != NoStream)
            {
                pending.Push((int)_entries[e].Right);
            }
        }

        // [MS-CFB]'s order for siblings: shorter names first, then by upper-case code unit.
        children.Sort((a, b) =>
        {
            string x = _entries[a].Name, y = _entries[b].Name;
            return x.Length != y.Length ? x.Length - y.Length : string.CompareOrdinal(x.ToUpperInvariant(), y.ToUpperInvariant());
        });
        return children;
    }

    /// <summary>The entry named <paramref name="name"/> in a storage (compared ignoring case, as storages do), or −1.</summary>
    public int Find(int storage, string name)
    {
        foreach (int e in ChildrenOf(storage))
        {
            if (string.Equals(_entries[e].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return e;
            }
        }

        return -1;
    }

    /// <summary>A stream's bytes.</summary>
    /// <exception cref="InvalidDataException">Its chain runs past the file or loops.</exception>
    public byte[] Read(int stream)
    {
        var entry = _entries[stream];
        if (entry.Type != EntryType.Stream)
        {
            throw new ArgumentException("Not a stream.", nameof(stream));
        }

        long size = entry.Size;
        if (size > _data.Length)
        {
            throw new InvalidDataException($"Stream '{entry.Name}' is larger than the file.");
        }

        if (size < _miniCutoff)
        {
            _miniStream ??= ReadChain(_entries[Root].Start, _entries[Root].Size);
            var bytes = new byte[size];
            uint sector = entry.Start;
            for (int done = 0, guard = 0; done < size; guard++)
            {
                long at = (long)sector * _miniSectorSize;
                if (sector >= _miniFat.Length || at + _miniSectorSize > _miniStream.Length || guard > _miniFat.Length)
                {
                    throw new InvalidDataException($"Stream '{entry.Name}' runs off the mini stream.");
                }

                int n = (int)Math.Min(_miniSectorSize, size - done);
                Buffer.BlockCopy(_miniStream, (int)at, bytes, done, n);
                done += n;
                sector = _miniFat[sector];
            }

            return bytes;
        }

        return ReadChain(entry.Start, size);
    }

    // A chain's bytes: `size` of them, or every sector's when it is −1 (the directory, the mini FAT).
    private byte[] ReadChain(uint start, long size)
    {
        if (size < 0)
        {
            int sectors = 0;
            for (uint s = start; s < EndOfChain - 3; s = _fat[s], sectors++)
            {
                if (s >= _fat.Length || sectors > _fat.Length)
                {
                    throw new InvalidDataException("A sector chain runs off the file's table or loops.");
                }
            }

            size = (long)sectors * _sectorSize;
        }

        var bytes = new byte[size];
        uint sector = start;
        int done = 0;
        for (int guard = 0; done < size; guard++)
        {
            if (sector >= _fat.Length || guard > _fat.Length)
            {
                throw new InvalidDataException("A stream's chain ends before its size, runs off the file's table or loops.");
            }

            int at = Offset(sector);
            int n = (int)Math.Min(_sectorSize, size - done);
            if (at + n > _data.Length)
            {
                throw new InvalidDataException("A sector chain runs past the file's end.");
            }

            Buffer.BlockCopy(_data, at, bytes, done, n);
            done += n;
            sector = _fat[sector];
        }

        return bytes;
    }

    private int Offset(uint sector) => checked((int)((sector + 1L) * _sectorSize));

    private int U16(int at) => BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(at));

    private uint U32(int at) => BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(at));

    public enum EntryType : byte
    {
        Unused = 0,
        Storage = 1,
        Stream = 2,
        Root = 5,
    }

    private readonly struct Entry
    {
        public Entry(ReadOnlySpan<byte> raw)
        {
            int nameBytes = Math.Min((int)BinaryPrimitives.ReadUInt16LittleEndian(raw.Slice(64)), 64);
            Name = Encoding.Unicode.GetString(raw.Slice(0, Math.Max(0, nameBytes - 2)).ToArray());
            Type = (EntryType)raw[66];
            Left = BinaryPrimitives.ReadUInt32LittleEndian(raw.Slice(68));
            Right = BinaryPrimitives.ReadUInt32LittleEndian(raw.Slice(72));
            Child = BinaryPrimitives.ReadUInt32LittleEndian(raw.Slice(76));
            Class = new Guid(raw.Slice(80, 16).ToArray());
            Start = BinaryPrimitives.ReadUInt32LittleEndian(raw.Slice(116));
            Size = BinaryPrimitives.ReadUInt32LittleEndian(raw.Slice(120)); // version 3 files leave the high half undefined
        }

        public string Name { get; }

        public EntryType Type { get; }

        public uint Left { get; }

        public uint Right { get; }

        public uint Child { get; }

        public Guid Class { get; }

        public uint Start { get; }

        public long Size { get; }
    }
}
