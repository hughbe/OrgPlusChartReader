using System.Diagnostics.CodeAnalysis;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace OrgPlusChartReader.Rendering.Layout;

/// <summary>
/// A collection of text objects as the program keeps one in a block of memory (<c>0x4D96E6</c>, <c>0x4D9D6A</c>):
/// a header of 0x30 bytes with the block's size at <c>+0x10</c>, then 31 slots' offsets at <c>+0x30</c>, -1 for an
/// empty slot, each from <c>+0xAC</c>, where the objects follow. A box's texts by field index, the document's fields
/// and the title's parts are each one. An object is stored in place of the slot's last, the objects after it moved
/// to make room, or else after the last object.
/// </summary>
[Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
public sealed class TextCollection
{
    /// <summary>How many objects a collection has room for.</summary>
    public const int Slots = 31;

    /// <summary>The largest a collection's block may be, 30,000 bytes: the program refuses a store that would make it
    /// larger (<c>0x4D9D6A</c>), and the slot keeps what it had.</summary>
    public const int Limit = 30000;

    private const int SizeAt = 0x10, OffsetsAt = 0x30, ObjectsAt = 0xAC;

    // A collection with no objects shares this block until its first store, which makes it a block of its own.
    private static readonly byte[] s_empty = NewBlock(ObjectsAt);

    private byte[] _bytes;

    /// <summary>An empty collection.</summary>
    public TextCollection() => _bytes = s_empty;

    /// <summary>An empty collection in <paramref name="block"/>, which it uses until it needs more room: a block
    /// rented for building collections in.</summary>
    internal TextCollection(byte[] block)
    {
        if (block.Length < ObjectsAt)
            throw new ArgumentException("The block is smaller than a collection's header.", nameof(block));
        _bytes = block;
        Init(block);
    }

    /// <summary>Empties the collection, keeping its block for the objects stored next: a layout that takes over another
    /// layout's collections starts each from empty.</summary>
    internal void Clear()
    {
        if (!ReferenceEquals(_bytes, s_empty))
            Init(_bytes);
    }

    /// <summary>The block's size: its header and offsets, and the objects after them.</summary>
    public int Size => I(SizeAt);

    /// <summary>The block as the program keeps it.</summary>
    public ReadOnlySpan<byte> Bytes => _bytes.AsSpan(0, Size);

    /// <summary>The object in a slot, or null when the slot is empty or past the 31.</summary>
    public TextObject? this[int slot] => Has(slot) ? new TextObject(this, slot) : null;

    /// <summary>Whether a slot has an object.</summary>
    public bool Has(int slot) => (uint)slot < Slots && Offset(slot) >= 0;

    /// <summary>The block's size once an object of <paramref name="size"/> bytes is stored in <paramref name="slot"/>.</summary>
    public int SizeWith(int slot, int size) => Size - (Has(slot) ? Extent(slot) : 0) + size;

    /// <summary>Whether the program would store an object of <paramref name="size"/> bytes in <paramref name="slot"/>:
    /// whether the block stays within <see cref="Limit"/>.</summary>
    public bool Fits(int slot, int size) => SizeWith(slot, size) <= Limit;

    /// <summary>Stores a copy of <paramref name="bytes"/> in a slot (<c>0x4D9D6A</c>), and gives the object there.</summary>
    public TextObject Store(int slot, ReadOnlySpan<byte> bytes)
    {
        if (bytes.Overlaps(_bytes))
            bytes = bytes.ToArray();
        bytes.CopyTo(Reserve(slot, bytes.Length, Fill.None));
        return new TextObject(this, slot);
    }

    /// <summary>Makes a slot's object <paramref name="size"/> bytes long, cleared, as a store of that size would, and
    /// gives its bytes to write.</summary>
    public Span<byte> Reserve(int slot, int size) => Reserve(slot, size, Fill.Clear);

    /// <summary>Gives a slot room for <paramref name="size"/> bytes as <see cref="Reserve(int, int)"/> does, without
    /// clearing them, for a caller that writes every byte.</summary>
    internal Span<byte> Overwrite(int slot, int size) => Reserve(slot, size, Fill.None);

    /// <summary>Copies every object of <paramref name="other"/> into this collection, as its block holds them.</summary>
    public void CopyFrom(TextCollection other)
    {
        int size = other.Size;
        if (_bytes.Length < size || ReferenceEquals(_bytes, s_empty))
            _bytes = new byte[size];
        other._bytes.AsSpan(0, size).CopyTo(_bytes);
    }

    /// <summary>A slot's object given room for <paramref name="size"/> bytes, the bytes it had kept and the rest
    /// cleared.</summary>
    internal void Resize(int slot, int size) => Reserve(slot, size, Fill.Keep);

    internal byte[] Raw => _bytes;

    /// <summary>Where a slot's object starts in the block.</summary>
    internal int At(int slot) => ObjectsAt + Offset(slot);

    /// <summary>
    /// A field of a slot's header, read without bounds checks: the measure reads these constantly. It is safe because
    /// a <see cref="TextObject"/> exists only for a slot with an object, whose offset this collection keeps, and
    /// every object has its whole header (<see cref="Reserve(int, int, Fill)"/> refuses a smaller one).
    /// </summary>
    internal ref int HeaderField(int slot, int at)
    {
        Debug.Assert((uint)slot < Slots && Offset(slot) >= 0 && (uint)at <= TextObject.Header - 4);
        ref byte block = ref MemoryMarshal.GetArrayDataReference(_bytes);
        int offset = Unsafe.ReadUnaligned<int>(ref Unsafe.Add(ref block, OffsetsAt + 4 * slot));
        return ref Unsafe.As<byte, int>(ref Unsafe.Add(ref block, ObjectsAt + offset + at));
    }

    /// <summary>The bytes the block gives a slot's object: up to the next object, or the block's end.</summary>
    internal Span<byte> ObjectBytes(int slot) => _bytes.AsSpan(At(slot), Extent(slot));

    private int Offset(int slot) => Offsets[slot];

    /// <summary>The slots' offsets, as the block holds them (little-endian, as is every machine .NET runs on here).</summary>
    private Span<int> Offsets => MemoryMarshal.Cast<byte, int>(_bytes.AsSpan(OffsetsAt, 4 * Slots));

    private int Extent(int slot)
    {
        // The nearest offset past this one, or the block's end. Counted from one past it and unsigned, an empty slot
        // (-1) and every object at or before it come out larger than any distance in the block, so the loop needs no
        // branch.
        var offsets = Offsets;
        int at = offsets[slot];
        uint nearest = (uint)(Size - ObjectsAt - at - 1);
        foreach (int other in offsets)
            nearest = Math.Min(nearest, (uint)(other - at - 1));
        return (int)nearest + 1;
    }

    /// <summary>What a slot's bytes hold once it is given room: cleared, its object's bytes kept and the rest cleared,
    /// or whatever they held, for a caller that writes every byte.</summary>
    private enum Fill { Clear, Keep, None }

    private Span<byte> Reserve(int slot, int size, Fill fill)
    {
        if ((uint)slot >= Slots)
            throw new ArgumentOutOfRangeException(nameof(slot));
        if (size < TextObject.Header)
            throw new ArgumentOutOfRangeException(nameof(size), "A text object is at least its header, 0x50 bytes.");
        int block = Size;
        int at, old;
        if ((at = Offset(slot)) >= 0)
        {
            old = Extent(slot);
        }
        else
        {
            at = block - ObjectsAt;
            old = 0;
        }

        int end = at + old, delta = size - old;
        if (block + delta > _bytes.Length || ReferenceEquals(_bytes, s_empty))
        {
            var grown = new byte[block + Math.Max(delta, 0)];
            _bytes.AsSpan(0, block).CopyTo(grown);
            _bytes = grown;
        }

        if (delta != 0)
        {
            // The objects after this one move by the difference, and so do their offsets.
            int tail = block - ObjectsAt - end;
            if (tail > 0)
                _bytes.AsSpan(ObjectsAt + end, tail).CopyTo(_bytes.AsSpan(ObjectsAt + end + delta));
            foreach (ref int other in Offsets)
            {
                if (other > at)
                    other += delta;
            }
            W(SizeAt, block + delta);
        }

        Offsets[slot] = at;
        var bytes = _bytes.AsSpan(ObjectsAt + at, size);
        if (fill == Fill.Keep)
            bytes[Math.Min(old, size)..].Clear();
        else if (fill == Fill.Clear)
            bytes.Clear();
        return bytes;
    }

    private int I(int at) => BinaryPrimitives.ReadInt32LittleEndian(_bytes.AsSpan(at));

    private void W(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(_bytes.AsSpan(at), value);

    private static byte[] NewBlock(int capacity)
    {
        var block = new byte[capacity];
        Init(block);
        return block;
    }

    private static void Init(byte[] block)
    {
        block.AsSpan(0, ObjectsAt).Clear();
        BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(SizeAt), ObjectsAt);
        for (int j = 0; j < Slots; j++)
            BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(OffsetsAt + 4 * j), -1);
    }
}
