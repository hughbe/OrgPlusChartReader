using BenchmarkDotNet.Attributes;
using OrgPlusChartReader.Rendering;

namespace OrgPlusChartReader.Benchmarks;

/// <summary>
/// Each step from a file's bytes to the list of what to draw (docs/library.md, Rendering), each over a whole input:
/// one operation is the step for every chart in it. The Charts column says how many; Mean/chart divides by it.
/// </summary>
[MemoryDiagnoser]
public class PipelineBenchmarks
{
    private Prepared _input = null!;

    [ParamsSource(nameof(Inputs))]
    public string Input { get; set; } = "";

    public static IEnumerable<string> Inputs() => Benchmarks.Inputs.All();

    [GlobalSetup(Target = nameof(Parse))]
    public void SetupParse() => _input = Prepared.For(Input, Prepared.Step.Bytes);

    [GlobalSetup(Target = nameof(BuildChart))]
    public void SetupChart() => _input = Prepared.For(Input, Prepared.Step.Parse);

    // Through the layout, so that a chart the program refuses, which the layout throws on, is left out.
    [GlobalSetup(Target = nameof(Layout))]
    public void SetupLayout() => _input = Prepared.For(Input, Prepared.Step.Layout);

    [GlobalSetup(Target = nameof(Draw))]
    public void SetupDraw() => _input = Prepared.For(Input, Prepared.Step.Layout);

    /// <summary>The bytes into the record tree: <c>new OrganizationChart(byte[])</c>.</summary>
    [Benchmark]
    public OrganizationChart? Parse()
    {
        OrganizationChart? last = null;
        foreach (var bytes in _input.Bytes)
        {
            last = new OrganizationChart(bytes);
        }

        return last;
    }

    /// <summary>The record tree into the chart model: <c>Chart.From</c>.</summary>
    [Benchmark]
    public Chart? BuildChart()
    {
        Chart? last = null;
        foreach (var file in _input.Files)
        {
            last = Chart.From(file);
        }

        return last;
    }

    /// <summary>Reading the groups, sizing, laying out, the pages and placing the shapes and connectors: <c>ChartLayout.Compute</c>.</summary>
    [Benchmark]
    public ChartLayout? Layout()
    {
        ChartLayout? last = null;
        foreach (var chart in _input.Charts)
        {
            last = ChartLayout.Compute(chart, Benchmarks.Inputs.Fonts);
        }

        return last;
    }

    /// <summary>The list of primitives: <c>ChartDrawing.Draw</c>.</summary>
    [Benchmark]
    public ChartDrawing? Draw()
    {
        ChartDrawing? last = null;
        var charts = _input.Charts;
        var layouts = _input.Layouts;
        for (int i = 0; i < charts.Length; i++)
        {
            last = ChartDrawing.Draw(layouts[i]);
        }

        return last;
    }
}

/// <summary>
/// Painting the primitives at 96 dpi: <c>ChartRaster.Render</c>. The picture holds every page across, so a wide
/// chart makes a large one. Not run over the corpus, which would take minutes.
/// </summary>
[MemoryDiagnoser]
public class RasterBenchmarks
{
    private Prepared _input = null!;

    [ParamsSource(nameof(Inputs))]
    public string Input { get; set; } = "";

    public static IEnumerable<string> Inputs() => Benchmarks.Inputs.All().Where(n => n != Benchmarks.Inputs.Corpus);

    [GlobalSetup]
    public void Setup() => _input = Prepared.For(Input, Prepared.Step.Drawing);

    [Benchmark]
    public ChartRaster? Raster()
    {
        ChartRaster? last = null;
        for (int i = 0; i < _input.Drawings.Length; i++)
        {
            last = ChartRaster.Render(_input.Layouts[i], _input.Drawings[i], Benchmarks.Inputs.Fonts);
        }

        return last;
    }
}

/// <summary>
/// Encoding a picture already painted at 96 dpi as a PNG: <c>ChartRaster.ToPng</c>. Run on one page (Lots) and on
/// the largest chart (Stacks433), three pages wide.
/// </summary>
[MemoryDiagnoser]
public class PngBenchmarks
{
    private ChartRaster[] _rasters = [];

    [Params(Benchmarks.Inputs.Lots, Benchmarks.Inputs.Stacks433)]
    public string Input { get; set; } = "";

    [GlobalSetup]
    public void Setup()
    {
        var input = Prepared.For(Input, Prepared.Step.Drawing);
        _rasters = input.Drawings.Select((d, i) => ChartRaster.Render(input.Layouts[i], d, Benchmarks.Inputs.Fonts)).ToArray();
    }

    [Benchmark]
    public byte[]? Png()
    {
        byte[]? last = null;
        foreach (var raster in _rasters)
        {
            last = raster.ToPng();
        }

        return last;
    }
}

/// <summary>
/// Writing the primitives as SVG: <c>ChartSvg.Write</c>, to a stream that keeps nothing, so only the writer's own
/// work and allocations count. Not run over the corpus.
/// </summary>
[MemoryDiagnoser]
public class SvgBenchmarks
{
    private Prepared _input = null!;

    [ParamsSource(nameof(Inputs))]
    public string Input { get; set; } = "";

    public static IEnumerable<string> Inputs() => Benchmarks.Inputs.All().Where(n => n != Benchmarks.Inputs.Corpus);

    [GlobalSetup]
    public void Setup() => _input = Prepared.For(Input, Prepared.Step.Drawing);

    [Benchmark]
    public void Svg()
    {
        for (int i = 0; i < _input.Drawings.Length; i++)
        {
            ChartSvg.Write(_input.Layouts[i], _input.Drawings[i], Benchmarks.Inputs.Fonts, Stream.Null);
        }
    }
}
