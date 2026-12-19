using System.ComponentModel;

namespace OrgPlusChartReader;

public class FontIndexRecord : OrganizationChartRecord
{
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort Index { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>
    /// The font's Windows character set (<c>LOGFONT.lfCharSet</c>), for example 0 for ANSI.
    /// The program only writes this record on Windows 95 and later.
    /// </summary>
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort CharacterSet { get => ReadUInt16(2); set => WriteUInt16(2, value); }

    internal FontIndexRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(4);
    }
}
