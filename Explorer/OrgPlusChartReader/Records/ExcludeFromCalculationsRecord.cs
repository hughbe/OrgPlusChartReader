namespace OrgPlusChartReader;

/// <summary>
/// Marks a box that is excluded from calculations (0x009A): formulas such as <c>@sum</c> skip it.
/// </summary>
public class ExcludeFromCalculationsRecord : OrganizationChartRecord
{
    public ushort Size { get; set; }

    /// <summary>Whether the box is excluded (always true as written).</summary>
    public bool Excluded { get; set; }

    internal ExcludeFromCalculationsRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Size = ReadUInt16(0);
        Excluded = ReadUInt16(2) != 0;
    }
}
