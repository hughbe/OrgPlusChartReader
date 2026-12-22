using System.ComponentModel;
using System.Text;

namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 5: a summary of its own document (0x0004), first in the file where Microsoft's edition has the banner. Its
/// bytes from offset 4 to 48 are those of the document's own header (<see cref="OrgPlus5Document.Header"/>), so a
/// program can learn what the file is without decompressing the document (docs/format/records/0x0004-document-header.md).
/// The record is 24 bytes long from builds that write the "ov5" document, 58 or more from those that write "ovx".
/// </summary>
public partial class DocumentHeaderRecord : OrganizationChartRecord
{
    /// <summary>
    /// What the file holds: whether its document is compressed, protected, and has a preview picture. 0xC000 in every
    /// sample. In the document's own header the same bytes are its signature, "ovx".
    /// </summary>
    [U32(0)]
    public partial DocumentFlags Flags { get; set; }

    [U16(4)]
    public partial OrgPlus5DocumentKind Kind { get; set; }

    /// <summary>What a template (<see cref="OrgPlus5DocumentKind.Template"/>) makes; 0 in anything else.</summary>
    [U16(6)]
    public partial TemplateType TemplateType { get; set; }

    /// <summary>
    /// The version of the document's format: 0xF2 in the low byte, then the minor and the major version. 0x000101F2,
    /// version 1.1, in every file. OrgPlus 5 refuses a document whose low byte isn't 0xF2 or whose major version is above 1.
    /// </summary>
    [U32(8)]
    public partial uint FormatVersion { get; set; }

    /// <summary>The id of the hierarchy that was imported from a data source and can be refreshed from it, or -1 for none.</summary>
    public long RefreshableHierarchyId { get => (long)((ulong)ReadUInt32(12) | (ulong)ReadUInt32(16) << 32); set { WriteUInt32(12, (uint)value); WriteUInt32(16, (uint)((ulong)value >> 32)); } }

    /// <summary>The number of offices in the chart, over all its scenarios; 0 in a template.</summary>
    [I32(20)]
    public partial int OfficeCount { get; set; }

    /// <summary>The import the refreshable hierarchy came from: its number on the computer that made the chart. -1 for none.</summary>
    public int ImportId { get => HasImport ? ReadInt32(24) : -1; set => WriteInt32(24, value); }

    /// <summary>The field that identifies a person when the chart is refreshed, or -1 for none.</summary>
    public int UniqueFieldId { get => HasImport ? ReadInt32(28) : -1; set => WriteInt32(28, value); }

    /// <summary>When the refreshable hierarchy was imported, or null when there is none.</summary>
    public DateTime? Imported { get => HasImport ? ReadDate(32) : null; set => WriteDouble(32, value?.ToOADate() ?? 0); }

    /// <summary>When it was last refreshed: <see cref="Imported"/> until it has been. Null when there is none.</summary>
    public DateTime? Refreshed { get => HasImport ? ReadDate(40) : null; set => WriteDouble(40, value?.ToOADate() ?? 0); }

    /// <summary>The chart's title, from its Summary page. Only in the record, like the four strings after it, not in the document's header.</summary>
    public string Title => ReadString(0);

    /// <summary>The company, from the Summary page.</summary>
    public string Company => ReadString(1);

    /// <summary>The manager, from the Summary page.</summary>
    public string Manager => ReadString(2);

    /// <summary>The contact information, from the Summary page.</summary>
    public string ContactInfo => ReadString(3);

    /// <summary>The comments, from the Summary page.</summary>
    public string Comments => ReadString(4);

    // Each string is a count of UTF-16 units that includes a terminator, which isn't stored.
    private string ReadString(int index)
    {
        for (int position = 48; position + 2 <= RecordSize; index--)
        {
            int length = Math.Max(0, ReadUInt16(position) - 1) * 2;
            if (index == 0)
            {
                return Encoding.Unicode.GetString(PayloadSpan.Slice(position + 2, length));
            }

            position += 2 + length;
        }

        return "";
    }

    // The fields from offset 24 on are there only in a record of 48 bytes or more.
    private bool HasImport => RecordSize >= 48;

    internal DocumentHeaderRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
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
    /// <summary>A chart of OrgPlus 4: what OrgPlus 5 calls a file without this record.</summary>
    OrgPlus4Chart = 1,

    /// <summary>A template of OrgPlus 4.</summary>
    OrgPlus4Template = 2,

    /// <summary>A chart of OrgViewer 2.0.</summary>
    OrgViewer2Chart = 3,

    /// <summary>An XML chart of OrgViewer 2.0.</summary>
    OrgViewer2XmlChart = 4,

    /// <summary>A chart, saved as <c>.opx</c>.</summary>
    Chart = 5,

    /// <summary>A template, saved as <c>.opxt</c>.</summary>
    Template = 6,

    /// <summary>A chart for OrgViewer 5.0, saved as <c>.ovx</c>.</summary>
    Ovx = 7,

    /// <summary>An XML chart for OrgViewer 5.0.</summary>
    OrgViewer5XmlChart = 8,
}
