namespace OrgPlusChartReader;

/// <summary>
/// A record or section of an OPX file that can be changed and written back: its id, a copy of its payload, and for a
/// section the records inside it.
/// </summary>
internal sealed class RecordNode
{
    public RecordNode(OrganizationChartRecordId id, byte[] payload, List<RecordNode>? children = null)
    {
        Id = id;
        Payload = payload;
        Children = children;
    }

    public OrganizationChartRecordId Id { get; }

    public byte[] Payload { get; set; }

    /// <summary>The records inside a section; null for a record.</summary>
    public List<RecordNode>? Children { get; }

    public bool IsSection => Children != null;

    /// <summary>Copies a file's records, leaving out the footer.</summary>
    public static List<RecordNode> From(IReadOnlyList<OrganizationChartRecord> records)
    {
        var nodes = new List<RecordNode>(records.Count);
        foreach (var record in records)
        {
            if (record is FooterRecord)
            {
                continue;
            }

            nodes.Add(record is OrganizationChartSubstream section
                ? new RecordNode(section.Id, Array.Empty<byte>(), From(section.Records))
                : new RecordNode(record.Id, (byte[])record.Bytes.Clone()));
        }

        return nodes;
    }

    public int U16(int offset) => offset + 2 <= Payload.Length ? Payload[offset] | Payload[offset + 1] << 8 : 0;

    public int I16(int offset) => (short)U16(offset);

    public int U32(int offset) => U16(offset) | U16(offset + 2) << 16;

    public void SetU16(int offset, int value)
    {
        if (offset + 2 <= Payload.Length)
        {
            Payload[offset] = (byte)value;
            Payload[offset + 1] = (byte)(value >> 8);
        }
    }

    public void SetU32(int offset, int value)
    {
        SetU16(offset, value);
        SetU16(offset + 2, value >> 16);
    }

    /// <summary>The first section with the given id, searching depth first.</summary>
    public static RecordNode? Find(List<RecordNode> nodes, OrganizationChartRecordId id)
    {
        foreach (var node in nodes)
        {
            if (node.Children == null)
            {
                continue;
            }

            if (node.Id == id)
            {
                return node;
            }

            if (Find(node.Children, id) is { } found)
            {
                return found;
            }
        }

        return null;
    }

    public static void Write(OpxWriter writer, List<RecordNode> nodes)
    {
        foreach (var node in nodes)
        {
            if (node.Children != null)
            {
                writer.Begin(node.Id);
                Write(writer, node.Children);
                writer.End(node.Id);
            }
            else
            {
                writer.Record(node.Id, node.Payload);
            }
        }
    }
}
