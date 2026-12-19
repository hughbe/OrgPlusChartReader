using System.ComponentModel;

namespace OrgPlusChartReader;

public partial class FontIndexRecord : OrganizationChartRecord
{
    [TypeConverter(typeof(HexTypeConverter))]
    [U16(0)]
    public partial ushort Index { get; set; }

    /// <summary>
    /// The font's Windows character set (<c>LOGFONT.lfCharSet</c>), for example 0 for ANSI.
    /// The program only writes this record on Windows 95 and later.
    /// </summary>
    [TypeConverter(typeof(HexTypeConverter))]
    [U16(2)]
    public partial ushort CharacterSet { get; set; }

    internal FontIndexRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
