using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using OrgPlusChartReader.Rendering;
using Xunit;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Edits made through <see cref="Box"/> against the program: each case of Data/edits.json.gz, which
/// Harness/orgharness/edits.py records, is an edit the 1995 build made through its box tools, mouse and Edit menu on a
/// chart of Samples/Editing, and the SHA-256 of the file it saved. The same edit through the API, then
/// <see cref="ProgramSave.Apply"/>, has to give the same file (docs/editing.md).
/// </summary>
public class EditingTests
{
    private static readonly Lazy<Dictionary<string, JsonElement>> Cases = new(() =>
    {
        using var stream = new GZipStream(File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "edits.json.gz")),
            CompressionMode.Decompress);
        return JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(stream)!;
    });

    private static readonly FontCatalog Fonts = FontCatalog.Mac();

    public static IEnumerable<object[]> Keys() =>
        Cases.Value.Where(c => !c.Value.TryGetProperty("error", out _)).Select(c => new object[] { c.Key }).Order(Comparer<object[]>.Create((a, b) => string.CompareOrdinal((string)a[0], (string)b[0])));

    [Theory]
    [MemberData(nameof(Keys))]
    public void Edit_SavesWhatTheProgramSaves(string key)
    {
        var edit = Cases.Value[key];
        var chart = OrganizationChart.Open(Path.Combine(AppContext.BaseDirectory, "Editing", edit.GetProperty("base").GetString() + ".opx"));
        Box? selected = null;
        foreach (var step in edit.GetProperty("steps").EnumerateArray())
        {
            var a = step.EnumerateArray().ToArray();
            switch (a[0].GetString())
            {
                case "tool":
                {
                    var box = Named(chart, a[2].GetString()!);
                    // A tool leaves the new box selected.
                    selected = a[1].GetInt32() switch
                    {
                        3004 => box.AddSubordinate(),
                        3005 => box.AddCoWorker(Side.Left),
                        3006 => box.AddCoWorker(Side.Right),
                        3007 => box.AddManager(),
                        3008 => box.AddAssistant(),
                        var tool => throw new InvalidOperationException($"No tool {tool}."),
                    };
                    break;
                }
                case "type":
                {
                    // Typing a box's fields in turn, Tab between them; a step naming no box types into the one a tool
                    // just made.
                    var box = a[1].ValueKind == JsonValueKind.Null ? selected! : Named(chart, a[1].GetString()!);
                    int field = 0;
                    foreach (var text in a[2].EnumerateArray())
                        box.SetText(field++, text.GetString()!);
                    selected = null;
                    break;
                }
                case "select":
                    selected = Named(chart, a[1].GetString()!);
                    break;
                case "command" when a[1].GetInt32() == 211:
                    // A command the program refused (its menu item greyed) changed nothing.
                    if (!edit.TryGetProperty("refused", out _))
                        selected!.Delete();
                    break;
                default:
                    throw new InvalidOperationException($"No step {a[0]}.");
            }
        }

        // The harness's window shows the chart at Actual Size when it saves.
        chart.EnumerateRecords().OfType<GlobalInfoRecord>().First().Magnification = -1;
        ProgramSave.Apply(chart, Fonts);
        Assert.Equal(edit.GetProperty("sha256").GetString(), Convert.ToHexStringLower(SHA256.HashData(chart.ToBytes())));
    }

    private static Box Named(OrganizationChart chart, string name) => chart.Boxes.First(b => b.Name == name);
}
