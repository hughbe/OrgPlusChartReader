using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// The first version record (0x0003, VersionA). The program always writes version 1001 and the date 26 December 1992.
/// Microsoft Organization Chart refuses a file whose <see cref="Version"/> is above 1001.
/// </summary>
public partial class VersionARecord : OrganizationChartRecord
{
    [TypeConverter(typeof(HexTypeConverter))]
    [U16(0)]
    public partial ushort Size { get; set; }

    [U16(2)]
    public partial ushort Version { get; set; }

    [U8(4)]
    public partial byte Day { get; set; }

    [U8(5)]
    public partial byte Month { get; set; }

    /// <summary>The year, as two digits (92).</summary>
    [U16(6)]
    public partial ushort Year { get; set; }

    internal VersionARecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
