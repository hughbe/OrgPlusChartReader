namespace OrgPlusChartReader;

/// <summary>
/// Marks a box that is excluded from calculations (0x009A): formulas such as <c>@sum</c> skip it.
/// </summary>
public partial class ExcludeFromCalculationsRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Size { get; set; }

    /// <summary>Whether the box is excluded (always true as written).</summary>
    [U16(2)]
    public partial bool Excluded { get; set; }

    internal ExcludeFromCalculationsRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
