using System.ComponentModel;
using System.Text;

namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 5: a summary of its own document (0x0004), first in the file where Microsoft's edition has the banner. Its
/// bytes from offset 4 to 48 are those of the document's own header (<see cref="OrgPlus5Document.Header"/>), so a
/// program can learn what the file is without decompressing the document (docs/format/records/0x0004-document-header.md).
/// The record is 24 bytes long from builds that write the "ov5" document, 58 or more from those that write "ovx".
/// </summary>
public class DocumentHeaderRecord : OrganizationChartRecord
{
    /// <summary>
    /// What the file holds: whether its document is compressed, protected, and has a preview picture. 0xC000 in every
    /// sample. In the document's own header the same bytes are its signature, "ovx".
    /// </summary>
    public DocumentFlags Flags { get => (DocumentFlags)ReadUInt32(0); set => WriteUInt32(0, (uint)value); }

    public OrgPlus5DocumentKind Kind { get => (OrgPlus5DocumentKind)ReadUInt16(4); set => WriteUInt16(4, (ushort)value); }

    /// <summary>What a template (<see cref="OrgPlus5DocumentKind.Template"/>) makes; 0 in anything else.</summary>
    public TemplateType TemplateType { get => (TemplateType)ReadUInt16(6); set => WriteUInt16(6, (ushort)value); }

    /// <summary>❓ 0x000101F2, 498 and 1, in every file: a constant the writer stores.</summary>
    public uint Unknown8 { get => ReadUInt32(8); set => WriteUInt32(8, value); }

    /// <summary>The id of the chart's current hierarchy, or -1 for none.</summary>
    public long HierarchyId { get => (long)((ulong)ReadUInt32(12) | (ulong)ReadUInt32(16) << 32); set { WriteUInt32(12, (uint)value); WriteUInt32(16, (uint)((ulong)value >> 32)); } }

    /// <summary>The number of offices in the chart, over all its scenarios; 0 in a template.</summary>
    public int OfficeCount { get => ReadInt32(20); set => WriteInt32(20, value); }

    /// <summary>❓ The hierarchy's: -1, or 4 in charts whose dates are set.</summary>
    public int Unknown24 { get => HasDates ? ReadInt32(24) : 0; set => WriteInt32(24, value); }

    /// <summary>❓ The hierarchy's: -1, or 1 or 4 in charts whose dates are set.</summary>
    public int Unknown28 { get => HasDates ? ReadInt32(28) : 0; set => WriteInt32(28, value); }

    /// <summary>When the chart was created, or null when it isn't recorded.</summary>
    public DateTime? Created { get => HasDates ? ReadDate(32) : null; set => WriteDouble(32, value?.ToOADate() ?? 0); }

    /// <summary>When the chart was last changed, or null when it isn't recorded.</summary>
    public DateTime? Modified { get => HasDates ? ReadDate(40) : null; set => WriteDouble(40, value?.ToOADate() ?? 0); }

    /// <summary>
    /// ❓ Five strings of the chart's style, only in the record, not in the document's header: the first four empty in
    /// every sample, the fifth "Example" in four sample charts.
    /// </summary>
    public string[] Strings
    {
        get
        {
            if (!HasDates)
            {
                return [];
            }

            // Each string is a count of UTF-16 units that includes a terminator, which isn't stored.
            var strings = new List<string>();
            var bytes = PayloadSpan;
            int position = 48;
            while (strings.Count < 5 && position + 2 <= bytes.Length)
            {
                int count = ReadUInt16(position);
                position += 2;
                int length = Math.Max(0, count - 1) * 2;
                strings.Add(Encoding.Unicode.GetString(bytes.Slice(position, length)));
                position += length;
            }

            return strings.ToArray();
        }
    }

    // The fields from offset 24 on are there only in a record of 48 bytes or more.
    private bool HasDates => RecordSize >= 48;

    internal DocumentHeaderRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(24);
        if (RecordSize < 48)
        {
            return;
        }

        // Each string is a count of UTF-16 units that includes a terminator, which isn't stored.
        int position = 48, strings = 0;
        while (strings < 5 && position + 2 <= RecordSize)
        {
            int count = ReadUInt16(position);
            position += 2 + Math.Max(0, count - 1) * 2;
            strings++;
            if (position > RecordSize)
            {
                throw new InvalidDataException($"A document header's string of {count - 1} characters runs past the record's end.");
            }
        }
    }

    // An OLE automation date: days since 30 December 1899. 0 means none, and so here does a value no date has.
    private DateTime? ReadDate(int offset)
    {
        double days = ReadDouble(offset);
        return days == 0 || double.IsNaN(days) || days <= -657435.0 || days >= 2958466.0 ? null : DateTime.FromOADate(days);
    }
}

/// <summary>What an OrgPlus 5 file's document is and how it is stored (<see cref="DocumentHeaderRecord.Flags"/>).</summary>
[Flags]
public enum DocumentFlags : uint
{
    /// <summary>The document is encrypted with a password.</summary>
    Protected = 0x10,

    /// <summary>The document is compressed.</summary>
    Compressed = 0x4000,

    /// <summary>The file has a picture of the chart, its preview.</summary>
    HasPreview = 0x8000,
}

/// <summary>What an OrgPlus 5 template makes (<see cref="DocumentHeaderRecord.TemplateType"/>); OrgPlus 5 calls it ETemplateType.</summary>
public enum TemplateType : ushort
{
    /// <summary>A whole chart's design, kept in My Templates.</summary>
    Chart = 0,

    /// <summary>A box and its staff, kept in My Templates\Box.</summary>
    Box = 1,

    /// <summary>A branch, kept in My Templates\Branch.</summary>
    Branch = 2,
}

/// <summary>What an OrgPlus 5 document is (<see cref="DocumentHeaderRecord.Kind"/>).</summary>
public enum OrgPlus5DocumentKind : ushort
{
    /// <summary>A chart, saved as <c>.opx</c>.</summary>
    Chart = 5,

    /// <summary>A template, saved as <c>.opxt</c>.</summary>
    Template = 6,

    /// <summary>A chart saved as OrgPlus 5's own <c>.ovx</c> file.</summary>
    Ovx = 7,
}
