using System.Buffers.Binary;
using System.Collections;
using System.Text;

namespace OrgPlusChartReader;

/// <summary>
/// The chart in an OrgPlus 5 document: the objects of its property stream, from the project down to each box's fields
/// (docs/format/property-stream.md). Reading makes two arrays, one of objects and one of properties; the objects and
/// properties it hands out are views of those and of the stream's bytes.
/// </summary>
public sealed class OrgPlus5Project
{
    internal struct Node
    {
        public OrgPlus5Class Class;
        public int Id;
        public int Parent;
        public int FirstProperty;
        public int PropertyCount;
        public int End; // the index after the object's last descendant
    }

    internal struct Entry
    {
        public int Tag;   // key << 4 | type
        public int Value; // a packed integer's value, or the offset of the data
        public int Length;
    }

    internal readonly ReadOnlyMemory<byte> Stream;
    internal readonly Node[] Nodes;
    internal readonly Entry[] Entries;
    private Dictionary<(OrgPlus5Class, int), int>? _byId;

    /// <summary>The number of objects, the project itself included.</summary>
    public int Count { get; }

    /// <summary>
    /// The length of the project in the stream. An "ov5" document may have other bytes after it, which OrgPlus never reads.
    /// </summary>
    public int Length { get; }

    /// <summary>The project, which holds everything else.</summary>
    public OrgPlus5Object Root => new(this, 0);

    /// <summary>Every object in the order of the stream, each before the objects inside it.</summary>
    public OrgPlus5Objects Objects => new(this, 0, Count, all: true);

    /// <summary>Reads a property stream (<see cref="OrgPlus5Document.Body"/>).</summary>
    /// <exception cref="InvalidDataException">The stream is damaged or ends too soon.</exception>
    public OrgPlus5Project(ReadOnlyMemory<byte> stream)
    {
        Stream = stream;
        var nodes = new Node[Math.Max(16, stream.Length / 24)];
        var entries = new Entry[Math.Max(16, stream.Length / 8)];
        int nodeCount = 0, entryCount = 0, current = -1;
        var reader = new Reader(stream.Span);
        do
        {
            int id = reader.Integer(), number = reader.Integer();
            if (id == -1 && number == -1)
            {
                if (current < 0)
                {
                    throw new InvalidDataException("The property stream has no project.");
                }

                nodes[current].End = nodeCount;
                current = nodes[current].Parent;
                continue;
            }

            if (nodeCount == nodes.Length)
            {
                Array.Resize(ref nodes, nodes.Length * 2);
            }

            int first = entryCount;
            for (int tag; (tag = reader.Integer() + 63) != -1; entryCount++)
            {
                if (entryCount == entries.Length)
                {
                    Array.Resize(ref entries, entries.Length * 2);
                }

                entries[entryCount] = reader.Property(tag);
            }

            nodes[nodeCount] = new Node
            {
                Class = (OrgPlus5Class)id, Id = number, Parent = current, FirstProperty = first, PropertyCount = entryCount - first,
            };
            current = nodeCount++;
        }
        while (current >= 0);

        Nodes = nodes;
        Entries = entries;
        Count = nodeCount;
        Length = reader.Position;
    }

    /// <summary>The first object of a class with an id, or null.</summary>
    public OrgPlus5Object? Find(OrgPlus5Class type, int id)
    {
        if (_byId == null)
        {
            var byId = new Dictionary<(OrgPlus5Class, int), int>(Count);
            for (int i = 0; i < Count; i++)
            {
                byId.TryAdd((Nodes[i].Class, Nodes[i].Id), i);
            }

            _byId = byId;
        }

        return _byId.TryGetValue((type, id), out int index) ? new OrgPlus5Object(this, index) : null;
    }

    /// <summary>The person who holds a box's office, or null for a vacant office and for a group, which has none.</summary>
    /// <param name="box">A <see cref="OrgPlus5Class.Position"/> or an <see cref="OrgPlus5Class.Office"/>.</param>
    public OrgPlus5Object? PersonOf(OrgPlus5Object box) =>
        Find(OrgPlus5Class.Office, box.Id)?.Integer(1) is { } person ? Find(OrgPlus5Class.Person, person) : null;

    private ref struct Reader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;

        public int Position { get; private set; }

