namespace OrgPlusChartReader;

/// <summary>
/// The layout style of the starting group (0x0052): the group named by <see cref="RootGroupRecord"/>.
/// Written by the program, ignored on read. 0 unless a style was applied to the whole chart.
/// </summary>
public class StartGroupStyleRecord : OrganizationChartRecord
{
    /// <summary>The style, as a file style code (the same codes as <see cref="GroupLayoutRecord"/>).</summary>
    public ushort Style { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    internal StartGroupStyleRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(2);
    }
}
