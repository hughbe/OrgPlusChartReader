namespace OrgPlusChartReader;

/// <summary>
/// OrgPlus 5: a note after the root section saying how the file was written (0x0D0B), such as
/// " Preview. Version 5.1.0. Embeded ovx. Compressed. Build 5.0.123.0" (docs/format/records/0x0d0b-writer-note.md).
/// </summary>
public class WriterNoteRecord : OrganizationChartRecord
{
    public string Text { get => ReadNullTerminatedString(0, out _); set => WriteNullTerminatedString(0, value); }

    /// <summary>Whether the document in the file is encrypted (" Protected."), which this reader can't undo.</summary>
    public bool IsProtected => Text.Contains(" Protected.");

    internal WriterNoteRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
