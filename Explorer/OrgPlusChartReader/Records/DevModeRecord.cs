using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// The printer settings (0x0089): a Windows <c>DEVMODEA</c> structure for the printer named in
/// <see cref="PageSetupRecord.Printer"/>, followed by the driver's private bytes.
/// </summary>
public class DevModeRecord : OrganizationChartRecord
{
    /// <summary><c>dmDeviceName</c>.</summary>
    public string DeviceName { get => ReadString(0, 32); set => WriteString(0, 32, value); }

    /// <summary><c>dmSpecVersion</c>: 0x030A or 0x0400.</summary>
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort SpecVersion { get => ReadUInt16(32); set => WriteUInt16(32, value); }

    /// <summary><c>dmDriverVersion</c>.</summary>
    public ushort DriverVersion { get => ReadUInt16(34); set => WriteUInt16(34, value); }

    /// <summary><c>dmSize</c>: the size of the public part of the structure.</summary>
    public ushort StructureSize { get => ReadUInt16(36); set => WriteUInt16(36, value); }

    /// <summary><c>dmDriverExtra</c>: the number of driver-private bytes after the public part.</summary>
    public ushort DriverExtraSize { get => ReadUInt16(38); set => WriteUInt16(38, value); }

    /// <summary><c>dmFields</c>: which of the following fields are set.</summary>
    [TypeConverter(typeof(HexTypeConverter))]
    public uint Fields { get => ReadUInt32(40); set => WriteUInt32(40, value); }

    /// <summary><c>dmOrientation</c>: 1 portrait, 2 landscape.</summary>
    public short Orientation { get => ReadInt16(44); set => WriteInt16(44, value); }

    /// <summary><c>dmPaperSize</c> (1 = Letter).</summary>
    public short PaperSize { get => ReadInt16(46); set => WriteInt16(46, value); }

    /// <summary><c>dmPaperLength</c>, in tenths of a millimetre.</summary>
    public short PaperLength { get => ReadInt16(48); set => WriteInt16(48, value); }

    /// <summary><c>dmPaperWidth</c>, in tenths of a millimetre.</summary>
    public short PaperWidth { get => ReadInt16(50); set => WriteInt16(50, value); }

    /// <summary><c>dmScale</c>, a percentage.</summary>
    public short Scale { get => ReadInt16(52); set => WriteInt16(52, value); }

    /// <summary><c>dmCopies</c>.</summary>
    public short Copies { get => ReadInt16(54); set => WriteInt16(54, value); }

    /// <summary><c>dmDefaultSource</c>: the paper bin.</summary>
    public short DefaultSource { get => ReadInt16(56); set => WriteInt16(56, value); }

    /// <summary><c>dmPrintQuality</c>: a resolution in dots per inch, or a negative quality setting.</summary>
    public short PrintQuality { get => ReadInt16(58); set => WriteInt16(58, value); }

    internal DevModeRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(60);
    }
}