        /// <summary>A packed integer: one byte for −64 to −1, two for 0 to 0x3FFF, four for anything above.</summary>
        public int Integer()
        {
            int first = Bytes(1)[0];
            return first switch
            {
                >= 0xC0 => -1 - (first & 0x3F),
                >= 0x80 => (first & 0x3F) << 8 | Bytes(1)[0],
                _ => (first << 24 | Bytes(1)[0] << 16 | BinaryPrimitives.ReadUInt16BigEndian(Bytes(2))) + 0x4000,
            };
        }

        public Entry Property(int tag)
        {
            var type = (OrgPlus5PropertyType)(tag & 15);
            if (type == OrgPlus5PropertyType.Integer)
            {
                return new Entry { Tag = tag, Value = Integer() };
            }

            int length = type switch
            {
                OrgPlus5PropertyType.Byte => 1,
                OrgPlus5PropertyType.Int16 => 2,
                OrgPlus5PropertyType.Int32 => 4,
                OrgPlus5PropertyType.Int64 or OrgPlus5PropertyType.Double => 8,
                > OrgPlus5PropertyType.NarrowString => 0,
                _ => Integer() + 64,
            };
            int start = Position;
            Bytes(length);
            return new Entry { Tag = tag, Value = start, Length = length };
        }

        private ReadOnlySpan<byte> Bytes(int count)
        {
            if ((uint)count > (uint)(_data.Length - Position))
            {
                throw new InvalidDataException($"The property stream ends inside a value at 0x{Position:X}.");
            }

            Position += count;
            return _data.Slice(Position - count, count);
        }
    }
}

/// <summary>An object of an OrgPlus 5 project: its class, its id, its properties and the objects inside it.</summary>
public readonly struct OrgPlus5Object : IEquatable<OrgPlus5Object>
{
    private readonly OrgPlus5Project _project;
    private readonly int _index;

    internal OrgPlus5Object(OrgPlus5Project project, int index)
    {
        _project = project;
        _index = index;
    }

    private ref OrgPlus5Project.Node Node => ref _project.Nodes[_index];

    /// <summary>What kind of object it is. A positive number is one of the program's own settings.</summary>
    public OrgPlus5Class Class => Node.Class;

    /// <summary>
    /// The id other objects of the project refer to it by. A box, its office and its record share one; a field's value
    /// has the id of its field.
    /// </summary>
    public int Id => Node.Id;

    /// <summary>The object it is inside, or null for the project.</summary>
    public OrgPlus5Object? Parent => Node.Parent < 0 ? null : new OrgPlus5Object(_project, Node.Parent);

    /// <summary>Its properties, in the order of the stream.</summary>
    public OrgPlus5Properties Properties => new(_project, Node.Class, Node.FirstProperty, Node.PropertyCount);

    /// <summary>The objects directly inside it.</summary>
    public OrgPlus5Objects Children => new(_project, _index + 1, Node.End, all: false);

    /// <summary>
    /// The first property with a key, or null. Key 0 can occur twice, as a name and as a unique id;
    /// <see cref="Name"/> and <see cref="UniqueId"/> tell them apart.
    /// </summary>
    public OrgPlus5Property? Property(int key)
    {
        foreach (var property in Properties)
        {
            if (property.Key == key)
            {
                return property;
            }
        }

        return null;
    }

    /// <summary>The name of a named object such as a field, a chart or a report (key 0), or null.</summary>
    public string? Name
    {
        get
        {
            foreach (var property in Properties)
            {
                if (property.Key == 0 && property.IsText)
                {
                    return property.Text;
                }
            }

            return null;
        }
    }

    /// <summary>The number that is this object's alone in the whole project (key 0), for the objects that have one.</summary>
    public int? UniqueId
    {
        get
        {
            foreach (var property in Properties)
            {
                if (property.Key == 0 && property.Type == OrgPlus5PropertyType.Integer)
                {
                    return property.Int32;
                }
            }

            return null;
        }
    }

    /// <summary>A whole-number property, often the id of another object, or null when the object hasn't got it.</summary>
    public int? Integer(int key) => Property(key)?.Int32;

    /// <summary>A text property, or null when the object hasn't got it.</summary>
    public string? Text(int key) => Property(key)?.Text;

    /// <summary>
    /// The value a person or a box has for a field: the <see cref="OrgPlus5Class.FieldValue"/> inside it with the field's
    /// id, or null when the field is empty.
    /// </summary>
    public OrgPlus5Object? Field(int fieldId)
    {
        foreach (var child in Children)
        {
            if (child.Class == OrgPlus5Class.FieldValue && child.Id == fieldId)
            {
                return child;
            }
        }

        return null;
    }

    /// <inheritdoc/>
    public bool Equals(OrgPlus5Object other) => ReferenceEquals(_project, other._project) && _index == other._index;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is OrgPlus5Object other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => _index;

    /// <inheritdoc/>
    public override string ToString() => $"{Class} {Id}";
}

