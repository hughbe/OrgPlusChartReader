using System.IO.Compression;
using System.Text;

namespace OrgPlusChartReader;

/// <summary>
/// The document OrgPlus 5 keeps in its <c>.opx</c> and <c>.opxt</c> files, compressed in the document section (0x4023),
/// and in its own <c>.ovx</c> files: a header, then the chart as a stream of tagged properties. The rest of such a
/// file is only a preview for older programs (docs/format/records/0x4023-embedded-document.md). <see cref="Project"/> is
/// the chart itself.
/// </summary>
public class OrgPlus5Document
{
    /// <summary>The signature: "ovx", or "ov5" from early builds, whose documents have no header.</summary>
    public string Signature { get; }

    /// <summary>The header, or null for an "ov5" document. Its fields are those of <see cref="DocumentHeaderRecord"/>.</summary>
    public DocumentHeaderRecord? Header { get; }

    /// <summary>The length of the property stream, from the header; or the length of <see cref="Body"/> without one.</summary>
    public int BodyLength { get; }

    /// <summary>The property stream, decompressed.</summary>
    public byte[] Body { get; }

    private OrgPlus5Project? _project;

    /// <summary>The chart: the objects of the property stream, read the first time it is asked for.</summary>
    /// <exception cref="InvalidDataException">The property stream is damaged.</exception>
    public OrgPlus5Project Project => _project ??= new OrgPlus5Project(Body);

    private const int HeaderLength = 52;

    /// <summary>
    /// Reads a document as OrgPlus 5 stores it: a document section's data, or a <c>.ovx</c> file. Either may be
    /// compressed (gzip), as a whole or after the header.
    /// </summary>
    /// <exception cref="InvalidDataException">The data isn't a document, or is encrypted.</exception>
    public OrgPlus5Document(byte[] data)
    {
        if (data == null)
        {
            throw new ArgumentNullException(nameof(data));
        }

        if (IsGzip(data, 0))
        {
            data = Decompress(data, 0);
        }

        Signature = data.Length >= 4 && data[3] == 0 ? Encoding.ASCII.GetString(data, 0, 3) : "";
        if (Signature == "ov5")
        {
            Body = data.AsSpan(4).ToArray();
            BodyLength = Body.Length;
            return;
        }

        if (Signature != "ovx" || data.Length < HeaderLength)
        {
            throw new InvalidDataException("The data isn't an OrgPlus 5 document; it may be protected by a password.");
        }

        Header = new DocumentHeaderRecord(OrganizationChartRecordId.DocumentHeader, data.AsSpan(0, 48).ToArray());
        BodyLength = BitConverter.ToInt32(data, 48);
        if (BodyLength < 0 || BodyLength > data.Length - HeaderLength)
        {
            throw new InvalidDataException($"The document's header gives {BodyLength} bytes, but {data.Length - HeaderLength} follow it.");
        }

        // A .ovx file compresses only what follows the header.
        Body = IsGzip(data, HeaderLength) ? Decompress(data, HeaderLength) : data.AsSpan(HeaderLength, BodyLength).ToArray();
    }

    /// <summary>
    /// Reads the document of an OrgPlus 5 chart, or returns null when the chart has no document section.
    /// </summary>
    /// <exception cref="InvalidDataException">The document is damaged or encrypted.</exception>
    public static OrgPlus5Document? Read(OrganizationChart chart)
    {
        if (chart == null)
        {
            throw new ArgumentNullException(nameof(chart));
        }

        var section = Find(chart.Records);
        if (section == null)
        {
            return null;
        }

        var data = section.Records.OfType<EmbeddedDocumentDataRecord>().SelectMany(chunk => chunk.Data.ToArray()).ToArray();
        return new OrgPlus5Document(data);
    }

    private static OrganizationChartSubstream? Find(IEnumerable<OrganizationChartRecord> records)
    {
        foreach (var record in records)
        {
            if (record is OrganizationChartSubstream section)
            {
                if (section.Id == OrganizationChartRecordId.EmbeddedDocumentSection)
                {
                    return section;
                }

                var inner = Find(section.Records);
                if (inner != null)
                {
                    return inner;
                }
            }
        }

        return null;
    }

    private static bool IsGzip(byte[] data, int offset) =>
        data.Length >= offset + 2 && data[offset] == 0x1F && data[offset + 1] == 0x8B;

    private static byte[] Decompress(byte[] data, int offset)
    {
        using var input = new MemoryStream(data, offset, data.Length - offset);
        using var gzip = new GZipStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        gzip.CopyTo(output);
        return output.ToArray();
    }
}
