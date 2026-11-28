namespace OrgPlusChartReader;

/// <summary>
/// The banner (0x0D0A): a copyright notice that doubles as a DOS <c>TYPE</c> trick. Its id bytes are LF CR,
/// and two backspaces after the length erase the length on screen. The program ignores it when reading.
/// </summary>
public class CopyrightRecord : OrganizationChartRecord
{
    public string Value { get; set; }

    internal CopyrightRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        int offset = 0;

        // Two backspaces (08 08).
        offset += 2;

        // Value (variable): null-terminated ASCII encoded copyright text.
        Value = ReadNullTerminatedString(offset, out int bytesRead);
        offset += bytesRead;
    }
}