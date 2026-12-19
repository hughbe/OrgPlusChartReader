using System.ComponentModel;

namespace OrgPlusChartReader;

public class BoxIndexRecord : OrganizationChartRecord
{
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort Index { get => ReadUInt16(0); set => WriteUInt16(0, value); }
   
    internal BoxIndexRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(2);
    }
}
