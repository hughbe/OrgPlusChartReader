using System.Text.Json;
using OrgPlusChartReader.Rendering;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Checks the layout against how Microsoft Organization Chart itself lays charts out: Data/layouts.json holds the
/// outline of every box the program prints for each sample (made by Harness/orgharness/goldens.py).
/// </summary>
public class LayoutTests
{
    private static readonly FontCatalog s_fonts = FontCatalog.Mac();

    private static readonly Lazy<Dictionary<string, JsonElement>> s_goldens = new(() =>
    {
        using var stream = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "layouts.json"));
        var document = JsonDocument.Parse(stream);
        return document.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => p.Value.Clone());
    });

    /// <summary>Every chart the program printed for the goldens.</summary>
    public static IEnumerable<object[]> Charts() => s_goldens.Value.Keys.OrderBy(p => p, StringComparer.Ordinal)
        .Select(p => new object[] { p });

    private static Chart Load(string path) =>
        Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, path))));

    [Fact]
    public void AChartFromAnotherEdition_IsMarkedAndHasItsLineShadow()
    {
        // OPS/3DGOLD.OPS was written by another Org Plus edition (0x0002 offset 2 is 2), so the chart is the program's
        // conversion of it (docs/format/versions.md#opening-a-chart-from-another-edition); its groups' lines keep a
        // raised-frame shadow of 1 (docs/rendering/connecting-lines.md).
        var gold = Load("OPS/3DGOLD.OPS");
        Assert.True(gold.FromOtherEdition);
        Assert.All(gold.Groups, g => Assert.Equal(ShadowRecord.ShadowType.RaisedFrame, g.LineShadow?.Type));
        var lots = Load("Lots.opx");
        Assert.False(lots.FromOtherEdition);
        Assert.All(lots.Groups, g => Assert.Null(g.LineShadow)); // type 0: none
    }

    private static (int, int, int, int) Segment(int x1, int y1, int x2, int y2) =>
        (Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2));

    private static readonly Lazy<Dictionary<string, JsonElement>> s_opened = new(() =>
    {
        using var stream = new System.IO.Compression.GZipStream(
            File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "opened.json.gz")), System.IO.Compression.CompressionMode.Decompress);
        return JsonDocument.Parse(stream).RootElement.EnumerateArray()
            .Where(c => c.TryGetProperty("anchor", out _))
            .ToDictionary(c => c.GetProperty("chart").GetString()!["Samples/".Length..], c => c.Clone());
    });

    /// <summary>The charts the program printed that it also opened with its paint walk recorded.</summary>
    public static IEnumerable<object[]> WalkedCharts() => s_goldens.Value.Keys.Where(s_opened.Value.ContainsKey)
        .OrderBy(p => p, StringComparer.Ordinal).Select(p => new object[] { p });

    /// <summary>
    /// The program's picture against the chart as the layout draws it, with the top group where the program's walk
    /// started it.
    /// </summary>
    [Theory]
    [MemberData(nameof(WalkedCharts))]
    public void GroupPicture_MatchesTheProgram(string path)
    {
        var c = s_opened.Value[path];
        DateTime? today = c.TryGetProperty("today", out var day) ? DateTime.Parse(day.GetString()!) : null;
        var anchor = c.GetProperty("anchor");
        var (missing, extra) = GroupPictures(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, path)), s_goldens.Value[path],
            anchor[0].GetInt32(), anchor[1].GetInt32(), today);
        Assert.True(missing.Count == 0 && extra.Count == 0,
            $"missing:\n  {string.Join("\n  ", missing)}\nextra:\n  {string.Join("\n  ", extra)}");
    }

    /// <summary>
    /// What the program printed that the layout's drawing doesn't, and what it draws that the program didn't, with the
    /// anchor the program used (<paramref name="x"/>, <paramref name="y"/>) when ours differs. <paramref name="change"/>
    /// may change the groups after they are laid out, before they are drawn.
    /// </summary>
    internal static (List<string> Missing, List<string> Extra) GroupPictures(byte[] file, JsonElement golden, int x, int y,
        DateTime? today, Action<Rendering.Layout.Group?[]>? change = null)
    {
        var chart = Chart.From(new OrganizationChart(file));
        var layout = ChartLayout.Compute(chart, s_fonts, today: today);
        change?.Invoke(layout.Read.Groups);
        var (expected, actual) = Pictures(chart, golden, layout);
        var only = (Missing: expected.Except(actual).ToList(), Extra: actual.Except(expected).ToList());
        if (layout.Pages.AnchorX != x || layout.Pages.AnchorY != y)
        {
            only.Missing.Insert(0, $"anchor {x},{y}");
            only.Extra.Insert(0, $"anchor {layout.Pages.AnchorX},{layout.Pages.AnchorY}");
        }

        return only;
    }

    [Theory]
    [MemberData(nameof(Charts))]
    public void Picture_MatchesTheProgram(string path)
    {
        var chart = Load(path);
        var (expected, actual) = Pictures(chart, s_goldens.Value[path], ChartLayout.Compute(chart, s_fonts));
        Assert.Equal(expected, actual);
    }

    /// <summary>
    /// The picture the program printed (a golden from Harness/orgharness/goldens.py) and the one the layout draws, each
    /// as a sorted list of primitives, for comparing.
    /// </summary>
    internal static (List<string> Expected, List<string> Actual) Pictures(Chart chart, JsonElement golden) =>
        Pictures(chart, golden, ChartLayout.Compute(chart, s_fonts));

    internal static (List<string> Expected, List<string> Actual) Pictures(Chart chart, JsonElement golden, ChartLayout layout)
    {
        // The program prints the whole chart, however many pages it takes.
        var drawing = layout.Draw(new Rendering.Layout.Bounds(0, 0, 20 * 1224, 10 * 1584), printed: true);

        string Line(int x1, int y1, int x2, int y2, int width, int colour, string clip)
        {
            var (l, t, r, b) = Segment(x1, y1, x2, y2);
            return $"line {l},{t},{r},{b} {width}/{colour:X6}{clip}";
        }

        var expected = new List<string>();
        foreach (var b in golden.GetProperty("boxes").EnumerateArray().Select(b => b.EnumerateArray().ToArray()))
        {
            expected.Add($"fill {b[0].GetInt32()},{b[1].GetInt32()},{b[2].GetInt32()},{b[3].GetInt32()} {b[5][1].GetInt32():X6}");
        }

        foreach (var line in golden.GetProperty("lines").EnumerateArray())
        {
            string clip = line.GetArrayLength() > 3
                ? $" clip {line[3][0].GetInt32()},{line[3][1].GetInt32()},{line[3][2].GetInt32()},{line[3][3].GetInt32()}"
                : "";
            expected.Add(Line(line[0][0].GetInt32(), line[0][1].GetInt32(), line[1][0].GetInt32(), line[1][1].GetInt32(),
                line[2][1].GetInt32(), line[2][2].GetInt32(), clip));
        }

        foreach (var t in golden.GetProperty("texts").EnumerateArray())
        {
            expected.Add($"text {t[0].GetInt32()},{t[1].GetInt32()} {t[2].GetString()}");
        }

        string Clip(JsonElement item, int at) => item.GetArrayLength() > at
            ? $" clip {item[at][0].GetInt32()},{item[at][1].GetInt32()},{item[at][2].GetInt32()},{item[at][3].GetInt32()}"
            : "";
        string Points(IEnumerable<int> values)
        {
            var v = values.ToArray();
            return string.Join(" ", Enumerable.Range(0, v.Length / 2).Select(i => $"{v[2 * i]},{v[2 * i + 1]}"));
        }

        // A polygon with a null brush (style 1) is an octagonal box's outline, drawn with a pen.
        var brushes = golden.GetProperty("polygon_brushes").EnumerateArray().ToList();
        var polygonPens = golden.GetProperty("polygon_pens").EnumerateArray().ToList();
        int k = 0;
        foreach (var polygon in golden.GetProperty("polygons").EnumerateArray())
        {
            string points = Points(polygon.EnumerateArray().SelectMany(p => new[] { p[0].GetInt32(), p[1].GetInt32() }));
            expected.Add(brushes[k][0].GetInt32() == 1
                ? $"outline {points} {polygonPens[k][1].GetInt32()}/{polygonPens[k][2].GetInt32():X6}"
                : $"polygon {points} {brushes[k][1].GetInt32():X6}");
            k++;
        }

        foreach (var r in golden.GetProperty("round_rects").EnumerateArray())
        {
            expected.Add($"roundrect {r[0].GetInt32()},{r[1].GetInt32()},{r[2].GetInt32()},{r[3].GetInt32()} " +
                $"{r[4].GetInt32()},{r[5].GetInt32()} {r[6][1].GetInt32():X6}");
        }

        foreach (var a in golden.GetProperty("arcs").EnumerateArray())
        {
            expected.Add($"arc {a[0].GetInt32()},{a[1].GetInt32()},{a[2].GetInt32()},{a[3].GetInt32()} " +
                $"{a[4].GetInt32()},{a[5].GetInt32()} {a[6].GetInt32()},{a[7].GetInt32()} {a[8][1].GetInt32()}/{a[8][2].GetInt32():X6}{Clip(a, 9)}");
        }

        // A picture's frame (Rectangle) and its bitmaps (StretchDIBits), each bitmap by its size and a digest of its
        // pixels as Windows decodes them (Harness/orgharness/dib.py).
        if (golden.TryGetProperty("rectangles", out var rectangles))
        {
            foreach (var r in rectangles.EnumerateArray())
            {
                expected.Add($"rectangle {r[0].GetInt32()},{r[1].GetInt32()},{r[2].GetInt32()},{r[3].GetInt32()} " +
                    $"{r[4][1].GetInt32()}/{r[4][2].GetInt32():X6}{Clip(r, 6)}");
            }
        }

        if (golden.TryGetProperty("images", out var images))
        {
            foreach (var i in images.EnumerateArray())
            {
                expected.Add($"image {i[0].GetInt32()},{i[1].GetInt32()},{i[2].GetInt32()},{i[3].GetInt32()} " +
                    $"{i[4].GetInt32()}x{i[5].GetInt32()} {i[6].GetString()}{Clip(i, 7)}");
            }
        }

        var actual = new List<string>();
        var strings = drawing.Texts;
        string ClipOf(Primitive p) => p.Clip is { } c ? $" clip {c.Left},{c.Top},{c.Right},{c.Bottom}" : "";
        foreach (var p in drawing.Primitives)
        {
            actual.Add(p.Kind switch
            {
                PrimitiveKind.FillRectangle => $"fill {p.X1},{p.Y1},{p.X2},{p.Y2} {p.Colour:X6}",
                PrimitiveKind.Line => Line(p.X1, p.Y1, p.X2, p.Y2, p.Width, p.Colour,
                    p.Clip is { } c ? $" clip {c.Left},{c.Top},{c.Right},{c.Bottom}" : ""),
                PrimitiveKind.Polygon => $"polygon {Points(p.Points!)} {p.Colour:X6}",
                PrimitiveKind.PolygonOutline => $"outline {Points(p.Points!)} {p.Width}/{p.Colour:X6}",
                PrimitiveKind.RoundRectangle => $"roundrect {p.X1},{p.Y1},{p.X2},{p.Y2} {p.Points![0]},{p.Points[1]} {p.Colour:X6}",
                PrimitiveKind.Arc => $"arc {p.X1},{p.Y1},{p.X2},{p.Y2} {p.Points![0]},{p.Points[1]} {p.Points[2]},{p.Points[3]} " +
                    $"{p.Width}/{p.Colour:X6}" + (p.Clip is { } a ? $" clip {a.Left},{a.Top},{a.Right},{a.Bottom}" : ""),
                PrimitiveKind.Rectangle => $"rectangle {p.X1},{p.Y1},{p.X2},{p.Y2} {p.Width}/{p.Colour:X6}{ClipOf(p)}",
                PrimitiveKind.Image => $"image {p.X1},{p.Y1},{p.X2},{p.Y2} {drawing.Images[p.Item].Width}x" +
                    $"{Math.Abs(drawing.Images[p.Item].Height)} {Digest(drawing.Images[p.Item])}{ClipOf(p)}",
                _ => $"text {p.X1},{p.Y1} {Undefined(strings[p.Item].Text)}",
            });
        }

        // The harness records a byte Windows-1252 doesn't define as U+FFFD; the reader keeps it as the control
        // character of the same number.
        static string Undefined(string text) =>
            text.AsSpan().IndexOfAny("\u0081\u008D\u008F\u0090\u009D") < 0 ? text
                : string.Create(text.Length, text, (to, from) =>
                {
                    for (int i = 0; i < from.Length; i++)
                        to[i] = from[i] is '\u0081' or '\u008D' or '\u008F' or '\u0090' or '\u009D' ? '\uFFFD' : from[i];
                });

        // The first 16 hex digits of the SHA-1 of "WIDTHxHEIGHT:" and the pixels, as orgharness.dib.digest makes it.
        static string Digest(DrawnImage image)
        {
            var head = System.Text.Encoding.ASCII.GetBytes($"{image.Width}x{Math.Abs(image.Height)}:");
            var hash = System.Security.Cryptography.SHA1.HashData([.. head, .. image.ToRgb()]);
            return Convert.ToHexStringLower(hash)[..16];
        }

        // The program draws some column lines twice, once each way: the same pixels, so lines are compared as a set.
        expected = expected.Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
        actual = actual.Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
        return (expected, actual);
    }

    [Theory]
    [MemberData(nameof(Charts))]
    public void Texts_MatchTheProgram(string path)
    {
        var chart = Load(path);
        var drawing = ChartLayout.Compute(chart, s_fonts).Draw(printed: true);
        var expected = s_goldens.Value[path].GetProperty("texts").EnumerateArray().Select(t =>
        {
            var font = t[3];
            return $"{t[0].GetInt32()},{t[1].GetInt32()} \"{t[2].GetString()}\" {font[0].GetString()} {font[1].GetInt32()} " +
                $"{font[2].GetInt32()} {font[3].GetInt32()}{font[4].GetInt32()} {font[5].GetInt32():X6}";
        }).OrderBy(s => s, StringComparer.Ordinal).ToList();
        var actual = drawing.Texts
            .Select(t => $"{t.X},{t.Y} \"{t.Text}\" {t.Face} {t.Height} {(t.Bold ? 700 : 400)} " +
                $"{(t.Italic ? 1 : 0)}{(t.Underline ? 1 : 0)} {t.Colour:X6}")
            .OrderBy(s => s, StringComparer.Ordinal).ToList();
        Assert.Equal(expected, actual);
    }
}
