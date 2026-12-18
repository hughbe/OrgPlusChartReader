using System.Buffers.Binary;
using System.Text.Json;
using OrgPlusChartReader.Rendering;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// <see cref="OtherEditionConversion"/> against the program: each Samples/Generated/Edition chart is a sample the program
/// wrote, marked as another edition's by the edits its manifest entry lists, then opened and saved by the program, which
/// converted it (docs/format/versions.md#opening-a-chart-from-another-edition). The conversion of the same edited bytes
/// must hold what the program saved, record by record, and list the same message.
/// </summary>
public class OtherEditionTests
{
    private static readonly string Generated = Path.Combine(AppContext.BaseDirectory, "Generated");
    private static readonly FontCatalog s_fonts = FontCatalog.Mac();

    public static IEnumerable<object[]> Samples()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Generated, "manifest.json")));
        return manifest.RootElement.EnumerateArray()
            .Select(e => e.GetProperty("name").GetString()!)
            .Where(n => n.StartsWith("Edition/", StringComparison.Ordinal))
            .OrderBy(n => n, StringComparer.Ordinal)
            .Select(n => new object[] { n })
            .ToList();
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void Conversion_HoldsWhatTheProgramSaves(string name)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(Generated, "manifest.json")));
        var entry = manifest.RootElement.EnumerateArray().Single(e => e.GetProperty("name").GetString() == name);
        string basePath = entry.GetProperty("base").GetString()!;
        Assert.StartsWith("Samples/Generated/", basePath, StringComparison.Ordinal);
        var data = Mutate.Edit(File.ReadAllBytes(Path.Combine(Generated, basePath.Substring("Samples/Generated/".Length))),
            entry.GetProperty("edits").EnumerateArray().Select(e => e.GetString()!));

        var chart = new OrganizationChart(data);
        Assert.True(OtherEditionConversion.Applies(chart));
        var converted = Paginated(data, OtherEditionConversion.ToOpx(chart, out var changes));
        var saved = File.ReadAllBytes(Path.Combine(Generated, name + ".opx"));
        var differences = OrgImportTests.CompareCharts(Settled(converted), Settled(saved));
        Assert.True(differences.Count == 0, string.Join("\n", differences.Take(20)));

        // The message box lists what was changed between its first line and its last; with nothing to list it isn't shown.
        if (entry.GetProperty("messages").EnumerateArray().SingleOrDefault() is { ValueKind: JsonValueKind.String } shown)
        {
            var lines = shown.GetString()!.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
            Assert.Equal(lines.Skip(1).Take(lines.Count - 2), OtherEditionConversion.Messages(changes));
        }
        else
        {
            Assert.Empty(OtherEditionConversion.Messages(changes));
        }
    }

    /// <summary>
    /// The chart with what every open and save of the program sets anew cleared, whatever the edition: the current box
    /// (docs/format/records/0x0ffd-global-info.md, offsets 20 and 22) and a line's colour <c>HH</c>, which is ignored on
    /// read (docs/format/records/0x0056-line.md, offset 12). The program writes the same chart saved as its own with
    /// other values there.
    /// </summary>
    private static byte[] Settled(byte[] data)
    {
        data = (byte[])data.Clone();
        Walk(data, (id, payload) =>
        {
            int from = id switch { 0x0FFD => 20, 0x0056 => 12, _ => -1 };
            if (from >= 0)
            {
                Array.Clear(data, payload + from, id == 0x0FFD ? 4 : 2);
            }

            return false;
        });
        UpdateFooter(data);
        return data;
    }

    /// <summary>
    /// The conversion with what the program's pagination settles as it opens the chart, which it saves
    /// (docs/format/versions.md#opening-a-chart-from-another-edition): the margins and scale it fitted the chart with,
    /// and each drawing shape where it was kept inside the margins. The layout of the chart works them out.
    /// </summary>
    private static byte[] Paginated(byte[] edited, byte[] converted)
    {
        var layout = ChartLayout.Compute(Chart.From(new OrganizationChart(edited)), s_fonts);
        var pages = layout.Pages;
        converted = (byte[])converted.Clone();
        int shape = 0;
        Walk(converted, (id, payload) =>
        {
            var p = converted.AsSpan(payload);
            switch (id)
            {
                case 0x0022:
                    BinaryPrimitives.WriteInt32LittleEndian(p[12..], pages.MarginLeft);
                    BinaryPrimitives.WriteInt32LittleEndian(p[16..], pages.MarginRight);
                    BinaryPrimitives.WriteInt32LittleEndian(p[20..], pages.MarginTop);
                    BinaryPrimitives.WriteInt32LittleEndian(p[24..], pages.MarginBottom);
                    break;
                case 0x009B:
                    BinaryPrimitives.WriteUInt16LittleEndian(p[4..], (ushort)pages.Scale);
                    break;
                case 0x0083 when shape < layout.ShapeMoves.Length:
                    var (dx, dy) = layout.ShapeMoves[shape++];
                    foreach (var (at, by) in new[] { (4, dy), (8, dx), (12, dx), (16, dy) })
                        BinaryPrimitives.WriteInt32LittleEndian(p[at..], BinaryPrimitives.ReadInt32LittleEndian(p[at..]) + by);
                    break;
            }

            return false;
        });
        UpdateFooter(converted);
        return converted;
    }

    /// <summary>
    /// Calls <paramref name="visit"/> with each record's id and where its payload starts, in file order, until it returns
    /// true; returns whether it did (docs/format/container.md).
    /// </summary>
    private static bool Walk(byte[] data, Func<int, int, bool> visit)
    {
        int at = 4, end = data.Length - 14;
        while (at < end)
        {
            int record = data[at] | data[at + 1] << 8;
            if (record is >= 0x4000 and <= 0x7FFF)
            {
                at += 2;
                continue;
            }

            int length = data[at + 2] | data[at + 3] << 8, payload = at + 4;
            if (length == 0xFFFF)
            {
                length = BitConverter.ToInt32(data, at + 4);
                payload += 4;
            }

            if (visit(record, payload))
            {
                return true;
            }

            at = payload + length;
        }

        return false;
    }

    private static void UpdateFooter(byte[] data)
    {
        int end = data.Length - 14;
        var (sum, rotateXor) = FooterRecord.ComputeChecksums(data, end);
        data[end + 6] = (byte)sum;
        data[end + 7] = (byte)(sum >> 8);
        data[end + 8] = (byte)rotateXor;
        data[end + 9] = (byte)(rotateXor >> 8);
    }
}
