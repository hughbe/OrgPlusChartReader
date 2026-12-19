namespace OrgPlusChartReader;

/// <summary>
/// The id of the root group (0x0024): the <see cref="GroupRecord.GroupId"/> of the group the groups
/// section starts from.
/// </summary>
public partial class RootGroupRecord : OrganizationChartRecord
{
    [I16(0)]
    public partial short GroupId { get; set; }

    internal RootGroupRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
