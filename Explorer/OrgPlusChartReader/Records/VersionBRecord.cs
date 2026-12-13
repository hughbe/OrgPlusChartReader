using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// The second version record (0x0002, VersionB): the writer id, then version 1010 and the date 26 December 1992.
/// Only <see cref="Writer"/> is read; the version and date aren't checked (docs/format/records/0x0002-0x0003-version.md).
/// </summary>
public class VersionBRecord : OrganizationChartRecord
{
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort Size { get; set; }

    /// <summary>
    /// Which program wrote the file. Microsoft Organization Chart writes 4, Org Plus for Windows 3.0 writes 2. Any
    /// value but 4 makes Microsoft's program treat the chart as one from another Org Plus edition and convert it.
    /// </summary>
    public WriterId Writer { get; set; }

    public ushort Version { get; set; }

    public byte Day { get; set; }

    public byte Month { get; set; }

    /// <summary>The year, as two digits (92).</summary>
    public ushort Year { get; set; }

    internal VersionBRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Size = ReadUInt16(0);
        Writer = (WriterId)ReadUInt16(2);
        Version = ReadUInt16(4);
        Day = ReadByte(6);
        Month = ReadByte(7);
        Year = ReadUInt16(8);
    }

    public enum WriterId : ushort
    {
        OrgPlusForWindows = 0x02,
        MicrosoftOrganizationChart = 0x04,
    }
}
