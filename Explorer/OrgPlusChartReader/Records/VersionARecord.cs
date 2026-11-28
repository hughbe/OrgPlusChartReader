using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// The first version record (0x0003, VersionA). The program always writes version 1001 and the date 26 December 1992.
/// Microsoft Organization Chart refuses a file whose <see cref="Version"/> is above 1001.
/// </summary>
public class VersionARecord : OrganizationChartRecord
{
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort Size { get; set; }

    public ushort Version { get; set; }

    public byte Day { get; set; }

    public byte Month { get; set; }

    /// <summary>The year, as two digits (92).</summary>
    public ushort Year { get; set; }

    internal VersionARecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Size = ReadUInt16(0);
        Version = ReadUInt16(2);
        Day = ReadByte(4);
        Month = ReadByte(5);
        Year = ReadUInt16(6);
    }
}
