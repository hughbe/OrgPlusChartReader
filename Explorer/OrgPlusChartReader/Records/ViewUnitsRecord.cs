namespace OrgPlusChartReader;

/// <summary>
/// The view units record (0x0021), called VIEWUNITS by the program. Coordinates and distances in the
/// file are in 1/<see cref="UnitsPerInch"/> inch. The program always writes {8, 0, 144, 100}.
/// </summary>
public class ViewUnitsRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>The base number of units per inch (144).</summary>
    public ushort BaseUnits { get => ReadUInt16(4); set => WriteUInt16(4, value); }

    /// <summary>A percentage scale applied to <see cref="BaseUnits"/> (100).</summary>
    public ushort Scale { get => ReadUInt16(6); set => WriteUInt16(6, value); }

    /// <summary>
    /// Units per inch: BaseUnits × Scale / 100. The program rejects a file where this is 0.
    /// </summary>
    public int UnitsPerInch => BaseUnits * Scale / 100;

    internal ViewUnitsRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        // Offset 2 is unused: never read, and always written as 0.
        Require(8);
    }
}
