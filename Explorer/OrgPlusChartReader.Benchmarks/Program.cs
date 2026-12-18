using System.Collections.Concurrent;
using BenchmarkDotNet.Columns;
using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Jobs;
using BenchmarkDotNet.Order;
using BenchmarkDotNet.Reports;
using BenchmarkDotNet.Running;
using Perfolizer.Horology;

namespace OrgPlusChartReader.Benchmarks;

// dotnet run -c Release --project Explorer/OrgPlusChartReader.Benchmarks [-- --filter '*Layout*']
// Set ORGPLUS_CORPUS to the corpus folder (Harness/.cache/corpus) to run the pipeline over it too.
public static class Program
{
    public static void Main(string[] args)
    {
        if (args is ["--write-synthetic", var folder])
        {
            // The large charts the benchmarks build, written out to open or compare with trees.build's.
            Directory.CreateDirectory(folder);
            File.WriteAllBytes(Path.Combine(folder, "Columns373.opx"), SyntheticCharts.Columns(Inputs.Repo));
            File.WriteAllBytes(Path.Combine(folder, "Stacks433.opx"), SyntheticCharts.Stacks(Inputs.Repo));
            File.WriteAllBytes(Path.Combine(folder, "Chain24.opx"), SyntheticCharts.Chain(Inputs.Repo));
            return;
        }

        var config = DefaultConfig.Instance
            .AddColumn(new ChartsColumn(), new PerChartColumn())
            .WithOrderer(new DefaultOrderer(SummaryOrderPolicy.Declared, MethodOrderPolicy.Declared));

        // A short job unless the command line names one (--job short, --job default, ...): the whole run takes a
        // few minutes, and runs vary more from one to the next than within one.
        if (!args.Any(a => a is "--job" or "-j" || a.StartsWith("--job=", StringComparison.Ordinal)))
        {
            config = config.AddJob(Job.Default
                .WithWarmupCount(3)
                .WithIterationCount(6)
                .WithIterationTime(TimeInterval.FromMilliseconds(250))
                .WithId("Short")
                .AsDefault());
        }

        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args, config);
    }
}

/// <summary>How many charts one operation goes through: the input's charts that every earlier step took.</summary>
internal sealed class ChartsColumn : IColumn
{
    private static readonly ConcurrentDictionary<string, Prepared> s_prepared = new();

    public static int Count(BenchmarkCase benchmarkCase)
    {
        if (!benchmarkCase.Parameters.Items.Any(p => p.Name == "Input"))
        {
            return 1; // a benchmark of something other than the pipeline's inputs
        }

        string input = (string)benchmarkCase.Parameters["Input"];
        var prepared = s_prepared.GetOrAdd(input, name => Prepared.For(name, Prepared.Step.Drawing));
        var step = benchmarkCase.Descriptor.WorkloadMethod.Name switch
        {
            nameof(PipelineBenchmarks.Parse) => Prepared.Step.Bytes,
            nameof(PipelineBenchmarks.BuildChart) => Prepared.Step.Parse,
            nameof(PipelineBenchmarks.Layout) => Prepared.Step.Chart,
            nameof(PipelineBenchmarks.Draw) => Prepared.Step.Layout,
            _ => Prepared.Step.Drawing,
        };
        return prepared.Counts[step];
    }

    public string Id => nameof(ChartsColumn);
    public string ColumnName => "Charts";
    public bool AlwaysShow => true;
    public ColumnCategory Category => ColumnCategory.Params;
    public int PriorityInCategory => 1;
    public bool IsNumeric => true;
    public UnitType UnitType => UnitType.Dimensionless;
    public string Legend => "Charts one operation goes through";
    public bool IsDefault(Summary summary, BenchmarkCase benchmarkCase) => false;
    public bool IsAvailable(Summary summary) => true;
    public string GetValue(Summary summary, BenchmarkCase benchmarkCase) => Count(benchmarkCase).ToString("N0");
    public string GetValue(Summary summary, BenchmarkCase benchmarkCase, SummaryStyle style) => GetValue(summary, benchmarkCase);
    public override string ToString() => ColumnName;
}

/// <summary>The mean time for one chart: Mean divided by Charts.</summary>
internal sealed class PerChartColumn : IColumn
{
    public string Id => nameof(PerChartColumn);
    public string ColumnName => "Mean/chart";
    public bool AlwaysShow => true;
    public ColumnCategory Category => ColumnCategory.Statistics;
    public int PriorityInCategory => 10;
    public bool IsNumeric => true;
    public UnitType UnitType => UnitType.Time;
    public string Legend => "Mean divided by Charts";
    public bool IsDefault(Summary summary, BenchmarkCase benchmarkCase) => false;
    public bool IsAvailable(Summary summary) => true;

    public string GetValue(Summary summary, BenchmarkCase benchmarkCase) =>
        GetValue(summary, benchmarkCase, SummaryStyle.Default);

    public string GetValue(Summary summary, BenchmarkCase benchmarkCase, SummaryStyle style)
    {
        var statistics = summary[benchmarkCase]?.ResultStatistics;
        int count = ChartsColumn.Count(benchmarkCase);
        if (statistics == null || count == 0) return "NA";
        double nanoseconds = statistics.Mean / count;
        return nanoseconds switch
        {
            < 1e3 => $"{nanoseconds:N1} ns",
            < 1e6 => $"{nanoseconds / 1e3:N2} μs",
            _ => $"{nanoseconds / 1e6:N3} ms",
        };
    }

    public override string ToString() => ColumnName;
}
