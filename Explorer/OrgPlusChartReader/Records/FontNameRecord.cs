using System.ComponentModel;

namespace OrgPlusChartReader;

public class FontNameRecord : OrganizationChartRecord
{
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort Index { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>The face name, without the NUL it ends with. Setting it writes the name and a NUL.</summary>
    public string Value { get => ReadString(2, RecordSize - 2); set => WriteStringToEnd(2, value, terminate: true); }

    internal FontNameRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(2);
    }
}
