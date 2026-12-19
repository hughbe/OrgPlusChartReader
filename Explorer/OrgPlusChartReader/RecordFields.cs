namespace OrgPlusChartReader;

// The attributes a record class puts on a partial property to make it a field of its payload. The generator
// (Explorer/OrgPlusChartReader.Generators) writes the property: it reads and writes the bytes at the offset, stored as
// the attribute says. A property of a different type is converted: an enum or a signed number is cast, and a bool is
// true when the stored value is nonzero, or with TrueWhen, when it is that value.

/// <summary>A field stored as one byte.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class U8Attribute(int offset) : Attribute
{
    public int Offset { get; } = offset;

    public int TrueWhen { get; set; } = -1;
}

/// <summary>A field stored as a little-endian <c>u16</c>.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class U16Attribute(int offset) : Attribute
{
    public int Offset { get; } = offset;

    public int TrueWhen { get; set; } = -1;
}

/// <summary>A field stored as a little-endian <c>i16</c>.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class I16Attribute(int offset) : Attribute
{
    public int Offset { get; } = offset;
}

/// <summary>A field stored as a little-endian <c>u32</c>.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class U32Attribute(int offset) : Attribute
{
    public int Offset { get; } = offset;

    public int TrueWhen { get; set; } = -1;
}

/// <summary>A field stored as a little-endian <c>i32</c>.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class I32Attribute(int offset) : Attribute
{
    public int Offset { get; } = offset;
}

/// <summary>A field stored as a little-endian <c>i64</c>.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class I64Attribute(int offset) : Attribute
{
    public int Offset { get; } = offset;
}

/// <summary>A field stored as a little-endian IEEE double.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class F64Attribute(int offset) : Attribute
{
    public int Offset { get; } = offset;
}

/// <summary>A colour stored as red, blue, green and a flag byte (RBG4), which a change leaves.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class RbgAttribute(int offset) : Attribute
{
    public int Offset { get; } = offset;
}

/// <summary>A colour stored as red, green, blue (RGB3), as text colours are.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class RgbAttribute(int offset) : Attribute
{
    public int Offset { get; } = offset;
}

/// <summary>Text in a field of <paramref name="length"/> bytes in code page 1252, padded with NULs.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class TextAttribute(int offset, int length) : Attribute
{
    public int Offset { get; } = offset;

    public int Length { get; } = length;
}

/// <summary>NUL-terminated text in code page 1252. A change moves whatever follows it.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class CTextAttribute(int offset) : Attribute
{
    public int Offset { get; } = offset;
}

/// <summary>Text in code page 1252 that runs to the record's end, written with a NUL after it.</summary>
[AttributeUsage(AttributeTargets.Property)]
internal sealed class TextToEndAttribute(int offset) : Attribute
{
    public int Offset { get; } = offset;
}

/// <summary>
/// One public property of a record and its value, as <see cref="OrganizationChartRecord.Properties"/> lists them: for
/// tools that show or change a record's fields without knowing its class, such as the dumper.
/// </summary>
public readonly struct RecordProperty
{
    private readonly OrganizationChartRecord _record;
    private readonly Func<OrganizationChartRecord, object?> _get;
    private readonly Action<OrganizationChartRecord, object?>? _set;

    public RecordProperty(string name, OrganizationChartRecord record, Func<OrganizationChartRecord, object?> get, bool isHex,
        Action<OrganizationChartRecord, object?>? set)
    {
        Name = name;
        _record = record;
        _get = get;
        IsHex = isHex;
        _set = set;
    }

    public string Name { get; }

    /// <summary>The property's value, read from the record now.</summary>
    public object? Value => _get(_record);

    /// <summary>Whether the value is best shown in hexadecimal.</summary>
    public bool IsHex { get; }

    public bool CanWrite => _set is not null;

    /// <summary>Sets the property, which writes the record's payload.</summary>
    /// <exception cref="InvalidOperationException">The property is read-only.</exception>
    public void SetValue(object? value) =>
        (_set ?? throw new InvalidOperationException($"{Name} is read-only."))(_record, value);

    /// <summary>The value as text: hexadecimal where <see cref="IsHex"/>, lists in brackets, and bytes as their count
    /// and first 16 in hexadecimal.</summary>
    public string FormatValue() => Format(Value, IsHex);

    public override string ToString() => $"{Name}={FormatValue()}";

    private static string Format(object? value, bool hex) => value switch
    {
        null => "null",
        uint u when hex => $"0x{u:X8}",
        ushort s when hex => $"0x{s:X4}",
        byte b when hex => $"0x{b:X2}",
        Memory<byte> memory => Bytes(memory.Span),
        ReadOnlyMemory<byte> memory => Bytes(memory.Span),
        byte[] bytes => Bytes(bytes),
        string text => text,
        System.Collections.IEnumerable items =>
            "[" + string.Join(", ", items.Cast<object?>().Select(item => Format(item, false))) + "]",
        _ => value.ToString() ?? "",
    };

    private static string Bytes(ReadOnlySpan<byte> bytes) =>
        $"{bytes.Length} bytes: {Convert.ToHexString(bytes[..Math.Min(bytes.Length, 16)])}{(bytes.Length > 16 ? "..." : "")}";
}
