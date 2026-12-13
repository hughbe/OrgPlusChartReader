using BenchmarkDotNet.Attributes;

namespace OrgPlusChartReader.Benchmarks;

/// <summary>
/// Converting a chart from another edition as the program does when it opens one (<c>OtherEditionConversion.ToOpx</c>,
/// docs/format/versions.md#opening-a-chart-from-another-edition). OrgPlus3 is Org Plus for Windows 3.0's four charts
/// (Samples/OrgPlus3), each once; Lots is Samples/Lots.opx marked as another edition's (writer id 2); Hidden1111 is the
/// 1,111-box tree of the layout benchmarks marked the same way, with every fourth box hidden, so that the hidden-box pass
/// takes 277 boxes out: a chart past the program's size limit, which it refuses whatever the edition.
/// </summary>
[MemoryDiagnoser]
public class OtherEditionBenchmarks
{
    private OrganizationChart[] _charts = [];

    [Params("OrgPlus3", "Lots", "Hidden1111")]
    public string Chart { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        var files = Chart switch
        {
            "OrgPlus3" => Directory.EnumerateFiles(Path.Combine(Inputs.Repo, "Samples", "OrgPlus3"), "*.OPX")
                .Where(p => !Path.GetFileName(p).Contains(" 2.")).OrderBy(p => p, StringComparer.Ordinal)
                .Select(File.ReadAllBytes).ToArray(),
            "Lots" => [AnotherEdition(File.ReadAllBytes(Path.Combine(Inputs.Repo, "Samples", "Lots.opx")), hideEvery: 0)],
            _ => [AnotherEdition(SyntheticCharts.Wide(Inputs.Repo), hideEvery: 4)],
        };
        _charts = files.Select(f => new OrganizationChart(f)).ToArray();
        if (!_charts.All(OtherEditionConversion.Applies))
        {
            throw new InvalidOperationException("Every input must be another edition's chart.");
        }
    }

    [Benchmark]
    public byte[]? Convert()
    {
        byte[]? last = null;
        foreach (var chart in _charts)
        {
            last = OtherEditionConversion.ToOpx(chart);
        }

        return last;
    }

    // The file with writer id 2 (0x0002 offset 2) and, when hideEvery isn't 0, every hideEvery-th box but the first
    // hidden (0x0051 offset 6), the footer's checksums written again (docs/format/container.md).
    private static byte[] AnotherEdition(byte[] data, int hideEvery)
    {
        data = (byte[])data.Clone();
        int at = 4, end = data.Length - 14, boxes = 0;
        while (at < end)
        {
            int id = data[at] | data[at + 1] << 8;
            if (id is >= 0x4000 and <= 0x7FFF)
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

            if (id == 0x0002)
            {
                data[payload + 2] = 2;
                data[payload + 3] = 0;
            }
            else if (id == 0x0051 && hideEvery > 0 && boxes++ % hideEvery == hideEvery - 1 && data[payload + 2] != 4)
            {
                data[payload + 6] = 1; // not a silent position, which is never hidden
            }

            at = payload + length;
        }

        var (sum, rotateXor) = FooterRecord.ComputeChecksums(data, end);
        data[end + 6] = (byte)sum;
        data[end + 7] = (byte)(sum >> 8);
        data[end + 8] = (byte)rotateXor;
        data[end + 9] = (byte)(rotateXor >> 8);
        return data;
    }
}
