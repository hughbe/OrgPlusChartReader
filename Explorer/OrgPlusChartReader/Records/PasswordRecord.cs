using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// The password record (0x0001), 144 bytes. A non-zero <see cref="PasswordFlag"/> means the chart is
/// password-protected; Microsoft Organization Chart refuses to open such files. The rest of the record is
/// not written by the program and holds leftover data.
/// </summary>
public class PasswordRecord : OrganizationChartRecord
{
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    [TypeConverter(typeof(HexTypeConverter))]
    public ushort PasswordFlag { get => ReadUInt16(2); set => WriteUInt16(2, value); }

    public bool IsPasswordProtected => PasswordFlag != 0;

    internal PasswordRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(4);
    }
}
