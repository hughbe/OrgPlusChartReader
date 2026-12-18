using OrgPlusChartReader.Rendering;

namespace OrgPlusChartReader.Benchmarks;

/// <summary>The charts each benchmark runs over, by name, and every step of the pipeline made ready for them.</summary>
internal static class Inputs
{
    public const string Lots = "Lots";
    public const string Samples = "Samples";
    public const string Columns373 = "Columns373";
    public const string Stacks433 = "Stacks433";
    public const string Chain24 = "Chain24";
    public const string Corpus = "Corpus";

    /// <summary>The inputs every run measures; the corpus too when <c>ORGPLUS_CORPUS</c> names its folder.</summary>
    public static IEnumerable<string> All()
    {
        yield return Lots;
        yield return Samples;
        yield return Columns373;
        yield return Stacks433;
        yield return Chain24;
        if (CorpusFolder != null) yield return Corpus;
    }

    public static FontCatalog Fonts { get; } = FontCatalog.Mac();

    public static string Repo { get; } = FindRepo();

    private static string? CorpusFolder =>
        Environment.GetEnvironmentVariable("ORGPLUS_CORPUS") is { Length: > 0 } folder && Directory.Exists(folder) ? folder : null;

    /// <summary>The files' bytes, read once.</summary>
    public static byte[][] Bytes(string name) => name switch
    {
        Lots => [File.ReadAllBytes(Path.Combine(Repo, "Samples", "Lots.opx"))],
        // Samples holds Samples/Generated; .ops is a style file, read like a chart (OrganizationChartTests.cs).
        Samples => Files(Path.Combine(Repo, "Samples"), [".opx", ".ops"]),
        Columns373 => [SyntheticCharts.Columns(Repo)],
        Stacks433 => [SyntheticCharts.Stacks(Repo)],
        Chain24 => [SyntheticCharts.Chain(Repo)],
        Corpus => Files(CorpusFolder ?? throw new InvalidOperationException("ORGPLUS_CORPUS is not set"), [".opx"], "sweeps", "probes"),
        _ => throw new ArgumentException($"no input named {name}", nameof(name)),
    };

    private static byte[][] Files(string folder, string[] extensions, params string[] subfolders) =>
        (subfolders.Length == 0 ? [folder] : subfolders.Select(s => Path.Combine(folder, s)))
            .Where(Directory.Exists)
            .SelectMany(f => Directory.EnumerateFiles(f, "*", SearchOption.AllDirectories))
            .Where(p => extensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase))
            // The folder is synced, and the sync makes "Name 2.opx" copies.
            .Where(p => !Path.GetFileName(p).Contains(" 2."))
            .OrderBy(p => p, StringComparer.Ordinal)
            .Select(File.ReadAllBytes)
            .ToArray();

    private static string FindRepo()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (var dir = new DirectoryInfo(start); dir != null; dir = dir.Parent)
            {
                if (File.Exists(Path.Combine(dir.FullName, "Samples", "Lots.opx"))) return dir.FullName;
            }
        }

        throw new DirectoryNotFoundException("can't find the repository (a folder holding Samples/Lots.opx) above " + AppContext.BaseDirectory);
    }
}

/// <summary>One input made ready up to <see cref="Through"/>: each array holds only the charts every earlier step took.</summary>
internal sealed class Prepared
{
    public enum Step { Bytes, Parse, Chart, Layout, Drawing }

    public byte[][] Bytes = [];
    public OrganizationChart[] Files = [];
    public Chart[] Charts = [];
    public ChartLayout[] Layouts = [];
    public ChartDrawing[] Drawings = [];

    /// <summary>How many charts came out of each step.</summary>
    public readonly Dictionary<Step, int> Counts = new();

    /// <summary>How many charts failed a step, by step: they're left out of the later ones.</summary>
    public readonly Dictionary<Step, int> Failures = new();

    public static Prepared For(string name, Step through)
    {
        var p = new Prepared { Bytes = Inputs.Bytes(name) };
        if (through >= Step.Parse) p.Files = Keep(p, Step.Parse, p.Bytes, b => new OrganizationChart(b));
        if (through >= Step.Chart) p.Charts = Keep(p, Step.Chart, p.Files, Chart.From);
        if (through >= Step.Layout)
        {
            var laid = Keep(p, Step.Layout, p.Charts, c => (Chart: c, Layout: ChartLayout.Compute(c, Inputs.Fonts)));
            p.Charts = laid.Select(x => x.Chart).ToArray();
            p.Layouts = laid.Select(x => x.Layout).ToArray();
        }

        if (through >= Step.Drawing)
        {
            var drawn = Keep(p, Step.Drawing, Enumerable.Range(0, p.Charts.Length).ToArray(),
                i => (i, Drawing: ChartDrawing.Draw(p.Layouts[i])));
            p.Charts = drawn.Select(x => p.Charts[x.i]).ToArray();
            p.Layouts = drawn.Select(x => p.Layouts[x.i]).ToArray();
            p.Drawings = drawn.Select(x => x.Drawing).ToArray();
        }

        p.Counts[Step.Bytes] = p.Bytes.Length;
        if (through >= Step.Parse) p.Counts[Step.Parse] = p.Files.Length;
        if (through >= Step.Chart) p.Counts[Step.Chart] = p.Files.Length - p.Failures.GetValueOrDefault(Step.Chart);
        if (through >= Step.Layout) p.Counts[Step.Layout] = p.Layouts.Length + p.Failures.GetValueOrDefault(Step.Drawing);
        if (through >= Step.Drawing) p.Counts[Step.Drawing] = p.Drawings.Length;

        foreach (var (step, count) in p.Failures)
        {
            Console.WriteLine($"// {name}: {count} chart(s) failed {step} and are left out of it and later steps");
        }

        return p;
    }

    private static TOut[] Keep<TIn, TOut>(Prepared p, Step step, TIn[] inputs, Func<TIn, TOut> make)
    {
        var kept = new List<TOut>(inputs.Length);
        foreach (var input in inputs)
        {
            try
            {
                kept.Add(make(input));
            }
            catch (Exception)
            {
                p.Failures[step] = p.Failures.GetValueOrDefault(step) + 1;
            }
        }

        return kept.ToArray();
    }
}
