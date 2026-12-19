namespace OrgPlusChartReader;

/// <summary>
/// An arrowhead on a line (0x0094). It follows the line it belongs to; a line can have one at each end.
/// The head is a filled triangle with its tip on the line's end, 4.25 × the line thickness long and
/// 5 × the thickness wide, with the thickness taken as at least 2 view units.
/// </summary>
public class ArrowRecord : OrganizationChartRecord
{
    public ushort Size { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>Which end of the line the arrowhead is on.</summary>
    public ArrowEnd End { get => (ArrowEnd)ReadUInt16(8); set => WriteUInt16(8, (ushort)value); }

    /// <summary>
    /// The item the line belongs to, as in <see cref="LineRecord.ItemIndex"/>. In a group's lines section it names a
    /// segment of the connecting lines: 0 is the stem below the parent, 1, 2, 3... the drops to each child in order.
    /// </summary>
    public ushort ItemIndex { get => ReadUInt16(12); set => WriteUInt16(12, value); }

    internal ArrowRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        // Offsets 2-7 and 10-11 are always 0 and ignored on read.
        Require(14);
    }

    public enum ArrowEnd : ushort
    {
        /// <summary>The start of the line as drawn: a drawn line's first point, or a connector's start box.</summary>
        Start = 0,

        /// <summary>The other end.</summary>
        End = 1,
    }
}
