using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// The second version record (0x0002, VersionB): the writer id, then version 1010 and the date 26 December 1992.
/// Only <see cref="Writer"/> is read; the version and date aren't checked (docs/format/records/0x0002-0x0003-version.md).
/// </summary>
public partial class VersionBRecord : OrganizationChartRecord
{
    [TypeConverter(typeof(HexTypeConverter))]
    [U16(0)]
    public partial ushort Size { get; set; }

    /// <summary>
    /// Which program wrote the file. Microsoft Organization Chart writes 4, Org Plus for Windows 3.0 writes 2. Any
    /// value but 4 makes Microsoft's program treat the chart as one from another Org Plus edition and convert it.
    /// </summary>
    [U16(2)]
    public partial WriterId Writer { get; set; }

    [U16(4)]
    public partial ushort Version { get; set; }

    [U8(6)]
    public partial byte Day { get; set; }

    [U8(7)]
    public partial byte Month { get; set; }

    /// <summary>The year, as two digits (92).</summary>
    [U16(8)]
    public partial ushort Year { get; set; }

    internal VersionBRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }

    public enum WriterId : ushort
    {
        OrgPlusForWindows = 0x02,
        MicrosoftOrganizationChart = 0x04,
    }
}
