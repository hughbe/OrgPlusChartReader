using System.IO.Compression;
using OrgPlusChartReader.Rendering;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Checks the rasteriser against GDI's documented rules (docs/rendering/rasterising.md). There are no Windows pixels to compare
/// with, so these check the rules themselves on known primitives, and that every sample draws.
/// </summary>
public class RasterTests
{
    private static readonly FontCatalog s_fonts = FontCatalog.Mac();

    private static (Chart Chart, ChartLayout Layout, ChartDrawing Drawing) Load(string path)
    {
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, path))));
        var layout = ChartLayout.Compute(chart, s_fonts);
        return (chart, layout, ChartDrawing.Draw(layout));
    }

    private const uint White = 0xFFFFFFFF, Black = 0xFF000000;

    [Fact]
    public void AtOneViewUnitAPixel_AWideBordersPenIsCentredOnItsLine()
    {
        // At 144 dpi a view unit is a pixel. The box's 2-wide border runs along its outline's top (y = t): the pen
        // paints the rows whose centres are within 1 of it, counting its top edge and not its bottom, so t - 1 and t.
        var (_, layout, drawing) = Load("Layout/OneBox.opx");
        var raster = ChartRaster.Render(layout, drawing, s_fonts, 144);
        var box = layout.Boxes[0];
        int x = (box.OutlineLeft + box.OutlineRight) / 2, t = box.OutlineTop;
        Assert.Equal(new[] { White, Black, Black, White },
            new[] { raster[x, t - 2], raster[x, t - 1], raster[x, t], raster[x, t + 1] });
    }

    [Fact]
    public void AFill_PaintsItsRectangleWithItsLeftEdgeAndWithoutItsBottomEdge()
    {
        // A drop shadow is a filled rectangle, drawn before the box, which shows its left and bottom edges here (it
        // is 4 left and 4 down): its left edge is painted, and its bottom edge left out.
        var (_, layout, drawing) = Load("Generated/Shadow/Shadow2.opx");
        var raster = ChartRaster.Render(layout, drawing, s_fonts, 144);
        var shadow = drawing.Primitives.First(p => p.Kind == PrimitiveKind.FillRectangle && p.Colour == 0);
        int y = shadow.Y2 - 2, x = shadow.X1 + 2;
        Assert.Equal(new[] { White, Black }, new[] { raster[shadow.X1 - 1, y], raster[shadow.X1, y] });
        Assert.Equal(new[] { Black, White }, new[] { raster[x, shadow.Y2 - 1], raster[x, shadow.Y2] });
    }

    [Fact]
    public void ABitmap_IsStretchedTakingThePixelUnderEachCentre()
    {
        // PasteStretched's 64 x 32 bitmap is drawn over 100 x 72 view units, a pixel each at 144 dpi: each pixel takes
        // the source pixel under its centre, and the right and bottom edges are left out, as a fill's are.
        var (_, layout, drawing) = Load("Generated/Picture/PasteStretched.opx");
        var raster = ChartRaster.Render(layout, drawing, s_fonts, 144);
        var p = drawing.Primitives.Single(p => p.Kind == PrimitiveKind.Image);
        var image = drawing.Images[p.Item];
        var rgb = image.ToRgb();
        uint Source(int x, int y) => 0xFF000000u | (uint)rgb[3 * (y * 64 + x)] << 16 | (uint)rgb[3 * (y * 64 + x) + 1] << 8 | rgb[3 * (y * 64 + x) + 2];
        int width = p.X2 - p.X1, height = p.Y2 - p.Y1;
        foreach (var (x, y) in new[] { (0, 0), (width - 1, height - 1), (37, 11), (50, 40) })
            Assert.Equal(Source((2 * x + 1) * 64 / (2 * width), (2 * y + 1) * 32 / (2 * height)), raster[p.X1 + x, p.Y1 + y]);
        Assert.Equal(White, raster[p.X2, p.Y1 + 1]);
        Assert.Equal(White, raster[p.X1 + 1, p.Y2]);
    }

    [Fact]
    public void APicturesFrame_IsDrawnInsideItsEdgesOverThePicture()
    {
        var (_, layout, drawing) = Load("Generated/Picture/BoxDibCentred.opx");
        var raster = ChartRaster.Render(layout, drawing, s_fonts, 144);
        var frame = drawing.Primitives.Single(p => p.Kind == PrimitiveKind.Rectangle);
        int y = (frame.Y1 + frame.Y2) / 2;
        Assert.Equal(new[] { White, Black }, new[] { raster[frame.X1 - 1, y], raster[frame.X1, y] });
        Assert.Equal(new[] { Black, White }, new[] { raster[frame.X2 - 1, y], raster[frame.X2, y] });
        Assert.NotEqual(Black, raster[frame.X1 + 1, y]);
    }

    [Fact]
    public void AHairline_IsOnePixelWide()
    {
        var (_, layout, drawing) = Load("Generated/Border/Border7.opx");
        var raster = ChartRaster.Render(layout, drawing, s_fonts, 144);
        var top = drawing.Primitives.First(p => p.Kind == PrimitiveKind.Line && p.Width == 1 && p.Y1 == p.Y2);
        int x = (top.X1 + top.X2) / 2;
        Assert.Equal(new[] { White, Black, White }, new[] { raster[x, top.Y1 - 1], raster[x, top.Y1], raster[x, top.Y1 + 1] });
    }

    [Fact]
    public void Text_IsDrawnInItsColourWithinItsAdvance()
    {
        var (_, layout, drawing) = Load("Layout/OneBox.opx");
        var raster = ChartRaster.Render(layout, drawing, s_fonts, 144);
        var text = drawing.Texts.First(t => t.Box == 0 && t.Text.Length > 0);
        var size = s_fonts.GetFace(text.Face, text.Bold, text.Italic).AtHeight(text.Height);
        int width = size.TextWidth(text.Text), painted = 0;
        for (int y = text.Y - size.Ascent; y < text.Y + size.Descent; y++)
        {
            for (int x = text.X; x < text.X + width; x++)
            {
                painted += raster[x, y] == Black ? 1 : 0;
            }
        }

        // Ink covers a fair part of the text's box, and nothing is drawn just left of it.
        Assert.InRange(painted, width * size.Height / 10, width * size.Height / 2);
        Assert.Equal(White, raster[text.X - 3, text.Y - size.Ascent / 2]);
    }

    [Fact]
    public void ThePng_HoldsThePixels()
    {
        var (_, layout, drawing) = Load("Layout/OneBox.opx");
        var raster = ChartRaster.Render(layout, drawing, s_fonts, 24);
        byte[] png = raster.ToPng();
        Assert.Equal(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G' }, png.Take(4).ToArray());
        int width = png[16] << 24 | png[17] << 16 | png[18] << 8 | png[19];
        int height = png[20] << 24 | png[21] << 16 | png[22] << 8 | png[23];
        Assert.Equal((raster.Width, raster.Height), (width, height));

        // The image data: one IDAT chunk after the header, a zlib stream of unfiltered RGB rows.
        int length = png[33] << 24 | png[34] << 16 | png[35] << 8 | png[36];
        using var inflate = new DeflateStream(new MemoryStream(png, 41 + 2, length - 2 - 4), CompressionMode.Decompress);
        using var rows = new MemoryStream();
        inflate.CopyTo(rows);
        byte[] data = rows.ToArray();
        Assert.Equal(height * (1 + width * 3), data.Length);
        for (int y = 0; y < height; y += 7)
        {
            for (int x = 0; x < width; x += 5)
            {
                int at = y * (1 + width * 3) + 1 + x * 3;
                Assert.Equal(raster[x, y] & 0xFFFFFF, (uint)(data[at] << 16 | data[at + 1] << 8 | data[at + 2]));
            }
        }
    }

    public static IEnumerable<object[]> AllCharts() => LayoutTests.Charts();

    [Theory]
    [MemberData(nameof(AllCharts))]
    public void EveryChart_Draws(string path)
    {
        var (_, layout, drawing) = Load(path);
        var raster = ChartRaster.Render(layout, drawing, s_fonts, 24);
        Assert.Equal(layout.PagesAcross * layout.PageWidth / 6, raster.Width);
        Assert.Contains(raster.Pixels.ToArray(), p => p != White);
    }
}
