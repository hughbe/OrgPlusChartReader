using System.ComponentModel;

namespace OrgPlusChartReader;

public partial class FontNameRecord : OrganizationChartRecord
{
    [TypeConverter(typeof(HexTypeConverter))]
    [U16(0)]
    public partial ushort Index { get; set; }

    /// <summary>The face name, without the NUL it ends with. Setting it writes the name and a NUL.</summary>
    [TextToEnd(2)]
    public partial string Value { get; set; }

    internal FontNameRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
