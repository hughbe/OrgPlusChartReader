using System.Xml.Linq;
using OrgPlusChartReader.Rendering;

namespace OrgPlusChartReader.Tests;

/// <summary><see cref="ChartSvg"/>: every chart's SVG is well-formed and draws each of its primitives (docs/library.md#svg).</summary>
public class SvgTests
{
    private static readonly FontCatalog s_fonts = FontCatalog.Installed;
    private static readonly XNamespace s_svg = "http://www.w3.org/2000/svg";

    private static (ChartLayout Layout, ChartDrawing Drawing, XDocument Svg) Load(string path)
    {
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, path))));
        var layout = ChartLayout.Compute(chart, s_fonts);
        var drawing = layout.Draw();
        return (layout, drawing, XDocument.Parse(drawing.ToSvg()));
    }

    public static IEnumerable<object[]> AllCharts() => LayoutTests.Charts();

    [Theory]
    [MemberData(nameof(AllCharts))]
    public void EveryChart_IsWellFormedAndDrawsEachPrimitive(string path)
    {
        var (layout, drawing, svg) = Load(path);
        var root = svg.Root!;
        Assert.Equal($"0 0 {layout.PagesAcross * layout.PageWidth} {layout.PageHeight}", (string?)root.Attribute("viewBox"));

        int Count(PrimitiveKind kind) => drawing.Primitives.Count(p => p.Kind == kind);
        // A metafile is a group of whatever it draws, counted as the one group.
        int Elements(string name) => root.Descendants(s_svg + name).Count(e => e.Parent?.Name != s_svg + "clipPath"
            && !e.Ancestors().Any(a => (string?)a.Attribute("class") == "metafile"));
        int underlines = drawing.Primitives.Count(p => p.Kind == PrimitiveKind.Text && drawing.Texts[p.Item].Underline);
        int images = drawing.Primitives.Count(p => p.Kind == PrimitiveKind.Image && drawing.Images[p.Item] is { Width: > 0, Height: not 0 });

        Assert.Equal(Count(PrimitiveKind.Line), Elements("line"));
        Assert.Equal(Count(PrimitiveKind.Polygon), Elements("polygon"));
        Assert.Equal(Count(PrimitiveKind.PolygonOutline), Elements("polyline"));
        Assert.Equal(Count(PrimitiveKind.Arc), Elements("path"));
        Assert.Equal(Count(PrimitiveKind.Text), Elements("text"));
        Assert.Equal(images, Elements("image"));
        Assert.Equal(Count(PrimitiveKind.Metafile), root.Descendants(s_svg + "g").Count(g => (string?)g.Attribute("class") == "metafile"));
        // The page, then the fills, outlines and rounded fills, and an underline under each underlined text.
        Assert.Equal(1 + Count(PrimitiveKind.FillRectangle) + Count(PrimitiveKind.Rectangle) + Count(PrimitiveKind.RoundRectangle) + underlines,
            Elements("rect"));
    }

    [Fact]
    public void Text_PlacesEachCharacterAtItsAdvanceFromTheLayoutsStart()
    {
        // Each character of a string starts where the one before it ends, measured as GDI measures it, from the
        // layout's start: so the last character ends at the start plus the string's width.
        var (_, drawing, svg) = Load("Lots.opx");
        var texts = svg.Root!.Descendants(s_svg + "text").ToList();
        Assert.Equal(drawing.Texts.Length, texts.Count);
        for (int i = 0; i < texts.Count; i++)
        {
            var placed = drawing.Texts[drawing.Primitives.Where(p => p.Kind == PrimitiveKind.Text).ElementAt(i).Item];
            var xs = ((string)texts[i].Attribute("x")!).Split(' ').Select(int.Parse).ToArray();
            var size = s_fonts.GetFace(placed.Face, placed.Bold, placed.Italic).AtHeight(placed.Height);
            Assert.Equal(placed.Text, texts[i].Value);
            Assert.Equal(placed.Text.Length, xs.Length);
            Assert.Equal(placed.X, xs[0]);
            Assert.Equal(placed.X + size.TextWidth(placed.Text),
                xs[^1] + size.TextWidth(placed.Text[^1].ToString()));
            Assert.Equal(placed.Y, (int)texts[i].Attribute("y")!);
        }
    }

    [Fact]
    public void Clips_AreTheirRectangles_AndAShadowLeavesOutItsBox()
    {
        // A drop shadow is clipped to the page with its box cut out (docs/rendering/drawing.md#shadows).
        var (_, drawing, svg) = Load("Generated/Shadow/Shadow6.opx");
        var shadow = drawing.Primitives.First(p => p.Exclude is not null);
        var cut = shadow.Exclude!.Value;
        var path = svg.Root!.Descendants(s_svg + "clipPath").Single(c => ((string)c.Attribute("id")!).StartsWith('x'))
            .Element(s_svg + "path")!;
        Assert.Equal("evenodd", (string?)path.Attribute("clip-rule"));
        Assert.EndsWith($"M{cut.Left},{cut.Top}H{cut.Right}V{cut.Bottom}H{cut.Left}Z", (string)path.Attribute("d")!);
    }

    [Fact]
    public void Images_AreEmbeddedAsPngsOverTheirRectangles()
    {
        var (_, drawing, svg) = Load("Generated/Picture/BoxDib.opx");
        var primitive = drawing.Primitives.Single(p => p.Kind == PrimitiveKind.Image);
        var image = svg.Root!.Descendants(s_svg + "image").Single();
        Assert.Equal(primitive.X1, (int)image.Attribute("x")!);
        Assert.Equal(primitive.Y2 - primitive.Y1, (int)image.Attribute("height")!);
        var href = (string)image.Attribute("href")!;
        Assert.StartsWith("data:image/png;base64,", href);
        var png = Convert.FromBase64String(href["data:image/png;base64,".Length..]);
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, png[..4]);
    }

    [Fact]
    public void Write_StreamsTheSameDocument()
    {
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Lots.opx"))));
        var layout = ChartLayout.Compute(chart, s_fonts);
        var drawing = layout.Draw();
        using var stream = new MemoryStream();
        drawing.WriteSvg(stream);
        Assert.Equal(drawing.ToSvg(), System.Text.Encoding.UTF8.GetString(stream.ToArray()));
    }
}
