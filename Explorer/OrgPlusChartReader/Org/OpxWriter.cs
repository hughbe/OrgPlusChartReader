using System.Text;

namespace OrgPlusChartReader;

/// <summary>
/// Writes an OPX file record by record (docs/format/container.md): the signature, records and sections as they are
/// added, then the footer with both checksums.
/// </summary>
internal sealed class OpxWriter
{
    private static readonly Encoding s_ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    private readonly MemoryStream _out = new();
    private readonly byte[] _scratch = new byte[256];
    private int _length;

    public OpxWriter()
    {
        _out.Write(new[] { (byte)'U', (byte)'O', (byte)'C', (byte)'F' }, 0, 4);
    }

    /// <summary>Opens a section: its id alone, with no length.</summary>
    public void Begin(OrganizationChartRecordId id) => U16Raw((ushort)id);

    /// <summary>Closes a section: its id plus 0x2000.</summary>
    public void End(OrganizationChartRecordId id) => U16Raw((ushort)((ushort)id + 0x2000));

    /// <summary>Starts a record whose payload the following calls write; <see cref="Close"/> writes its length.</summary>
    public void Start() => _length = 0;

    public void U16(int value)
    {
        _scratch[_length++] = (byte)value;
        _scratch[_length++] = (byte)(value >> 8);
    }

    public void U32(int value)
    {
        U16(value);
        U16(value >> 16);
    }

    public void Bytes(ReadOnlySpan<byte> bytes)
    {
        bytes.CopyTo(_scratch.AsSpan(_length));
        _length += bytes.Length;
    }

    /// <summary>Writes the record started with <see cref="Start"/>.</summary>
    public void Close(OrganizationChartRecordId id)
    {
        U16Raw((ushort)id);
        U16Raw((ushort)_length);
        _out.Write(_scratch, 0, _length);
    }

    /// <summary>Writes a record of the given payload.</summary>
    public void Record(OrganizationChartRecordId id, ReadOnlySpan<byte> payload)
    {
        U16Raw((ushort)id);
        U16Raw((ushort)payload.Length);
        _out.Write(payload.ToArray(), 0, payload.Length);
    }

    /// <summary>Writes a NUL-terminated string record in code page 1252.</summary>
    public void Text(OrganizationChartRecordId id, string text)
    {
        byte[] bytes = s_ansi.GetBytes(text);
        U16Raw((ushort)id);
        U16Raw((ushort)(bytes.Length + 1));
        _out.Write(bytes, 0, bytes.Length);
        _out.WriteByte(0);
    }

    /// <summary>Writes the footer and returns the file.</summary>
    public byte[] Finish()
    {
        byte[] body = _out.ToArray();
        var (sum, rotateXor) = FooterRecord.ComputeChecksums(body, body.Length);
        var file = new byte[body.Length + 14];
        body.CopyTo(file, 0);
        int p = body.Length;
        Put16(file, ref p, (ushort)OrganizationChartRecordId.Footer);
        Put16(file, ref p, 10);
        Put16(file, ref p, 10);
        Put16(file, ref p, sum);
        Put16(file, ref p, rotateXor);
        Put16(file, ref p, body.Length);
        Put16(file, ref p, body.Length >> 16);
        return file;
    }

    private static void Put16(byte[] data, ref int position, int value)
    {
        data[position++] = (byte)value;
        data[position++] = (byte)(value >> 8);
    }

    private void U16Raw(ushort value)
    {
        _out.WriteByte((byte)value);
        _out.WriteByte((byte)(value >> 8));
    }
}
