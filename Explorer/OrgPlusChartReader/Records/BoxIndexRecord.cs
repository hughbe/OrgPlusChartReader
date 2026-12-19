using System.ComponentModel;

namespace OrgPlusChartReader;

public partial class BoxIndexRecord : OrganizationChartRecord
{
    [TypeConverter(typeof(HexTypeConverter))]
    [U16(0)]
    public partial ushort Index { get; set; }
   
    internal BoxIndexRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
