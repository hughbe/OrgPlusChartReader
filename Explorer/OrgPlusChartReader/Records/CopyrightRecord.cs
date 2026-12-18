namespace OrgPlusChartReader;

/// <summary>
/// The banner (0x0D0A): a copyright notice that doubles as a DOS <c>TYPE</c> trick. Its id bytes are LF CR,
/// and two backspaces after the length erase the length on screen. The program ignores it when reading.
/// </summary>
public class CopyrightRecord : OrganizationChartRecord
{
    public string Value { get; set; }

    /// <summary>The banner the 1995 build writes in every file it saves, whatever the file it opened held.</summary>
    internal static ReadOnlySpan<byte> ProgramBanner =>
        "\b\b(c) Copyright 1992 Banner Blue Software Incorporated.\r\nAll rights reserved.\r\n"u8 +
        "The OPX file format is the confidential and proprietary property of\r\n"u8 +
        "Banner Blue.  Banner Blue requires prior written consent and advanced\r\n"u8 +
        "royalty payment to use this format.  A violation of these rights is\r\n"u8 +
        "against the law and Banner Blue will aggressively pursue prosecution.\r\n\x1A\0"u8;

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