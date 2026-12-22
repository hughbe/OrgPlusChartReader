using OrgPlusChartReader.Rendering;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader.Tests;

/// <summary>The pagination and the title's layout (<see cref="Pages"/>) where the program never finishes.</summary>
public class PagesTests
{
    private static readonly FontCatalog s_fonts = FontCatalog.Installed;

    [Fact]
    public void TitleOfNegativeWidth_TakesACharacterALine()
    {
        // On a page 58 wide a title side width of 100 leaves the centre title a negative width, at which the program
        // wraps for ever (docs/rendering/text-control.md#laying-out-the-lines). The reader takes a character a line.
        var data = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Layout", "TitleWrappedInWords.opx"));
        int record = data.AsSpan().IndexOf((ReadOnlySpan<byte>)[0x20, 0x00, 0x22, 0x00, 0x22, 0x00]);
        Assert.True(record > 0);
        BitConverter.TryWriteBytes(data.AsSpan(record + 4 + 24), 100);

        var file = new OrganizationChart(data);
        var read = GroupReader.Read(file);
        var layout = GroupLayout.Open(read, s_fonts);
        var top = read.Groups[read.Root]!;
        layout.Size(top, force: true);
        layout.LayOut(top, read.SubtreeGap, force: true);
        var pages = Pages.Settle(file, read, layout);

        var title = read.Title[1]!.Value;
        Assert.Equal(72, pages.TopSide);
        Assert.Equal(22, title.LineCount);
        foreach (var line in title.Lines)
            Assert.Equal(1, line.Break);
    }

    [Fact]
    public void ChartWithNoCentreTitle_GetsThePlaceholder()
    {
        // A chart with no title section has no centre part, and the title layout gives it "Chart Title" (string 720),
        // which the control holds in one run from its creation (0x4D37AD).
        var data = Mutate.Edit(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Lots.opx")), ["delete=0x4009"]);
        var file = new OrganizationChart(data);
        var read = GroupReader.Read(file);
        Assert.False(read.Title.Has(1));

        var settled = Task.Run(() =>
        {
            var layout = GroupLayout.Open(read, s_fonts);
            var top = read.Groups[read.Root]!;
            layout.Size(top, force: true);
            layout.LayOut(top, read.SubtreeGap, force: true);
            return Pages.Settle(file, read, layout);
        });
        Assert.True(settled.Wait(TimeSpan.FromSeconds(60)), "the title layout didn't finish");

        var title = read.Title[1]!.Value;
        Assert.Equal("Chart Title"u8.ToArray(), title.Text.ToArray());
        Assert.Equal(1, title.LineCount);
    }
}
