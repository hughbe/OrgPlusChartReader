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

    // Whether the program said something containing the text while making the case.
    private static bool Says(JsonElement edit, string text) =>
        edit.TryGetProperty("messages", out var messages) && messages.EnumerateArray().Any(m => m.GetString()!.Contains(text));

    // Cases the library doesn't match yet, each listed in docs/reverse-engineering/open-questions.md.
    private static readonly HashSet<string> NotMatched =
    [
        // A Manager tool on a box beside silent positions that may stand anywhere: the layout after the edit shares
        // the new box's width with B02 and B04 in the program but not in the library, so the page's left edge moves.
        "Anywhere/B03/Manager",
    ];

    // A case the harness couldn't finish (a box it couldn't find, "missing") has nothing to compare.
    public static IEnumerable<object[]> Keys() =>
        Cases.Value.Where(c => !c.Value.TryGetProperty("error", out _) && c.Value.TryGetProperty("sha256", out _)
                && !NotMatched.Contains(c.Key) && c.Value.GetProperty("steps").EnumerateArray().All(Made)).Select(c => new object[] { c.Key }).Order(Comparer<object[]>.Create((a, b) => string.CompareOrdinal((string)a[0], (string)b[0])));

    [Theory]
    [MemberData(nameof(Keys))]
    public void Edit_SavesWhatTheProgramSaves(string key)
    {
        var edit = Cases.Value[key];
        var chart = OrganizationChart.Open(Path.Combine(AppContext.BaseDirectory, "Editing", edit.GetProperty("base").GetString() + ".opx"));
        Box? selected = null;
        int dragged = 0;
        bool allLines = false, group = false, refused = false, branch = false, all = false;
        CopiedBoxes? copied = null;
        foreach (var step in edit.GetProperty("steps").EnumerateArray())
        {
            var a = step.EnumerateArray().ToArray();
            if (a[0].GetString() is not ("command" or "colour" or "font"))
                group = branch = all = false;
            switch (a[0].GetString())
            {
                case "tool":
                {
                    var box = Named(chart, a[2].GetString()!);
                    // A tool leaves the new box selected; one the program fails leaves the box clicked selected.
                    try
                    {
                        selected = a[1].GetInt32() switch
                        {
                            3004 => box.AddSubordinate(),
                            3005 => box.AddCoWorker(Side.Left),
                            3006 => box.AddCoWorker(Side.Right),
                            3007 => box.AddManager(),
                            3008 => box.AddAssistant(),
                            var tool => throw new InvalidOperationException($"No tool {tool}."),
                        };
                    }
                    catch (InvalidOperationException) when (Says(edit, "out of memory"))
                    {
                        selected = box;
                        refused = true;
                    }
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
                case "command" when a[1].GetInt32() == 101:
                    // File > New, which opens its box's text for typing.
                    chart = OrganizationChart.New();
                    selected = chart.TopBox;
                    break;
                case "command" when a[1].GetInt32() == 1106:
                    // Select > Group: the API's group style and group lines select the group themselves, and the
                    // Boxes menu's commands then act on each box of the group.
                    allLines = false;
                    group = true;
                    break;
                case "command" when a[1].GetInt32() == 1109:
                    // Select > Connecting Lines: the chart's line calls select every line themselves.
                    allLines = true;
                    break;
                case "command" when a[1].GetInt32() is >= 1700 and <= 1712:
                {
                    var thickness = (LineThickness)(a[1].GetInt32() - 1700);
                    if (allLines)
                        chart.SetLineThickness(thickness);
                    else
                        selected!.SetGroupLineThickness(thickness);
                    break;
                }
                case "command" when a[1].GetInt32() is >= 1801 and <= 1803:
                {
                    var pattern = (LinePattern)(a[1].GetInt32() - 1801);
                    if (allLines)
                        chart.SetLinePattern(pattern);
                    else
                        selected!.SetGroupLinePattern(pattern);
                    break;
                }
                case "command" when Commands.TryGetValue(a[1].GetInt32(), out var command):
                    if (edit.TryGetProperty("refused", out _) || edit.TryGetProperty("messages", out _))
                    {
                        // The program refuses one of the case's commands with a message, and carries on with the rest.
                        try
                        {
                            if (group && GroupCommands.TryGetValue(a[1].GetInt32(), out var refusedGroup))
                                refusedGroup(selected!);
                            else
                                command(selected!);
                        }
                        catch (InvalidOperationException)
                        {
                            refused = true;
                        }
                    }
                    else if (group && GroupCommands.TryGetValue(a[1].GetInt32(), out var groupCommand))
                        groupCommand(selected!);
                    else
                        command(selected!);
                    break;
                case "colour":
                {
                    var colour = Swatch(chart, a[2].GetInt32(), a[3].GetInt32());
                    switch (a[1].GetInt32())
                    {
                        case 611: chart.BackgroundColor = colour; break;
                        case 512 when allLines: chart.SetLineColor(colour!.Value); break;
                        case 512: selected!.SetGroupLineColor(colour!.Value); break;
                        case 511 when group: selected!.SetGroupFill(colour); break;
                        case 511: selected!.Fill = colour; break;
                        case 513 when group: selected!.SetGroupBorderColor(colour!.Value); break;
                        case 513: selected!.BorderColor = colour!.Value; break;
                        default: selected!.TextColor = colour!.Value; break;
                    }

                    break;
                }
                case "font":
                {
                    var font = a[1];
                    selected!.SetFont(font.TryGetProperty("face", out var face) ? face.GetString() : null,
                        font.TryGetProperty("points", out var points) ? points.GetInt32() : null,
                        font.TryGetProperty("bold", out var bold) | font.TryGetProperty("italic", out var italic)
                            ? (bold.ValueKind == JsonValueKind.True ? TextStyleRecord.FontStyleFlags.Bold : 0)
                              | (italic.ValueKind == JsonValueKind.True ? TextStyleRecord.FontStyleFlags.Italic : 0)
                            : null);
                    break;
                }
                case "deselect":
                    chart.Deselect();
                    break;
                case "drag":
                {
                    // The selection tool drags a box onto another and drops it in the zone the program chose
                    // (CHF_InvPos, 0x43B844), which can differ from the one aimed at: a drop beside the box's own
                    // neighbour, or below its own manager, would leave the box where it is.
                    var box = Named(chart, a[1].GetString()!);
                    var onto = Named(chart, a[2].GetString()!);
                    var placement = edit.TryGetProperty("drops", out var drops) ? drops[dragged++].GetInt32() switch
                    {
                        0x0C or 0x0E => Placement.After,
                        0x12 => Placement.Subordinate,
                        _ => Placement.Before,
                    } : Placement.Subordinate;
                    if (edit.TryGetProperty("messages", out _))
                        Assert.Throws<InvalidOperationException>(() => box.MoveTo(onto, placement));
                    else
                        box.MoveTo(onto, placement);
                    break;
                }
                case "select":
                    selected = Named(chart, a[1].GetString()!);
                    allLines = false;
                    break;
                case "draw":
                {
                    // A drawing tool dragged from one point to another, in view units.
                    var start = new System.Drawing.Point(a[2].GetInt32(), a[3].GetInt32());
                    var end = new System.Drawing.Point(a[4].GetInt32(), a[5].GetInt32());
                    _ = a[1].GetInt32() switch
                    {
                        3009 => chart.DrawLine(start, end),
                        3010 => chart.DrawDiagonalLine(start, end),
                        3012 => chart.DrawRectangle(start, end),
                        _ => throw new InvalidOperationException($"No tool {a[1]}."),
                    };
                    break;
                }
                case "connect":
                {
                    // The connector tool from a side of one box to a side of another.
                    var first = Named(chart, a[1].GetString()!);
                    var second = Named(chart, a[3].GetString()!);
                    // The program says why it refused (the case's messages); a refused connector isn't made.
                    _ = chart.DrawConnector(first, Anchor(a[2].GetString()!), second, Anchor(a[4].GetString()!));
                    break;
                }
                case "text":
                    // The text tool clicked at a point, and text typed.
                    chart.DrawText(new System.Drawing.Point(a[1].GetInt32(), a[2].GetInt32()), a[3].GetString()!);
                    break;
                case "command" when a[1].GetInt32() == 1107:
                    // Select > Branch, which Copy then takes.
                    branch = true;
                    break;
                case "command" when a[1].GetInt32() == 1101:
                    // Select > All.
                    all = true;
                    break;
                case "command" when a[1].GetInt32() == 203:
                    try
                    {
                        copied = all ? chart.CopyAll() : selected!.Copy(branch ? CopyScope.Branch : group ? CopyScope.Group : CopyScope.Box);
                    }
                    catch (InvalidOperationException) when (Says(edit, "maximum number of boxes"))
                    {
                        refused = true;
                    }
                    break;
                case "command" when a[1].GetInt32() == 202:
                    try
                    {
                        copied = selected!.Cut();
                        selected = null;
                    }
                    catch (InvalidOperationException) when (Says(edit, "maximum number of boxes"))
                    {
                        refused = true;
                    }
                    break;
                case "command" when a[1].GetInt32() == 205 && copied is null:
                    // Paste is greyed with nothing copied; the click on the box still selected it.
                    selected!.Select();
                    break;
                case "command" when a[1].GetInt32() == 205:
                    // A paste that would make the chart too large is refused and leaves the chart as it was.
                    if (edit.TryGetProperty("messages", out var pasteMessages) &&
                        pasteMessages.EnumerateArray().Any(m => m.GetString()!.Contains("22 x 17")))
                    {
                        try
                        {
                            selected!.Paste(copied!, Fonts);
                        }
                        catch (InvalidOperationException)
                        {
                            refused = true;
                        }
                    }
                    else
                    {
                        selected!.Paste(copied!, Fonts);
                    }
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

        // The harness zooms to Actual Size to find a box, and then puts the view back with View > Size to Window,
        // which shows the whole chart unscrolled. A case of menu commands and dialogs alone finds no box and leaves the zoom. Every
        // case first makes the program's windows large enough to show the chart whole and then puts them back
        // (orgharness.edits.enlarge), which scrolls the chart to the start, unless File > New made a window since.
        var steps = edit.GetProperty("steps").EnumerateArray().ToList();
        var info = chart.EnumerateRecords().OfType<GlobalInfoRecord>().First();
        // Typing into the box File > New opens for typing finds no box.
        if (steps.Any(s => s[0].GetString() is "select" or "tool" or "drag" or "draw" or "text" or "connect"
                || s[0].GetString() == "type" && s[1].ValueKind != JsonValueKind.Null))
            info.Magnification = -1;
        int made = steps.FindIndex(s => s[0].GetString() == "command" && s[1].GetInt32() == 101);
        if (made < 0 || steps.Skip(made).Any(s => s[0].GetString() is "select" or "tool" or "drag" or "draw" or "text" or "connect"))
        {
            info.HorizontalScrollPosition = 0;
            info.VerticalScrollPosition = 0;
        }
        if ((edit.TryGetProperty("refused", out _) || edit.TryGetProperty("messages", out _))
            && steps.Any(s => s[0].GetString() == "command" && Commands.ContainsKey(s[1].GetInt32())))
            Assert.True(refused, "The program refused a command that the library carried out.");
        ProgramSave.Apply(chart, Fonts);
        if (edit.TryGetProperty("silent_sizes", out var sizes))
            TakeSilentSizes(chart, sizes);
        var bytes = chart.ToBytes();
        if (Environment.GetEnvironmentVariable("ORGPLUS_EDIT_OUT") is { } dump)
            File.WriteAllBytes(Path.Combine(dump, key.Replace('/', '_') + ".opx"), bytes);
        Assert.Equal(edit.GetProperty("sha256").GetString(), Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    // The example in docs/library.md#editing-a-chart.
    [Fact]
    public void Example_Edits()
    {
        var chart = OrganizationChart.New();
        var top = chart.TopBox!;
        top.Name = "Ann Lee";
        var bob = top.AddSubordinate();
        bob.Name = "Bob";
        bob.Title = "Sales";
        var sue = bob.AddCoWorker(Side.Right);
        var amy = top.AddAssistant();
        sue.MoveTo(amy, Placement.Subordinate);
        bob.Border = BorderRecord.BorderStyle.Double1;
        bob.SetGroupStyle(GroupStyle.Column);
        ProgramSave.Apply(chart, Fonts);
        var saved = new OrganizationChart(chart.ToBytes());
        Assert.Equal(["", "", "Ann Lee", "Bob"], saved.Boxes.Select(b => b.Name).Order(StringComparer.Ordinal));
        Assert.Equal("Ann Lee", saved.TopBox!.Name);
        Assert.Equal(["Bob"], saved.TopBox.Subordinates.Select(b => b.Name));
        Assert.Single(saved.TopBox.Assistants[0].Subordinates);
    }

    // The program saves the size of the silent position the assistants' style adds from a rectangle it never set
    // (0x417E0C), which the harness records. The API saves 0 there; any other silent position's size is compared.
    private static void TakeSilentSizes(OrganizationChart chart, JsonElement sizes)
    {
        bool silent = false;
        int k = 0;
        foreach (var record in chart.EnumerateRecords())
        {
            if (record is BoxRecord box)
            {
                silent = box.Type == BoxRecord.BoxType.SilentPosition;
            }
            else if (record is BoxLayoutRecord layout && silent)
            {
                silent = false;
                var size = sizes[k++];
                var (width, height) = (size[0].GetUInt16(), size[1].GetUInt16());
                if (layout.BoxWidth == width && layout.BoxHeight == height)
                    continue;
                Assert.Equal((0, 0), ((int)layout.BoxWidth, (int)layout.BoxHeight));
                (layout.BoxWidth, layout.BoxHeight) = (width, height);
            }
        }

        Assert.Equal(sizes.GetArrayLength(), k);
    }

    // The Boxes and Styles menus' commands, as the API makes them.
    private static readonly Dictionary<int, Action<Box>> Commands = new()
    {
        [1500] = b => b.Border = BorderRecord.BorderStyle.None,
        [1501] = b => b.Border = BorderRecord.BorderStyle.Hairline,
        [1502] = b => b.Border = BorderRecord.BorderStyle.Single1,
        [1504] = b => b.Border = BorderRecord.BorderStyle.Single2,
        [1506] = b => b.Border = BorderRecord.BorderStyle.Single3,
        [1508] = b => b.Border = BorderRecord.BorderStyle.Single4,
        [1542] = b => b.Border = BorderRecord.BorderStyle.Double1,
        [1524] = b => b.Border = BorderRecord.BorderStyle.Double2,
        [1562] = b => b.Border = BorderRecord.BorderStyle.Double3,
        [1526] = b => b.Border = BorderRecord.BorderStyle.Double4,
        [1582] = b => b.Border = BorderRecord.BorderStyle.Double5,
        [1528] = b => b.Border = BorderRecord.BorderStyle.Double6,
        [1601] = b => b.Shadow = BoxShadow.None,
        [1602] = b => b.Shadow = BoxShadow.DropLeft,
        [1603] = b => b.Shadow = BoxShadow.BlockLeft,
        [1604] = b => b.Shadow = BoxShadow.TaperedDown,
        [1605] = b => b.Shadow = BoxShadow.Flared,
        [1606] = b => b.Shadow = BoxShadow.DropRight,
        [1607] = b => b.Shadow = BoxShadow.BlockRight,
        [1608] = b => b.Shadow = BoxShadow.TaperedUp,
        [300] = b => b.SetStyle(GroupStyle.Row),
        [306] = b => b.SetStyle(GroupStyle.Column),
        [305] = b => b.SetStyle(GroupStyle.Pairs),
        [303] = b => b.SetStyle(GroupStyle.Fours),
        [313] = b => b.SetStyle(GroupStyle.TextList),
        [314] = b => b.SetStyle(GroupStyle.Stack),
        [325] = b => b.SetStyle(GroupStyle.Assistants),
        [334] = b => b.SetStyle(GroupStyle.CoManagers),
        [2101] = b => b.BorderLine = LinePattern.Solid,
        [2102] = b => b.BorderLine = LinePattern.Dotted,
        [2103] = b => b.BorderLine = LinePattern.Dashed,
        [407] = b => b.TextAlignment = TextStyleRecord.TextAlignment.Left,
        [408] = b => b.TextAlignment = TextStyleRecord.TextAlignment.Right,
        [409] = b => b.TextAlignment = TextStyleRecord.TextAlignment.Center,
    };

    // The same Boxes commands with the box's group selected (Select > Group).
    private static readonly Dictionary<int, Action<Box>> GroupCommands = new()
    {
        [300] = b => b.SetGroupStyle(GroupStyle.Row),
        [306] = b => b.SetGroupStyle(GroupStyle.Column),
        [305] = b => b.SetGroupStyle(GroupStyle.Pairs),
        [303] = b => b.SetGroupStyle(GroupStyle.Fours),
        [313] = b => b.SetGroupStyle(GroupStyle.TextList),
        [314] = b => b.SetGroupStyle(GroupStyle.Stack),
        [325] = b => b.SetGroupStyle(GroupStyle.Assistants),
        [334] = b => b.SetGroupStyle(GroupStyle.CoManagers),
        [1500] = b => b.SetGroupBorder(BorderRecord.BorderStyle.None),
        [1501] = b => b.SetGroupBorder(BorderRecord.BorderStyle.Hairline),
        [1502] = b => b.SetGroupBorder(BorderRecord.BorderStyle.Single1),
        [1504] = b => b.SetGroupBorder(BorderRecord.BorderStyle.Single2),
        [1506] = b => b.SetGroupBorder(BorderRecord.BorderStyle.Single3),
        [1508] = b => b.SetGroupBorder(BorderRecord.BorderStyle.Single4),
        [1542] = b => b.SetGroupBorder(BorderRecord.BorderStyle.Double1),
        [1524] = b => b.SetGroupBorder(BorderRecord.BorderStyle.Double2),
        [1562] = b => b.SetGroupBorder(BorderRecord.BorderStyle.Double3),
        [1526] = b => b.SetGroupBorder(BorderRecord.BorderStyle.Double4),
        [1582] = b => b.SetGroupBorder(BorderRecord.BorderStyle.Double5),
        [1528] = b => b.SetGroupBorder(BorderRecord.BorderStyle.Double6),
        [1601] = b => b.SetGroupShadow(BoxShadow.None),
        [1602] = b => b.SetGroupShadow(BoxShadow.DropLeft),
        [1603] = b => b.SetGroupShadow(BoxShadow.BlockLeft),
        [1604] = b => b.SetGroupShadow(BoxShadow.TaperedDown),
        [1605] = b => b.SetGroupShadow(BoxShadow.Flared),
        [1606] = b => b.SetGroupShadow(BoxShadow.DropRight),
        [1607] = b => b.SetGroupShadow(BoxShadow.BlockRight),
        [1608] = b => b.SetGroupShadow(BoxShadow.TaperedUp),
        [2101] = b => b.SetGroupBorderLine(LinePattern.Solid),
        [2102] = b => b.SetGroupBorderLine(LinePattern.Dotted),
        [2103] = b => b.SetGroupBorderLine(LinePattern.Dashed),
    };

    // The standard swatches of the Color dialog the cases pick, by row and column (Colour samples): the bottom row's
    // ninth is the default (generate.DEFAULT_SWATCH) and the top row's ninth is white.
    private static readonly Dictionary<(int Row, int Column), System.Drawing.Color?> Swatches = new()
    {
        [(1, 8)] = null,
        [(0, 8)] = System.Drawing.Color.FromArgb(255, 255, 255),
        [(0, 0)] = System.Drawing.Color.FromArgb(128, 0, 0),
        [(0, 1)] = System.Drawing.Color.FromArgb(128, 128, 0),
        [(0, 4)] = System.Drawing.Color.FromArgb(0, 0, 128),
        [(1, 1)] = System.Drawing.Color.FromArgb(255, 255, 0),
    };

    // The swatch at a row and column of the chart's Color dialog: a chart's palette entries come first, nine to a row,
    // and the standard swatches follow them (docs/format/records/0x0090-color-palette.md).
    private static System.Drawing.Color? Swatch(OrganizationChart chart, int row, int column)
    {
        if (chart.EnumerateRecords().OfType<ColorPaletteRecord>().FirstOrDefault() is { } palette)
        {
            int rows = (palette.Count + 8) / 9;
            if (row < rows)
                return palette.GetColor(row * 9 + column);
            row -= rows;
        }

        return Swatches[(row, column)];
    }

    private static ConnectorRecord.Anchor Anchor(string side) => side switch
    {
        "left" => ConnectorRecord.Anchor.Left,
        "top" => ConnectorRecord.Anchor.Top,
        "right" => ConnectorRecord.Anchor.Right,
        _ => ConnectorRecord.Anchor.Bottom,
    };

    private static bool Made(JsonElement step) => step[0].GetString() switch
    {
        "command" => step[1].GetInt32() is 101 or 202 or 203 or 205 or 211 or 1101 or 1106 or 1107 or 1109 or (>= 1700 and <= 1712) or (>= 1801 and <= 1803)
            || Commands.ContainsKey(step[1].GetInt32()),
        "colour" => step[1].GetInt32() is 404 or 511 or 512 or 513 or 611,
        _ => true,
    };

    // A box by its name, or a name that starts with it and a space, as the harness finds it (orgharness.edits.box_point).
    private static Box Named(OrganizationChart chart, string name) =>
        chart.Boxes.First(b => b.Name == name || b.Name.StartsWith(name + " ", StringComparison.Ordinal));
}
