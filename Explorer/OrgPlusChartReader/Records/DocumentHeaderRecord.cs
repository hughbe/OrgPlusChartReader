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
    public DocumentFlags Flags { get; set; }

    public OrgPlus5DocumentKind Kind { get; set; }

    /// <summary>What a template (<see cref="OrgPlus5DocumentKind.Template"/>) makes; 0 in anything else.</summary>
    public TemplateType TemplateType { get; set; }

    /// <summary>❓ 0x000101F2, 498 and 1, in every file: a constant the writer stores.</summary>
    public uint Unknown8 { get; set; }

    /// <summary>The id of the chart's current hierarchy, or -1 for none.</summary>
    public long HierarchyId { get; set; }

    /// <summary>The number of offices in the chart, over all its scenarios; 0 in a template.</summary>
    public int OfficeCount { get; set; }

    /// <summary>❓ The hierarchy's: -1, or 4 in charts whose dates are set.</summary>
    public int Unknown24 { get; set; }

    /// <summary>❓ The hierarchy's: -1, or 1 or 4 in charts whose dates are set.</summary>
    public int Unknown28 { get; set; }

    /// <summary>When the chart was created, or null when it isn't recorded.</summary>
    public DateTime? Created { get; set; }

    /// <summary>When the chart was last changed, or null when it isn't recorded.</summary>
    public DateTime? Modified { get; set; }

    /// <summary>
    /// ❓ Five strings of the chart's style, only in the record, not in the document's header: the first four empty in
    /// every sample, the fifth "Example" in four sample charts.
    /// </summary>
    public string[] Strings { get; set; } = Array.Empty<string>();

    internal DocumentHeaderRecord(OrganizationChartRecordId id, byte[] bytes) : base(id, bytes)
    {
        Flags = (DocumentFlags)ReadUInt32(0);
        Kind = (OrgPlus5DocumentKind)ReadUInt16(4);
        TemplateType = (TemplateType)ReadUInt16(6);
        Unknown8 = ReadUInt32(8);
        HierarchyId = (long)((ulong)ReadUInt32(12) | (ulong)ReadUInt32(16) << 32);
        OfficeCount = ReadInt32(20);
        if (bytes.Length < 48)
        {
            return;
        }

        Unknown24 = ReadInt32(24);
        Unknown28 = ReadInt32(28);
        Created = ReadDate(32);
        Modified = ReadDate(40);

        // Each string is a count of UTF-16 units that includes a terminator, which isn't stored.
        var strings = new List<string>();
        int position = 48;
        while (strings.Count < 5 && position + 2 <= bytes.Length)
        {
            int count = ReadUInt16(position);
            position += 2;
            int length = Math.Max(0, count - 1) * 2;
            if (position + length > bytes.Length)
            {
                throw new InvalidDataException($"A document header's string of {count - 1} characters runs past the record's end.");
            }

            strings.Add(Encoding.Unicode.GetString(ReadBytes(position, length)));
            position += length;
        }

        Strings = strings.ToArray();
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
