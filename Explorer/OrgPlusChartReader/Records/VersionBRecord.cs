using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// The second version record (0x0002, VersionB): the writer id, then version 1010 and the date 26 December 1992.
/// Only <see cref="Writer"/> is read; the version and date aren't checked (docs/format/records/0x0002-0x0003-version.md).
/// </summary>
public class VersionBRecord : OrganizationChartRecord
{
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>
    /// Which program wrote the file. Microsoft Organization Chart writes 4, Org Plus for Windows 3.0 writes 2. Any
    /// value but 4 makes Microsoft's program treat the chart as one from another Org Plus edition and convert it.
    /// </summary>
    public WriterId Writer { get => (WriterId)ReadUInt16(2); set => WriteUInt16(2, (ushort)value); }

    public ushort Version { get => ReadUInt16(4); set => WriteUInt16(4, value); }

    public byte Day { get => ReadByte(6); set => WriteByte(6, value); }

    public byte Month { get => ReadByte(7); set => WriteByte(7, value); }

    /// <summary>The year, as two digits (92).</summary>
    public ushort Year { get => ReadUInt16(8); set => WriteUInt16(8, value); }

    internal VersionBRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(10);
    }

    public enum WriterId : ushort
    {
        OrgPlusForWindows = 0x02,
        MicrosoftOrganizationChart = 0x04,
    }
}
