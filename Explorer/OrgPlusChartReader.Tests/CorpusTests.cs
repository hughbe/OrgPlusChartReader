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
    public void Corpus_IsWrittenBackAsItWasRead()
    {
        string? folder = Environment.GetEnvironmentVariable("ORGPLUS_CORPUS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        var differ = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(Directory.EnumerateFiles(folder, "*.opx", SearchOption.AllDirectories), path =>
        {
            var data = File.ReadAllBytes(path);
            if (!data.AsSpan().SequenceEqual(new OrganizationChart(data).ToBytes()))
            {
                differ.Add(path);
            }
        });
        Assert.True(differ.IsEmpty, $"{differ.Count} charts were written back differently, such as {differ.FirstOrDefault()}");
    }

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
        var progress = Progress(paths.Count, differ);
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

            progress();
        });

        var report = differ.OrderBy(s => s, StringComparer.Ordinal).ToList();
        string? reportPath = Environment.GetEnvironmentVariable("ORGPLUS_CORPUS_REPORT");
        if (!string.IsNullOrEmpty(reportPath))
        {
            File.WriteAllLines(reportPath, report); // every difference, where the message keeps only the first 50
        }

        Assert.True(report.Count == 0, $"{report.Count} of {paths.Count} charts differ:\n" + string.Join("\n", report.Take(50)));
    }

    /// <summary>
    /// A step to call after each chart, which with <c>ORGPLUS_CORPUS_PROGRESS</c> set appends a line to that file at
    /// every 5% of the charts: how many are done and how many differ.
    /// </summary>
    private static Action Progress(int total, System.Collections.Concurrent.ConcurrentBag<string> differ)
    {
        string? file = Environment.GetEnvironmentVariable("ORGPLUS_CORPUS_PROGRESS");
        if (string.IsNullOrEmpty(file))
            return static () => { };
        int done = 0, step = Math.Max(1, total / 20);
        var gate = new object();
        return () =>
        {
            int n = Interlocked.Increment(ref done);
            if (n % step == 0 || n == total)
            {
                lock (gate)
                    File.AppendAllText(file, $"{n} of {total} ({100L * n / total}%), {differ.Count} differ\n");
            }
        };
    }

    /// <summary>
    /// The corpus drawn from its groups (ChartDrawing.Groups.cs) against what the program printed, with each chart's
    /// anchor from a recording of the program opening it (<c>ORGPLUS_OPENED</c>, see <see cref="OpenedTests"/>).
    /// </summary>
    [Fact]
    public void CorpusGroups_MatchTheProgram()
    {
        string? folder = Environment.GetEnvironmentVariable("ORGPLUS_CORPUS");
        string? opened = Environment.GetEnvironmentVariable("ORGPLUS_OPENED");
        if (string.IsNullOrEmpty(folder) || string.IsNullOrEmpty(opened))
        {
            return;
        }

        var anchors = new Dictionary<string, (int X, int Y, DateTime? Today)>(StringComparer.Ordinal);
        using (var stream = new System.IO.Compression.GZipStream(File.OpenRead(opened), System.IO.Compression.CompressionMode.Decompress))
        using (var document = JsonDocument.Parse(stream))
        {
            foreach (var c in document.RootElement.EnumerateArray())
            {
                if (!c.TryGetProperty("anchor", out var anchor))
                    continue;
                string chart = c.GetProperty("chart").GetString()!;
                int at = chart.IndexOf("corpus/", StringComparison.Ordinal);
                if (at < 0)
                    continue;
                DateTime? today = c.TryGetProperty("today", out var day) ? DateTime.Parse(day.GetString()!) : null;
                anchors[chart[(at + "corpus/".Length)..]] = (anchor[0].GetInt32(), anchor[1].GetInt32(), today);
            }
        }

        var paths = Directory.EnumerateFiles(folder, "*.opx", SearchOption.AllDirectories)
            .Where(p => File.Exists(p + ".json") && !Path.GetFileName(p).Contains(" 2.")
                && anchors.ContainsKey(Path.GetRelativePath(folder, p)))
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToList();
        Assert.NotEmpty(paths);
        var differ = new System.Collections.Concurrent.ConcurrentBag<string>();
        Parallel.ForEach(paths, path =>
        {
            string name = Path.GetRelativePath(folder, path);
            try
            {
                using var document = JsonDocument.Parse(File.ReadAllBytes(path + ".json"));
                var golden = document.RootElement.EnumerateObject().First().Value;
                var (x, y, today) = anchors[name];
                var (missing, extra) = LayoutTests.GroupPictures(File.ReadAllBytes(path), golden, x, y, today);
                if (missing.Count != 0 || extra.Count != 0)
                {
                    differ.Add($"{name}: {string.Join("; ", missing.Take(2).Select(s => "only program: " + s).Concat(extra.Take(2).Select(s => "only ours: " + s)))}");
                }
            }
            catch (Exception e)
            {
                differ.Add($"{name}: {e.GetType().Name} {e.Message}");
            }
        });

        var report = differ.OrderBy(s => s, StringComparer.Ordinal).ToList();
        string? reportPath = Environment.GetEnvironmentVariable("ORGPLUS_CORPUS_REPORT");
        if (!string.IsNullOrEmpty(reportPath))
        {
            File.WriteAllLines(reportPath, report);
        }

        Assert.True(report.Count == 0, $"{report.Count} of {paths.Count} charts differ:\n" + string.Join("\n", report.Take(50)));
    }
}
