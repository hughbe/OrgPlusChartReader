namespace OrgPlusChartReader;

/// <summary>
/// A section: a start marker (ID &gt;= 0x4000), the records and sections it contains,
/// and an end marker (start ID + 0x2000).
/// </summary>
public class OrganizationChartSubstream : OrganizationChartRecord
{
    /// <summary>Makes an empty section with the given start id (<c>0x4000</c>–<c>0x5FFF</c>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The id doesn't start a section.</exception>
    public OrganizationChartSubstream(OrganizationChartRecordId id) : base(id, default)
    {
        if ((ushort)id is < 0x4000 or >= 0x6000)
        {
            throw new ArgumentOutOfRangeException(nameof(id), $"0x{(ushort)id:X4} doesn't start a section.");
        }
    }

    /// <summary>The records and sections inside the section, in order. Change it to change what is written.</summary>
    public List<OrganizationChartRecord> Records { get; } = [];

    internal void Add(OrganizationChartRecord record) => Records.Add(record);
}
