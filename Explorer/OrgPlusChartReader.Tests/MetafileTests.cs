using System.Buffers.Binary;
using System.Text;
using System.Xml.Linq;
using OrgPlusChartReader.Rendering;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Metafile pictures (docs/rendering/shapes.md#pictures): drawn over the picture's rectangle as the program plays them
/// on screen, and left out of a drawing made to match its print. The metafiles here take the place of the one in
/// BoxMetafile.opx, whose picture is 144 x 72 and is shown 200 x 100.
/// </summary>
public class MetafileTests
{
    private static readonly FontCatalog s_fonts = FontCatalog.Installed;
    private static readonly XNamespace s_svg = "http://www.w3.org/2000/svg";
    private const uint White = 0xFFFFFFFF, Black = 0xFF000000, Red = 0xFFFF0000, Green = 0xFF00FF00, Blue = 0xFF0000FF;

    private static byte[] Record(int function, params int[] words)
    {
        var record = new byte[6 + 2 * words.Length];
        BinaryPrimitives.WriteInt32LittleEndian(record, 3 + words.Length);
        BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(4), (ushort)function);
        for (int i = 0; i < words.Length; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(record.AsSpan(6 + 2 * i), unchecked((ushort)words[i]));
        return record;
    }

    private static int[] Words(byte[] bytes) =>
        Enumerable.Range(0, bytes.Length / 2).Select(i => (int)BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(2 * i))).ToArray();

    private static byte[] Metafile(params byte[][] records)
    {
        var body = records.Append(Record(0)).SelectMany(r => r).ToArray();
        var header = new byte[18];
        ReadOnlySpan<ushort> words = [1, 9, 0x300, (ushort)(9 + body.Length / 2), 0, 16];
        for (int i = 0; i < words.Length; i++)
            BinaryPrimitives.WriteUInt16LittleEndian(header.AsSpan(2 * i), words[i]);
        return [.. header, .. body];
    }

    // A window of the shown rectangle's own size, so a unit is a view unit and at 144 dpi a pixel.
    private static readonly byte[] s_window = Record(0x020C, 100, 200);
    private static readonly byte[] s_noPen = Record(0x02FA, 5, 0, 0, 0, 0);

    private static byte[] Brush(int colour) => Record(0x02FC, 0, colour & 0xFFFF, colour >> 16, 0);

    private static byte[] Select(int index) => Record(0x012D, index);

    private static ChartDrawing Draw(byte[]? metafile, string name = "BoxMetafile", bool printed = false)
    {
        var chart = new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, $"Generated/Picture/{name}.opx")));
        if (metafile is not null)
            chart.EnumerateRecords().OfType<PictureDataRecord>().Single().Data = metafile;
        return ChartLayout.Compute(chart, s_fonts).Draw(printed);
    }

    // The picture's pixels at 144 dpi, 200 across and 100 down.
    private static Func<int, int, uint> Pixels(params byte[][] records)
    {
        var drawing = Draw(Metafile(records));
        var at = drawing.Primitives.Single(p => p.Kind == PrimitiveKind.Metafile);
        var raster = drawing.Rasterize(144);
        return (x, y) => raster[at.X1 + x, at.Y1 + y];
    }

    private static XElement Svg(params byte[][] records) => XDocument.Parse(Draw(Metafile(records)).ToSvg()).Root!;

    [Theory]
    [InlineData("BoxMetafile", 144, 72, 200, 100)]
    [InlineData("BoxMetafileUnsized", 50, 50, 100, 100)]
    public void APicture_IsPlayedInsideItsFrame_ButNotPrinted(string name, int width, int height, int shownWidth, int shownHeight)
    {
        var drawing = Draw(null, name);
        var picture = drawing.Primitives.Single(p => p.Kind == PrimitiveKind.Metafile);
        Assert.Equal((shownWidth, shownHeight), (picture.X2 - picture.X1, picture.Y2 - picture.Y1));
        var metafile = drawing.Metafiles[picture.Item];
        Assert.Equal((width, height), (metafile.Width, metafile.Height));

        var printed = Draw(null, name, printed: true);
        Assert.Empty(printed.Metafiles);
        Assert.Equal(drawing.Primitives.Where(p => p.Kind != PrimitiveKind.Metafile).Select(p => p.Kind), printed.Primitives.Select(p => p.Kind));
    }

    [Fact]
    public void TheSample_DrawsItsRectangleAndEllipse()
    {
        // SMALL_WMF (orgharness.generate): a window of 1000 x 500 with a rectangle at 10, 10 to 990, 490 and an
        // ellipse at 200, 100 to 800, 400, here a fifth of that.
        var drawing = Draw(null);
        var at = drawing.Primitives.Single(p => p.Kind == PrimitiveKind.Metafile);
        var raster = drawing.Rasterize(144);
        Assert.Equal(Black, raster[at.X1 + 100, at.Y1 + 2]); // the rectangle's top
        Assert.Equal(Black, raster[at.X1 + 2, at.Y1 + 50]); // and its left
        Assert.Equal(Black, raster[at.X1 + 100, at.Y1 + 20]); // the ellipse's top
        Assert.Equal(White, raster[at.X1 + 100, at.Y1 + 50]);
        Assert.Equal(2, XDocument.Parse(drawing.ToSvg()).Descendants(s_svg + "path").Count(p => (string?)p.Attribute("fill") == "none"));
    }

    [Fact]
    public void WithoutAWindow_ThePicturesOwnSizeIsTheWindow()
    {
        // 72 x 36 of the picture's 144 x 72: the left and top halves of the shown rectangle.
        var pixel = Pixels(s_noPen, Select(0), Brush(0x0000FF), Select(1), Record(0x041B, 36, 72, 0, 0));
        Assert.Equal((Red, White, White), (pixel(98, 48), pixel(102, 48), pixel(98, 52)));
    }

    [Fact]
    public void ObjectsTakeTheLowestFreeSlot_AndRestoreDcBringsBackWhatWasSelected()
    {
        var pixel = Pixels(s_window, s_noPen, Select(0), Brush(0x0000FF), Brush(0x00FF00), Select(1),
            Record(0x001E), Record(0x01F0, 2), Brush(0xFF0000), Select(2), // blue takes green's slot
            Record(0x041B, 50, 50, 0, 0),
            Record(0x0127, -1), Record(0x041B, 50, 150, 0, 100));
        Assert.Equal((Blue, Red), (pixel(25, 25), pixel(125, 25)));
    }

    [Fact]
    public void RestoreDc_GoesToTheSaveItNumbers_AndPassesOverOneThatIsntThere()
    {
        var pixel = Pixels(s_window, s_noPen, Select(0), Brush(0x0000FF), Brush(0x00FF00), Brush(0xFF0000),
            Select(1), Record(0x001E), Select(2), Record(0x001E), Select(3),
            Record(0x0127, -3), Record(0x041B, 50, 50, 0, 0), // only two saves: nothing is restored
            Record(0x0127, 1), Record(0x041B, 50, 150, 0, 100)); // the first save, the second dropped with it
        Assert.Equal((Blue, Red), (pixel(25, 25), pixel(125, 25)));
    }

    [Fact]
    public void AClipHoldsForWhatFollows_AndThePictureStaysInsideItsRectangle()
    {
        var pixel = Pixels(s_window, s_noPen, Select(0), Brush(0x0000FF), Select(1),
            Record(0x0416, 60, 60, 20, 20), Record(0x041B, 200, 400, -50, -50));
        Assert.Equal((Red, White, White), (pixel(40, 40), pixel(10, 40), pixel(70, 40)));

        pixel = Pixels(s_window, s_noPen, Select(0), Brush(0x0000FF), Select(1), Record(0x041B, 200, 400, -50, -50));
        // The frame is drawn over the picture's edge.
        Assert.Equal((Red, Red), (pixel(2, 2), pixel(197, 97)));
        Assert.NotEqual(Red, pixel(-1, 50));
        Assert.NotEqual(Red, pixel(200, 50));
    }

    [Theory]
    [InlineData(1, White)] // ALTERNATE leaves the overlap out
    [InlineData(2, Red)] // WINDING fills it
    public void APolyPolygon_FillsByTheModeSet(int mode, uint overlap)
    {
        var pixel = Pixels(s_window, s_noPen, Select(0), Brush(0x0000FF), Select(1), Record(0x0106, mode),
            Record(0x0538, 2, 4, 4, 0, 0, 90, 0, 90, 90, 0, 90, 30, 30, 60, 30, 60, 60, 30, 60));
        Assert.Equal((Red, overlap), (pixel(10, 10), pixel(45, 45)));
    }

    [Fact]
    public void Curves_RunAnticlockwiseFromTheStartPointToTheEnd()
    {
        // From three o'clock to twelve: the top right quarter of the circle about 50, 50.
        int[] quarter = [0, 50, 50, 100, 90, 90, 10, 10];
        var pie = Pixels(s_window, s_noPen, Select(0), Brush(0x0000FF), Select(1), Record(0x081A, quarter));
        Assert.Equal((Red, Red, White, White), (pie(55, 45), pie(70, 30), pie(45, 45), pie(55, 55)));
        var chord = Pixels(s_window, s_noPen, Select(0), Brush(0x0000FF), Select(1), Record(0x0830, quarter));
        Assert.Equal((White, Red), (chord(55, 45), chord(75, 27)));
        var arc = Pixels(s_window, Record(0x02FA, 0, 4, 0, 0, 0), Select(0), Record(0x0817, quarter));
        Assert.Equal((Black, White, White), (arc(78, 22), arc(55, 45), arc(22, 78)));
    }

    [Fact]
    public void Lines_FollowTheCurrentPosition_AtTheWidthOfThePen()
    {
        var pixel = Pixels(s_window, Record(0x02FA, 0, 6, 0, 0x00FF, 0), Select(0), Record(0x0214, 20, 10), Record(0x0213, 20, 100),
            Record(0x0213, 80, 100));
        Assert.Equal((Red, Red, Red, White), (pixel(50, 18), pixel(50, 21), pixel(100, 50), pixel(50, 26)));
        // A pen of width 0 keeps its width at any scale.
        var stroke = Svg(s_window, Record(0x0214, 20, 10), Record(0x0213, 20, 100)).Descendants(s_svg + "path").Single();
        Assert.Equal("non-scaling-stroke", (string?)stroke.Attribute("vector-effect"));
    }

    private static byte[] Font(int height, string face)
    {
        var font = new byte[50];
        BinaryPrimitives.WriteInt16LittleEndian(font, (short)height);
        BinaryPrimitives.WriteInt16LittleEndian(font.AsSpan(8), 700);
        font[11] = 1; // underlined
        Encoding.ASCII.GetBytes(face).CopyTo(font, 18);
        return Record(0x02FB, Words(font));
    }

    [Fact]
    public void Text_StandsWhereItsAlignmentAndAdvancesPutIt()
    {
        var size = s_fonts.GetFace("Arial", true, false).AtHeight(-20);
        int[] ab = Words("AB"u8.ToArray());
        var svg = Svg(s_window, Font(-20, "Arial"), Select(0), Record(0x0102, 1), Record(0x0209, 0x00FF, 0),
            Record(0x0521, [2, .. ab, 10, 20]), // TextOut, by its top left
            Record(0x012E, 24), Record(0x0A32, [60, 20, 2, 0, .. ab, 30, 30])); // ExtTextOut on its baseline, 30 apart
        var drawing = Draw(null);
        var at = drawing.Primitives.Single(p => p.Kind == PrimitiveKind.Metafile);
        var texts = svg.Descendants(s_svg + "g").Single(g => (string?)g.Attribute("class") == "metafile").Descendants(s_svg + "text").ToList();
        Assert.Equal(2, texts.Count);
        Assert.All(texts, t => Assert.Equal(("AB", "bold"), (t.Value, (string?)t.Attribute("font-weight"))));
        Assert.Equal(at.Y1 + 10 + size.Ascent, (double)texts[0].Attribute("y")!, 3);
        Assert.Equal(at.Y1 + 60, (double)texts[1].Attribute("y")!, 3);
        Assert.Equal([at.X1 + 20, at.X1 + 20 + size.CharWidth((byte)'A')], ((string)texts[0].Attribute("x")!).Split(' ').Select(int.Parse));
        Assert.Equal([at.X1 + 20, at.X1 + 50], ((string)texts[1].Attribute("x")!).Split(' ').Select(int.Parse));

        // The raster has its ink there too, on the opaque background when the mode is left as it starts.
        var pixel = Pixels(s_window, Font(-20, "Arial"), Select(0), Record(0x0201, 0xFF00, 0), Record(0x0209, 0x00FF, 0),
            Record(0x0521, [2, .. ab, 10, 20]));
        var inside = Enumerable.Range(20, size.TextWidth("AB")).SelectMany(x => Enumerable.Range(10, size.Height - 1).Select(y => pixel(x, y))).ToHashSet();
        Assert.Contains(Red, inside);
        Assert.Contains(Green, inside);
        Assert.DoesNotContain(White, inside);
    }

    // A 2 x 2 bitmap of 24 bits, stored bottom row first: red and green above, blue and black below.
    private static byte[] Bitmap()
    {
        var bitmap = new byte[40 + 16];
        BinaryPrimitives.WriteInt32LittleEndian(bitmap, 40);
        BinaryPrimitives.WriteInt32LittleEndian(bitmap.AsSpan(4), 2);
        BinaryPrimitives.WriteInt32LittleEndian(bitmap.AsSpan(8), 2);
        bitmap[12] = 1;
        bitmap[14] = 24;
        bitmap[40] = 0xFF; // blue
        bitmap[48 + 2] = 0xFF; // red
        bitmap[48 + 4] = 0xFF; // green
        return bitmap;
    }

    [Fact]
    public void Bitmaps_StretchTheirSourceRectangleOverTheDestination()
    {
        int[] copy = [0x0020, 0x00CC], bitmap = Words(Bitmap());
        // StretchDIBits: usage, source height, width, y and x, then the destination's.
        var whole = Pixels(s_window, Record(0x0F43, [.. copy, 0, 2, 2, 0, 0, 40, 40, 10, 10, .. bitmap]));
        Assert.Equal((Red, Green, Blue, Black, White), (whole(15, 15), whole(45, 15), whole(15, 45), whole(45, 45), whole(55, 45)));
        // Its source counts rows from the bottom: row 0 is the lower one.
        var row = Pixels(s_window, Record(0x0F43, [.. copy, 0, 1, 2, 0, 0, 40, 40, 10, 10, .. bitmap]));
        Assert.Equal((Blue, Black, White), (row(15, 30), row(45, 30), row(15, 55)));
        // DIBStretchBlt has no usage and counts from the top.
        row = Pixels(s_window, Record(0x0B41, [.. copy, 1, 2, 0, 0, 40, 40, 10, 10, .. bitmap]));
        Assert.Equal((Red, Green), (row(15, 30), row(45, 30)));
        // A width below 0 mirrors it.
        var mirrored = Pixels(s_window, Record(0x0F43, [.. copy, 0, 2, 2, 0, 0, 40, -40, 10, 50, .. bitmap]));
        Assert.Equal((Green, Red), (mirrored(15, 15), mirrored(45, 15)));
        Assert.Single(Svg(s_window, Record(0x0F43, [.. copy, 0, 2, 2, 0, 0, 40, -40, 10, 50, .. bitmap])).Descendants(s_svg + "image"));
    }

    [Fact]
    public void ADamagedMetafile_DrawsWhatItCan()
    {
        var good = new[] { s_window, s_noPen, Select(0), Brush(0x0000FF), Select(1), Record(0x041B, 50, 50, 0, 0) };
        byte[][] bad =
        [
            Record(0x0324, 30000), Record(0x0325, -5), Record(0x0538, -1), Record(0x0538, 3, 9000, -9000, 5), Record(0x0538),
            Record(0x0521, -1), Record(0x0521, 9000), Record(0x0A32, 0, 0, -4, 0), Record(0x0A32, 0, 0, 5, 6), Record(0x012D, -1),
            Record(0x01F0, 99), Record(0x061D), Record(0x041F), Record(0x0F43), Record(0x020C, 0, 0), Record(0x0410, 0, 0, 0, 0),
            Record(0x0127, 0), Record(0x0127, -32768), Record(0x02FB, 5), Record(0x01F0, 0), Record(0x0817), Record(0x061C),
            Record(0x0F43, [0x20, 0xCC, 0, 1, 1, 0, 0, 5, 5, 0, 0, .. Enumerable.Repeat(0xFFFF, 30)]),
            Record(0x0F43, [0x20, 0xCC, 0, 1, 1, 0, 0, 5, 5, 0, 0, 40, 0, 0xFFFF, 0x7FFF, 0xFFFF, 0x7FFF, 1, 24, .. new int[20]]),
            Record(0x0F43, [0x20, 0xCC, 0, 1, 1, 0, 0, 5, 5, 0, 0, 40, 0, 100, 0, 100, 0, 1, 8, .. new int[14]]),
        ];
        Assert.Equal(Red, Pixels([.. bad, .. good])(25, 25));
        Svg([.. bad, .. good]);

        // Cut short anywhere, or with a record longer than the file.
        byte[] whole = Metafile(good);
        for (int length = 0; length < whole.Length; length++)
            Draw(whole[..length]).ToPng(36);
        whole[18] = 0xFF;
        Draw(whole).ToPng(36);
    }
}
