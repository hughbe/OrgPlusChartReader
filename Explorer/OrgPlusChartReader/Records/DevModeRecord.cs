using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// The printer settings (0x0089): a Windows <c>DEVMODEA</c> structure for the printer named in
/// <see cref="PageSetupRecord.Printer"/>, followed by the driver's private bytes.
/// </summary>
public partial class DevModeRecord : OrganizationChartRecord
{
    /// <summary><c>dmDeviceName</c>.</summary>
    [Text(0, 32)]
    public partial string DeviceName { get; set; }

    /// <summary><c>dmSpecVersion</c>: 0x030A or 0x0400.</summary>
    [TypeConverter(typeof(HexTypeConverter))]
    [U16(32)]
    public partial ushort SpecVersion { get; set; }

    /// <summary><c>dmDriverVersion</c>.</summary>
    [U16(34)]
    public partial ushort DriverVersion { get; set; }

    /// <summary><c>dmSize</c>: the size of the public part of the structure.</summary>
    [U16(36)]
    public partial ushort StructureSize { get; set; }

    /// <summary><c>dmDriverExtra</c>: the number of driver-private bytes after the public part.</summary>
    [U16(38)]
    public partial ushort DriverExtraSize { get; set; }

    /// <summary><c>dmFields</c>: which of the following fields are set.</summary>
    [TypeConverter(typeof(HexTypeConverter))]
    [U32(40)]
    public partial uint Fields { get; set; }

    /// <summary><c>dmOrientation</c>: 1 portrait, 2 landscape.</summary>
    [I16(44)]
    public partial short Orientation { get; set; }

    /// <summary><c>dmPaperSize</c> (1 = Letter).</summary>
    [I16(46)]
    public partial short PaperSize { get; set; }

    /// <summary><c>dmPaperLength</c>, in tenths of a millimetre.</summary>
    [I16(48)]
    public partial short PaperLength { get; set; }

    /// <summary><c>dmPaperWidth</c>, in tenths of a millimetre.</summary>
    [I16(50)]
    public partial short PaperWidth { get; set; }

    /// <summary><c>dmScale</c>, a percentage.</summary>
    [I16(52)]
    public partial short Scale { get; set; }

    /// <summary><c>dmCopies</c>.</summary>
    [I16(54)]
    public partial short Copies { get; set; }

    /// <summary><c>dmDefaultSource</c>: the paper bin.</summary>
    [I16(56)]
    public partial short DefaultSource { get; set; }

    /// <summary><c>dmPrintQuality</c>: a resolution in dots per inch, or a negative quality setting.</summary>
    [I16(58)]
    public partial short PrintQuality { get; set; }

    internal DevModeRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