/// <summary>One property of an <see cref="OrgPlus5Object"/>: a key, a type and a value.</summary>
public readonly struct OrgPlus5Property
{
    private readonly OrgPlus5Project _project;
    private readonly OrgPlus5Class _class;
    private readonly int _index;

    internal OrgPlus5Property(OrgPlus5Project project, OrgPlus5Class type, int index)
    {
        _project = project;
        _class = type;
        _index = index;
    }

    private ref OrgPlus5Project.Entry Entry => ref _project.Entries[_index];

    /// <summary>The property's number, whose meaning depends on the object's class.</summary>
    public int Key => Entry.Tag >> 4;

    /// <summary>How the value is stored.</summary>
    public OrgPlus5PropertyType Type => (OrgPlus5PropertyType)(Entry.Tag & 15);

    /// <summary>What the property is, or null for one whose meaning isn't known.</summary>
    public string? Name => Key == 0 && Type == OrgPlus5PropertyType.Integer ? "UniqueId" : OrgPlus5Names.Of(_class, Key);

    /// <summary>The value's bytes, little-endian; empty for a packed integer, which <see cref="Int32"/> gives.</summary>
    public ReadOnlySpan<byte> Data => _project.Stream.Span.Slice(Type == OrgPlus5PropertyType.Integer ? 0 : Entry.Value, Entry.Length);

    /// <summary>Whether the value is text, of either type.</summary>
    public bool IsText => Type is OrgPlus5PropertyType.String or OrgPlus5PropertyType.NarrowString;

    /// <summary>The value of a whole-number property of any size up to 32 bits, or null for another type.</summary>
    public int? Int32 => Type switch
    {
        OrgPlus5PropertyType.Integer => Entry.Value,
        OrgPlus5PropertyType.Byte => Data[0],
        OrgPlus5PropertyType.Int16 => BinaryPrimitives.ReadInt16LittleEndian(Data),
        OrgPlus5PropertyType.Int32 => BinaryPrimitives.ReadInt32LittleEndian(Data),
        _ => null,
    };

    /// <summary>The value of a 64-bit property, an amount of money in ten-thousandths, or null for another type.</summary>
    public decimal? Money => Type == OrgPlus5PropertyType.Int64 ? decimal.FromOACurrency(BinaryPrimitives.ReadInt64LittleEndian(Data)) : null;

    /// <summary>The value of a floating-point property, or null for another type.</summary>
    public double? Double => Type == OrgPlus5PropertyType.Double ? BinaryPrimitives.ReadDoubleLittleEndian(Data) : null;

    /// <summary>The values of a property that holds several floating-point numbers; empty for another type.</summary>
    public double[] Doubles
    {
        get
        {
            if (Type != OrgPlus5PropertyType.Doubles)
            {
                return [];
            }

            var values = new double[Data.Length / 8];
            for (int i = 0; i < values.Length; i++)
            {
                values[i] = BinaryPrimitives.ReadDoubleLittleEndian(Data[(i * 8)..]);
            }

            return values;
        }
    }

    /// <summary>The value of a text property, or null for another type.</summary>
    public string? Text => Type switch
    {
        // Stored one byte to a character when every character is below U+0100.
        OrgPlus5PropertyType.NarrowString => Encoding.Latin1.GetString(Data),
        OrgPlus5PropertyType.String => Encoding.Unicode.GetString(Data),
        _ => null,
    };
}

/// <summary>How an <see cref="OrgPlus5Property"/> is stored.</summary>
public enum OrgPlus5PropertyType
{
    /// <summary>One byte.</summary>
    Byte = 0,

    /// <summary>Any number of bytes.</summary>
    Bytes = 1,

    /// <summary>A 16-bit number.</summary>
    Int16 = 2,

