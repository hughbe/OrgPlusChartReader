using System.Buffers;
using System.Text;

namespace OrgPlusChartReader;

/// <summary>
/// Writes an OPX file record by record (docs/format/container.md) into one growing buffer: the signature, records and
/// sections as they are added, then the footer with both checksums. The buffer is rented, and goes back to the pool when
/// <see cref="Finish"/> copies the file out of it.
/// </summary>
internal sealed class OpxWriter
{
    private static readonly Encoding s_ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    private byte[] _buffer;
    private int _length;

    // Where the payload of the record Start began.
    private int _payload = -1;

    /// <summary>Starts a file with room for <paramref name="capacity"/> bytes before it has to grow.</summary>
    public OpxWriter(int capacity = 4096)
    {
        _buffer = ArrayPool<byte>.Shared.Rent(Math.Max(capacity, 64));
        Bytes("UOCF"u8);
    }

    /// <summary>Opens a section: its id alone, with no length.</summary>
    public void Begin(OrganizationChartRecordId id) => U16((ushort)id);

    /// <summary>Closes a section: its id plus 0x2000.</summary>
    public void End(OrganizationChartRecordId id) => U16((ushort)id + 0x2000);

    /// <summary>Starts a record whose payload the following calls write; <see cref="Close"/> writes its id and length.</summary>
    public void Start()
    {
        Reserve(4);
        _length += 4;
        _payload = _length;
    }

    /// <summary>Writes the record started with <see cref="Start"/>.</summary>
    public void Close(OrganizationChartRecordId id)
    {
        int length = _length - _payload;
        Put16(_payload - 4, (ushort)id);
        Put16(_payload - 2, length);
        _payload = -1;
    }

    public void U8(int value)
    {
        Reserve(1);
        _buffer[_length++] = (byte)value;
    }

    public void U16(int value)
    {
        Reserve(2);
        Put16(_length, value);
        _length += 2;
    }

    public void U32(int value)
    {
        U16(value);
        U16(value >> 16);
    }

    public void Bytes(ReadOnlySpan<byte> bytes)
    {
        Reserve(bytes.Length);
        bytes.CopyTo(_buffer.AsSpan(_length));
        _length += bytes.Length;
    }

    /// <summary>Writes a record of the given payload.</summary>
    public void Record(OrganizationChartRecordId id, ReadOnlySpan<byte> payload)
    {
        U16((ushort)id);
        if (payload.Length >= 0xFFFF)
        {
            // A long record: a length of 0xFFFF, then the length as a u32 (docs/format/container.md).
            U16(0xFFFF);
            U32(payload.Length);
        }
        else
        {
            U16(payload.Length);
        }

        Bytes(payload);
    }

    /// <summary>Writes a record whose payload is one <c>u16</c>.</summary>
    public void Record16(OrganizationChartRecordId id, int value)
    {
        U16((ushort)id);
        U16(2);
        U16(value);
    }

    /// <summary>Writes a NUL-terminated string record in code page 1252, one byte a character.</summary>
    public void Text(OrganizationChartRecordId id, string text)
    {
        U16((ushort)id);
        int header = _length;
        U16(0);
        Reserve(text.Length + 1);
        int count = s_ansi.GetBytes(text, 0, text.Length, _buffer, _length);
        _length += count;
        _buffer[_length++] = 0;
        Put16(header, count + 1);
    }

    /// <summary>Writes a NUL-terminated string record of bytes already in code page 1252.</summary>
    public void Text(OrganizationChartRecordId id, ReadOnlySpan<byte> text)
    {
        U16((ushort)id);
        U16(text.Length + 1);
        Bytes(text);
        U8(0);
    }

    /// <summary>Writes the footer and returns the file.</summary>
    public byte[] Finish()
    {
        int body = _length;
        var (sum, rotateXor) = FooterRecord.ComputeChecksums(_buffer, body);
        var file = new byte[body + 14];
        Buffer.BlockCopy(_buffer, 0, file, 0, body);
        Put16(file, body, (ushort)OrganizationChartRecordId.Footer);
        Put16(file, body + 2, 10);
        Put16(file, body + 4, 10);
        Put16(file, body + 6, sum);
        Put16(file, body + 8, rotateXor);
        Put16(file, body + 10, body);
        Put16(file, body + 12, body >> 16);
        ArrayPool<byte>.Shared.Return(_buffer);
        _buffer = [];
        return file;
    }

    private void Reserve(int count)
    {
        if (_length + count > _buffer.Length)
        {
            var larger = ArrayPool<byte>.Shared.Rent(Math.Max(_buffer.Length * 2, _length + count));
            Buffer.BlockCopy(_buffer, 0, larger, 0, _length);
            ArrayPool<byte>.Shared.Return(_buffer);
            _buffer = larger;
        }
    }

    private void Put16(int position, int value) => Put16(_buffer, position, value);

    private static void Put16(byte[] data, int position, int value)
    {
        data[position] = (byte)value;
        data[position + 1] = (byte)(value >> 8);
    }
}
