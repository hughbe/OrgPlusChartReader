namespace OrgPlusChartReader;

/// <summary>
/// The banner (0x0D0A): a copyright notice that doubles as a DOS <c>TYPE</c> trick. Its id bytes are LF CR,
/// and two backspaces after the length erase the length on screen. The program ignores it when reading.
/// </summary>
public class CopyrightRecord : OrganizationChartRecord
{
    /// <summary>The text after the two backspaces the record starts with, up to its NUL.</summary>
    public string Value { get => ReadNullTerminatedString(2, out _); set => WriteNullTerminatedString(2, value); }

    /// <summary>The banner the 1995 build writes in every file it saves, whatever the file it opened held.</summary>
    internal static ReadOnlySpan<byte> ProgramBanner =>
        "\b\b(c) Copyright 1992 Banner Blue Software Incorporated.\r\nAll rights reserved.\r\n"u8 +
        "The OPX file format is the confidential and proprietary property of\r\n"u8 +
        "Banner Blue.  Banner Blue requires prior written consent and advanced\r\n"u8 +
        "royalty payment to use this format.  A violation of these rights is\r\n"u8 +
        "against the law and Banner Blue will aggressively pursue prosecution.\r\n\x1A\0"u8;

    internal CopyrightRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        // Two backspaces (08 08), then the NUL-terminated text.
        Require(2);
    }
}