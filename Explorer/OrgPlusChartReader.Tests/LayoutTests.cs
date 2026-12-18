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

    /// <summary>
    /// The group styles the layout covers: rows (0), staggered rows (1), a column (2), pairs (3), fours (4), a text list (5), a stack (6),
    /// the Org Plus columns (12, 16 and 22), trunks (8 and 15) and mirrored text list (18), assistants (25) and
    /// co-managers (34).
    /// </summary>
    private static readonly HashSet<int> s_laidOutStyles = new() { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 12, 15, 16, 18, 19, 22, 23, 24, 25, 26, 28, 29, 32, 33, 34 };

    /// <summary>
    /// Charts the layout covers completely: every group in a covered style.
    /// </summary>
    public static IEnumerable<object[]> RowStyleCharts()
    {
        foreach (var (path, _) in s_goldens.Value.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var chart = Load(path);
            if (chart.Groups.All(g => s_laidOutStyles.Contains(g.Style))
                && chart.Boxes.All(b => b.Type is BoxRecord.BoxType.Normal or BoxRecord.BoxType.Assistant
                    or BoxRecord.BoxType.SilentPosition or BoxRecord.BoxType.CoManager))
            {
                yield return new object[] { path };
            }
        }
    }

    private static bool HasShapedBoxes(Chart chart) =>
        chart.Boxes.Any(b => b.Border.Shape != BorderRecord.BoxShape.Rectangle);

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

    private static bool HasConnectors(string path)
    {
        var file = new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, path)));
        return Contains(file.Records);

        static bool Contains(IEnumerable<OrganizationChartRecord> records) => records.Any(r =>
            r is OrganizationChartSubstream s
            && (s.Id == OrganizationChartRecordId.ConnectorsSection && s.Records.Count > 0 || Contains(s.Records)));
    }

    /// <summary>The lines our drawing gives connectors and drawn lines (not rectangles or text boxes), as "l,t,r,b width/colour".</summary>
    private static IEnumerable<string> ShapeLines(Chart chart, ChartLayout layout) =>
        ChartDrawing.Draw(chart, layout).Primitives
            .Where(p => p.Kind == PrimitiveKind.Line && (p.Connector >= 0 || p.Shape >= 0
                && chart.Shapes[p.Shape].Type is not (ShapeRecord.ShapeType.Rectangle or ShapeRecord.ShapeType.Text)))
            .Select(p =>
            {
                var (l, t, r, b) = Segment(p.X1, p.Y1, p.X2, p.Y2);
                return $"{l},{t},{r},{b} {p.Width}/{p.Colour:X6}";
            });

    /// <summary>
    /// The hairlines our drawing puts under the own part of a box that encloses its children (style 19,
    /// docs/rendering/lists-and-stacks.md#enclosed-stack-style-19): lines, not edges of a rectangle.
    /// </summary>
    private static IEnumerable<string> Hairlines(Chart chart, ChartLayout layout, List<(int L, int T, int R, int B)> rectangles) =>
        ChartDrawing.Draw(chart, layout).Primitives
            .Where(p => p.Kind == PrimitiveKind.Line && p.Box >= 0 && p.Y1 == p.Y2 && p.Y1 == layout.Boxes[p.Box].Divider)
            .Where(p => !OnRectangle(Segment(p.X1, p.Y1, p.X2, p.Y2), rectangles)) // removed from the printed lines too
            .Select(p =>
            {
                var (l, t, r, b) = Segment(p.X1, p.Y1, p.X2, p.Y2);
                return $"{l},{t},{r},{b} {p.Width}/{p.Colour:X6}";
            });

    /// <summary>The lines of pen 0 down the cuts hidden boxes make in stacks' frames (docs/rendering/drawing.md#hidden-boxes).</summary>
    private static IEnumerable<string> FrameCutLines(Chart chart, ChartLayout layout) =>
        ChartDrawing.Draw(chart, layout).Primitives
            .Where(p => p.Kind == PrimitiveKind.Line && p.Box < 0 && p.Width == 0 && p.X1 == p.X2
                && layout.Frames.Any(f => f.Cuts != null && (p.X1 == (f.Left + f.Right) / 2 || p.X1 == (f.Left + f.Right + 1) / 2) && f.Top < p.Y1 && p.Y2 < f.Bottom))
            .Select(p =>
            {
                var (l, t, r, b) = Segment(p.X1, p.Y1, p.X2, p.Y2);
                return $"{l},{t},{r},{b} {p.Width}/{p.Colour:X6}";
            });

    /// <summary>The lines inside boxes as they are drawn (docs/rendering/drawing.md#lines-inside-boxes).</summary>
    private static IEnumerable<string> BoxRules(Chart chart, ChartLayout layout) =>
        ChartDrawing.Draw(chart, layout).Primitives
            .Where(p => p.Kind == PrimitiveKind.Line && p.Box >= 0
                && layout.Rules.Any(r => r.Box == p.Box && (r.X1, r.Y1, r.X2, r.Y2) == (p.X1, p.Y1, p.X2, p.Y2)))
            .Select(p =>
            {
                var (l, t, r, b) = Segment(p.X1, p.Y1, p.X2, p.Y2);
                return $"{l},{t},{r},{b} {p.Width}/{p.Colour:X6}";
            });

    /// <summary>The rectangles the program printed as rectangles: filled boxes and drop shadows.</summary>
    private static List<string> PrintedRectangles(string path) =>
        s_goldens.Value[path].GetProperty("boxes").EnumerateArray()
            .Select(b => string.Join(",", b.EnumerateArray().Take(4).Select(v => v.GetInt32()))).ToList();

    /// <summary>The rectangles the program printed as four lines: outlines, including those of unfilled boxes.</summary>
    private static HashSet<string> PrintedOutlines(string path)
    {
        var golden = s_goldens.Value[path];
        var found = new HashSet<string>();
        var segments = new HashSet<(int, int, int, int)>();
        foreach (var line in golden.GetProperty("lines").EnumerateArray())
        {
            var a = line[0];
            var b = line[1];
            int x1 = a[0].GetInt32(), y1 = a[1].GetInt32(), x2 = b[0].GetInt32(), y2 = b[1].GetInt32();
            segments.Add((Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2)));
        }

        foreach (var (l, t, r, _) in segments.Where(s => s.Item2 == s.Item4).ToList())
        {
            // a top edge: look for the left, right and bottom edges that close it
            foreach (var (_, _, _, b) in segments.Where(s => s.Item1 == l && s.Item3 == l && s.Item2 == t))
            {
                if (b > t && segments.Contains((r, t, r, b)) && segments.Contains((l, b, r, b)))
                {
                    found.Add($"{l},{t},{r},{b}");
                }
            }
        }

        return found;
    }

    private static (int, int, int, int) Segment(int x1, int y1, int x2, int y2) =>
        (Math.Min(x1, x2), Math.Min(y1, y2), Math.Max(x1, x2), Math.Max(y1, y2));

    /// <summary>The printed boxes' rectangles and outlines.</summary>
    private static List<(int L, int T, int R, int B)> RectangleEdges(string path)
    {
        var rectangles = new List<(int L, int T, int R, int B)>();
        foreach (var b in s_goldens.Value[path].GetProperty("boxes").EnumerateArray().Select(b => b.EnumerateArray().ToArray()))
        {
            rectangles.Add((b[0].GetInt32(), b[1].GetInt32(), b[2].GetInt32(), b[3].GetInt32()));
        }

        foreach (var outline in PrintedOutlines(path))
        {
            var v = outline.Split(',').Select(int.Parse).ToArray();
            rectangles.Add((v[0], v[1], v[2], v[3]));
        }

        return rectangles;
    }

    /// <summary>Whether a segment lies along one of the rectangles' edges.</summary>
    private static bool OnRectangle((int, int, int, int) s, List<(int L, int T, int R, int B)> rectangles) => rectangles.Any(r =>
        s.Item2 == s.Item4 && (s.Item2 == r.T || s.Item2 == r.B) && s.Item1 >= r.L && s.Item3 <= r.R
        || s.Item1 == s.Item3 && (s.Item1 == r.L || s.Item1 == r.R) && s.Item2 >= r.T && s.Item4 <= r.B);

    /// <summary>
    /// The lines the program printed that aren't edges of a rectangle: the connecting lines, as "l,t,r,b" and their
    /// pens' widths and colours. (Box borders, double borders' inner lines and stepped shadows are all rectangles.)
    /// </summary>
    private static List<string> PrintedConnectingLines(string path)
    {
        var golden = s_goldens.Value[path];
        var segments = new HashSet<(int, int, int, int)>();
        var pens = new Dictionary<(int, int, int, int), HashSet<string>>(); // a shadow can redraw a segment in another colour
        foreach (var line in golden.GetProperty("lines").EnumerateArray())
        {
            var segment = Segment(line[0][0].GetInt32(), line[0][1].GetInt32(), line[1][0].GetInt32(), line[1][1].GetInt32());
            segments.Add(segment);
            var pen = line[2];
            (pens.TryGetValue(segment, out var set) ? set : pens[segment] = new HashSet<string>())
                .Add(pen.ValueKind == JsonValueKind.Null ? "no pen" : $"{pen[1].GetInt32()}/{pen[2].GetInt32():X6}");
        }

        // Remove the rectangles' edges, and the pieces of dashed and dotted ones.
        var rectangles = RectangleEdges(path);
        segments.RemoveWhere(s => OnRectangle(s, rectangles));

        return segments.SelectMany(s => pens[s].Select(pen => $"{s.Item1},{s.Item2},{s.Item3},{s.Item4} {pen}"))
            .OrderBy(s => s, StringComparer.Ordinal).ToList();
    }

    [Theory]
    [MemberData(nameof(RowStyleCharts))]
    public void ConnectingLines_MatchTheProgram(string path)
    {
        var chart = Load(path);
        if (HasShapedBoxes(chart))
        {
            return; // rounded and octagonal outlines aren't rectangles: compared by Picture_MatchesTheProgram
        }

        var layout = ChartLayout.Compute(chart, s_fonts);
        var actual = new List<string>();
        var rectangles = RectangleEdges(path);
        foreach (var line in layout.Lines)
        {
            if (line.Style == LineStyle.None)
            {
                continue;
            }

            if (line.Style != LineStyle.Solid)
            {
                return; // printed in pieces: compared by Picture_MatchesTheProgram
            }
            var (l, t, r, b) = Segment(line.X1, line.Y1, line.X2, line.Y2);
            if (OnRectangle((l, t, r, b), rectangles))
            {
                continue; // removed from the printed lines too, where a line runs along a frame
            }

            actual.Add($"{l},{t},{r},{b} {line.Thickness}/{line.Colour:X6}");
        }

        actual.AddRange(ShapeLines(chart, layout));
        actual.AddRange(Hairlines(chart, layout, rectangles));
        actual.AddRange(BoxRules(chart, layout));
        actual.AddRange(FrameCutLines(chart, layout));
        actual.Sort(StringComparer.Ordinal);
        Assert.Equal(PrintedConnectingLines(path).Distinct(), actual.Distinct());
    }

    [Fact]
    public void Stack_IsFramedAndItsBoxesAreFillsAlone()
    {
        // Style 6: the boxes are drawn as fills to their rectangles, in one frame drawn along the program's lines.
        const string path = "Generated/Style/Style26.opx";
        var chart = Load(path);
        var layout = ChartLayout.Compute(chart, s_fonts);
        Assert.NotEmpty(layout.Frames);
        var printed = new HashSet<(int, int, int, int)>(s_goldens.Value[path].GetProperty("lines").EnumerateArray()
            .Select(l => Segment(l[0][0].GetInt32(), l[0][1].GetInt32(), l[1][0].GetInt32(), l[1][1].GetInt32())));
        foreach (var frame in layout.Frames)
        {
            var stacked = chart.Groups[frame.Group].Boxes;
            Assert.Equal(6, chart.Groups[frame.Group].Style);
            Assert.All(stacked, b => Assert.Equal(
                (layout.Boxes[b].Left, layout.Boxes[b].Top, layout.Boxes[b].Right, layout.Boxes[b].Bottom),
                (layout.Boxes[b].OutlineLeft, layout.Boxes[b].OutlineTop, layout.Boxes[b].OutlineRight, layout.Boxes[b].OutlineBottom)));
            Assert.Contains((frame.Left, frame.Top, frame.Right, frame.Top), printed);
            Assert.Contains((frame.Left, frame.Bottom, frame.Right, frame.Bottom), printed);
            Assert.Contains((frame.Left, frame.Top, frame.Left, frame.Bottom), printed);
            Assert.Contains((frame.Right, frame.Top, frame.Right, frame.Bottom), printed);
            Assert.All(stacked, b => Assert.True(frame.Left < layout.Boxes[b].Left && layout.Boxes[b].Right < frame.Right));
        }
    }

    [Fact]
    public void ConnectingLines_AreNumberedStemDropsThenPieces()
    {
        // Three children under a centred parent: the stem meets the middle child, so piece 5 has no length.
        var chart = Load("Generated/Structure/ThreeSubordinates.opx");
        var lines = ChartLayout.Compute(chart, s_fonts).Lines;
        Assert.Equal(new[]
        {
            (0, ConnectingLinePart.Stem, 612, 236, 612, 259),
            (1, ConnectingLinePart.Drop, 406, 259, 406, 282),
            (2, ConnectingLinePart.Drop, 612, 259, 612, 282),
            (3, ConnectingLinePart.Drop, 818, 259, 818, 282),
            (4, ConnectingLinePart.Joining, 406, 259, 612, 259),
            (6, ConnectingLinePart.Joining, 612, 259, 818, 259),
        }, lines.Select(l => (l.Index, l.Part, l.X1, l.Y1, l.X2, l.Y2)).OrderBy(l => l.Index).ToArray());
        Assert.All(lines, l => Assert.Equal((LineStyle.Solid, 2, 0), (l.Style, l.Thickness, l.Colour)));
    }

    /// <summary>
    /// The charts whose whole picture the drawing covers: no shadows of the types not yet measured.
    /// </summary>
    public static IEnumerable<object[]> DrawnCharts()
    {
        foreach (var item in RowStyleCharts())
        {
            var chart = Load((string)item[0]);
            var layout = ChartLayout.Compute(chart, s_fonts);
            yield return item;
        }
    }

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
    /// The program's picture against the chart's groups as the ported painters draw them (ChartDrawing.Groups.cs), laid
    /// out from the file and walked from the anchor the program used; the title, the drawing shapes, the connectors and
    /// the text still come from <see cref="ChartLayout"/>.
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
    /// What the program printed that the groups' drawing doesn't, and what it draws that the program didn't: the chart
    /// laid out from its file, walked from <paramref name="x"/>, <paramref name="y"/> (where the program put the top
    /// group) and drawn by ChartDrawing.Groups.cs, with the title, the drawing shapes, the connectors and the text from
    /// <see cref="ChartLayout"/>.
    /// </summary>
    internal static (List<string> Missing, List<string> Extra) GroupPictures(byte[] file, JsonElement golden, int x, int y,
        DateTime? today, Action<Rendering.Layout.Group?[]>? change = null)
    {
        var chart = new OrganizationChart(file);
        var read = Rendering.Layout.GroupReader.Read(chart, today);
        var layout = Rendering.Layout.GroupLayout.Open(read, s_fonts);
        var top = read.Groups[read.Root]!;
        layout.Size(top, force: true);
        layout.LayOut(top, read.SubtreeGap, force: true);

        // The pages put the top group where the program's walk started it.
        var pages = Rendering.Layout.Pages.Settle(chart, read, layout);
        change?.Invoke(read.Groups);
        var groups = ChartDrawing.Draw(read, layout, pages, new Rendering.Layout.Bounds(0, 0, 20 * 1224, 10 * 1584));
        // The drawing shapes and the connectors come from ChartLayout, their texts numbered after the groups' texts.
        var texts = groups.Texts.ToList();
        var (expected, actual) = Pictures(Chart.From(new OrganizationChart(file)), golden, d => d.Primitives
            .Where(p => p.Shape >= 0 || p.Connector >= 0)
            .Select(p =>
            {
                if (p.Kind != PrimitiveKind.Text)
                    return p;
                texts.Add(d.Texts[p.Text]);
                return new Primitive(p.Kind, p.Box, p.X1, p.Y1, p.X2, p.Y2, p.Width, p.Colour, text: texts.Count - 1,
                    shape: p.Shape, connector: p.Connector, clip: p.Clip);
            }).ToList().Concat(groups.Primitives), () => texts);
        var only = (Missing: expected.Except(actual).ToList(), Extra: actual.Except(expected).ToList());
        if (pages.AnchorX != x || pages.AnchorY != y)
        {
            only.Missing.Insert(0, $"anchor {x},{y}");
            only.Extra.Insert(0, $"anchor {pages.AnchorX},{pages.AnchorY}");
        }

        return only;
    }

    [Theory]
    [MemberData(nameof(DrawnCharts))]
    public void Picture_MatchesTheProgram(string path)
    {
        var (expected, actual) = Pictures(Load(path), s_goldens.Value[path]);
        Assert.Equal(expected, actual);
    }

    /// <summary>
    /// The picture the program printed (a golden from Harness/orgharness/goldens.py) and the one the layout draws, each
    /// as a sorted list of primitives, for comparing.
    /// </summary>
    internal static (List<string> Expected, List<string> Actual) Pictures(Chart chart, JsonElement golden,
        Func<ChartDrawing, IEnumerable<Primitive>>? drawn = null, Func<IReadOnlyList<TextPlacement>>? texts = null)
    {
        var layout = ChartLayout.Compute(chart, s_fonts);
        var drawing = ChartDrawing.Draw(chart, layout);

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

        var actual = new List<string>();
        var primitives = (drawn?.Invoke(drawing) ?? drawing.Primitives).ToList();
        var strings = texts?.Invoke() ?? drawing.Texts;
        foreach (var p in primitives)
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
                _ => $"text {p.X1},{p.Y1} {Undefined(strings[p.Text].Text)}",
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

        // The program draws some column lines twice, once each way: the same pixels, so lines are compared as a set.
        expected = expected.Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
        actual = actual.Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
        return (expected, actual);
    }

    [Theory]
    [MemberData(nameof(RowStyleCharts))]
    public void Texts_MatchTheProgram(string path)
    {
        var chart = Load(path);
        var layout = ChartLayout.Compute(chart, s_fonts);
        var expected = s_goldens.Value[path].GetProperty("texts").EnumerateArray().Select(t =>
        {
            var font = t[3];
            return $"{t[0].GetInt32()},{t[1].GetInt32()} \"{t[2].GetString()}\" {font[0].GetString()} {font[1].GetInt32()} " +
                $"{font[2].GetInt32()} {font[3].GetInt32()}{font[4].GetInt32()} {font[5].GetInt32():X6}";
        }).OrderBy(s => s, StringComparer.Ordinal).ToList();
        var actual = layout.Texts
            .Select(t => $"{t.X},{t.Y} \"{t.Text}\" {t.Face} {t.Height} {(t.Bold ? 700 : 400)} " +
                $"{(t.Italic ? 1 : 0)}{(t.Underline ? 1 : 0)} {t.Colour:X6}")
            .OrderBy(s => s, StringComparer.Ordinal).ToList();
        Assert.Equal(expected, actual);
    }

    [Theory]
    [MemberData(nameof(RowStyleCharts))]
    public void BoxOutlines_MatchTheProgram(string path)
    {
        var chart = Load(path);
        var layout = ChartLayout.Compute(chart, s_fonts);

        if (HasShapedBoxes(chart))
        {
            return; // rounded and octagonal outlines aren't rectangles: compared by Picture_MatchesTheProgram
        }

        var printed = PrintedRectangles(path);
        var outlines = PrintedOutlines(path);
        var missing = new List<string>();
        for (int b = 0; b < layout.Boxes.Length; b++)
        {
            var p = layout.DrawnBox(b); // as the program draws it (docs/rendering/drawing.md#lines-inside-boxes)
            if (chart.Groups[chart.Boxes[b].Group].Style is 5 or 18 || chart.Boxes[b].Type == BoxRecord.BoxType.SilentPosition
                || chart.Boxes[b].Record.IsHidden)
            {
                continue; // a text list's box has no outline, and a silent position or hidden box isn't drawn
            }

            // A frame drawn upside down is printed between its edges (docs/rendering/text.md#lines-outside-the-markers).
            string outline = $"{p.OutlineLeft},{Math.Min(p.OutlineTop, p.OutlineBottom)},{p.OutlineRight},{Math.Max(p.OutlineTop, p.OutlineBottom)}";
            if (p.Divider != int.MinValue && ChartLayout.BorderWidths(chart.Boxes[b].Border.Style).Outer == 0)
            {
                outline = $"{p.OutlineLeft},{p.OutlineTop},{p.OutlineRight},{p.OwnBottom}"; // no border: only its own part's fill
            }

            if (!printed.Remove(outline) && !outlines.Contains(outline))
            {
                missing.Add(outline);
            }

            // A drop shadow is printed as a filled copy of the outline, one unit further out than its offsets.
            var shadow = chart.Boxes[b].Shadow;
            if (shadow is { Type: ShadowRecord.ShadowType.Drop })
            {
                int dx = shadow.OffsetX + Math.Sign(shadow.OffsetX), dy = shadow.OffsetY + Math.Sign(shadow.OffsetY);
                printed.Remove($"{p.OutlineLeft + dx},{p.OutlineTop + dy},{p.OutlineRight + dx},{p.OutlineBottom + dy}");
            }
        }

        // Text boxes' fills and shadows are printed as rectangles too, and so are the fills of boxes that enclose
        // their children (only their own part) and of stack frames' shadows.
        foreach (var p in ChartDrawing.Draw(chart, layout).Primitives)
        {
            if (p.Kind == PrimitiveKind.FillRectangle
                && (p.Shape >= 0 || p.Box < 0 && p.Connector < 0 || p.Box >= 0 && layout.Boxes[p.Box].Divider != int.MinValue))
            {
                printed.Remove($"{p.X1},{p.Y1},{p.X2},{p.Y2}");
            }
        }

        Assert.Empty(missing);
        Assert.Empty(printed);
    }
}
