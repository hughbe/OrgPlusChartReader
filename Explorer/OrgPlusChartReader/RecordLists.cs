using System.Runtime.InteropServices;

namespace OrgPlusChartReader;

internal static class RecordLists
{
    /// <summary>A file's or a section's records as a span, so a reader walks them without an enumerator: the lists
    /// the file reader makes are <see cref="List{T}"/>s.</summary>
    internal static ReadOnlySpan<OrganizationChartRecord> AsSpan(this List<OrganizationChartRecord> records) =>
        CollectionsMarshal.AsSpan(records);

    internal static ReadOnlySpan<OrganizationChartRecord> AsSpan(this IReadOnlyList<OrganizationChartRecord> records) =>
        records switch
        {
            List<OrganizationChartRecord> list => CollectionsMarshal.AsSpan(list),
            OrganizationChartRecord[] array => array,
            _ => records.ToArray(),
        };
}
