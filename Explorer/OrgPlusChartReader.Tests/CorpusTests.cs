using System.Text.Json;
using OrgPlusChartReader.Rendering;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Checks the layout against the program on a corpus too large to keep in the repository: thousands of charts made with
/// Harness/orgharness/trees and sweeps, each beside the picture the program printed for it (`name.opx` and
/// `name.opx.json`, as Harness/orgharness/goldens.py writes them). Set ORGPLUS_CORPUS to the folder to run it, such as
/// Harness/.cache/corpus; without it the test does nothing. Set ORGPLUS_CORPUS_REPORT to a file path to have every
/// differing chart written there, and ORGPLUS_CORPUS_ALL=1 to list each one's every differing primitive.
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
        bool all = Environment.GetEnvironmentVariable("ORGPLUS_CORPUS_ALL") == "1"; // every difference, not the first two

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
                    int take = all ? int.MaxValue : 2;
                    var onlyProgram = expected.Except(actual).Take(take).Select(s => "only program: " + s);
                    var onlyOurs = actual.Except(expected).Take(take).Select(s => "only ours: " + s);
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
