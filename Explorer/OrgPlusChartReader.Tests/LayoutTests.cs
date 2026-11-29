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
    /// Charts the row layout covers completely: every group in style 0, no assistants or co-managers, no drawing
    /// objects (whose rectangles the program prints among the boxes), and no text shadows (which enlarge boxes in a
    /// way not yet measured: Display.md, open questions).
    /// </summary>
    public static IEnumerable<object[]> RowStyleCharts()
    {
        foreach (var (path, _) in s_goldens.Value.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            var chart = Load(path);
            if (chart.Groups.All(g => g.Style == 0 && !g.IsCoManager)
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
            && (s.Id == OrganizationChartRecordId.ShapesSection && s.Records.Count > 0 || Contains(s.Records)));
    }

    /// <summary>The rectangles the program printed as rectangles: filled boxes and drop shadows.</summary>
    private static List<string> PrintedRectangles(string path) =>
        s_goldens.Value[path].GetProperty("boxes").EnumerateArray()
            .Select(b => string.Join(",", b.EnumerateArray().Select(v => v.GetInt32()))).ToList();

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
            if (p.OutlineRight < 0 || p.OutlineLeft > 1224 || p.OutlineBottom < 0 || p.OutlineTop > 1584)
            {
                continue; // off the printed page, which is all the golden holds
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
