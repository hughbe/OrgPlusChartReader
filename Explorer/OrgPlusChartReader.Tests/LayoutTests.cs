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

    /// <summary>The group styles the layout covers: rows (0), a column (2), pairs (3), fours (4) and a text list (5).</summary>
    private static readonly HashSet<int> s_laidOutStyles = new() { 0, 2, 3, 4, 5 };

    /// <summary>
    /// Charts the layout covers completely: every group in a covered style, no assistants or co-managers, no drawing
    /// objects or connectors (which the program prints among the boxes), and no text shadows (which enlarge boxes in
    /// a way not yet measured: Display.md, open questions).
    /// </summary>
    public static IEnumerable<object[]> RowStyleCharts()
    {
        foreach (var (path, _) in s_goldens.Value.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var chart = Load(path);
            if (chart.Groups.All(g => s_laidOutStyles.Contains(g.Style) && !g.IsCoManager)
                && chart.Boxes.All(b => b.Type == BoxRecord.BoxType.Normal)
                && !HasDrawingObjects(path)
                && !HasTextShadows(path))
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

    private static bool HasDrawingObjects(string path)
    {
        var file = new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, path)));
        return Contains(file.Records);

        static bool Contains(IEnumerable<OrganizationChartRecord> records) => records.Any(r =>
            r is OrganizationChartSubstream s
            && (s.Id is OrganizationChartRecordId.ShapesSection or OrganizationChartRecordId.ConnectorsSection
                    && s.Records.Count > 0
                || Contains(s.Records)));
    }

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

    private static bool OnFirstPage(BoxPlacement p) =>
        p.OutlineRight >= 0 && p.OutlineLeft <= 1224 && p.OutlineBottom >= 0 && p.OutlineTop <= 1584;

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
        // Only lines that start on the page are compared: which lines beyond it the program prints isn't settled
        // (Display.md §12).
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

        actual.RemoveAll(s => int.Parse(s.Split(',')[0]) > 1224);
        actual.Sort(StringComparer.Ordinal);
        var expected = PrintedConnectingLines(path);
        expected.RemoveAll(s => int.Parse(s.Split(',')[0]) > 1224);
        Assert.Equal(expected, actual);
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

        Assert.Empty(golden.GetProperty("polygons").EnumerateArray());
        var actual = new List<string>();
        foreach (var p in drawing.Primitives)
        {
            if (p.Box >= 0 && !OnFirstPage(layout.Boxes[p.Box]))
            {
                continue; // a box beyond the first page isn't printed
            }

            actual.Add(p.Kind switch
            {
                PrimitiveKind.FillRectangle => $"fill {p.X1},{p.Y1},{p.X2},{p.Y2} {p.Colour:X6}",
                PrimitiveKind.Line => Line(p.X1, p.Y1, p.X2, p.Y2, p.Width, p.Colour,
                    p.Clip is { } c ? $" clip {c.Left},{c.Top},{c.Right},{c.Bottom}" : ""),
                _ => $"text {p.X1},{p.Y1} {layout.Texts[p.Text].Text}",
            });
        }

        // Lines that start beyond the first page aren't compared (Display.md §12).
        static bool Compared(string s) => !s.StartsWith("line ", StringComparison.Ordinal) || int.Parse(s.Substring(5).Split(',')[0]) <= 1224;
        // The program draws some column lines twice, once each way: the same pixels, so lines are compared as a set.
        expected = expected.Where(Compared).Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
        actual = actual.Where(Compared).Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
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
            .Where(t => t.Box < 0 || OnFirstPage(layout.Boxes[t.Box]))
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
            if (!OnFirstPage(p) || chart.Groups[chart.Boxes[b].Group].Style == 5)
            {
                continue; // off the printed page, which is all the golden holds, or a text list's (no outline)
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

        Assert.Empty(missing);
        Assert.Empty(printed);
    }
}
