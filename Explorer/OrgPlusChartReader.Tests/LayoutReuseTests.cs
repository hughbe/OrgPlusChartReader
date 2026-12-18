using OrgPlusChartReader.Rendering;

namespace OrgPlusChartReader.Tests;

/// <summary>A layout laid out in another layout's storage (<see cref="ChartLayout.Compute"/>'s <c>reuse</c>) comes out
/// as a new one does.</summary>
public class LayoutReuseTests
{
    private static readonly FontCatalog s_fonts = FontCatalog.Mac();
    private static readonly DateTime s_today = new(2026, 12, 18);

    private static Chart[] Samples() => OrganizationChartTests.SampleFiles()
        .Select(row => (string)row[0])
        .Select(path =>
        {
            try
            {
                var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, path))));
                ChartLayout.Compute(chart, s_fonts, today: s_today);
                return chart;
            }
            catch (Exception e) when (e is InvalidDataException or NotSupportedException)
            {
                return null;
            }
        })
        .OfType<Chart>()
        .ToArray();

    [Fact]
    public void LayingTheSameChartOutAgain_GivesWhatANewLayoutGives()
    {
        var charts = Samples();
        Assert.True(charts.Length > 500);
        foreach (var chart in charts)
        {
            var fresh = ChartLayout.Compute(chart, s_fonts, today: s_today);
            var first = ChartLayout.Compute(chart, s_fonts, today: s_today);
            var again = ChartLayout.Compute(chart, s_fonts, today: s_today, reuse: first);
            var twice = ChartLayout.Compute(chart, s_fonts, today: s_today, reuse: again);
            AssertSame(fresh, twice);
        }
    }

    [Fact]
    public void LayingEachChartOutInTheOneBefore_GivesWhatANewLayoutGives()
    {
        // Charts of other sizes leave some arrays the wrong length, which the layout makes new.
        ChartLayout? before = null;
        foreach (var chart in Samples())
        {
            var fresh = ChartLayout.Compute(chart, s_fonts, today: s_today);
            before = ChartLayout.Compute(chart, s_fonts, today: s_today, reuse: before);
            AssertSame(fresh, before);
        }
    }

    [Fact]
    public void AReusedLayout_CantBeReusedOrDrawnAgain()
    {
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Lots.opx"))));
        var first = ChartLayout.Compute(chart, s_fonts);
        _ = ChartLayout.Compute(chart, s_fonts, reuse: first);
        Assert.True(first.IsReused);
        Assert.Throws<InvalidOperationException>(() => ChartLayout.Compute(chart, s_fonts, reuse: first));
        Assert.Throws<InvalidOperationException>(() => ChartDrawing.Draw(first));
    }

    [Fact]
    public void LayingTheSameChartOutAgain_AllocatesLittle()
    {
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Lots.opx"))));
        long before = GC.GetAllocatedBytesForCurrentThread();
        var layout = ChartLayout.Compute(chart, s_fonts, today: s_today);
        long fresh = GC.GetAllocatedBytesForCurrentThread() - before;
        layout = ChartLayout.Compute(chart, s_fonts, today: s_today, reuse: layout);
        before = GC.GetAllocatedBytesForCurrentThread();
        _ = ChartLayout.Compute(chart, s_fonts, today: s_today, reuse: layout);
        long again = GC.GetAllocatedBytesForCurrentThread() - before;
        Assert.True(again < fresh / 2, $"a new layout allocated {fresh} bytes and a reused one {again}");
    }

    private static void AssertSame(ChartLayout fresh, ChartLayout reused)
    {
        Assert.Equal(fresh.Result, reused.Result);
        Assert.Equal(fresh.Boxes, reused.Boxes);
        Assert.Equal(fresh.Texts, reused.Texts);
        var a = ChartDrawing.Draw(fresh);
        var b = ChartDrawing.Draw(reused);
        Assert.Equal(a.Primitives.Select(Describe), b.Primitives.Select(Describe));
        Assert.Equal(a.Texts, b.Texts);
    }

    // A primitive's points are an array, which compares by reference.
    private static string Describe(Primitive p) =>
        $"{p.Kind} {p.Box} {p.X1},{p.Y1},{p.X2},{p.Y2} {p.Width} {p.Colour} {p.Style} {p.Item} {p.Clip} {p.Shape} " +
        $"{p.Connector} {p.Exclude} {(p.Points is { } points ? string.Join(",", points) : "")}";
}
