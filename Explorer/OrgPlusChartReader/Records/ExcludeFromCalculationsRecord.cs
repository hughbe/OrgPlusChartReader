namespace OrgPlusChartReader;

/// <summary>
/// Marks a box that is excluded from calculations (0x009A): formulas such as <c>@sum</c> skip it.
/// </summary>
public class ExcludeFromCalculationsRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>Whether the box is excluded (always true as written).</summary>
    public bool Excluded { get => ReadUInt16(2) != 0; set { if (value != Excluded) WriteUInt16(2, value ? (ushort)1 : (ushort)0); } }

    internal ExcludeFromCalculationsRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(4);
    }
}