    /// <summary>Text, two bytes to a character.</summary>
    String = 3,

    /// <summary>A 32-bit number.</summary>
    Int32 = 4,

    /// <summary>Several 32-bit numbers.</summary>
    Int32s = 5,

    /// <summary>A 64-bit number: money, in ten-thousandths.</summary>
    Int64 = 6,

    /// <summary>Several 64-bit numbers.</summary>
    Int64s = 7,

    /// <summary>A 64-bit floating-point number.</summary>
    Double = 8,

    /// <summary>Several 64-bit floating-point numbers.</summary>
    Doubles = 9,

    /// <summary>A packed whole number, usually the id of another object.</summary>
    Integer = 10,

    /// <summary>Text whose characters are all below U+0100, one byte to a character.</summary>
    NarrowString = 11,

    /// <summary>No value.</summary>
    Empty = 12,
}

/// <summary>Objects of an <see cref="OrgPlus5Project"/>, walked without allocating.</summary>
public readonly struct OrgPlus5Objects : IEnumerable<OrgPlus5Object>
{
    private readonly OrgPlus5Project _project;
    private readonly int _start;
    private readonly int _end;
    private readonly bool _all;

    internal OrgPlus5Objects(OrgPlus5Project project, int start, int end, bool all)
    {
        _project = project;
        _start = start;
        _end = end;
        _all = all;
    }

    /// <summary>Walks the objects.</summary>
    public Enumerator GetEnumerator() => new(_project, _start, _end, _all);

    IEnumerator<OrgPlus5Object> IEnumerable<OrgPlus5Object>.GetEnumerator() => GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>The walk over the objects.</summary>
    public struct Enumerator : IEnumerator<OrgPlus5Object>
    {
        private readonly OrgPlus5Project _project;
        private readonly int _end;
        private readonly bool _all;
        private int _next;
        private int _current;

        internal Enumerator(OrgPlus5Project project, int start, int end, bool all)
        {
            _project = project;
            _next = start;
            _end = end;
            _all = all;
        }

        /// <inheritdoc/>
        public readonly OrgPlus5Object Current => new(_project, _current);

        readonly object IEnumerator.Current => Current;

        /// <inheritdoc/>
        public bool MoveNext()
        {
            if (_next >= _end)
            {
                return false;
            }

            _current = _next;
            _next = _all ? _next + 1 : _project.Nodes[_next].End;
            return true;
        }

        /// <inheritdoc/>
        public void Reset() => throw new NotSupportedException();

        /// <inheritdoc/>
        public readonly void Dispose()
        {
        }
    }
}

/// <summary>The properties of an <see cref="OrgPlus5Object"/>, walked without allocating.</summary>
public readonly struct OrgPlus5Properties : IReadOnlyList<OrgPlus5Property>
{
    private readonly OrgPlus5Project _project;
    private readonly OrgPlus5Class _class;
    private readonly int _first;

    internal OrgPlus5Properties(OrgPlus5Project project, OrgPlus5Class type, int first, int count)
    {
        _project = project;
        _class = type;
        _first = first;
        Count = count;
    }

    /// <inheritdoc/>
    public int Count { get; }

    /// <inheritdoc/>
    public OrgPlus5Property this[int index] => (uint)index < (uint)Count
        ? new OrgPlus5Property(_project, _class, _first + index)
        : throw new ArgumentOutOfRangeException(nameof(index));

    /// <summary>Walks the properties.</summary>
    public Enumerator GetEnumerator() => new(this);

    IEnumerator<OrgPlus5Property> IEnumerable<OrgPlus5Property>.GetEnumerator() => GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>The walk over the properties.</summary>
    public struct Enumerator : IEnumerator<OrgPlus5Property>
    {
        private readonly OrgPlus5Properties _properties;
        private int _index;

        internal Enumerator(OrgPlus5Properties properties)
        {
            _properties = properties;
            _index = -1;
        }

        /// <inheritdoc/>
        public readonly OrgPlus5Property Current => _properties[_index];

        readonly object IEnumerator.Current => Current;

        /// <inheritdoc/>
        public bool MoveNext() => ++_index < _properties.Count;

        /// <inheritdoc/>
        public void Reset() => _index = -1;

        /// <inheritdoc/>
        public readonly void Dispose()
        {
        }
    }
}
