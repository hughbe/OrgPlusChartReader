using System.Globalization;
using System.Text.Json;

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
        var data = File.ReadAllBytes(Path.Combine(Generated, basePath.Substring("Samples/Generated/".Length)));
        foreach (var edit in entry.GetProperty("edits").EnumerateArray())
        {
            Set(data, edit.GetString()!);
        }

        UpdateFooter(data);

        var chart = new OrganizationChart(data);
        Assert.True(OtherEditionConversion.Applies(chart));
        var converted = OtherEditionConversion.ToOpx(chart, out var changes);
        var saved = File.ReadAllBytes(Path.Combine(Generated, name + ".opx"));
        var differences = OrgImportTests.CompareCharts(Settled(converted), Settled(saved));
        Assert.True(differences.Count == 0, string.Join("\n", differences.Take(20)));

        // The message box lists what was changed between its first line and its last.
        string message = entry.GetProperty("messages").EnumerateArray().Single().GetString()!;
        var lines = message.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).ToList();
        Assert.Equal(lines.Skip(1).Take(lines.Count - 2), OtherEditionConversion.Messages(changes));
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
    /// Applies an orgharness.mutate edit of the form <c>set=0xID[#N]:OFFSET:u16=VALUE</c> to the Nth record with that id,
    /// in file order.
    /// </summary>
    private static void Set(byte[] data, string edit)
    {
        var parts = edit.Substring("set=".Length).Split(':');
        Assert.True(edit.StartsWith("set=", StringComparison.Ordinal) && parts.Length == 3 && parts[2].StartsWith("u16=", StringComparison.Ordinal),
            $"unsupported edit {edit}");
        var selector = parts[0].Split('#');
        int id = int.Parse(selector[0].Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        int which = selector.Length > 1 ? int.Parse(selector[1], CultureInfo.InvariantCulture) : 0;
        int offset = int.Parse(parts[1], CultureInfo.InvariantCulture);
        int value = int.Parse(parts[2].Substring(4), CultureInfo.InvariantCulture);

        int seen = 0;
        bool done = Walk(data, (record, payload) =>
        {
            if (record != id || seen++ != which)
            {
                return false;
            }

            data[payload + offset] = (byte)value;
            data[payload + offset + 1] = (byte)(value >> 8);
            return true;
        });
        Assert.True(done, $"{edit}: no such record");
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
