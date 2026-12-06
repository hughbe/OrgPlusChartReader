using System.Text.Json;
using OrgPlusChartReader.Rendering;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Checks the layout against the program on a corpus too large to keep in the repository: thousands of charts made with
/// Harness/orgharness/trees and sweeps, each beside the picture the program printed for it (`name.opx` and
/// `name.opx.json`, as Harness/orgharness/goldens.py writes them). Set ORGPLUS_CORPUS to the folder to run it, such as
/// Harness/.cache/corpus; without it the test does nothing. Set ORGPLUS_CORPUS_REPORT to a file path to have every
/// difference written there.
/// </summary>
public class CorpusTests
{
    [Fact]
    public void Corpus_MatchesTheProgram()
    {
        string? folder = Environment.GetEnvironmentVariable("ORGPLUS_CORPUS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        var paths = Directory.EnumerateFiles(folder, "*.opx", SearchOption.AllDirectories)
            .Where(p => File.Exists(p + ".json") && !Path.GetFileName(p).Contains(" 2."))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();
        Assert.NotEmpty(paths);
        var differ = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(paths, path =>
        {
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllBytes(path + ".json"));
                var golden = document.RootElement.EnumerateObject().First().Value;
                var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(path)));
                var (expected, actual) = LayoutTests.Pictures(chart, golden);
                if (!expected.SequenceEqual(actual))
                {
                    var onlyProgram = expected.Except(actual).Take(2).Select(s => "only program: " + s);
                    var onlyOurs = actual.Except(expected).Take(2).Select(s => "only ours: " + s);
                    differ.Add($"{Path.GetRelativePath(folder, path)}: {string.Join("; ", onlyProgram.Concat(onlyOurs))}");
                }
            }
            catch (Exception e)
            {
                differ.Add($"{Path.GetRelativePath(folder, path)}: {e.GetType().Name} {e.Message}");
            }
        });

        var report = differ.OrderBy(s => s, StringComparer.Ordinal).ToList();
        string? reportPath = Environment.GetEnvironmentVariable("ORGPLUS_CORPUS_REPORT");
        if (!string.IsNullOrEmpty(reportPath))
        {
            File.WriteAllLines(reportPath, report); // every difference, where the message keeps only the first 50
        }

        Assert.True(report.Count == 0, $"{report.Count} of {paths.Count} charts differ:\n" + string.Join("\n", report.Take(50)));
    }
}
