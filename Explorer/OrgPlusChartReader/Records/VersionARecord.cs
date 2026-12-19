using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// The first version record (0x0003, VersionA). The program always writes version 1001 and the date 26 December 1992.
/// Microsoft Organization Chart refuses a file whose <see cref="Version"/> is above 1001.
/// </summary>
public class VersionARecord : OrganizationChartRecord
{
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    public ushort Version { get => ReadUInt16(2); set => WriteUInt16(2, value); }

    public byte Day { get => ReadByte(4); set => WriteByte(4, value); }

    public byte Month { get => ReadByte(5); set => WriteByte(5, value); }

    /// <summary>The year, as two digits (92).</summary>
    public ushort Year { get => ReadUInt16(6); set => WriteUInt16(6, value); }

    internal VersionARecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(8);
    }
}
