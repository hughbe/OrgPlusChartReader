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
    /// The group styles the layout covers: rows (0), a column (2), pairs (3), fours (4), a text list (5), a stack (6)
    /// assistants (25) and co-managers (34), without groups below them yet.
    /// </summary>
    private static readonly HashSet<int> s_laidOutStyles = new() { 0, 2, 3, 4, 5, 6, 25, 34 };

    /// <summary>
    /// Charts the layout covers completely: every group in a covered style, no groups below co-managers, no connectors, no text
    /// shadows and no style runs (which the renderer doesn't apply yet: Display.md §11).
    /// </summary>
    public static IEnumerable<object[]> RowStyleCharts()
    {
        foreach (var (path, _) in s_goldens.Value.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var chart = Load(path);
            if (chart.Groups.All(g => s_laidOutStyles.Contains(g.Style) && g.CoManagerChildren.Count == 0)
                && chart.Boxes.All(b => b.Type is BoxRecord.BoxType.Normal or BoxRecord.BoxType.Assistant
                    or BoxRecord.BoxType.SilentPosition or BoxRecord.BoxType.CoManager)

                && !HasTextShadows(path)
                && !HasStyleRuns(path))
            {
                yield return new object[] { path };
            }
        }
    }

    private static Chart Load(string path) =>
        Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, path))));

    private static bool HasTextShadows(string path)
    {
        var file = new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, path)));
        return Contains(file.Records);

        static bool Contains(IEnumerable<OrganizationChartRecord> records) => records.Any(r =>
            r is TextStyleRecord { Property: TextStyleRecord.TextStyleProperty.TextShadowType, Value: not 0 }
            || r is OrganizationChartSubstream s && Contains(s.Records));
    }

    /// <summary>Whether any text has style runs (a text style starting after its first character), not drawn yet.</summary>
    private static bool HasStyleRuns(string path)
    {
        var file = new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, path)));
        return Contains(file.Records);

        static bool Contains(IEnumerable<OrganizationChartRecord> records) => records.Any(r =>
            r is TextStyleRecord { CharacterPosition: > 0 } || r is OrganizationChartSubstream s && Contains(s.Records));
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

    /// <summary>
    /// The lines the program printed that aren't edges of a rectangle: the connecting lines, as "l,t,r,b" and their
    /// pens' widths and colours. (Box borders, double borders' inner lines and stepped shadows are all rectangles.)
    /// </summary>
    private static List<string> PrintedConnectingLines(string path)
    {
        var golden = s_goldens.Value[path];
        var segments = new HashSet<(int, int, int, int)>();
        var pens = new Dictionary<(int, int, int, int), string>();
        foreach (var line in golden.GetProperty("lines").EnumerateArray())
        {
            var segment = Segment(line[0][0].GetInt32(), line[0][1].GetInt32(), line[1][0].GetInt32(), line[1][1].GetInt32());
            segments.Add(segment);
            var pen = line[2];
            pens[segment] = pen.ValueKind == JsonValueKind.Null ? "no pen" : $"{pen[1].GetInt32()}/{pen[2].GetInt32():X6}";
        }

        var rectangles = new List<(int L, int T, int R, int B)>();
        foreach (var b in golden.GetProperty("boxes").EnumerateArray().Select(b => b.EnumerateArray().ToArray()))
        {
            rectangles.Add((b[0].GetInt32(), b[1].GetInt32(), b[2].GetInt32(), b[3].GetInt32()));
        }

        foreach (var outline in PrintedOutlines(path))
        {
            var v = outline.Split(',').Select(int.Parse).ToArray();
            rectangles.Add((v[0], v[1], v[2], v[3]));
        }

        // Remove the rectangles' edges, and the pieces of dashed and dotted ones.
        segments.RemoveWhere(s => rectangles.Any(r =>
            s.Item2 == s.Item4 && (s.Item2 == r.T || s.Item2 == r.B) && s.Item1 >= r.L && s.Item3 <= r.R
            || s.Item1 == s.Item3 && (s.Item1 == r.L || s.Item1 == r.R) && s.Item2 >= r.T && s.Item4 <= r.B));

        return segments.Select(s => $"{s.Item1},{s.Item2},{s.Item3},{s.Item4} {pens[s]}").OrderBy(s => s, StringComparer.Ordinal).ToList();
    }

    [Theory]
    [MemberData(nameof(RowStyleCharts))]
    public void ConnectingLines_MatchTheProgram(string path)
    {
        var chart = Load(path);
        var layout = ChartLayout.Compute(chart, s_fonts);
        var actual = new List<string>();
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
            actual.Add($"{l},{t},{r},{b} {line.Thickness}/{line.Colour:X6}");
        }

        actual.AddRange(ShapeLines(chart, layout));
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
            bool unmeasured = chart.Boxes.Any(b => b.Shadow is { } s && s.Type > ShadowRecord.ShadowType.Flared);
            if (!unmeasured)
            {
                yield return item;
            }
        }
    }

    [Theory]
    [MemberData(nameof(DrawnCharts))]
    public void Picture_MatchesTheProgram(string path)
    {
        var chart = Load(path);
        var layout = ChartLayout.Compute(chart, s_fonts);
        var drawing = ChartDrawing.Draw(chart, layout);
        var golden = s_goldens.Value[path];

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

        var brushes = golden.GetProperty("polygon_brushes").EnumerateArray().ToList();
        int k = 0;
        foreach (var polygon in golden.GetProperty("polygons").EnumerateArray())
        {
            expected.Add($"polygon {string.Join(" ", polygon.EnumerateArray().Select(p => $"{p[0].GetInt32()},{p[1].GetInt32()}"))} {brushes[k++][1].GetInt32():X6}");
        }

        var actual = new List<string>();
        foreach (var p in drawing.Primitives)
        {
            actual.Add(p.Kind switch
            {
                PrimitiveKind.FillRectangle => $"fill {p.X1},{p.Y1},{p.X2},{p.Y2} {p.Colour:X6}",
                PrimitiveKind.Line => Line(p.X1, p.Y1, p.X2, p.Y2, p.Width, p.Colour,
                    p.Clip is { } c ? $" clip {c.Left},{c.Top},{c.Right},{c.Bottom}" : ""),
                PrimitiveKind.Polygon => $"polygon {string.Join(" ", Enumerable.Range(0, p.Points!.Length / 2).Select(i => $"{p.Points[2 * i]},{p.Points[2 * i + 1]}"))} {p.Colour:X6}",
                _ => $"text {p.X1},{p.Y1} {layout.Texts[p.Text].Text}",
            });
        }

        // The program draws some column lines twice, once each way: the same pixels, so lines are compared as a set.
        expected = expected.Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
        actual = actual.Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
        Assert.Equal(expected, actual);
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

        var printed = PrintedRectangles(path);
        var outlines = PrintedOutlines(path);
        var missing = new List<string>();
        for (int b = 0; b < layout.Boxes.Length; b++)
        {
            var p = layout.Boxes[b];
            if (chart.Groups[chart.Boxes[b].Group].Style == 5 || chart.Boxes[b].Type == BoxRecord.BoxType.SilentPosition)
            {
                continue; // a text list's box has no outline, and a silent position isn't drawn
            }

            string outline = $"{p.OutlineLeft},{p.OutlineTop},{p.OutlineRight},{p.OutlineBottom}";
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

        // Text boxes' fills and shadows are printed as rectangles too.
        foreach (var p in ChartDrawing.Draw(chart, layout).Primitives)
        {
            if (p.Kind == PrimitiveKind.FillRectangle && p.Shape >= 0)
            {
                printed.Remove($"{p.X1},{p.Y1},{p.X2},{p.Y2}");
            }
        }

        Assert.Empty(missing);
        Assert.Empty(printed);
    }
}
