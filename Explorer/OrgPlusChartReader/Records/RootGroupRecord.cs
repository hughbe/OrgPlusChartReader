namespace OrgPlusChartReader;

/// <summary>
/// The id of the root group (0x0024): the <see cref="GroupRecord.GroupId"/> of the group the groups
/// section starts from.
/// </summary>
public class RootGroupRecord : OrganizationChartRecord
{
    public short GroupId { get => ReadInt16(0); set => WriteInt16(0, value); }

    internal RootGroupRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(2);
    }
}
