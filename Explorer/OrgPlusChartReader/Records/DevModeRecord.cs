using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// The printer settings (0x0089): a Windows <c>DEVMODEA</c> structure for the printer named in
/// <see cref="PageSetupRecord.Printer"/>, followed by the driver's private bytes.
/// </summary>
public class DevModeRecord : OrganizationChartRecord
{
    /// <summary><c>dmDeviceName</c>.</summary>
    public string DeviceName { get; set; }

    /// <summary><c>dmSpecVersion</c>: 0x030A or 0x0400.</summary>
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort SpecVersion { get; set; }

    /// <summary><c>dmDriverVersion</c>.</summary>
    public ushort DriverVersion { get; set; }

    /// <summary><c>dmSize</c>: the size of the public part of the structure.</summary>
    public ushort StructureSize { get; set; }

    /// <summary><c>dmDriverExtra</c>: the number of driver-private bytes after the public part.</summary>
    public ushort DriverExtraSize { get; set; }

    /// <summary><c>dmFields</c>: which of the following fields are set.</summary>
    [TypeConverter(typeof(HexTypeConverter))]
    public uint Fields { get; set; }

    /// <summary><c>dmOrientation</c>: 1 portrait, 2 landscape.</summary>
    public short Orientation { get; set; }

    /// <summary><c>dmPaperSize</c> (1 = Letter).</summary>
    public short PaperSize { get; set; }

    /// <summary><c>dmPaperLength</c>, in tenths of a millimetre.</summary>
    public short PaperLength { get; set; }

    /// <summary><c>dmPaperWidth</c>, in tenths of a millimetre.</summary>
    public short PaperWidth { get; set; }

    /// <summary><c>dmScale</c>, a percentage.</summary>
    public short Scale { get; set; }

    /// <summary><c>dmCopies</c>.</summary>
    public short Copies { get; set; }

    /// <summary><c>dmDefaultSource</c>: the paper bin.</summary>
    public short DefaultSource { get; set; }

    /// <summary><c>dmPrintQuality</c>: a resolution in dots per inch, or a negative quality setting.</summary>
    public short PrintQuality { get; set; }

    internal DevModeRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        DeviceName = ReadString(0, 32);
        SpecVersion = ReadUInt16(32);
        DriverVersion = ReadUInt16(34);
        StructureSize = ReadUInt16(36);
        DriverExtraSize = ReadUInt16(38);
        Fields = ReadUInt32(40);
        Orientation = ReadInt16(44);
        PaperSize = ReadInt16(46);
        PaperLength = ReadInt16(48);
        PaperWidth = ReadInt16(50);
        Scale = ReadInt16(52);
        Copies = ReadInt16(54);
        DefaultSource = ReadInt16(56);
        PrintQuality = ReadInt16(58);
    }
}
