using System.Drawing;
using System.Text.Json;
using OrgPlusChartReader.Rendering;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Tests against the charts in Samples/Generated, which Microsoft Organization Chart itself wrote after one feature was
/// applied through its menus, dialogs or mouse (Samples/Generated/manifest.json says how). Each test checks that the
/// reader finds that feature where docs/format says it is stored.
/// </summary>
public class GeneratedSampleTests
{
    private static List<OrganizationChartRecord> Records(string name)
    {
        var chart = new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", name + ".opx")));
        return Flatten(chart.Records).ToList();
    }

    private static IEnumerable<OrganizationChartRecord> Flatten(IEnumerable<OrganizationChartRecord> records)
    {
        foreach (var record in records)
        {
            yield return record;
            if (record is OrganizationChartSubstream substream)
            {
                foreach (var child in Flatten(substream.Records))
                {
                    yield return child;
                }
            }
        }
    }

    // The 16 swatches of the Color dialog, top row first.
    private static readonly Color[] s_swatches =
    {
        Color.FromArgb(0x80, 0x00, 0x00), Color.FromArgb(0x80, 0x80, 0x00), Color.FromArgb(0x00, 0x80, 0x00), Color.FromArgb(0x00, 0x80, 0x80),
        Color.FromArgb(0x00, 0x00, 0x80), Color.FromArgb(0x80, 0x00, 0x80), Color.FromArgb(0xC0, 0xC0, 0xC0), Color.FromArgb(0xA0, 0xA0, 0xA4),
        Color.FromArgb(0xFF, 0x00, 0x00), Color.FromArgb(0xFF, 0xFF, 0x00), Color.FromArgb(0x00, 0xFF, 0x00), Color.FromArgb(0x00, 0xFF, 0xFF),
        Color.FromArgb(0x00, 0x00, 0xFF), Color.FromArgb(0xFF, 0x00, 0xFF), Color.FromArgb(0x80, 0x80, 0x80), Color.FromArgb(0x00, 0x00, 0x00),
    };

    /// <summary>The program-written charts the layout covers (those in the layout goldens).</summary>
    public static IEnumerable<object[]> LaidOutGeneratedCharts() =>
        LayoutTests.RowStyleCharts().Where(c => ((string)c[0]).StartsWith("Generated/", StringComparison.Ordinal));

    [Theory]
    [MemberData(nameof(LaidOutGeneratedCharts))]
    public void TheSavedAnchorX_IsWhereTheTopBoxEndedUp(string path)
    {
        // docs/rendering/page.md: when it saves, the program writes the anchor x (0x0022 offset 36) the chart ended up with:
        // where the top-level boxes' stem ended up, on the page (the margins aren't taken off).
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, path))));
        if (!chart.PageSetup.CenterHorizontally || chart.RootGroup < 0)
        {
            return;
        }

        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        Assert.Equal((int)chart.PageSetup.AnchorX, layout.RootStem);
    }

    public static IEnumerable<object[]> Swatches() => Enumerable.Range(0, 16).Select(i => new object[] { i });

    private static int Argb(Color color) => color.ToArgb();

    [Fact]
    public void DefaultBoxColour_SetsTheFillFlag()
    {
        // Colour > Default (the swatch beyond the palette) leaves the fill to the program: nothing is painted.
        Assert.True(Records("Colour/BoxDefault").OfType<BoxRecord>().Single().IsDefaultFill);
    }

    [Theory]
    [MemberData(nameof(Swatches))]
    public void ColourSwatch_IsStoredInEachColourField(int swatch)
    {
        int expected = Argb(s_swatches[swatch]);
        Assert.Equal(expected, Argb(Records($"Colour/Box{swatch:00}").OfType<BoxRecord>().Single().FillColor));
        Assert.False(Records($"Colour/Box{swatch:00}").OfType<BoxRecord>().Single().IsDefaultFill);
        Assert.Equal(expected, Argb(Records($"Colour/Border{swatch:00}").OfType<BorderRecord>()
            .Last(x => x.Id == OrganizationChartRecordId.Border).Color));
        Assert.Equal(expected, Argb(Records($"Colour/Background{swatch:00}").OfType<BodyInfoRecord>().Single().BackgroundColor));
        Assert.Contains(Records($"Colour/Line{swatch:00}").OfType<LineRecord>(), x => Argb(x.Color) == expected);

        // Text colours are stored red, green, blue rather than red, blue, green, but name the same colour.
        var text = Records($"Colour/Text{swatch:00}").OfType<TextStyleRecord>()
            .First(x => x.Property == TextStyleRecord.TextStyleProperty.TextColor);
        Assert.Equal(expected, Argb(text.Color!.Value));
    }

    [Fact]
    public void DefaultColour_SetsTheDefaultFlag()
    {
        var box = Records("Colour/BoxDefault").OfType<BoxRecord>().Single();
        Assert.Equal(0xFF, box.ColorHighByte);
    }

    [Theory]
    [InlineData(1, BorderRecord.BorderStyle.None)]
    [InlineData(2, BorderRecord.BorderStyle.Single1)]
    [InlineData(3, BorderRecord.BorderStyle.Single3)]
    [InlineData(4, BorderRecord.BorderStyle.Double1)]
    [InlineData(5, BorderRecord.BorderStyle.Double3)]
    [InlineData(6, BorderRecord.BorderStyle.Double5)]
    [InlineData(7, BorderRecord.BorderStyle.Hairline)]
    [InlineData(8, BorderRecord.BorderStyle.Single2)]
    [InlineData(9, BorderRecord.BorderStyle.Single4)]
    [InlineData(10, BorderRecord.BorderStyle.Double2)]
    [InlineData(11, BorderRecord.BorderStyle.Double4)]
    [InlineData(12, BorderRecord.BorderStyle.Double6)]
    public void BorderStyleMenu_IsStored(int menuItem, BorderRecord.BorderStyle expected)
    {
        var borders = Records($"Border/Border{menuItem}").OfType<BorderRecord>().Where(x => x.Id == OrganizationChartRecordId.Border);
        Assert.All(borders, x => Assert.Equal(expected, x.Style));
    }

    [Theory]
    [InlineData("WrapAlone", 0)]
    [InlineData("WrapBesideWide", 1)]
    [InlineData("WrapRounded", 1)]
    [InlineData("WrapOctagonRoot", 0)]
    [InlineData("WrapRoundedRoot", 0)]
    public void WrappingField_IsKeptThroughTheProgramsSave(string name, int box)
    {
        // Set by edit (text-style property 6 on the field's own style; no menu sets it in this edition).
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Text", name + ".opx"))));
        Assert.True(chart.Boxes[box].Fields[0].Style.Wrap);
        Assert.False(chart.Boxes[box].Fields[1].Style.Wrap);
    }

    [Fact]
    public void FieldLabelsNameFormat_KeepsTheFieldsTheirLabelsAndTheFormatInTheDefaultStyle()
    {
        // Set by edit (properties 8 and 5 of the canvas default's style; no menu sets them in this edition). Only the
        // Name field inherits the format: the program writes 0 into every other style.
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Text", "FieldLabelsNameFormat.opx"))));
        Assert.Equal(new[] { "Name", "Title", "Comment 1", "Comment 2" }, chart.FieldDefinitions.Select(d => d.Label));
        Assert.Equal(new[] { BoxTextPartTypeRecord.BoxTextPartType.Name, BoxTextPartTypeRecord.BoxTextPartType.Text,
            BoxTextPartTypeRecord.BoxTextPartType.Text, BoxTextPartTypeRecord.BoxTextPartType.Text },
            chart.FieldDefinitions.Select(d => d.Kind));
        Assert.Equal(15, chart.DefaultTextStyle.NameFormat);
        Assert.Equal(new[] { 15, 0, 0, 0 }, chart.Boxes[0].Fields.Select(f => f.Style.NameFormat));
        Assert.All(chart.Boxes[0].Fields, f => Assert.True(f.Style.ShowsLabel));
    }

    [Theory]
    [InlineData("NameFormatInitials", "J. Q. Public, Jr.")]
    [InlineData("NameFormatLastFirst", "PUBLIC, John Quincy, Jr.")]
    public void NameFormat_IsShownInTheBox(string name, string shown)
    {
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Text", name + ".opx"))));
        Assert.Equal("John Quincy Public, Jr.", chart.Boxes[0].Fields[0].Text); // stored as typed
        Assert.Contains(ChartLayout.Compute(chart, FontCatalog.Mac()).Texts, t => t.Box == 0 && t.Text == shown);
    }

    [Theory]
    // The octagonal root sets its level's width itself, so it wraps at its own text width, one word to a line, and is
    // widened by twice its growth; the rounded one is narrower than its children and wraps at the width it shares.
    [InlineData("WrapOctagonRoot", new[] { "The", "quick", "brown", "fox", "jumps", "over", "Boss" }, 159, 305)]
    [InlineData("WrapRoundedRoot", new[] { "a b c d e", "f", "Boss" }, 141, 133)]
    public void ShapedWrappingRoot_WrapsAtTheWidthItsLevelHad(string name, string[] lines, int width, int height)
    {
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Text", name + ".opx"))));
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        Assert.Equal(lines, layout.Texts.Where(t => t.Box == 0).OrderBy(t => t.Y).Select(t => t.Text));
        var root = layout.Boxes[0];
        Assert.Equal((width, height), (root.OutlineRight - root.OutlineLeft, root.OutlineBottom - root.OutlineTop));
    }

    [Theory]
    [InlineData("OrgPlus12", 12)]
    [InlineData("OrgPlus16", 16)]
    [InlineData("OrgPlus22", 22)]
    [InlineData("OrgPlus16NoBorder", 16)]
    [InlineData("OrgPlus16Rounded", 16)]
    [InlineData("OrgPlus12NoBorder", 12, 22)]
    [InlineData("OrgPlus22DoubleBorder", 22, 24)]
    [InlineData("OrgPlus12Pen8", 12)]
    [InlineData("OrgPlus16Pen8", 16)]
    public void OrgPlusColumn_IsKeptAndHangsItsBoxesBesideItsLine(string name, int style, int joining = 23)
    {
        // The program keeps an Org Plus style through its save, and lays it out (docs/rendering/columns.md#the-org-plus-columns):
        // 16 and 22 hang the boxes left of the line (16Rounded: the line width / 8 in from the right, the corner being larger), 12 lines its boxes up with the parent's left, 22 with its right.
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Style", name + ".opx"))));
        Assert.All(chart.Groups.Where(g => g.Boxes.Count > 0), g => Assert.Equal(style, g.Style));
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        int root = chart.Groups[chart.RootGroup].Boxes[0], group = chart.Boxes[root].ChildGroups[0];
        var parent = layout.Boxes[root];
        var branches = layout.Lines.Where(l => l.Group == group && l.Part == ConnectingLinePart.Branch).ToList();
        int line = Assert.Single(branches.Select(l => l.X1).Distinct());
        // Every box stands the same distance from the line, on its side: far enough that the subtrees clear it.
        int distance = Assert.Single(chart.Groups[group].Boxes
            .Select(b => style == 12 ? layout.Boxes[b].OutlineLeft - line : line - layout.Boxes[b].OutlineRight).Distinct());
        Assert.True(distance >= 22);
        foreach (int b in chart.Groups[group].Boxes)
        {
            var box = layout.Boxes[b];
            if (style == 12)
            {
                Assert.Equal(parent.OutlineLeft, box.OutlineLeft);
            }
            else if (style == 22)
            {
                Assert.Equal(parent.OutlineRight - (parent.Right - parent.Left) % 2, box.OutlineRight);
            }
        }

        if (style != 16)
        {
            // Hung from a horizontal at the height of a row's joining line, from under the parent's centre: offset 10 + o/2
            // below the parent's outline, 23 with the default border.
            var across = Assert.Single(layout.Lines, l => l.Group == group && l.Part == ConnectingLinePart.Joining);
            Assert.Equal((parent.OutlineBottom + joining, line), (across.Y1, across.X2));
        }
    }

    [Fact]
    public void OrgPlusStaggered_HangsEverySecondBoxALevelLower()
    {
        // Style 1 (docs/rendering/rows.md#staggered-rows): the second and fourth boxes hang a level lower, the vertical
        // gap + the outer width (14 + 2) below the upper boxes; each lower box's drop stands the near gap (22 + o/2) from
        // the upper boxes either side, and every box's groups hang from below the lower boxes.
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Style", "OrgPlus1.opx"))));
        Assert.All(chart.Groups.Where(g => g.Boxes.Count > 0), g => Assert.Equal(1, g.Style));
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        int root = chart.Groups[chart.RootGroup].Boxes[0], group = chart.Boxes[root].ChildGroups[0];
        var boxes = chart.Groups[group].Boxes.Select(b => layout.Boxes[b]).ToList();
        Assert.Equal((boxes[0].OutlineTop, boxes[1].OutlineTop), (boxes[2].OutlineTop, boxes[3].OutlineTop));
        Assert.Equal(boxes[0].OutlineBottom + 14 + 2, boxes[1].OutlineTop);

        var drops = layout.Lines.Where(l => l.Group == group && l.Part == ConnectingLinePart.Drop).Select(l => l.X1).OrderBy(x => x).ToList();
        Assert.Equal(4, drops.Count);
        // The third box stands against the second's drop, and the fourth's drop against the third box; the second
        // stands further out, as its children clear the first's.
        Assert.Equal((23, 23), (boxes[2].OutlineLeft - drops[1], drops[3] - boxes[2].OutlineRight));
        Assert.True(drops[1] - boxes[0].OutlineRight > 23);

        // The first two boxes' groups, one upper and one lower, hang from the same height.
        var below = chart.Groups[group].Boxes.Take(2).Select(b => chart.Boxes[b].ChildGroups[0]).ToList();
        Assert.Single(below.Select(g => layout.Lines.First(l => l.Group == g && l.Part == ConnectingLinePart.Joining).Y1).Distinct());
    }

    [Fact]
    public void OrgPlusEnclosed_StacksChildrenInsideTheParentsBox()
    {
        // Style 19 (docs/rendering/lists-and-stacks.md#enclosed-stack-style-19): a box's children stack inside its own
        // outline, below a hairline under its own part, with no lines; the stack's boxes share one width.
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Style", "OrgPlus19.opx"))));
        Assert.All(chart.Groups.Where(g => g.ParentBox >= 0), g => Assert.Equal(19, g.Style));
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        var parent = layout.Boxes[root];
        var kids = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes;
        Assert.NotEqual(int.MinValue, parent.Divider);
        Assert.Single(kids.Select(b => layout.Boxes[b].OutlineLeft + layout.Boxes[b].OutlineRight).Distinct()); // centred alike
        Assert.All(kids, b =>
        {
            var box = layout.Boxes[b];
            Assert.True(box.OutlineLeft > parent.OutlineLeft && box.OutlineRight < parent.OutlineRight);
            Assert.True(box.OutlineTop > parent.Divider && box.OutlineBottom < parent.OutlineBottom);
        });
        // The first two children enclose their own; the last two don't.
        Assert.Equal(new[] { true, true, false, false }, kids.Select(b => layout.Boxes[b].Divider != int.MinValue));
        Assert.DoesNotContain(layout.Lines, l => l.Group != chart.RootGroup && chart.Groups[l.Group].ParentBox >= 0);
    }

    [Theory]
    [InlineData("OrgPlus7", 7)]
    [InlineData("OrgPlus9", 9)]
    public void OrgPlusListedStack_HangsAFrameBesideALine(string name, int style)
    {
        // Styles 7 and 9 (docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9): each group below the top is a
        // stack whose frame stands left (7) or right (9) of a vertical line, joined to it by a horizontal halfway down;
        // the boxes' rectangles are lined up.
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Style", name + ".opx"))));
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        var groups = chart.Groups.Select((g, i) => (g, i)).Where(x => x.g.ParentBox >= 0).ToList();
        Assert.NotEmpty(groups);
        foreach (var (group, g) in groups)
        {
            Assert.Equal(style, group.Style);
            var stem = Assert.Single(layout.Lines, l => l.Group == g && l.Part == ConnectingLinePart.Stem);
            var branch = Assert.Single(layout.Lines, l => l.Group == g && l.Part == ConnectingLinePart.Branch);
            var frame = Assert.Single(layout.Frames, f => f.Group == g);
            Assert.Equal((stem.X2, stem.Y2), (branch.X1, branch.Y1));
            Assert.True(frame.Top < branch.Y1 && branch.Y1 < frame.Bottom);
            Assert.Equal(style == 7 ? frame.Right : frame.Left, branch.X2);
            Assert.Single(group.Boxes.Select(b => layout.Boxes[b].OutlineLeft).Distinct());
        }
    }

    [Theory]
    [InlineData(23)]
    [InlineData(29)]
    [InlineData(24)]
    [InlineData(32)]
    [InlineData(26)]
    [InlineData(28)]
    [InlineData(33)]
    public void AssistantStyles_PlaceTheAssistantsAsTheProgramDoes(int style)
    {
        // docs/rendering/assistants-and-co-managers.md#other-assistant-styles: three assistants beside or under the root.
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Style", $"Assistants{style}.opx"))));
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int g = chart.Boxes[root].ChildGroups[0];
        Assert.Equal(style, chart.Groups[g].Style);
        var manager = layout.Boxes[root];
        int centre = (manager.Left + manager.Right) / 2;
        var assistants = chart.Groups[g].Boxes.Where(b => chart.Boxes[b].Type != BoxRecord.BoxType.SilentPosition).Select(b => layout.Boxes[b]).ToList();
        Assert.Equal(3, assistants.Count);
        switch (style)
        {
            case 23 or 29:
                // One column on one side of the stem, a box a row.
                Assert.All(assistants, a => Assert.Equal(style == 29, a.Left > centre));
                Assert.Equal(3, assistants.Select(a => a.Top).Distinct().Count());
                break;
            case 24 or 32 or 26:
                // A chain at the manager's height, joined by a link between each two neighbours.
                Assert.All(assistants, a => Assert.Equal(manager.Top, a.Top));
                int left = style == 24 ? 3 : style == 32 ? 0 : 2;
                Assert.Equal(left, assistants.Count(a => a.Right < manager.Left));
                Assert.Equal(3, layout.Lines.Count(l => l.Group == g && l.Part == ConnectingLinePart.Link));
                break;
            case 28:
                // A stack in a frame under the manager, the subordinates below the frame.
                var frame = Assert.Single(layout.Frames, f => f.Group == g);
                Assert.All(assistants, a => Assert.True(a.Left > frame.Left && a.Right < frame.Right && a.Top > frame.Top));
                break;
            case 33:
                // A stack inside the manager's box, below its hairline.
                Assert.NotEqual(int.MinValue, manager.Divider);
                Assert.All(assistants, a => Assert.True(a.Top > manager.Divider && a.Bottom <= manager.Bottom));
                break;
        }
    }

    [Fact]
    public void StackedBoxOverNarrowerGroups_DrawsItsFrameNearer()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: one box over a narrower stack, under a double border of 8
        // (outer width 4): it counts ⌈8/2⌉ narrower each side, so its frame's outer lines are 2 outside its rectangle,
        // not 6.
        var (chart, layout) = Laid("Style", "OrgPlus6OverNarrowStack");
        int box = chart.Groups.Select((g, i) => i).Where(i => chart.Groups[i].Boxes.Count == 1)
            .Select(i => chart.Groups[i].Boxes[0]).Single(b => chart.Boxes[b].ChildGroups.Count > 0 && chart.Boxes[b].Group != chart.RootGroup);
        var frame = Assert.Single(layout.Frames, f => f.Group == chart.Boxes[box].Group);
        Assert.Equal(layout.Boxes[box].Left - 2, frame.Left);
        Assert.Equal(layout.Boxes[box].Right + 2, frame.Right);
    }

    [Theory]
    [InlineData("OrgPlus6OverColumnDoubleBorder", 2)]
    [InlineData("OrgPlus6OverColumnThickInnerBorder", 5)]
    public void StackedBoxOverAColumn_SizesItsFrameByTheWholeBorderAndPlacesItsBoxByTheOuter(string name, int outside)
    {
        // docs/rendering/lists-and-stacks.md#exceptions: a stacked box over a column, under a border whose whole width W
        // is more than its outer width o (8 and 4; 12 and 2). The frame counts the box and the column ⌈W/2⌉ narrower, so
        // its outer line is (W − o)/2 outside the box's rectangle, and the parent stands over the frame's middle; the
        // box itself is placed as if they were o/2 narrower.
        var (chart, layout) = Laid("Style", name);
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int box = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0];
        var frame = Assert.Single(layout.Frames);
        Assert.Equal(layout.Boxes[box].Left - outside, frame.Left);
        Assert.Equal((layout.Boxes[root].Left + layout.Boxes[root].Right) / 2, (frame.Left + frame.Right) / 2);
    }

    [Theory]
    [InlineData("OrgPlus6OverHungColumn", 29, 54)]
    [InlineData("OrgPlus6WideOverHungColumn", 2, 150)]
    public void StackedBoxOverAHungColumn_CountsTheLineNearer(string name, int outside, int parentFromBox)
    {
        // docs/rendering/lists-and-stacks.md#exceptions, under a double border (outer width 4, whole 8). Over a style 12
        // column the line, 22 left of the box, counts 4/2 − 1 nearer, so the frame's outer line is 29 left of the box
        // and the parent 54 right of its left side. In style 22 a box wider than its column sizes its frame 4 narrower
        // each side: 2 outside the box, the parent over the middle.
        var (chart, layout) = Laid("Style", name);
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int box = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0];
        var frame = Assert.Single(layout.Frames);
        Assert.Equal(layout.Boxes[box].Left - outside, frame.Left);
        Assert.Equal(layout.Boxes[box].Left + parentFromBox, (layout.Boxes[root].Left + layout.Boxes[root].Right) / 2);
    }

    [Fact]
    public void TrunkOfOneBoxOverAGroup_CountsOnlyDownToItsJoiningLine()
    {
        // docs/rendering/columns.md#trunks-styles-8-and-15: the first box's trunk of one box over a box counts in
        // packing only as far as it is drawn, so the second box's row may come within 12 of it lower down, and the two
        // boxes stand a row's 24 apart.
        var (chart, layout) = Laid("Style", "TrunkOfOneBesideRow");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        var boxes = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes;
        Assert.Equal(24, layout.Boxes[boxes[1]].OutlineLeft - layout.Boxes[boxes[0]].OutlineRight);
    }

    [Fact]
    public void TrunkOfOneBoxOverAGroup_CountsAgainBelowItsBox()
    {
        // docs/rendering/columns.md#trunks-styles-8-and-15: below its box the trunk counts again, so the pairs box two
        // rows down under the second box stands 23 from it, and the two boxes stand 46 apart.
        var (chart, layout) = Laid("Style", "TrunkOfOneBesideLowerBox");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        var boxes = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes;
        Assert.Equal(46, layout.Boxes[boxes[1]].OutlineLeft - layout.Boxes[boxes[0]].OutlineRight);
    }

    [Fact]
    public void FoursOfThreeOverGroups_KeepsTheLineAboveClearOfItsSecondLine()
    {
        // docs/rendering/columns.md#fours-beside-a-neighbour: the pairs line stands 22 from the second line of the fours
        // group under its third box, as from a subtree's line, though boxes beside the fours don't count that line.
        var (chart, layout) = Laid("Style", "FoursOfThreeBesidePairsLine");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int pairs = chart.Boxes[root].ChildGroups[0];
        int fours = chart.Boxes[chart.Groups[pairs].Boxes[2]].ChildGroups[0];
        int pairsLine = layout.Lines.Where(l => l.Group == pairs && l.Part == ConnectingLinePart.Column).Max(l => l.X1);
        int foursLine = layout.Lines.Where(l => l.Group == fours && l.Part == ConnectingLinePart.Column).Max(l => l.X1);
        Assert.Equal(22, pairsLine - foursLine);
    }

    [Fact]
    public void FoursSecondLine_LeavesOutThePushFromTheMiddleSubtreesReachLeft()
    {
        // docs/rendering/columns.md#fours-style-4: the row of two under the second box reaches left of it, which
        // pushes the box out but not the second line, so the line runs through the third box, left of it.
        var (chart, layout) = Laid("Style", "FoursSecondLineThroughBox");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int fours = chart.Boxes[root].ChildGroups[0];
        int third = chart.Groups[fours].Boxes[2];
        int line2 = layout.Lines.Where(l => l.Group == fours && l.Part == ConnectingLinePart.Column).Max(l => l.X1);
        Assert.InRange(line2, layout.Boxes[third].Left + 1, layout.Boxes[third].Right - 1);
        var branch = layout.Lines.Single(l => l.Group == fours && l.Part == ConnectingLinePart.Branch && l.X1 == line2 && l.Layer == 2);
        Assert.True(branch.BoxLeft);
    }

    [Theory]
    [InlineData("OrgPlus6WideOverHungColumn12Hairline", false)]
    [InlineData("OrgPlus6WideOverHungColumn22Hairline", true)]
    public void HairlineStackedBoxWiderThanItsHungColumn_EndsItsFrameAtItsReach(string name, bool column)
    {
        // docs/rendering/lists-and-stacks.md#exceptions: under a hairline, a stacked box wider than its style 12 column
        // reaches furthest right itself and is measured at its reach, so the frame's right line is on the box's; in
        // style 22 the frame's right line is on the column's line.
        var (chart, layout) = Laid("Style", name);
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int box = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0];
        int columnGroup = chart.Boxes[box].ChildGroups[0];
        var frame = Assert.Single(layout.Frames);
        int right = column ? layout.Lines.Where(l => l.Group == columnGroup && l.X1 == l.X2).Max(l => l.X1) : layout.Boxes[box].Right;
        Assert.Equal(right, frame.Right);
    }

    [Theory]
    [InlineData("Style22")]
    [InlineData("TopTextListThinLine")]
    public void TopLevelTextList_IsCentredFromItsLineWhateverItsPen(string name)
    {
        // docs/rendering/page.md#centred: the same top-level text list with its line 2 and 1 wide. The outline starts at
        // the line either way, so the line is at 489 in both, as the program prints it.
        var (chart, layout) = Laid("Style", name);
        Assert.Equal(489, layout.Lines.First(l => l.Group == chart.RootGroup && l.X1 == l.X2).X1);
    }

    [Fact]
    public void Style7OverColumns_FrameLeftLineAtTheBoxesReach()
    {
        // docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: every box over a column, under a double border
        // (outer 4, whole 8). The columns' boxes stand the whole width, 8, inside the frame's right line, and the frame's
        // left line is at the boxes' reach, 2 inside their rectangles: 408 and 758 round boxes from 406 and to 750.
        var (chart, layout) = Laid("Style", "OrgPlus7OverColumnsDoubleBorder");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int group = chart.Boxes[root].ChildGroups[0];
        var frame = layout.Frames.Single(f => f.Group == group);
        int boxesLeft = chart.Groups[group].Boxes.Min(b => layout.Boxes[b].OutlineLeft);
        int columnsRight = chart.Groups[group].Boxes.SelectMany(b => chart.Groups[chart.Boxes[b].ChildGroups[0]].Boxes).Max(b => layout.Boxes[b].OutlineRight);
        Assert.Equal((406, 750), (boxesLeft, columnsRight));
        Assert.Equal((boxesLeft + 2, columnsRight + 8), (frame.Left, frame.Right));
    }

    [Fact]
    public void Style9OverColumns_FrameStaysTheNearGapFromTheLine()
    {
        // docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: both boxes over columns, so the last box has
        // groups below. The boxes stand as near the line as a column's would, 21 right of it, but the frame's left line
        // stays the near gap, 23, from it.
        var (chart, layout) = Laid("Style", "OrgPlus9OverColumns");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int group = chart.Boxes[root].ChildGroups[0];
        int line = layout.Lines.First(l => l.Group == group && l.X1 == l.X2).X1;
        var frame = layout.Frames.Single(f => f.Group == group);
        Assert.Equal(450, line);
        Assert.Equal(line + 23, frame.Left);
        Assert.All(chart.Groups[group].Boxes, b => Assert.Equal(line + 21, layout.Boxes[b].OutlineLeft));
    }

    [Theory]
    [InlineData("OrgPlus7OverPairsHairline", 474)]
    [InlineData("OrgPlus9OverPairsThickBorder", 496)]
    [InlineData("OrgPlus9OverPairsHairline", 431)]
    public void ListedStackOverPairs_IsPlacedAsTheProgramPrintsIt(string name, int rootLeft)
    {
        // docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: a hairline box reaching furthest right is
        // counted at its reach; a style 9 frame reaching across its line keeps the near gap clear of it in the outline;
        // a hairline style 9 frame's outline reaches a unit further right past pairs that reach past their box.
        var (chart, layout) = Laid("Style", name);
        Assert.Equal(rootLeft, layout.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].OutlineLeft);
    }

    [Fact]
    public void HairlineFrameRoundAnEvenStack_StartsPastItsLine()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: the stack's width is even, so the hairline frame's outline starts
        // a unit past its left line, and the chart is centred with the parent and the frame on 566..656.
        var (chart, layout) = Laid("Style", "OrgPlus6HairlineEvenStack");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        var frame = Assert.Single(layout.Frames);
        Assert.Equal((566, 656), (frame.Left, frame.Right));
        Assert.Equal((566, 656), (layout.Boxes[root].OutlineLeft, layout.Boxes[root].OutlineRight));
    }

    [Theory]
    // docs/rendering/lists-and-stacks.md#a-text-list-below, as the program prints them.
    // Border 6, every box over a list of two: m = 1, so the frame is 1 outside the boxes on the left and 1 + 1 − 1
    // outside the lists on the right; the second box stands 2 higher than under the default border's spacing.
    [InlineData("OrgPlus6OverTextListsThickBorder", 572, 652, new[] { 573, 573 }, new[] { 196, 367 })]
    // Border 22, a childless box and one over a list: the list counts 1 nearer at its right, and each box is centred.
    [InlineData("OrgPlus6OverTextListDoubleBorder", 566, 657, new[] { 586, 572 }, new[] { 202, 249 })]
    // A hairline: the parent stands over the frame's middle, 611, with no extra unit.
    [InlineData("OrgPlus6OverTextListHairline", 571, 651, new[] { 586, 572 }, new[] { 181, 228 })]
    // A box wider than its list of one, border 2 + 2 + 8: centred in the frame, its odd half not moved right.
    [InlineData("OrgPlus6WideOverTextList", 468, 756, new[] { 473 }, new[] { 214 })]
    // A wide box over a wider list: the frame a column's would have, (W − o)/2 = 2 outside the box and the list.
    [InlineData("OrgPlus6WideOverWideTextList", 443, 780, new[] { 445 }, new[] { 202 })]
    // Style 7, border 6: the frame as wide as in style 6, W − ⌊o/2⌋ + 1 outside the lists on the right.
    [InlineData("OrgPlus7OverTextListsThickBorder", 557, 637, new[] { 555, 555 }, new[] { 196, 367 })]
    // Style 9, border 22: the boxes stand 25 from the line at 560, not 21, so the frame round the first box's list
    // keeps the near gap, 24, from it.
    [InlineData("OrgPlus9OverTextListsDoubleBorder", 584, 670, new[] { 585, 585 }, new[] { 202, 373 })]
    // A hairline style 9 box over a list of one: the frame's left line stays the near gap, 22, from the line at 565.
    [InlineData("OrgPlus9OverTextListHairline", 587, 664, new[] { 586 }, new[] { 181 })]
    // A style 9 box over a list above a childless box: the boxes stand off the line as above, the frame W − ⌊o/2⌋
    // outside them.
    [InlineData("OrgPlus9OverTextListAndBox", 579, 670, new[] { 585, 585 }, new[] { 202, 373 })]
    public void StackedBoxesOverTextLists_ArePlacedAsTheProgramPrintsThem(string name, int frameLeft, int frameRight, int[] lefts, int[] tops)
    {
        var (chart, layout) = Laid("Style", name);
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int group = chart.Boxes[root].ChildGroups[0];
        var frame = layout.Frames.Single(f => f.Group == group);
        Assert.Equal((frameLeft, frameRight), (frame.Left, frame.Right));
        Assert.Equal(lefts, chart.Groups[group].Boxes.Select(b => layout.Boxes[b].OutlineLeft).ToArray());
        Assert.Equal(tops, chart.Groups[group].Boxes.Select(b => layout.Boxes[b].OutlineTop).ToArray());
    }

    [Fact]
    public void StackedBoxOverAStaggeredRow_FrameTakesInTheOutlinePoint()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: the row's first box has a box below, so the row's outline point
        // (docs/rendering/rows.md#the-outline) is its left edge less half its width and o. The frame's left line is a
        // unit outside it: 473, 48 left of the box drawn from 521, as the program prints it.
        var (chart, layout) = Laid("Style", "OrgPlus6OverStaggeredRow");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int first = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0];
        var box = layout.Boxes[first];
        var frame = layout.Frames.Single(f => f.Group == chart.RootGroup);
        Assert.Equal(box.OutlineLeft - (box.OutlineRight - box.OutlineLeft) / 2 - 2 - 1, frame.Left);
        Assert.Equal(473, frame.Left);
    }

    [Fact]
    public void TextListUnderABox_StandsOffItsLineByItsOwnBorder()
    {
        // docs/rendering/lists-and-stacks.md#place: a text list under an ordinary box is placed as if its border were the
        // default, but stands off its line by half its own border's outer width. With an outer width of 4 its boxes
        // stand 4 further from the line than with none, as the program prints them (text 127 and 123 from the line).
        int Offset(string name)
        {
            var (chart, layout) = Laid("Style", name);
            int root = chart.Groups[chart.RootGroup].Boxes[0];
            int group = chart.Boxes[root].ChildGroups[0];
            int line = layout.Lines.First(l => l.Group == group && l.X1 == l.X2).X1;
            return layout.Boxes[chart.Groups[group].Boxes[0]].Left - line;
        }

        Assert.Equal(4, Offset("TextListUnderBoxThickBorder") - Offset("TextListUnderBoxNoBorder"));
    }

    [Fact]
    public void ShadowedStack_CountsItsShadowInItsFrame()
    {
        // docs/rendering/lists-and-stacks.md: a drop shadow 3 left and 5 down. The top frame round the root, which is
        // wider than its stack, narrows by the shadow, 1 on its left and 2 on its right, and ends 2 below the shadow of
        // the stack under the root.
        var (chart, layout) = Laid("Style", "OrgPlus6ShadowedOverStack");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        var top = Assert.Single(layout.Frames, f => f.Group == chart.RootGroup);
        var inner = Assert.Single(layout.Frames, f => f.Group == chart.Boxes[root].ChildGroups[0]);
        Assert.Equal(layout.Boxes[root].Left + 1, top.Left);
        Assert.Equal(layout.Boxes[root].Right - 2, top.Right);
        Assert.Equal(inner.Bottom + 5 + 2, top.Bottom);
    }

    [Fact]
    public void ParentOverAShadowedStack_StandsOverTheFrameAndShadow()
    {
        // docs/rendering/lists-and-stacks.md#across: a drop shadow 8 right; the frame's outline is one outside its lines.
        var (chart, layout) = Laid("Style", "OrgPlus6ShadowedNested");
        foreach (var frame in layout.Frames.Where(f => chart.Groups[f.Group].ParentBox >= 0))
        {
            var parent = layout.Boxes[chart.Groups[frame.Group].ParentBox];
            Assert.Equal((frame.Left - 1 + frame.Right + 1 + 8) / 2, (parent.Left + parent.Right) / 2);
        }
    }

    [Theory]
    // docs/rendering/columns.md#where-the-line-is: the parent's rectangle is 274 wide with the default border, so
    // without a shadow the line is ⌊(274 − 12) ÷ 8⌋ = 32 in from its left. The shadow's room either side adds to the
    // width: 8 for a drop shadow 8 right, 12 for one 12 left, 8 each side for a flared shadow 8 across.
    [InlineData("ColumnUnderDropShadowRight", 33)]
    [InlineData("ColumnUnderDropShadowLeft", 34)]
    [InlineData("ColumnUnderFlaredShadow", 34)]
    public void ColumnUnderAShadowedBox_CountsTheShadowsRoomInItsLine(string name, int offset)
    {
        var (chart, layout) = Laid("Style", name);
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int group = chart.Boxes[root].ChildGroups[0];
        int line = layout.Lines.First(l => l.Group == group && l.X1 == l.X2).X1;
        Assert.Equal(274, layout.Boxes[root].Right - layout.Boxes[root].Left);
        Assert.Equal(offset, line - layout.Boxes[root].Left);
    }

    [Theory]
    // docs/rendering/columns.md#styles-12-and-22: in style 22 the boxes' right edges line up with the parent's right
    // and the room its drop shadow keeps on its left: none for a shadow 8 right, 12 for one 12 left. In style 12 their
    // left edges line up with the parent's, less the same room. docs/rendering/page.md#the-saved-anchor: the top-level
    // group is hung too, so the saved anchor is the middle of the first box's reach, 4 right or 6 left of its centre.
    [InlineData("OrgPlus22UnderDropShadowRight", 0, 4)]
    [InlineData("OrgPlus22UnderDropShadowLeft", 12, -6)]
    [InlineData("OrgPlus12UnderDropShadowRight", 0, 4)]
    [InlineData("OrgPlus12UnderDropShadowLeft", -12, -6)]
    public void HungColumnUnderAShadowedBox_LinesUpWithTheRoomOnItsLeft(string name, int beyond, int stem)
    {
        var (chart, layout) = Laid("Style", name);
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int group = chart.Boxes[root].ChildGroups[0];
        var parent = layout.Boxes[root];
        Assert.All(chart.Groups[group].Boxes, b => Assert.Equal(name.Contains("22") ? parent.Right + beyond : parent.Left + beyond,
            name.Contains("22") ? layout.Boxes[b].Right : layout.Boxes[b].Left));
        Assert.Equal((parent.Left + parent.Right) / 2 + stem, layout.RootStem);
    }

    [Theory]
    // docs/rendering/lists-and-stacks.md#exceptions: a 51-wide stacked box over a column, whose line is 6 in from the
    // box. Style 6, border 6: the subtree counts from 2 left of the line, so the frame is 92 wide, not the 90 the box and
    // its column make. Under a double border of 8 (outer 4), (W − o)/2 = 2 further. Over a column of two, from 1 left of
    // the line, and the box centred so. Styles 7 and 9: the frame's left line W − ⌊o/2⌋ beyond that point.
    [InlineData("OrgPlus6NarrowOverColumnThickBorder", 566, 658, 567)]
    [InlineData("OrgPlus6NarrowOverColumnDoubleBorder", 561, 663, 565)]
    [InlineData("OrgPlus6NarrowOverLongerColumn", 566, 658, 567)]
    [InlineData("OrgPlus7NarrowOverColumnThickBorder", 551, 643, 550)]
    [InlineData("OrgPlus9NarrowOverColumnDoubleBorder", 573, 675, 575)]
    public void NarrowStackedBoxOverAColumn_FrameKeepsClearOfTheLine(string name, int frameLeft, int frameRight, int boxLeft)
    {
        var (chart, layout) = Laid("Style", name);
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int group = chart.Boxes[root].ChildGroups[0];
        int box = chart.Groups[group].Boxes[0];
        var frame = layout.Frames.Single(f => f.Group == group);
        Assert.Equal((frameLeft, frameRight), (frame.Left, frame.Right));
        Assert.Equal(boxLeft, layout.Boxes[box].Left);
        Assert.Equal(boxLeft + 6, layout.Lines.First(l => l.Group == chart.Boxes[box].ChildGroups[0] && l.X1 == l.X2).X1);
    }

    [Fact]
    public void FoursLastRow_RightBoxWithAnInsetSubtree_MovesItsColumnOut()
    {
        // docs/rendering/columns.md#the-right-columns-can-stand-off-further: the sixth box, right of the first line in
        // the last row, has a text list below whose line starts 27 inside it, so that column stands 27 from the line,
        // not 23: its rectangles 52 from the left column's, not 48. The fourth box's text list, in the first row, moves
        // nothing.
        var (chart, layout) = Laid("Style", "FoursLastRowStandsOff");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        var boxes = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes.Select(b => layout.Boxes[b]).ToList();
        Assert.Equal(52, boxes[1].Left - boxes[0].Right);
        Assert.Equal(52, boxes[5].Left - boxes[4].Right);
        Assert.Equal(48, boxes[3].Left - boxes[2].Right);
    }

    private static int StemX(Chart chart, ChartLayout layout, int group) =>
        layout.Lines.First(l => l.Group == group && l.Part == ConnectingLinePart.Stem).X1;

    private static List<BoxPlacement> BoxesOf(Chart chart, ChartLayout layout, int group) =>
        chart.Groups[group].Boxes.Select(b => layout.Boxes[b]).ToList();

    [Fact]
    public void TrunkOuterColumn_KeepsItsSubtreeClearOfTheTrunk()
    {
        // docs/rendering/columns.md#trunks-styles-8-and-15: the row of four under the first box, in the outer column
        // left of the trunk, stands the near gap (23 from its outline) clear of the trunk, which runs down to the
        // second row; so the first row's inner box stands 53 from it, not 23.
        var (chart, layout) = Laid("Style", "TrunkOuterColumnClearsTrunk");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int trunk = chart.Boxes[root].ChildGroups[0];
        int line = StemX(chart, layout, trunk);
        var row = BoxesOf(chart, layout, chart.Boxes[chart.Groups[trunk].Boxes[0]].ChildGroups[0]);
        Assert.Equal(23, line - (row.Max(b => b.Right) + 1));
        Assert.Equal(53, line - (layout.Boxes[chart.Groups[trunk].Boxes[1]].Right + 1));
    }

    [Fact]
    public void OrgPlus16LineToOneBox_ReachesTwiceAsFarBesideFoursWithGroupsBelow()
        // docs/rendering/columns.md#how-far-a-line-reaches: the style 16 line to Dominique Smith, who has a row below,
        // reaches x − 1 + 2 beside fours whose box has a group below, so the pairs side beside it stands 24 past that:
        // its box's outline 25 from the line.
    {
        var (chart, layout) = Laid("Style", "OrgPlus16OneBoxOverRow");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        var pairs = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes;
        int column = chart.Boxes[pairs[0]].ChildGroups[0];
        int line = layout.Lines.First(l => l.Group == column && l.X1 == l.X2).X1;
        int beside = chart.Groups[chart.Boxes[pairs[1]].ChildGroups[0]].Boxes[0];
        Assert.Equal(25, layout.Boxes[beside].Left - 1 - line);
    }

    [Fact]
    public void OrgPlus16LineToOneBox_ReachesOnceBesideFoursWithNothingBelow()
    {
        // docs/rendering/columns.md#how-far-a-line-reaches: beside fours whose boxes have nothing below, the same line
        // reaches only x − 1 + 1, so the first of them stands 24 from it.
        var (chart, layout) = Laid("Style", "OrgPlus16OneBoxBesideFours");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        var pairs = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes;
        int column = chart.Boxes[pairs[0]].ChildGroups[0];
        int line = layout.Lines.First(l => l.Group == column && l.X1 == l.X2).X1;
        int beside = chart.Groups[chart.Boxes[pairs[1]].ChildGroups[0]].Boxes[0];
        Assert.Equal(24, layout.Boxes[beside].Left - 1 - line);
    }

    [Theory]
    [InlineData("ColumnNearerOverNarrowRow")]
    [InlineData("OrgPlus12NearerOverNarrowRow")]
    public void ColumnBoxes_AreNearerOverARowNarrowerThanTheBox(string name)
    {
        // docs/rendering/columns.md#when-the-boxes-are-nearer: the first box's row stays inside its left edge, so the
        // boxes stand the near gap less half the pen, 22, from the line.
        var (chart, layout) = Laid("Style", name);
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int column = chart.Boxes[root].ChildGroups[0];
        int line = layout.Lines.Where(l => l.Group == column && l.X1 == l.X2).Min(l => l.X1);
        Assert.All(chart.Groups[column].Boxes, b => Assert.Equal(22, layout.Boxes[b].Left - 1 - line));
    }

    [Fact]
    public void PairsRightSide_StandsOffFromWhereANearerColumnsBoxesLessTheNearGapStart()
    {
        // docs/rendering/columns.md#the-right-side-can-stand-off-further: the right box's column is nearer, its boxes 50
        // right of the box, so the side stands at the line + 50 − 23 + 1.
        var (chart, layout) = Laid("Style", "PairsRightOverNearerColumn");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int pairs = chart.Boxes[root].ChildGroups[0];
        int line = StemX(chart, layout, pairs);
        int right = chart.Groups[pairs].Boxes[1];
        int column = chart.Groups[chart.Boxes[right].ChildGroups[0]].Boxes[0];
        Assert.Equal(50, layout.Boxes[column].Left - layout.Boxes[right].Left);
        Assert.Equal(28, layout.Boxes[right].Left - 1 - line);
    }

    [Fact]
    public void OrgPlus16LineToOneBox_ReachesTwiceBelowTheBox()
    {
        // docs/rendering/columns.md#how-far-a-line-reaches: below the box, down to the bottom of its subtree, the style
        // 16 line counts x − 1 + 2, so the row of two beside the box's child stands 24 past that: 25 from the line.
        var (chart, layout) = Laid("Style", "OrgPlus16OneBoxBesideLowerRow");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        var pairs = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes;
        int column = chart.Boxes[pairs[0]].ChildGroups[0];
        int line = layout.Lines.First(l => l.Group == column && l.X1 == l.X2).X1;
        int below = chart.Groups[chart.Boxes[pairs[1]].ChildGroups[0]].Boxes[0];
        int row = chart.Groups[chart.Boxes[below].ChildGroups[0]].Boxes[0];
        Assert.Equal(25, layout.Boxes[row].Left - 1 - line);
    }

    [Theory]
    [InlineData("OrgPlus16OverhangBelowBox", false, 47)]
    [InlineData("OrgPlus16OverhangUnderColumn", true, 47)]
    [InlineData("OrgPlus16OverhangUnderStyle22", true, 70)]
    public void OrgPlus16Overhang_IsKeptBelowTheBoxAndAtTheLineBeyondTheParentsGroup(string name, bool underColumn, int past)
    {
        // docs/rendering/columns.md#overhang: the row under the style 16 box reaches past it, and the pairs box beside
        // keeps the overhang, 22 + ⌊w/2⌋ past the row, then 24 more: below the box always, and at the line's heights
        // when the column's parent box is in a column of its own. A style 22 column above keeps its own overhang below
        // its box, 23 past the style 16 one's.
        var (chart, layout) = Laid("Style", name);
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        var pairs = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes;
        int parent = underColumn ? chart.Groups[chart.Boxes[pairs[0]].ChildGroups[0]].Boxes[0] : pairs[0];
        int box = chart.Groups[chart.Boxes[parent].ChildGroups[0]].Boxes[0];
        int row = chart.Groups[chart.Boxes[box].ChildGroups[0]].Boxes.Max(b => layout.Boxes[b].Right);
        int beside = chart.Groups[chart.Boxes[pairs[1]].ChildGroups[0]].Boxes[0];
        beside = chart.Groups[chart.Boxes[beside].ChildGroups[0]].Boxes[0];
        Assert.Equal(past, layout.Boxes[beside].Left - 1 - (row + 1)); // their outlines
    }

    [Fact]
    public void PairsRightBox_ClearsTheSubtreeBesideItOnlyDownToItsOwn()
    {
        // docs/rendering/columns.md#packing-against-other-columns: the row two levels under the left box hangs below
        // the right box's whole subtree, so the right box stays the near gap from the line though the row reaches past.
        var (chart, layout) = Laid("Style", "PairsRightBoxOverShallowerSubtree");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int pairs = chart.Boxes[root].ChildGroups[0];
        int line = StemX(chart, layout, pairs);
        var right = layout.Boxes[chart.Groups[pairs].Boxes[1]];
        Assert.Equal(23, right.Left - 1 - line);
        int child = chart.Groups[chart.Boxes[chart.Groups[pairs].Boxes[0]].ChildGroups[0]].Boxes[0];
        Assert.True(BoxesOf(chart, layout, chart.Boxes[child].ChildGroups[0]).Max(b => b.Right) > right.Left);
    }

    [Fact]
    public void FoursOfThree_ParentCountsTheFirstLineMovedWithItsPackedColumn()
    {
        // docs/rendering/columns.md#fours-style-4: the second box is packed 8 out by the first box's row, and the parent
        // stands midway between the second line and the first line moved out by as much: 4 right of the lines' middle.
        var (chart, layout) = Laid("Style", "FoursOfThreeParentAfterPackedColumn");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        var boxes = BoxesOf(chart, layout, chart.Boxes[root].ChildGroups[0]);
        int line1 = boxes[0].Right + 1 + 23, line2 = boxes[2].Right + 1 + 23;
        Assert.Equal(23 + 8, boxes[1].Left - 1 - line1);
        Assert.Equal((line1 + 8 + line2) / 2, layout.Boxes[root].CentreX);
    }

    [Fact]
    public void OrgPlus9OverTextListWithinBox_FrameGoesAsFarInAsTheListLetsIt()
    {
        // docs/rendering/lists-and-stacks.md#a-text-list-below: a style 9 box 117 wide over a text list within it,
        // border 0x33: the frame's left line is ⌊117/8⌋ − 13 = 1 inside the box's rectangle, as it would be over a list
        // reaching past the box, not the 2 a box with nothing below would give.
        var (chart, layout) = Laid("Style", "OrgPlus9OverTextListWithinBox");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int group = chart.Boxes[root].ChildGroups[0];
        var frame = layout.Frames.Single(f => f.Group == group);
        var box = layout.Boxes[chart.Groups[group].Boxes[0]];
        Assert.Equal(117, box.Right - box.Left);
        Assert.Equal(1, frame.Left - box.Left);
    }

    [Fact]
    public void TrailingSpaces_AreNeitherMeasuredNorDrawn()
    {
        // docs/rendering/text.md#which-lines-a-box-has: the file keeps "Box ", but the box is sized and drawn as "Box".
        var (chart, layout) = Laid("Text", "TrailingSpaces");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        Assert.Contains(chart.Boxes[root].Fields, f => f.Text == "Box ");
        Assert.Contains(layout.Texts, t => t.Box == root && t.Text == "Box");
        Assert.DoesNotContain(layout.Texts, t => t.Text.EndsWith(" "));
    }

    [Fact]
    public void OrgPlus9NarrowBoxOverAColumn_KeepsTheColumnsLineClearOfTheLine()
    {
        // docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: the first box, 51 wide, has its column's
        // line ⌊51/8⌋ = 6 into it, which stays 23 + W = 31 from the stack's line under border 22, so the boxes'
        // rectangles stand 25 from it, not 21.
        var (chart, layout) = Laid("Style", "OrgPlus9NarrowOverColumnBesideLine");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int group = chart.Boxes[root].ChildGroups[0];
        int line = StemX(chart, layout, group);
        var boxes = BoxesOf(chart, layout, group);
        Assert.Equal(51, boxes[0].Right - boxes[0].Left);
        Assert.All(boxes, b => Assert.Equal(25, b.Left - line));
    }

    [Theory]
    [InlineData("ColumnRowsBesideRow", 2, 1, 2, 0, 24)]
    [InlineData("FoursOverColumnBesideRow", 2, 1, 3, 1, 24)]
    [InlineData("FoursOverRowBesideRow", 2, 1, 3, 1, 24)]
    [InlineData("ColumnLineBelowLastBoxOverRow", 2, 1, 3, 1, 47)]
    [InlineData("ColumnLineBelowLastBoxOverColumn", 2, 1, 3, 1, 45)]
    [InlineData("ColumnLineBelowLastBoxOverTextList", 2, 1, 4, 1, 45)]
    [InlineData("FoursLastRowClearsBeside", 1, 1, 2, 0, 24)]
    [InlineData("FoursLastRowReachingBehind", 1, 1, 1, 0, 46)]
    public void Columns_PackARowAtATimeAndCountTheirLineBelowTheLastBox(string name, int level, int index, int besideLevel, int beside, int gap)
    {
        // docs/rendering/columns.md#packing-against-other-columns and #how-far-a-line-reaches: a column, pairs or fours
        // group outlined a row at a time; a column's line counted below its last box, down to its subtree's bottom,
        // x + 1 over a column or text list and x + 1 − 2⌊w/2⌋ over a row; a fours box of the last row clearing the
        // subtree beside it unless what is below it reaches behind it.
        var (_, layout) = Laid("Style", name);
        var levels = Levels(layout).Values.ToList();
        Assert.Equal(gap, levels[level][index].OutlineLeft - levels[besideLevel][beside].OutlineRight);
    }

    /// <summary>The boxes' outlines level by level, each level's left to right, keyed by their top.</summary>
    private static SortedDictionary<int, List<BoxPlacement>> Levels(ChartLayout layout)
    {
        var levels = new SortedDictionary<int, List<BoxPlacement>>();
        foreach (var b in layout.Boxes.OrderBy(b => b.OutlineLeft))
        {
            if (!levels.TryGetValue(b.OutlineTop, out var level))
            {
                levels[b.OutlineTop] = level = new List<BoxPlacement>();
            }

            level.Add(b);
        }

        return levels;
    }

    /// <summary>The x of the line a branch joins a box from: on its left or right.</summary>
    private static int BranchFrom(ChartLayout layout, BoxPlacement box, bool right) =>
        right
            ? layout.Lines.Where(l => l.Part == ConnectingLinePart.Branch && Math.Min(l.X1, l.X2) == box.OutlineRight).Max(l => Math.Max(l.X1, l.X2))
            : layout.Lines.Where(l => l.Part == ConnectingLinePart.Branch && Math.Max(l.X1, l.X2) == box.OutlineLeft).Min(l => Math.Min(l.X1, l.X2));

    [Theory]
    [InlineData("ColumnOverhangBesideFours")]
    [InlineData("OrgPlus12OverhangBesideFours")]
    public void ColumnOverhang_IsNotKeptByItsParentsNeighboursInFours(string name)
    {
        // docs/rendering/columns.md#overhang: the row under the column's box reaches past the column's line, but the
        // fours column beside the parent box packs against the line, 24 from the first box's row, not the kept space.
        var (_, layout) = Laid("Style", name);
        var level = Levels(layout).Values.ElementAt(3);
        Assert.Equal(46, level[2].OutlineLeft - level[1].OutlineRight);
    }

    [Theory]
    [InlineData("OrgPlus16LineToLastBoxBottom", true)]
    [InlineData("ColumnLineToLastBoxBottom", false)]
    public void ColumnLine_CountsDownToItsLastBoxsBottom(string name, bool rowOnRight)
    {
        // docs/rendering/columns.md#how-far-a-line-reaches: the row starts below the column's last box's middle, where
        // the line ends, but above its bottom, and still stands 24 from the line: 47 from the column's boxes.
        var (_, layout) = Laid("Style", name);
        var levels = Levels(layout).Values.ToList();
        var last = levels[4][0];
        var row = levels[5];
        Assert.Equal(47, rowOnRight ? row[0].OutlineLeft - last.OutlineRight : last.OutlineLeft - row[^1].OutlineRight);
    }

    [Theory]
    [InlineData("OrgPlus16LineAboveOverhang", true)]
    [InlineData("ColumnLineAboveOverhang", false)]
    public void ColumnLine_ReachesOnlyXLessOne_AboveABoxWhoseSubtreeReachesBehindIt(string name, bool boxesLeftOfLine)
    {
        // docs/rendering/columns.md#how-far-a-line-reaches: the column's second box has a row below it reaching behind
        // it towards the line, so above that box the line counts to x - 1 and the box beside the first stands 23 from it.
        var (_, layout) = Laid("Style", name);
        var level = Levels(layout).Values.ElementAt(2);
        var (left, right) = (level[0], level[^1]);
        Assert.Equal(23, boxesLeftOfLine
            ? right.OutlineLeft - BranchFrom(layout, left, true)
            : BranchFrom(layout, right, false) - left.OutlineRight);
    }

    [Fact]
    public void ColumnUnderATextList_HasItsLineItsTextsWidthOver8Plus1In()
    {
        // docs/rendering/lists-and-stacks.md#below-a-text-list-box: the root's text, "Manager", is 112 wide, so the
        // column's line is 112 / 8 + 1 = 15 right of the text-list box's left, not 14.
        var (_, layout) = Laid("Style", "TextListColumnLine");
        var levels = Levels(layout).Values.ToList();
        var root = levels[0][0];
        int first = levels[1][0].OutlineTop;
        int line = layout.Lines.Single(l => l.X1 == l.X2 && Math.Min(l.Y1, l.Y2) < first && Math.Max(l.Y1, l.Y2) > first).X1;
        Assert.Equal(15, line - root.OutlineLeft);
    }

    [Theory]
    [InlineData("OrgPlus19TopOverStyle22", 0, 1)]
    [InlineData("OrgPlus7TopOverStyle22", 1, 2)]
    public void StackFrameBesideAStyle22Column_IsNarrowed(string name, int left, int right)
    {
        // docs/rendering/lists-and-stacks.md#exceptions: a top-level style 19 group is framed as a style 6 stack, a unit
        // narrower each side beside a style 22 column: from the root's outline to a unit past the column's line. Style 7
        // narrows its frame too, but keeps its boxes where they were, so the frame starts a unit inside the root's
        // outline and ends W = 2 past the line.
        var (_, layout) = Laid("Style", name);
        var levels = Levels(layout).Values.ToList();
        var root = levels[0][0];
        int line = BranchFrom(layout, levels[1][0], true);
        var frame = Assert.Single(layout.Frames);
        Assert.Equal(root.OutlineLeft + left, frame.Left);
        Assert.Equal(line + right, frame.Right);
    }

    [Fact]
    public void HungLineUnderAStackedBox_ClearsWhatIsBelowByItsOutline()
    {
        // docs/rendering/columns.md#styles-12-and-22: under a stacked box, the style 12 line clears the row below its
        // first box by the gap + 1 beyond the row's outline: 22 + floor(8/2) = 26 from its rectangle under border 14.
        var (_, layout) = Laid("Style", "StackOverHungColumnRow");
        var levels = Levels(layout).Values.ToList();
        int line = BranchFrom(layout, levels[1][0], false);
        Assert.Equal(26, levels[2][0].OutlineLeft - line);
    }

    [Fact]
    public void Style9TopStack_WithAWiderPen_BringsItsFrameIn()
    {
        // docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: with a pen of 4 the frame's left line is 3
        // right of the root's outline, a unit further than with the default pen, and the chart stays where it was.
        var (_, layout) = Laid("Style", "OrgPlus9TopPen4");
        var root = Levels(layout).Values.First()[0];
        var frame = Assert.Single(layout.Frames);
        Assert.Equal(3, frame.Left - root.OutlineLeft);
        Assert.Equal(558, root.OutlineLeft);
    }

    [Fact]
    public void HairlineStackFrame_IsOnABoxReachingPastItsStyle16Column()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: a hairline stacked box reaching furthest right itself, over a
        // style 16 column, measures its frame at its reach: the frame's right line is on the box's.
        var (_, layout) = Laid("Style", "HairlineStackOverStyle16");
        var root = layout.Boxes.OrderBy(b => b.OutlineTop).First();
        Assert.Equal(root.OutlineRight, Assert.Single(layout.Frames).Right);
    }

    [Fact]
    public void HairlineListedFrame_IsCentredByAnOutlineReachingItsRightLine()
    {
        // docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: the chart is centred on an outline reaching the
        // hairline frame's right line, which puts the root at 558 to 686, not a unit right of that.
        var (_, layout) = Laid("Style", "OrgPlus9HairlineTop");
        var root = layout.Boxes.OrderBy(b => b.OutlineTop).First();
        Assert.Equal((558, 686), (root.OutlineLeft, root.OutlineRight));
        Assert.Equal(686, Assert.Single(layout.Frames).Right);
    }

    [Fact]
    public void StackFrameOverAStaggeredRow_IsWLessHalfOOutsideTheOutlinePoint()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: under a border of 8 the subtree reaches ⌊o/2⌋ = 4 inside the
        // staggered row's outline point, the first box's left less half its width and o, so the frame's left line is
        // W − ⌊o/2⌋ = 4 outside that point.
        var (_, layout) = Laid("Style", "StackOverStaggeredRowBorder14");
        var root = layout.Boxes.OrderBy(b => b.Top).First();
        var first = layout.Boxes.Where(b => b.Top > root.Bottom).OrderBy(b => b.Top).ThenBy(b => b.Left).First();
        // The rectangle as drawn: the border's lines are ⌊o/2⌋ outside the placement's own.
        int drawnLeft = first.Left - 4, drawnWidth = first.Right - first.Left + 8;
        int point = drawnLeft - drawnWidth / 2 - 8;
        Assert.Equal(point - 4, layout.Frames.Min(f => f.Left));
    }

    [Fact]
    public void EnclosingBoxInARow_DrawsItsHairlineHalfOBelowTheOthersAndKeepsItsHeight()
    {
        // docs/rendering/lists-and-stacks.md#down-the-page-1: under a border of 8 the hairline is ⌈o/2⌉ = 4 below the
        // other boxes' outlines; docs/rendering/box-size.md#stacked-boxes: the enclosing box doesn't take the two-line
        // box's height.
        var (_, layout) = Laid("Style", "EnclosedInRowBorder14");
        var row = Levels(layout).Values.ElementAt(1);
        var enclosing = Assert.Single(row, b => b.Divider != int.MinValue);
        var others = row.Where(b => b.Divider == int.MinValue).ToList();
        Assert.Equal(others.Max(b => b.OutlineBottom) + 4, enclosing.Divider);
        Assert.True(enclosing.OwnBottom - enclosing.Top < others.Max(b => b.Bottom - b.Top));
    }

    [Fact]
    public void EnclosingUpperBoxInAStaggeredRow_IsCountedWShortAndDrawsItsHairlineBelowTheLowerBox()
    {
        // docs/rendering/rows.md#levels: the lower box stands 16 + o below the enclosing box's own rectangle less its
        // border's whole width, W = 2; docs/rendering/lists-and-stacks.md#down-the-page-1: the hairline is one below the lower
        // box's outline.
        var (_, layout) = Laid("Style", "EnclosedInStaggeredRow");
        var row = Levels(layout).Values.ElementAt(1);
        var enclosing = Assert.Single(row, b => b.Divider != int.MinValue);
        var lower = layout.Boxes.Where(b => b.Top > enclosing.Top && b.Left > enclosing.Right).OrderBy(b => b.Top).First();
        Assert.Equal(16 + 2 - 2, lower.Top - enclosing.OwnBottom); // 18 for a box not enclosing a group
        Assert.Equal(lower.OutlineBottom + 1, enclosing.Divider);
    }

    [Fact]
    public void EnclosingBoxesInARow_ShareTheLowestHairline()
    {
        // docs/rendering/lists-and-stacks.md#down-the-page-1.
        var (_, layout) = Laid("Style", "EnclosedBoxesShareHairline");
        var enclosing = Levels(layout).Values.ElementAt(1).Where(b => b.Divider != int.MinValue).ToList();
        Assert.Equal(2, enclosing.Count);
        Assert.Equal(enclosing[0].Divider, enclosing[1].Divider);
        Assert.Equal(enclosing.Max(b => b.OwnBottom), enclosing[0].Divider);
    }

    [Fact]
    public void HairlineStackFrame_EndsWBelowAStackFurtherDown()
    {
        // docs/rendering/lists-and-stacks.md#down-the-page: what reaches lowest is a stack's box two levels down, so the
        // frame is measured from its reach, not one short at its outline.
        var (_, layout) = Laid("Style", "HairlineStackOverRowOfStack");
        var lowest = layout.Boxes.OrderBy(b => b.Bottom).Last();
        Assert.Equal(1, layout.Frames.Max(f => f.Bottom) - lowest.Bottom);
    }

    [Fact]
    public void HairlineFrameRoundAnEvenWidthFrame_IsWOutsideItsLines()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: a frame round an even-width hairline frame measures it at its
        // lines, so it stands a unit outside it on both sides.
        var (_, layout) = Laid("Style", "HairlineNestedStacks");
        Assert.Contains(layout.Frames, outer => layout.Frames.Any(inner => inner.Top > outer.Top
            && inner.Left == outer.Left + 1 && inner.Right == outer.Right - 1));
    }

    [Fact]
    public void ColumnBlock_RunsDownToTheBottomOfItsSubtrees()
    {
        // docs/rendering/columns.md#packing-against-other-columns: beside a style 2 column box whose only box below is
        // a style 16 box, the style 16 box beside it two levels down stays 24 past the column box.
        var (_, layout) = Laid("Style", "ColumnBlockToSubtreeBottom");
        var levels = Levels(layout).Values.ToList();
        Assert.Equal(24, levels[3][1].OutlineLeft - levels[2][0].OutlineRight);
    }

    [Fact]
    public void FoursSecondLine_KeepsAMiddleSubtreeClearWhereTheFirstLineRuns()
    {
        // docs/rendering/columns.md#fours-style-4: the first line runs down to the fifth box, past the style 22 box under
        // the third, so the fourth box stands 46 past that box's line reach, 23 right of the box: 69.
        var (_, layout) = Laid("Style", "FoursMiddleSubtreeBelowFirstRow");
        var levels = Levels(layout).Values.ToList();
        Assert.Equal(69, levels[3][3].OutlineLeft - levels[4][0].OutlineRight);
    }

    [Fact]
    public void FoursParent_StandsOverItsMiddleColumns()
    {
        // docs/rendering/columns.md#fours-style-4: the second box's pairs below pushes its column out; the parent stays
        // over the middle of the two middle columns, not midway between the lines.
        var (_, layout) = Laid("Style", "FoursParentOverMiddleColumns");
        var levels = Levels(layout).Values.ToList();
        var parent = levels[2][0];
        Assert.Equal((levels[3][1].OutlineLeft + levels[3][2].OutlineRight) / 2, (parent.OutlineLeft + parent.OutlineRight) / 2);
    }

    [Fact]
    public void FoursSecondLine_LeavesOutWhatTheLastRowsSubtreeReachesLeft()
    {
        // docs/rendering/columns.md#fours-style-4: the second box is pushed 8 by the row under the first, but the row two
        // levels under it reaches 30 left of it, so the second line leaves the push out: 15 from the third box, not 23.
        var (_, layout) = Laid("Style", "FoursSecondLineShortOfDeepRow");
        var third = Levels(layout).Values.ElementAt(2)[2];
        Assert.Equal(15, BranchFrom(layout, third, true) - third.OutlineRight);
    }

    [Fact]
    public void FoursLastBox_ClearsTheBoxBesideAsIfUnpushed()
    {
        // docs/rendering/columns.md#the-last-box-keeps-its-own-push: the fifth box's style 22 line reaches 23 right of
        // it; the sixth, the last, moves its column out by 23 − 22, however far the first box's pairs pushed the first
        // column: the second box stands 24 from the first line.
        var (_, layout) = Laid("Style", "FoursLastBoxClearsUnpushed");
        var second = Levels(layout).Values.ElementAt(3)[1];
        Assert.Equal(24, second.OutlineLeft - BranchFrom(layout, second, false));
    }

    [Fact]
    public void FoursLastBox_BelowItsColumn_KeepsItsOwnPush()
    {
        // docs/rendering/columns.md#the-last-box-keeps-its-own-push: the row under the sixth box packs against the style
        // 22 line beside; the sixth box alone moves out 30, the second stays at the column.
        var (_, layout) = Laid("Style", "FoursLastBoxOwnPush");
        var levels = Levels(layout).Values.ToList();
        Assert.Equal(30, levels[4][1].OutlineLeft - levels[3][1].OutlineLeft);
    }

    private static int ColumnLineX(ChartLayout layout, int group) =>
        layout.Lines.Where(l => l.Group == group && l.X1 == l.X2).Min(l => l.X1);

    [Fact]
    public void TextList_StandsOffItsLineAsWithTheDefaultBorder()
    {
        // docs/rendering/lists-and-stacks.md#place: under borders 8 wide, a text list of two still stands its boxes the
        // gap + 1 from its line, as with the default border.
        var (chart, layout) = Laid("Style", "TextListBorder8");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int list = chart.Boxes[root].ChildGroups[0];
        int line = ColumnLineX(layout, list);
        Assert.All(chart.Groups[list].Boxes, b => Assert.Equal(23, layout.Boxes[b].Left - line));
    }

    [Theory]
    [InlineData("TextListOverStyle16Border8", 26)]
    [InlineData("TextListOverStyle18Border8", 23)]
    public void TextListBox_MovesOutUntilWhatHangsBelowStandsItsOwnNearGap(string name, int gap)
    {
        // docs/rendering/lists-and-stacks.md#place: what hangs below the first box, left of its line and past the box,
        // stands its own near gap from the list's line: a style 16 column's box's outline 22 + ⌊8/2⌋, a style 18 text
        // list's box 23, as with the default border.
        var (chart, layout) = Laid("Style", name);
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int list = chart.Boxes[root].ChildGroups[0];
        int below = chart.Groups[chart.Boxes[chart.Groups[list].Boxes[0]].ChildGroups[0]].Boxes[0];
        var placed = layout.Boxes[below];
        Assert.Equal(gap, (name.Contains("16") ? placed.OutlineLeft : placed.Left) - ColumnLineX(layout, list));
    }

    [Fact]
    public void OrgPlus9BoxOverATextListBesideTheLine_MovesTheBoxesOnePastItsFramesWidening()
    {
        // docs/rendering/lists-and-stacks.md#a-text-list-below: border 8 widens the box's own style 6 frame by 6, so
        // the boxes stand 7 further than a nearer column's box's 21 from the line.
        var (chart, layout) = Laid("Style", "OrgPlus9OverTextListBesideLine");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int stack = chart.Boxes[root].ChildGroups[0];
        int line = ColumnLineX(layout, stack);
        Assert.All(chart.Groups[stack].Boxes, b => Assert.Equal(21 + 7, layout.Boxes[b].Left - line));
    }

    [Fact]
    public void NarrowStackedBoxOverALongerColumn_IsCentredByItsNarrowedReach()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: under border 8 the box is centred as if its subtree reached
        // 2⌊8/2⌋ − 1 inside its rectangle, not 1 left of the column's line, so it starts 3 inside the frame.
        var (chart, layout) = Laid("Style", "OrgPlus6NarrowOverLongerColumnBorder8");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        var frame = Assert.Single(layout.Frames, f => f.Group == chart.RootGroup);
        Assert.Equal(3, layout.Boxes[root].Left - frame.Left);
    }

    [Fact]
    public void StackFrameOverAColumn_ClearsTheColumnsReachWithItsLinesPen()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: with a pen of 10 the column below reaches past its line's drawn
        // edge, to the second column's line's edge less the gap and half the pen, and the frame clears that.
        var (chart, layout) = Laid("Style", "OrgPlus6OverColumnThickPen");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int first = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0];
        var frame = Assert.Single(layout.Frames, f => f.Group == chart.RootGroup);
        Assert.Equal(31, layout.Boxes[first].OutlineLeft - frame.Left);
    }

    [Fact]
    public void Column_IsOnlyAsNearAsTheColumnBelowItsBoxStaysInsideIt()
    {
        // docs/rendering/columns.md#when-the-boxes-are-nearer: the first box's column line, drawn with a pen of 8,
        // reaches within 2 of its outline, so the column stands 2 nearer its line, not ⌊8/2⌋: 24 rather than 26.
        var (chart, layout) = Laid("Style", "ColumnNearerOverThickColumn");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int column = chart.Boxes[root].ChildGroups[0];
        int line = ColumnLineX(layout, column);
        Assert.All(chart.Groups[column].Boxes, b => Assert.Equal(24, layout.Boxes[b].OutlineLeft - line));
    }

    [Fact]
    public void ColumnOverNestedHungColumns_CountsTheInnerColumnAgain()
    {
        // docs/rendering/columns.md#how-far-a-column-reaches: the first box's hung column reaches 23 left of its box,
        // and its last box's own hung column 23 again beyond that by the program's measure, though both lines are
        // drawn at the same x: the column's boxes stand the near gap, 22, and 46 from its line.
        var (chart, layout) = Laid("Style", "ColumnOverNestedHungColumns");
        int column = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        int first = chart.Groups[column].Boxes[0];
        Assert.Equal(68, layout.Boxes[first].Left - ColumnLineX(layout, column));
    }

    [Fact]
    public void TextListOverNestedHungColumns_StandsByTheProgramsMeasure()
    {
        // docs/rendering/lists-and-stacks.md#a-text-list-below: the list's boxes stand as a column's do, the near gap
        // (23 for a list item) and the hung columns' measure, 46, from the line, whatever the hung boxes' border.
        var (chart, layout) = Laid("Style", "TextListOverNestedHungColumns");
        int list = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        int first = chart.Groups[list].Boxes[0];
        Assert.Equal(69, layout.Boxes[first].Left - ColumnLineX(layout, list));
    }

    [Fact]
    public void HungLineUnderAStackedBox_ClearsTheHungLinesBelowByTheGap()
    {
        // docs/rendering/columns.md#the-org-plus-columns: under a stacked box, a hung line clears the hung columns below
        // its boxes by the program's measure of them, standing 23 left of their lines under border 12, not 24.
        var (chart, layout) = Laid("Style", "StackOverHungColumnsOfHungColumns");
        int stacked = chart.Groups[chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0]].Boxes[0];
        int hung = chart.Boxes[stacked].ChildGroups[0];
        int below = chart.Boxes[chart.Groups[hung].Boxes[0]].ChildGroups[0];
        Assert.Equal(23, ColumnLineX(layout, below) - ColumnLineX(layout, hung));
    }

    [Fact]
    public void MirroredColumnOverNestedHungColumns_IsMeasuredOnItsRight()
    {
        // docs/rendering/columns.md#how-far-a-column-reaches: the mirror image of a column over nested hung columns:
        // the style 16 line stands 68 right of its boxes.
        var (chart, layout) = Laid("Style", "MirroredColumnOverNestedHungColumns");
        int column = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        int first = chart.Groups[column].Boxes[0];
        int line = layout.Lines.Where(l => l.Group == column && l.X1 == l.X2).Max(l => l.X1);
        Assert.Equal(68, line - layout.Boxes[first].Right);
    }

    [Fact]
    public void TopLevelRow_CentresItsParentAcrossTheOutline()
    {
        // docs/rendering/rows.md: under border 14 a hung line at the row's left and a box at its right: the root is
        // centred across the program's outline, 13 right of the first box's centre, not across the packing contour.
        var (chart, layout) = Laid("Style", "RowOverNestedHungColumnsBorder14");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int first = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0];
        static int Centre(BoxPlacement b) => (b.Left + b.Right) / 2;
        Assert.Equal(13, Centre(layout.Boxes[root]) - Centre(layout.Boxes[first]));
    }

    [Fact]
    public void Style7StackOverNestedEnclosures_KeepsItsFrame()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: a box whose only group is enclosed counts as one with nothing
        // below, so the style 7 frame isn't narrowed as over groups within the box: its left edge is W + ⌊o/2⌋ = 6 outside it.
        var (chart, layout) = Laid("Style", "Style7StackOverNestedEnclosures");
        int stack = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        int box = chart.Groups[stack].Boxes[0];
        Assert.Equal(6, layout.Boxes[box].Left - layout.Frames.Single(f => f.Group == stack).Left);
    }

    [Fact]
    public void Style9BoxEnclosingAStack_StandsByItsOuterEdge()
    {
        // docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: a box enclosing a group has a border, so a
        // style 9 stack of it stands its rectangle W further out than a stacked box: 21 + 4 = 25 from the line.
        var (chart, layout) = Laid("Style", "Style9StackOverEnclosingBox");
        int stack = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        int box = chart.Groups[stack].Boxes[0];
        Assert.Equal(25, layout.Boxes[box].Left - ColumnLineX(layout, stack));
    }

    [Fact]
    public void Style7StackOverRowOverColumn_KeepsItsWholeWidthOnTheLeft()
    {
        // docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: a column below a row of one box under the
        // stacked box doesn't bring the style 7 frame's left line in to the boxes' reach: its edge stays W + ⌊o/2⌋ = 6 out.
        var (chart, layout) = Laid("Style", "Style7StackOverRowOverColumn");
        int stack = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        int box = chart.Groups[stack].Boxes[0];
        Assert.Equal(6, layout.Boxes[box].Left - layout.Frames.Single(f => f.Group == stack).Left);
    }

    [Fact]
    public void Style7WideBoxOverRowOverColumn_BringsTheFramesLeftLineNearer()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: the stacked box is wider than the row and column below it, so
        // the frame's left line comes W nearer, 2 inside the box; a column below a row isn't right below it.
        var (chart, layout) = Laid("Style", "Style7WideBoxOverRowOverColumn");
        int stack = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        int box = chart.Groups[stack].Boxes[0];
        Assert.Equal(-2, layout.Boxes[box].Left - layout.Frames.Single(f => f.Group == stack).Left);
    }

    [Theory]
    [InlineData("StackOverColumnOverStacksHairline", 498, 724)]
    [InlineData("StackOverTextListOverStackHairline", 579, 643)]
    public void StacksBelowUnderAHairline_AreMeasuredAsTheProgramDoes(string name, int left, int right)
    {
        // docs/rendering/columns.md#how-far-a-column-reaches: the top stack's frame is sized by the program's measure of
        // the group below, which counts a stack whose boxes have stacks below at its frame's outline, a unit past its line.
        var (chart, layout) = Laid("Style", name);
        var frame = layout.Frames.Single(f => f.Group == chart.RootGroup);
        Assert.Equal((left, right), (frame.Left, frame.Right));
    }

    [Fact]
    public void Style9StackOverTextListOverColumn_CountsTheColumnsBoxAsAnyBox()
    {
        // docs/rendering/lists-and-stacks.md#a-text-list-below: the column's box below the list sets the frame's
        // right edge W + ⌊o/2⌋ = 6 outside its rectangle, not a unit nearer for the list's border.
        var (chart, layout) = Laid("Style", "Style9StackOverTextListOverColumn");
        int stack = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        int column = chart.Groups[chart.Boxes[chart.Groups[chart.Boxes[chart.Groups[stack].Boxes[0]].ChildGroups[0]].Boxes[0]].ChildGroups[0]].Boxes[0];
        Assert.Equal(6, layout.Frames.Single(f => f.Group == stack).Right - layout.Boxes[column].Right);
    }

    [Fact]
    public void Style7StackOverTextListOverColumn_IsNoWiderForTheOutline()
    {
        // docs/rendering/lists-and-stacks.md#a-text-list-below: in style 7 the frame's left edge stays ⌊o/2⌋ = 2 inside
        // the box's rectangle when a column's box below the list reaches furthest right.
        var (chart, layout) = Laid("Style", "Style7StackOverTextListOverColumn");
        int stack = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        int box = chart.Groups[stack].Boxes[0];
        Assert.Equal(2, layout.Frames.Single(f => f.Group == stack).Left - layout.Boxes[box].Left);
    }

    [Fact]
    public void Style9BoxOverATextList_KeepsItTheGapAndWholeWidthFromTheLine()
    {
        // docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: as over a column of one childless box, the
        // list's line is g + W + 2⌊pen/2⌋ = 22 + 4 + 4 from the stack's line, so the 34-wide box's rectangle 26.
        var (chart, layout) = Laid("Style", "Style9StackOverTextListWidePen");
        int stack = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        int box = chart.Groups[stack].Boxes[0];
        Assert.Equal(26, layout.Boxes[box].Left - ColumnLineX(layout, stack));
    }

    [Fact]
    public void Style9BoxOverATextList_KeepsNoUnitUnderAPenOfOne()
    {
        // docs/rendering/lists-and-stacks.md#a-text-list-below: under a 1-wide pen the box stands g = 22 from the line.
        var (chart, layout) = Laid("Style", "Style9StackOverTextListPen1");
        int stack = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        int box = chart.Groups[stack].Boxes[0];
        Assert.Equal(22, layout.Boxes[box].Left - ColumnLineX(layout, stack));
    }

    [Fact]
    public void Style9StackOverTextListOfTwo_KeepsItsFrameByTheBoxes()
    {
        // docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: the list's line reaching into the box under
        // a 6-wide pen moves the boxes but the frame's left line stays W − ⌊o/2⌋ = 4 left of them.
        var (chart, layout) = Laid("Style", "Style9StackOverTextListOfTwoWidePen");
        int stack = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        int box = chart.Groups[stack].Boxes[0];
        Assert.Equal(4, layout.Boxes[box].Left - layout.Frames.Single(f => f.Group == stack).Left);
    }

    [Fact]
    public void TopStyle9StackOverEnclosure_TakesItsFrameAlong()
    {
        // docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: a box whose only group it encloses has nothing
        // below it, so a style 9 frame goes with it: W = 2 outside its outline, border 1.
        var (chart, layout) = Laid("Style", "TopStyle9StackOverEnclosure");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        Assert.Equal(2, layout.Boxes[root].OutlineLeft - layout.Frames.Single(f => f.Group == chart.RootGroup).Left);
    }

    [Fact]
    public void TopTextListOverEnclosure_CountsNoFurtherUnitRight()
    {
        // docs/rendering/page.md#centred: a top-level text list of one box enclosing a group counts its outline at the
        // box's own rectangle without the unit further right, so the chart is centred half a unit further left.
        var (chart, layout) = Laid("Style", "TopTextListOverEnclosure");
        int enclosed = chart.Groups[chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0]].Boxes[0];
        Assert.Equal(606, layout.Boxes[enclosed].Left);
    }

    [Fact]
    public void TopStyle9StackOverStyle9Stack_DrawsItsFrameByTheStackBelow()
    {
        // docs/rendering/lists-and-stacks.md#a-style-9-stack-below: at the top, the frame's left line is W − ⌊o/2⌋ left of
        // the program's count of how far the stack below reaches: under the double border 4, 12 left of the box.
        var (chart, layout) = Laid("Style", "TopStyle9StackOverStyle9Stack");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        Assert.Equal(12, layout.Boxes[root].Left - layout.Frames.Single(f => f.Group == chart.RootGroup).Left);
    }

    [Fact]
    public void TopStyle7StackOverStyle9Stack_IsFramedAsOverAColumn()
    {
        // docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: in style 7 a style 9 stack below counts as a
        // column does, so the frame's left line is at the boxes' reach: border 12, a unit inside the box.
        var (chart, layout) = Laid("Style", "TopStyle7StackOverStyle9Stack");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        Assert.Equal(1, layout.Frames.Single(f => f.Group == chart.RootGroup).Left - layout.Boxes[root].Left);
    }

    [Fact]
    public void TopStyle7StackOverStyle9StackOfOne_DrawsItsFrameByTheStackBelow()
    {
        // docs/rendering/lists-and-stacks.md#a-style-9-stack-below: at the top a style 7 frame's left line is also as far
        // as W − ⌊o/2⌋ left of the program's count of the stack below: border 12, 4 left of the box.
        var (chart, layout) = Laid("Style", "TopStyle7StackOverStyle9StackOfOne");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        Assert.Equal(4, layout.Boxes[root].Left - layout.Frames.Single(f => f.Group == chart.RootGroup).Left);
    }

    [Fact]
    public void TopStyle7StackOverStyle9StackHairline_CountsTheFrameBelowAtItsLine()
    {
        // docs/rendering/lists-and-stacks.md#a-style-9-stack-below: the hairline frame below counts at its right line,
        // so the stack's frame's right line is W = 1 right of it, not 2.
        var (chart, layout) = Laid("Style", "TopStyle7StackOverStyle9StackHairline");
        int below = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        Assert.Equal(1, layout.Frames.Single(f => f.Group == chart.RootGroup).Right - layout.Frames.Single(f => f.Group == below).Right);
    }

    [Fact]
    public void TopStyle7StackOverTextListOverColumnHairline_IsAUnitWiderOnTheLeft()
    {
        // docs/rendering/lists-and-stacks.md#a-text-list-below: a hairline column box's outline is a unit short of its
        // reach, so the style 7 frame is a unit wider on its left: at the box's rectangle.
        var (chart, layout) = Laid("Style", "TopStyle7StackOverTextListOverColumnHairline");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        Assert.Equal(0, layout.Frames.Single(f => f.Group == chart.RootGroup).Left - layout.Boxes[root].Left);
    }

    [Fact]
    public void TopColumnOverRowWidePen_MeasuresTheRowAsItsBox()
    {
        // docs/rendering/columns.md#how-far-a-column-reaches: below a top-level box, a row of one counts as its box,
        // so the column's measure is known and the chart is centred on it.
        var (chart, layout) = Laid("Style", "TopColumnOverRowWidePen");
        Assert.Equal(597, layout.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].Left);
    }

    [Fact]
    public void EnclosedHairlineFrame_RunsAcrossTheFrame()
    {
        // docs/rendering/lists-and-stacks.md#enclosed-stack-style-19: the parent's own width wins, and the column below
        // the enclosed box reaches 6 past W inside it, so the hairline runs 3 outside the parent's rectangle each side.
        var (_, layout) = Laid("Style", "EnclosedHairlineFrame");
        var parent = layout.Boxes.Single(b => b.Divider != int.MinValue);
        Assert.Equal((-3, 3), (parent.DividerLeft - parent.Left, parent.DividerRight - parent.Right));
    }

    [Fact]
    public void Style33OnAnOrdinaryGroup_EnclosesBelowItsParentsOwnBox()
    {
        // docs/rendering/lists-and-stacks.md#style-33: the program saves an ordinary group's style 33 as 0, so the
        // sample's style 19 group is set to 33 here. The enclosing box keeps its own height, the row's, and the group
        // stands below it inside the enclosure; the divider is drawn in the group's pen across the frame, as 19's.
        var file = new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Style", "EnclosedHairlineFrame.opx")));
        foreach (var group in Flatten(file.Records).OfType<GroupLayoutRecord>().Where(g => g.Style == 19))
        {
            group.Style = 33;
        }

        var chart = Chart.From(file);
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        var row = chart.Groups[chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0]].Boxes.Select(b => layout.Boxes[b]).ToList();
        Assert.Equal((231, 292), (row[0].OutlineTop, row[0].Divider));
        Assert.Equal(row[1].Bottom, row[0].OwnBottom);
        Assert.Equal((406, 596), (row[0].DividerLeft, row[0].DividerRight));
    }

    [Fact]
    public void EnclosedInColumnNearer_StandsTheBoxes22FromTheLine()
    {
        // docs/rendering/columns.md#when-the-boxes-are-nearer: a wide box enclosing a box over a column keeps its
        // enclosure inside it, k < W, so the column's boxes stand nearer their line by half its pen.
        var (chart, layout) = Laid("Style", "EnclosedInColumnNearer");
        int column = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        var encloser = layout.Boxes[chart.Groups[column].Boxes[0]];
        Assert.Equal(487, encloser.OutlineLeft);
        Assert.Contains(layout.Lines, l => l.Group == column && l.X1 == 465 && l.X2 == 465);
    }

    [Fact]
    public void EnclosedOddReach_StandsTheEnclosureAUnitLeft()
    {
        // docs/rendering/lists-and-stacks.md#across-1: F 315, k 3: the enclosed box's rectangle −3 + 8 + 102 = 107
        // from the frame's left, a unit left of the enclosure's centring in its box.
        var (chart, layout) = Laid("Style", "EnclosedOddReach");
        var parent = chart.Groups[chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0]].Boxes[0];
        Assert.Equal(593, layout.Boxes[chart.Groups[chart.Boxes[parent].ChildGroups[0]].Boxes[0]].Left);
    }

    [Fact]
    public void Style33InAHungColumn_ClearsTheEnclosuresGroupByTheGap()
    {
        // docs/rendering/lists-and-stacks.md#style-33: the sample's style 19 group set to 33. In a style 12 column the
        // line stands 22 left of the enclosure's group, k left of its frame: 36 from the encloser's outline.
        var file = new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Style", "EnclosedInHungColumn.opx")));
        foreach (var group in Flatten(file.Records).OfType<GroupLayoutRecord>().Where(g => g.Style == 19))
        {
            group.Style = 33;
        }

        var chart = Chart.From(file);
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        int column = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        Assert.Equal(605, layout.Boxes[chart.Groups[column].Boxes[0]].OutlineLeft);
        Assert.Contains(layout.Lines, l => l.Group == column && l.X1 == 569 && l.X2 == 569);
    }

    [Fact]
    public void NestedEnclosuresNoBorder_LeaveTheRootItsWidth()
    {
        // docs/rendering/box-size.md#stacked-boxes: with no border both enclosing boxes are 59 wide, neither narrower,
        // so the root keeps its own 34.
        var (chart, layout) = Laid("Style", "NestedEnclosuresNoBorder");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int stacked = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0];
        Assert.Equal(34, layout.Boxes[root].Right - layout.Boxes[root].Left);
        Assert.Equal(59, layout.Boxes[stacked].Right - layout.Boxes[stacked].Left);
    }

    [Fact]
    public void Style33UnderAStackedBox_WidensItToTheBoxesItEncloses()
    {
        // docs/rendering/lists-and-stacks.md#style-33: the sample's stacked box's style 19 group set to 33. The stacked
        // box is 61 wide, as the box it encloses, against an enclosure of 65; the root keeps its 34; and the enclosed
        // box, enclosing by style 19, is drawn round its own part at its outline, without its text.
        var file = new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Style", "NestedEnclosuresWidenRoot.opx")));
        Flatten(file.Records).OfType<GroupLayoutRecord>().ElementAt(2).Style = 33;
        var chart = Chart.From(file);
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int stacked = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0];
        int enclosed = chart.Groups[chart.Boxes[stacked].ChildGroups[0]].Boxes[0];
        Assert.Equal(33, chart.Groups[chart.Boxes[stacked].ChildGroups[0]].Style);
        Assert.Equal(34, layout.Boxes[root].Right - layout.Boxes[root].Left);
        Assert.Equal((580, 643), (layout.Boxes[stacked].OutlineLeft, layout.Boxes[stacked].OutlineRight));
        var drawing = ChartDrawing.Draw(chart, layout);
        Assert.DoesNotContain(drawing.Primitives, p => p.Box == enclosed && p.Kind == PrimitiveKind.Text);
        Assert.Contains(drawing.Primitives, p => p.Box == enclosed && p.Kind == PrimitiveKind.Line && p.X1 == 580 && p.X2 == 580);
    }

    [Fact]
    public void Style33AloneInAColumn_KeepsClearFromItsGroup()
    {
        // docs/rendering/lists-and-stacks.md#style-33: the sample's style 19 group set to 33. The chart is centred on
        // an outline 7 further left than the enclosed box's, a unit inside the group's left.
        var file = new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Style", "EnclosedLeafInColumn.opx")));
        foreach (var group in Flatten(file.Records).OfType<GroupLayoutRecord>().Where(g => g.Style == 19))
        {
            group.Style = 33;
        }

        var chart = Chart.From(file);
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        Assert.Equal(575, layout.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].OutlineLeft);
    }

    [Fact]
    public void EnclosedEncloserBesideSubtree_CountsTheEncloserFromItsRectanglesLeft()
    {
        // docs/rendering/lists-and-stacks.md#enclosed-stack-style-19: the enclosed box enclosing a group of its own
        // counts from its rectangle's left to 2W past its right, so beside a box whose subtree reaches 4 past the
        // floor the stacked box is 46 wide, not 42.
        var (chart, layout) = Laid("Style", "EnclosedEncloserBesideSubtree");
        int stacked = chart.Groups[chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0]].Boxes[0];
        Assert.Equal(46, layout.Boxes[stacked].Right - layout.Boxes[stacked].Left);
    }

    [Fact]
    public void EnclosureFirstMeasureWidensRoot_GivesTheRootTheFirstMeasure()
    {
        // docs/rendering/box-size.md#stacked-boxes: measured before the enclosed boxes share their width, lined up on
        // the left, the stacked box is 54 wide, which the root keeps; laid out again, the stacked box is 50.
        var (chart, layout) = Laid("Style", "EnclosureFirstMeasureWidensRoot");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int stacked = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0];
        Assert.Equal(54, layout.Boxes[root].Right - layout.Boxes[root].Left);
        Assert.Equal(50, layout.Boxes[stacked].Right - layout.Boxes[stacked].Left);
    }

    [Fact]
    public void EnclosedConnectors_LeaveAnEnclosingBoxFromItsOwnPart()
    {
        // docs/rendering/connectors.md#where-an-end-leaves-its-box: the enclosing box's own part runs 221 to 303; a
        // left end leaves at its middle, 262, and a bottom end at 303.
        var (_, layout) = Laid("Connector", "EnclosedLeftToLeft");
        var points = layout.Connectors[0].Points;
        Assert.Equal((483, 262), (points[points.Length - 2], points[points.Length - 1]));
        (_, layout) = Laid("Connector", "EnclosedBottomToLeft");
        points = layout.Connectors[0].Points;
        Assert.Equal((611, 303), (points[0], points[1]));
    }

    [Fact]
    public void EnclosedBottomToLeft_RunsTheSideStubBeyondTheStartBox()
    {
        // docs/rendering/connectors.md#a-top-or-bottom-with-a-side: the left end, 485, is within the box below, so the
        // route runs the second offset beyond that box's left, at 465.
        var (_, layout) = Laid("Connector", "EnclosedBottomToLeft");
        var points = layout.Connectors[0].Points;
        Assert.Equal(new[] { 611, 303, 611, 321, 465, 321, 465, 189, 485, 189 }, points);
    }

    [Fact]
    public void FoursOuterColumnClearsSecondLine_StandsTheBoxOut()
    {
        // docs/rendering/columns.md#fours-style-4: the box right of the second line, in the first row, keeps its
        // subtree clear of the line as far down as the first line runs, 887 right of the parent.
        var (chart, layout) = Laid("Style", "FoursOuterColumnClearsSecondLine");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int outer = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[3];
        Assert.Equal(887, layout.Boxes[outer].Left - layout.Boxes[root].Left);
    }

    private static bool HasLine(ChartLayout layout, int x1, int y1, int x2, int y2) =>
        layout.Lines.Any(l => (l.X1, l.Y1, l.X2, l.Y2) == (x1, y1, x2, y2) || (l.X2, l.Y2, l.X1, l.Y1) == (x1, y1, x2, y2));

    [Fact]
    public void MarkersSecondLineFirst_DrawsTheFrameUpsideDown()
    {
        // docs/rendering/text.md#lines-outside-the-markers: 05 on the name's line, 04 on the title's. The root's frame is
        // drawn from the title's line, its outline's top at 138, up to the name's, its bottom at 103: the stem leaves
        // from 103 and a child's line ends at the child's top, 277.
        var (chart, layout) = Laid("Text", "MarkersSecondLineFirst");
        var root = layout.DrawnBox(chart.Groups[chart.RootGroup].Boxes[0]);
        Assert.Equal((138, 103), (root.OutlineTop, root.OutlineBottom));
        Assert.True(HasLine(layout, 611, 103, 611, 202));
        Assert.True(HasLine(layout, 553, 202, 553, 277));
    }

    [Fact]
    public void MarkersSecondLineFirstTextList_ShowsNothing()
    {
        // docs/rendering/text.md#lines-outside-the-markers: a text list ends at 05's line, before 04's.
        var (_, layout) = Laid("Style", "MarkersSecondLineFirstTextList");
        Assert.Equal(new[] { "Organization Chart Title" }, layout.Texts.Select(t => t.Text));
    }

    [Fact]
    public void MarkersFrame_StandsTheLinesOutsideTheMarkersAboveAndBelowTheFrame()
    {
        // docs/rendering/text.md#lines-outside-the-markers: Name above the root's frame (outline 119 to 170), Title in
        // it, Comment1 below; the stem leaves the frame.
        var (chart, layout) = Laid("Text", "MarkersFrame");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        Assert.Equal((119, 170), (layout.Boxes[root].OutlineTop, layout.Boxes[root].OutlineBottom));
        Assert.Equal(new[] { ("Boss", 110), ("Chief", 153), ("Notes", 196) },
            layout.Texts.Where(t => t.Box == root).OrderBy(t => t.Y).Select(t => (t.Text, t.Y)));
        Assert.True(HasLine(layout, 612, 170, 612, 226));
    }

    [Fact]
    public void MarkersPairsMeetHighestMiddle_MeetsBothBoxesAtTheHigherMiddle()
    {
        // docs/rendering/text.md#lines-outside-the-markers: the left frame is lower; the line meets both at 241.
        var (_, layout) = Laid("Style", "MarkersPairsMeetHighestMiddle");
        Assert.True(HasLine(layout, 589, 241, 612, 241));
        Assert.True(HasLine(layout, 612, 241, 635, 241));
    }

    [Theory]
    [InlineData("MarkersColumnPassesLinesBelow", 560, 236)]
    [InlineData("MarkersOrgPlus16StartsAtFrame", 663, 170)]
    public void MarkersColumn_StartsBelowTheLinesUnderTheFrameWhenOneOnItsSideShowsText(string name, int x, int top)
    {
        // docs/rendering/text.md#lines-outside-the-markers: on the left, an even line from 05's has text ("Note"), so
        // the line passes the lines below; on the right (style 16) only an odd one counts, and it is empty.
        var (chart, layout) = Laid("Style", name);
        int group = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        Assert.Equal(top, layout.Lines.Where(l => l.Group == group && l.X1 == x && l.X2 == x).Min(l => Math.Min(l.Y1, l.Y2)));
    }

    [Fact]
    public void MarkersStemAfterSideColumn_PassesTheLinesBelowForTheRestOfTheRun()
    {
        // docs/rendering/text.md#lines-outside-the-markers: after the first box's column, the third box's stem starts
        // below its line under the frame; the second has no text there and starts at its frame.
        var (_, layout) = Laid("Style", "MarkersStemAfterSideColumn");
        Assert.True(HasLine(layout, 766, 300, 766, 323));
        Assert.True(HasLine(layout, 580, 267, 580, 323));
    }

    [Fact]
    public void MarkersPairsHangFromOwnBox_HangsTheGroupFromItsOwnFrame()
    {
        // docs/rendering/text.md#lines-outside-the-markers: before the last row each box of pairs is laid out alone.
        var (_, layout) = Laid("Style", "MarkersPairsHangFromOwnBox");
        Assert.True(HasLine(layout, 661, 234, 661, 257));
    }

    [Theory]
    [InlineData("MarkersFourFieldsOutside", 322, 902, new[] { "Widermm", "Narrowishx", "Comment1", "iiiimm" }, new[] { 337, 472, 613, 792 })]
    [InlineData("MarkersThreeFieldsOutside", 395, 828, new[] { "Name", "Title", "Comment1" }, new[] { 431, 585, 685 })]
    [InlineData("MarkersFieldAboveFieldsInFrame", 326, 898, new[] { "abcx", "Comment1mm", "Comment1" }, new[] { 397, 520, 728 })]
    public void MarkersFieldsOnALine_TakeTheGapsTheProgramGives(string name, int left, int right, string[] fields, int[] xs)
    {
        // docs/rendering/text.md#several-fields-on-a-line: on a line outside the frame, a gap after the first field only.
        var (_, layout) = Laid("Text", name);
        Assert.Equal((left, right), (layout.Boxes[0].OutlineLeft, layout.Boxes[0].OutlineRight));
        Assert.Equal(xs, fields.Select(f => layout.Texts.First(t => t.Text == f).X).ToArray());
    }

    [Theory]
    [InlineData("MarkersRowPackedFromJoiningLine", 443)]
    [InlineData("MarkersRowPackedToRunBottom", 476)]
    public void MarkersRowPacked_StandsTheRowClearOfTheBoxBeside(string name, int top)
    {
        // docs/rendering/text.md#lines-outside-the-markers: a row is packed from its joining line down, and a box down
        // to the lowest of its run, so the row below N7 stands 24 right of N6.
        var (_, layout) = Laid("Style", name);
        int box = layout.Texts.First(t => t.Text == "N9").Box;
        Assert.Equal((600, top), (layout.Boxes[box].OutlineLeft, layout.Boxes[box].OutlineTop));
    }

    [Fact]
    public void MarkersEncloserGivesOrdinaryWidth_LeavesTheRootItsOwnWidth()
    {
        // docs/rendering/text.md#lines-outside-the-markers: the enclosing box shows nothing between its markers, so is
        // drawn the stored width, but as an ordinary box it would be no wider than the root, which keeps 92.
        var (chart, layout) = Laid("Style", "MarkersEncloserGivesOrdinaryWidth");
        int root = chart.Groups[chart.RootGroup].Boxes[0], encloser = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0];
        Assert.Equal(92, layout.Boxes[root].OutlineRight - layout.Boxes[root].OutlineLeft);
        Assert.Equal(182, layout.Boxes[encloser].OutlineRight - layout.Boxes[encloser].OutlineLeft);
    }

    [Fact]
    public void MarkersConnectors_SwapHeadsAndGoRoundAbove()
    {
        // docs/rendering/connectors.md#before-routing: two bottoms, the start's the lower: the heads change ends.
        var (_, layout) = Laid("Connector", "MarkersHeadsSwapped");
        Assert.True(layout.Connectors[0].HeadsSwapped);
        // docs/rendering/connectors.md#two-sides: the end higher than the start: round above, at 148.
        (_, layout) = Laid("Connector", "MarkersRoundAbove");
        var points = layout.Connectors[0].Points;
        Assert.Contains(148, Enumerable.Range(0, points.Length / 2).Select(i => points[2 * i + 1]));
    }

    [Fact]
    public void MarkersAnchoredLine_FollowsTheWholeBox()
    {
        // docs/rendering/text.md#lines-outside-the-markers: centred on the whole box, its lines below the frame too.
        var (_, layout) = Laid("Draw", "MarkersAnchoredLine");
        var line = layout.Shapes[0];
        Assert.Equal((201, 117, 501, 267), (line.Left, line.Top, line.Right, line.Bottom));
    }

    [Fact]
    public void MarkersWrapOutside_WrapsAcrossTheBoxAndFitsTheOctagonToTheFrame()
    {
        // docs/rendering/text.md#lines-outside-the-markers: the name above the frame wraps at the box's width less 1.
        var (chart, layout) = Laid("Text", "MarkersWrapOutside");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        Assert.Equal(new[] { "The quick", "brown fox", "jumps", "over", "Boss" },
            layout.Texts.Where(t => t.Box == root).OrderBy(t => t.Y).Select(t => t.Text));
        Assert.Equal((542, 218, 682, 281), (layout.Boxes[root].OutlineLeft, layout.Boxes[root].OutlineTop,
            layout.Boxes[root].OutlineRight, layout.Boxes[root].OutlineBottom));
    }

    [Fact]
    public void MarkersChainLinksWholeMiddle_LinksAtTheWholeBoxesMiddle()
    {
        // docs/rendering/text.md#lines-outside-the-markers: the frames are 86 to 137, a line below each; links at 128.
        var (_, layout) = Laid("Style", "MarkersChainLinksWholeMiddle");
        Assert.True(HasLine(layout, 799, 128, 823, 128));
    }

    [Fact]
    public void AStackedBoxWiderThanAStaggeredRow_IsNarrowedByTheRoomItsPointLeaves()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: the row's outline point, 99 left of the box's centre, leaves a
        // box 430 wide more than W on the left, so the frame is narrowed to the box's rectangle, 397 to 827.
        var (chart, layout) = Laid("Style", "StackWideOverStaggeredRowBorder14");
        var root = layout.Boxes[chart.Groups[chart.RootGroup].Boxes[0]];
        Assert.Equal((397, 827), (root.Left, root.Right));
        var frame = Assert.Single(layout.Frames, f => f.Group == chart.RootGroup);
        Assert.Equal((397, 89, 827, 477), (frame.Left, frame.Top, frame.Right, frame.Bottom));
    }

    [Fact]
    public void AHairlineBoxReachingPastItsHungColumn_HasItsParentOverTheMiddleRoundedUp()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: the frame 329 to 894 round a box reaching furthest right itself
        // over a style 12 column: the parent's stem at 612, the middle as if a unit wider.
        var (chart, layout) = Laid("Style", "OrgPlus6WideOverHungColumn12HairlineOdd");
        var frame = Assert.Single(layout.Frames, f => f.Group == chart.Boxes[1].Group);
        Assert.Equal((329, 894), (frame.Left, frame.Right));
        Assert.Equal((342, 883), (layout.Boxes[0].Left, layout.Boxes[0].Right));
        Assert.True(HasLine(layout, 612, 135, 612, 180));
    }

    [Fact]
    public void MarginsTwoPagesWide_TakesAsManyPagesAsHoldTheChartAndBothMargins()
    {
        // docs/rendering/page.md#centred: a row 2,062 wide, more than twice the 924 between margins of 200 and 100, but
        // with them within two pages: centred across two, its first box at 244.
        var (_, layout) = Laid("Layout", "MarginsTwoPagesWide");
        Assert.Equal(2, layout.PagesAcross);
        Assert.Equal(244, layout.Boxes.Min(b => b.OutlineLeft));
    }

    [Fact]
    public void TopTextListOnANarrowPage_CountsAUnitNarrowerEachSideTowardsThePages()
    {
        // docs/rendering/page.md#centred: a list of one box's outline starts a unit right of its line, so it counts 78
        // towards the pages, not 80, and fits on a page 1,144 wide, its stacked box at 46.
        var (chart, layout) = Laid("Style", "TopTextListOnANarrowPage");
        Assert.Equal(1, layout.PagesAcross);
        int stacked = chart.Groups[chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0]].Boxes[0];
        Assert.Equal(46, layout.Boxes[stacked].Left);
    }

    [Theory]
    [InlineData("TopColumnOverHungColumnOverColumnOfOne", 28)]
    [InlineData("TopColumnOverHungColumnOverColumn", 26)]
    [InlineData("TopColumnOverMirroredHungColumnOverColumn", 96)]
    public void TopColumnOverHungColumn_KeepsClearToAUnitInsideItsMeasure(string name, int line)
    {
        // docs/rendering/columns.md#overhang: on a page anchored left, the chart keeps clear to a unit inside the
        // program's measure of the hung column below the top box, so its line stands where the program draws it.
        var (chart, layout) = Laid("Style", name);
        int hung = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        Assert.Contains(layout.Lines, l => l.Group == hung && l.X1 == line && l.X2 == line && l.Y1 != l.Y2);
    }

    [Fact]
    public void HairlineStackInStack_CountsTheInnerFrameAtItsRightLine()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: under a hairline, the innermost stack's column box reaches a
        // unit past its frame's right line, and the frame round it counts it at the line, so every frame stands 1
        // outside the one within it on both sides.
        var (_, layout) = Laid("Style", "HairlineStackInStack");
        var frames = layout.Frames.OrderBy(f => f.Left).ToArray();
        Assert.Equal(3, frames.Length);
        for (int i = 1; i < frames.Length; i++)
        {
            Assert.Equal(frames[i - 1].Left + 1, frames[i].Left);
            Assert.Equal(frames[i - 1].Right - 1, frames[i].Right);
        }
    }

    [Fact]
    public void HairlineEncloserInStack_LinesTheRectanglesUp()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: under a hairline an enclosing box's subtree is measured at its
        // outline, as a box's is, so its rectangle lines up with its stack-mate's.
        var (chart, layout) = Laid("Style", "HairlineEncloserInStack");
        var stack = chart.Groups[chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0]].Boxes;
        Assert.Equal(594, layout.Boxes[stack[0]].Left);
        Assert.Equal(594, layout.Boxes[stack[1]].Left);
    }

    [Fact]
    public void StackedEncloserBesideColumn_LaysTheColumnOutAgainAtTheSharedWidth()
    {
        // docs/rendering/lists-and-stacks.md#the-boxes: the stacked box widened from 34 to 42 has its column's line
        // ⌊42/8⌋ = 5 inside it, at 569.
        var (chart, layout) = Laid("Style", "StackedEncloserBesideColumn");
        var stack = chart.Groups[chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0]].Boxes;
        int widened = stack[1];
        Assert.Equal(564, layout.Boxes[widened].Left);
        Assert.Equal(42, layout.Boxes[widened].Right - layout.Boxes[widened].Left);
        int column = chart.Boxes[widened].ChildGroups[0];
        Assert.Contains(layout.Lines, l => l.Group == column && l.X1 == 569 && l.X2 == 569);
    }

    [Fact]
    public void TopColumnOverStyle9Stack_IsCentredOnTheProgramsMeasure()
    {
        // docs/rendering/columns.md#how-far-a-column-reaches: a top-level column's outline reaches a unit inside the
        // program's measure of it, here further left than the stack's frame.
        var (chart, layout) = Laid("Style", "TopColumnOverStyle9Stack");
        Assert.Equal(596, layout.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].Left);
    }

    [Fact]
    public void TopTextListOverStyle9Stack_IsCentredOnTheProgramsMeasure()
    {
        // docs/rendering/columns.md#how-far-a-column-reaches: so too a top-level text list's.
        var (chart, layout) = Laid("Style", "TopTextListOverStyle9Stack");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        Assert.Equal(618, layout.Boxes[chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0]].Left);
    }

    [Fact]
    public void TopColumnOverStyle9StackWidePen_StartsAtTheProgramsMeasure()
    {
        // docs/rendering/columns.md#how-far-a-column-reaches: on a page anchored at its left, with 8-wide lines, the
        // chart starts at the program's measure of the column, 8 further left than its line reaches.
        var (chart, layout) = Laid("Style", "TopColumnOverStyle9StackWidePen");
        Assert.Equal(30, layout.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].Left);
    }

    [Fact]
    public void TopStyle9StackOverRowWidePen_FramesAtTheBoxBelow()
    {
        // docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: a row of one below a top-level style 9 box
        // counts at its box's edge, so the frame's left line is there and the chart is centred on it.
        var (chart, layout) = Laid("Style", "TopStyle9StackOverRowWidePen");
        Assert.Equal(608, layout.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].Left);
    }

    [Fact]
    public void TopStyle9StackOverRowOverColumnOfTwo_CountsTheColumnsLineBelowItsLastBoxAsAboveIt()
    {
        // docs/rendering/columns.md#how-far-a-line-reaches: below its last box's middle a column's line counts toward a
        // box packed against it as above it, ⌊o/2⌋ − 1 nearer, so the frame stays where the row's box puts it.
        var (chart, layout) = Laid("Style", "TopStyle9StackOverRowOverColumnOfTwo");
        int root = chart.Groups[chart.RootGroup].Boxes[0], row = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0];
        Assert.Equal(12, layout.Boxes[row].Left - layout.Frames.Single(f => f.Group == chart.RootGroup).Left);
    }

    [Fact]
    public void ColumnBelowNotBehindItsBox_KeepsNothingBeyondTheLine()
    {
        // docs/rendering/columns.md#overhang: a column's line below a box that reaches just to its rectangle isn't behind it.
        var (chart, layout) = Laid("Style", "ColumnBelowNotBehindItsBox");
        int root = chart.Groups[chart.RootGroup].Boxes[0], row = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0];
        Assert.Equal(12, layout.Boxes[row].Left - layout.Frames.Single(f => f.Group == chart.RootGroup).Left);
    }

    [Fact]
    public void ColumnBelowBehindItsBox_KeepsSpaceFromWhatIsBelow()
    {
        // docs/rendering/columns.md#overhang: the space kept beyond the line is counted from the line below, not the box's outline.
        var (chart, layout) = Laid("Style", "ColumnBelowBehindItsBox");
        int root = chart.Groups[chart.RootGroup].Boxes[0], row = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0];
        Assert.Equal(16, layout.Boxes[row].Left - layout.Frames.Single(f => f.Group == chart.RootGroup).Left);
    }

    [Fact]
    public void StackOverTextListOfTwoWidePen_CountsTheListsLineWhereItPacks()
    {
        // docs/rendering/lists-and-stacks.md#a-text-list-below: beside a list of two, a 12-wide line counts toward the
        // box at x + 1 − ⌊w/2⌋ + ⌊o/2⌋ − 1, so under border 14 the frame stands only W + 2 left of the box.
        var (chart, layout) = Laid("Style", "StackOverTextListOfTwoWidePen");
        int stack = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        int box = chart.Groups[stack].Boxes[0];
        Assert.Equal(6, layout.Boxes[box].Left - layout.Frames.Single(f => f.Group == stack).Left);
    }

    [Fact]
    public void Style7StackOverTextListNoBorderWidePen_CountsTheListsLineAtItsReach()
    {
        // docs/rendering/columns.md#how-far-a-line-reaches: toward a box without a border, the list's line counts at its
        // reach, not a unit further, so the chart is centred half a unit further right.
        var (chart, layout) = Laid("Style", "Style7StackOverTextListNoBorderWidePen");
        int stack = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        Assert.Equal(558, layout.Boxes[chart.Groups[stack].Boxes[0]].Left);
    }

    [Fact]
    public void Style7StackLineWidePen_CountsForCentring()
    {
        // docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: a 12-wide style 7 line reaches 2 past its
        // parent's right edge, and the chart is centred by it.
        var (chart, layout) = Laid("Style", "Style7StackLineWidePen");
        Assert.Equal(621, layout.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].Left);
    }

    [Fact]
    public void TopTextList_ClearsItsLineByTheOutlineOfWhatHangsBelow()
    {
        // docs/rendering/lists-and-stacks.md#a-top-level-text-list: the row under the first of three top-level list
        // boxes, border 12 (outer width 4), stands with its outline, not its reach, 24 from the list's line.
        var (chart, layout) = Laid("Style", "TopTextListOverRowBorder12");
        int first = chart.Groups[chart.RootGroup].Boxes[0];
        int row = chart.Boxes[first].ChildGroups[0];
        int line = ColumnLineX(layout, chart.RootGroup);
        Assert.Equal(24, chart.Groups[row].Boxes.Min(b => layout.Boxes[b].OutlineLeft) - line);
    }

    [Fact]
    public void TopTextListOfSeveralBoxes_CountsItsLinesLeftHalf()
    {
        // docs/rendering/page.md#centred: nothing reaches further left than the line's left half, so the outline
        // starts there and counts a unit further right: the line is at 498, not 499.
        var (chart, layout) = Laid("Style", "TopTextListOverHungColumns");
        Assert.Equal(498, ColumnLineX(layout, chart.RootGroup));
    }

    [Fact]
    public void Style9StackUnderABox_IsFramedByTheProgramsMeasure()
    {
        // docs/rendering/lists-and-stacks.md#a-style-9-stack-below: a single box over a column, border 12: the box
        // stands g − ⌊pen/2⌋ = 21 right of the line, and the frame's left line is on its rectangle.
        var (chart, layout) = Laid("Style", "Style9StackOverColumnUnderBox");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int stack = chart.Boxes[root].ChildGroups[0];
        int box = chart.Groups[stack].Boxes[0];
        int line = ColumnLineX(layout, stack);
        Assert.Equal(21, layout.Boxes[box].Left - line);
        Assert.Equal(layout.Boxes[box].Left, layout.Frames.Single(f => f.Group == stack).Left);
    }

    [Fact]
    public void Style9BoxOverAColumnOfOneChildlessBox_StandsOutByBothHalfPens()
    {
        // docs/rendering/lists-and-stacks.md#listed-stacks-styles-7-and-9: under a parent, the column's line is g + W + ⌊pen/2⌋ for the
        // stack's line and again for the column of one childless box, 22 + 4 + 2 = 28, from the line; the box is 34
        // wide, so its rectangle is 28 − 4 = 24 from the line.
        var (chart, layout) = Laid("Style", "StackOverStyle9Stack");
        int stacked = chart.Groups[chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0]].Boxes[0];
        int nine = chart.Boxes[stacked].ChildGroups[0];
        int first = chart.Groups[nine].Boxes[0];
        Assert.Equal(24, layout.Boxes[first].Left - ColumnLineX(layout, nine));
    }

    [Fact]
    public void ColumnOverAnEnclosingBox_CountsItAsChildless()
    {
        // docs/rendering/columns.md#how-far-a-column-reaches: the column's box encloses a stack, which doesn't count, so
        // the stacked box's frame keeps the column's measure as for a childless box: its left line 5 left of the line.
        var (chart, layout) = Laid("Style", "ColumnOverEnclosingBox");
        int stack = chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0];
        int column = chart.Boxes[chart.Groups[stack].Boxes[0]].ChildGroups[0];
        Assert.Equal(5, ColumnLineX(layout, column) - layout.Frames.Single(f => f.Group == stack).Left);
    }

    [Fact]
    public void NestedEnclosures_WidenTheRoot()
    {
        // docs/rendering/box-size.md#stacked-boxes: the stacked box encloses a stack whose box encloses another, over a
        // column; the stacked box gives the width its stack widened it to, 65, to the top level as well.
        var (chart, layout) = Laid("Style", "NestedEnclosuresWidenRoot");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int stacked = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0];
        Assert.Equal(65, layout.Boxes[stacked].Right - layout.Boxes[stacked].Left);
        Assert.Equal(65, layout.Boxes[root].Right - layout.Boxes[root].Left);
    }

    [Fact]
    public void NestedEnclosuresKeepRoot_LeaveTheRootItsWidth()
    {
        // docs/rendering/box-size.md#stacked-boxes: each frame is left empty by the name above it, so the inner encloser
        // is wider than its stack measures and isn't widened; the stacked box is 183 wide, the root keeps 180.
        var (chart, layout) = Laid("Style", "NestedEnclosuresKeepRoot");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int stacked = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0];
        Assert.Equal((520, 702), (layout.Boxes[root].OutlineLeft, layout.Boxes[root].OutlineRight));
        Assert.Equal((519, 704), (layout.Boxes[stacked].OutlineLeft, layout.Boxes[stacked].OutlineRight));
    }

    [Fact]
    public void WideEncloserInEnclosure_CountsLessThanItsBorderLeftOfItsRectangle()
    {
        // docs/rendering/lists-and-stacks.md#across-1: the 180-wide encloser's frame is 182, so it counts 1 left of its
        // rectangle, not its border's 2, and the stack stands under the root's middle.
        var (chart, layout) = Laid("Style", "WideEncloserInEnclosure");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int stacked = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0];
        int encloser = chart.Groups[chart.Boxes[stacked].ChildGroups[0]].Boxes[0];
        Assert.Equal((520, 702), (layout.Boxes[root].OutlineLeft, layout.Boxes[root].OutlineRight));
        Assert.Equal((521, 703), (layout.Boxes[encloser].OutlineLeft, layout.Boxes[encloser].OutlineRight));
    }

    [Fact]
    public void AnEnclosure_WidensTheStackedBoxAboveButNotTheRoot()
    {
        // docs/rendering/box-size.md#stacked-boxes: the lower stacked box encloses a stack and is widened to 61; it gives
        // that to the level above, whose stacked box takes it, but not to the top level.
        var (chart, layout) = Laid("Style", "EnclosureWidensStackedBoxAbove");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        int upper = chart.Groups[chart.Boxes[root].ChildGroups[0]].Boxes[0];
        int lower = chart.Groups[chart.Boxes[upper].ChildGroups[0]].Boxes[0];
        Assert.Equal(61, layout.Boxes[lower].Right - layout.Boxes[lower].Left);
        Assert.Equal(61, layout.Boxes[upper].Right - layout.Boxes[upper].Left);
        Assert.Equal(34, layout.Boxes[root].Right - layout.Boxes[root].Left);
    }

    [Fact]
    public void StackOverAColumnOfColumns_ClearsOnlyHalfThePenInsideItsLine()
    {
        // docs/rendering/columns.md#how-far-a-column-reaches: both boxes of the column have a column below that stays
        // right of the line, so the column reaches only half the pen inside it, and the frame's left line comes to
        // the stacked box's left; the box is centred as if its subtree reached no further.
        var (chart, layout) = Laid("Style", "StackOverColumnOfColumns");
        var frame = Assert.Single(layout.Frames);
        int stacked = chart.Groups[frame.Group].Boxes[0];
        Assert.Equal(0, layout.Boxes[stacked].OutlineLeft - frame.Left);
    }

    [Fact]
    public void StackOverANestedTextList_IsAsWideAsTheProgramsMeasureOfTheList()
    {
        // docs/rendering/lists-and-stacks.md#a-text-list-below: the list reaches 2 inside the box on the left and its
        // first box's list 51 past it on the right, 83 in all, so under border 13 (W = o = 6) the frame's lines are
        // 83 + 2W − o = 89 apart.
        var (_, layout) = Laid("Style", "StackOverNestedTextList");
        var frame = Assert.Single(layout.Frames);
        Assert.Equal(89, frame.Right - frame.Left);
    }

    [Theory]
    [InlineData("EnclosedStackOverColumns", 89)]
    [InlineData("EnclosedStackOverTextLists", 85)]
    public void EnclosedStack_IsCentredByEachBoxsSubtree(string name, int outline)
    {
        // docs/rendering/lists-and-stacks.md#enclosed-stack-style-19: the enclosure runs from the boxes' rectangles W
        // inside it, or a column's or text list's reach if further left, to the furthest right; each box is centred in
        // it by its own subtree, halves rounded toward zero. The first box's subtree is a unit narrower than the
        // second's, so it stands a unit right of it.
        var (_, layout) = Laid("Style", name);
        Assert.Equal(outline, layout.Boxes[0].OutlineRight - layout.Boxes[0].OutlineLeft);
        Assert.Equal(1, layout.Boxes[1].Left - layout.Boxes[2].Left);
    }

    [Fact]
    public void HairlineStackOfWideBoxes_FramesOutlineStartsAUnitPastItsLine()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: a hairline stack whose width is odd is centred on the page as
        // its parent alone would be, its frame's outline starting a unit past its left line.
        var (_, layout) = Laid("Style", "HairlineStackOfWideBoxes");
        Assert.Equal((457, 765), (layout.Boxes[0].OutlineLeft, layout.Boxes[0].OutlineRight));
    }

    [Fact]
    public void HairlineStackOverColumnsPen6_IsCentredByTheProgramsMeasure()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: the program measures a childless box's reach ⌊o/2⌋ outside
        // it, its rectangle under a hairline, and the frame stays a unit further clear of a column under a hairline.
        // The frame is 90 wide and the stacked box stands a unit inside its left line.
        var (_, layout) = Laid("Style", "HairlineStackOverColumnsPen6");
        var frame = Assert.Single(layout.Frames);
        Assert.Equal(90, frame.Right - frame.Left);
        Assert.Equal(1, layout.Boxes[1].Left - frame.Left);
    }

    [Fact]
    public void StackOverTextListsBorder14_IsFramedByTheProgramsMeasure()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: the program's group is the measure of the boxes' subtrees, 107,
        // and W = 8 each side, its middle under the parent; the frame's lines are ⌊o/2⌋ = 4 inside it, 115 apart, and
        // the first box stands 3 inside the left line.
        var (_, layout) = Laid("Style", "StackOverTextListsBorder14");
        var frame = Assert.Single(layout.Frames);
        Assert.Equal(115, frame.Right - frame.Left);
        Assert.Equal(3, layout.Boxes[1].Left - frame.Left);
    }

    [Fact]
    public void Style9OverNestedTextList_CountsTheListsByTheProgramsMeasure()
    {
        // docs/rendering/lists-and-stacks.md#a-text-list-below: a style 9 stack's lists count by the program's measure
        // of them, for its frame and for how far it stands off the line: under border 24 the frame is 322 wide and
        // the first box stands 8 inside its left line.
        var (_, layout) = Laid("Style", "Style9OverNestedTextList");
        var frame = Assert.Single(layout.Frames);
        Assert.Equal(322, frame.Right - frame.Left);
        Assert.Equal(8, layout.Boxes[1].Left - frame.Left);
    }

    [Theory]
    [InlineData("HorizontalInset", 520, 128, 703, 128)]
    [InlineData("HorizontalFull", 511, 130, 712, 130)]
    [InlineData("HorizontalMiddle", 520, 161, 703, 161)]
    [InlineData("VerticalOneRow", 611, 95, 611, 128)]
    [InlineData("VerticalOneRowFull", 611, 85, 611, 138)]
    [InlineData("VerticalTableLastField", 795, 95, 795, 161)]
    [InlineData("VerticalTableFullThick", 611, 91, 611, 177)]
    [InlineData("HorizontalAfterEmptyField", 428, 95, 795, 95)]
    [InlineData("HorizontalOneRow", 538, 128, 685, 128)]
    [InlineData("HorizontalInsetRounded", 510, 138, 713, 138)]
    [InlineData("VerticalTableInsetOctagon", 611, 95, 611, 181)]
    public void LinesInsideBoxes_AreWhereTheProgramDrawsThem(string name, int x1, int y1, int x2, int y2)
    {
        // docs/rendering/drawing.md#lines-inside-boxes: a line under a row at the bottom of the field before it (an
        // empty one's being the row's top) between the insets, but not a shape's, or 2 lower to the border; a line
        // after a field 2 right of its share, or 1 left of the box's middle just beyond it. A frame of one line keeps
        // a line under it.
        var (_, layout) = Laid("Text", $"LinesInside{name}");
        var rule = layout.Rules.First(r => r.Box == 0);
        Assert.Equal((x1, y1, x2, y2), (rule.X1, rule.Y1, rule.X2, rule.Y2));
    }

    [Theory]
    [InlineData("Stacked", 1, 570, 285, 701, 285)]
    [InlineData("Stacked", 1, 558, 324, 713, 324)]
    [InlineData("TextList", 1, 568, 301, 699, 301)]
    [InlineData("TextList", 1, 556, 340, 711, 340)]
    public void LinesInsideBoxes_InFlatBoxes_KeepInsideTheBorderTheyWouldHave(string name, int box, int x1, int y1, int x2, int y2)
    {
        // docs/rendering/drawing.md#lines-inside-boxes: a stacked or text list box draws no border, but its lines lie
        // inside the 8-wide border it would have, from its outline (a text list's 1 wider each side and 1 lower).
        var (_, layout) = Laid("Text", $"LinesInside{name}");
        Assert.Contains(layout.Rules, r => r.Box == box && (r.X1, r.Y1, r.X2, r.Y2) == (x1, y1, x2, y2));
    }

    [Fact]
    public void LinesInsideBoxes_InAnEncloser_StayInItsOwnPartAndKeepClearOfTheColumnLine()
    {
        // docs/rendering/drawing.md#lines-inside-boxes: the root's line after the name stands 2 right of its share,
        // the column's line below leaving the box far to the left, not 1 left of its middle; the box enclosing a
        // style 19 group clips its lines to its own part.
        var (_, layout) = Laid("Text", "LinesInsideEncloser");
        Assert.Contains(layout.Rules, r => r.Box == 0 && (r.X1, r.Y1, r.X2, r.Y2) == (582, 95, 582, 161));
        var rule = layout.Rules.First(r => r.Box == 1);
        Assert.Equal((483, 215, 801, 299), (rule.ClipLeft, rule.ClipTop, rule.ClipRight, rule.ClipBottom));
    }

    [Fact]
    public void LinesInsideBoxes_AfterAFieldOverARowOfOneField_AreNotDrawn()
    {
        // docs/rendering/drawing.md#lines-inside-boxes: a row of two over one whose only field is empty: the template
        // lines hold different numbers of fields, so the line after the title isn't drawn and takes no gap.
        var (_, layout) = Laid("Text", "LinesInsideVerticalOverEmptyRow");
        Assert.DoesNotContain(layout.Rules, r => r.Box == 0);
        Assert.Equal((419, 804), (layout.Boxes[0].OutlineLeft, layout.Boxes[0].OutlineRight));
    }

    [Fact]
    public void LinesInsideBoxes_TheRoomTheProgramOverwrites_IsNotLeft()
    {
        // docs/rendering/drawing.md#lines-inside-boxes: the last field, alone on a line below the frame, has its field
        // after past the last, so the program writes 0 over line 0's room: the line under the name is drawn at 120, but
        // the frame starts at 119, not 4 lower.
        var (_, layout) = Laid("Text", "LinesInsideOverwrittenRoom");
        Assert.Contains(layout.Rules, r => (r.X1, r.Y1, r.X2, r.Y2) == (571, 120, 653, 120));
        Assert.Equal((119, 170), (layout.Boxes[0].OutlineTop, layout.Boxes[0].OutlineBottom));
    }

    [Fact]
    public void LinesInsideBoxes_AfterFieldsOutsideTheFrame_KeepTheirGaps()
    {
        // docs/rendering/drawing.md#lines-inside-boxes: four fields on a line outside the frame, each with a line after:
        // the first two have gaps of 1 and 0, the last two keep 4.
        var (_, layout) = Laid("Text", "LinesInsideVerticalOutsideGaps");
        Assert.Equal((400, 823), (layout.Boxes[0].OutlineLeft, layout.Boxes[0].OutlineRight));
        Assert.Equal(new[] { 510, 610, 709, 820 }, layout.Rules.Select(r => r.X1).OrderBy(x => x));
    }

    [Fact]
    public void LinesInsideBoxes_AfterAFieldAloneOutsideTheFrame_StandAtItsRight()
    {
        // docs/rendering/drawing.md#lines-inside-boxes: the name alone on its line above the frame: its line after it
        // stands at the row's width less its gap of 1, + 2.
        var (_, layout) = Laid("Text", "LinesInsideVerticalAloneOutside");
        Assert.Contains(layout.Rules, r => (r.X1, r.Y1, r.X2, r.Y2) == (695, 118, 695, 204));
    }

    [Fact]
    public void LinesInsideBoxes_UnderEmptyRowsOfTheFrame_LeaveItNineTall()
    {
        // docs/rendering/text.md#lines-outside-the-markers: the frame's rows are all empty, kept only for their lines:
        // the frame counts 9 tall between its insets, as with no rows.
        var (_, layout) = Laid("Text", "LinesInsideEmptyFrame");
        Assert.Equal((123, 150), (layout.Boxes[0].OutlineTop, layout.Boxes[0].OutlineBottom));
        Assert.Equal((233, 260), (layout.Boxes[1].OutlineTop, layout.Boxes[1].OutlineBottom));
    }

    [Fact]
    public void LinesInsideBoxes_TheFrameIsDrawnWhereThePlacedLinesPutIt()
    {
        // docs/rendering/drawing.md#lines-inside-boxes: an empty row with a line under it starts the frame. The box is
        // laid out 49 tall, 87 to 136, but drawn 4 lower, to 140, where the placed lines put the frame; the line below
        // it and the stem follow, but the lines inside are clipped at the layout's 171.
        var (chart, layout) = Laid("Text", "LinesInsideDrawnFrameBelowEmptyRow");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        var box = layout.Boxes[root];
        Assert.Equal((87, 136), (box.Top, box.Bottom));
        Assert.Equal((87, 140), (layout.DrawnBox(root).Top, layout.DrawnBox(root).Bottom));
        Assert.Contains(layout.Texts, t => (t.Text, t.X, t.Y) == ("Note", 539, 167));
        Assert.True(HasLine(layout, 611, 141, 611, 216));
        Assert.Contains(layout.Rules, r => r.Box == root && (r.Y1, r.ClipBottom) == (95, 171));
    }

    [Fact]
    public void ATextListWithItsMarkerMidLine_ShowsTheWholeLine()
    {
        // docs/rendering/text.md#lines-outside-the-markers: the name before the first marker on its line shows, and the
        // frame ends at the second marker's line, so its one line holds two fields and both lines after them are drawn.
        var (_, layout) = Laid("Text", "LinesInsideTextListMarkerMidLine");
        Assert.Equal(2, layout.Texts.Count(t => t.Text == "Anna Smith" && t.X == 492));
        Assert.Contains(layout.Rules, r => (r.X1, r.Y1, r.X2, r.Y2) == (641, 215, 641, 248));
        Assert.Contains(layout.Rules, r => (r.X1, r.Y1, r.X2, r.Y2) == (792, 262, 792, 295));
    }

    [Theory]
    [InlineData("WrapInRow", "The", 544, 120, 302)]
    [InlineData("WrapInRow", "over", 541, 285, 302)]
    [InlineData("WrapInRow", "Title", 628, 120, 302)]
    [InlineData("WrapInRowSecond", "quick", 621, 153, 302)]
    [InlineData("WrapInRowOverRow", "Comment here", 518, 318, 335)]
    [InlineData("WrapInRowBoth", "long", 627, 153, 302)]
    [InlineData("WrapInRowOfThree", "Comm", 656, 120, 302)]
    public void AWrappingFieldOnALineOfSeveral_WrapsWithinItsShare(string name, string text, int x, int y, int bottom)
    {
        // docs/rendering/text.md#several-fields-on-a-line: it wraps within its own share, a word a line here, each
        // line aligned in the share; the others stand at the line's top, and the next line comes below the field.
        var (_, layout) = Laid("Text", name);
        var placed = layout.Texts.Single(t => t.Text == text);
        Assert.Equal((x, y), (placed.X, placed.Y));
        Assert.Equal(bottom, layout.Boxes[0].OutlineBottom);
    }

    [Fact]
    public void AnEmptyFieldOnALineOfSeveral_KeepsItsShare()
    {
        // docs/rendering/text.md#which-lines-a-box-has: Anna Smith, an empty Title and Note on one line; Note is drawn
        // in the third share, as the program draws it.
        var (_, layout) = Laid("Text", "EmptyFieldKeepsItsShare");
        Assert.Equal((381, 842), (layout.Boxes[0].OutlineLeft, layout.Boxes[0].OutlineRight));
        Assert.Equal(729, layout.Texts.Single(t => t.Text == "Note").X);
    }

    [Fact]
    public void LinesInsideBoxes_UnderEmptyRows_AreDrawn4ApartInABoxMeasuredForTheFirst()
    {
        // docs/rendering/drawing.md#lines-inside-boxes: the name and three empty rows, lines under all but the last;
        // each line moves the next 4 down, but the box is measured for the room under rows that show text.
        var (_, layout) = Laid("Text", "LinesInsideHorizontalEmptyRows");
        Assert.Equal(new[] { 128, 132, 136 }, layout.Rules.Where(r => r.Box == 0).Select(r => r.Y1).ToArray());
        Assert.Equal((86, 141), (layout.Boxes[0].OutlineTop, layout.Boxes[0].OutlineBottom));
    }

    [Fact]
    public void LinesInsideBoxes_AreClippedToTheBoxAndItsShadow()
    {
        // docs/rendering/drawing.md#lines-inside-boxes: a drop shadow 6 down and right widens the clip by as much.
        var (_, layout) = Laid("Text", "LinesInsideHorizontalShadow");
        var rule = layout.Rules.First(r => r.Box == 0);
        Assert.Equal((507, 85, 716, 214), (rule.ClipLeft, rule.ClipTop, rule.ClipRight, rule.ClipBottom));
    }

    [Theory]
    [InlineData("HorizontalLast")]
    [InlineData("HorizontalLastFull")]
    [InlineData("VerticalUneven")]
    public void LinesInsideBoxes_TheProgramSavesWithoutThoseItDoesntDraw(string name)
    {
        // docs/format/records/0x0023-box-template.md#lines-inside-boxes: the recipe put a line under the last row, or
        // after a field of uneven rows; the program saved the templates without them.
        var (chart, layout) = Laid("Text", $"LinesInside{name}");
        Assert.All(chart.Templates.Values, t => Assert.DoesNotContain(t.Instructions, i =>
            i.Opcode is BoxTemplateRecord.Opcode.VerticalLine or BoxTemplateRecord.Opcode.HorizontalLine));
        Assert.Empty(layout.Rules);
    }

    [Theory]
    // A line under the last of three rows, in place of one under the first: its room is kept, the line not drawn.
    [InlineData("HorizontalInset", "04010003010601010601020600", "04010006010106010203010600", 0, 201, 121)]
    // Rows of two, one and one: the lines after fields are ignored, and take no room.
    [InlineData("VerticalTable", "04010002010101060102020101030600", "04010002010101060102060103060000", 0, 385, 117)]
    public void LinesInsideBoxes_ThatArentDrawn(string sample, string from, string to, int rules, int width, int height)
    {
        // docs/rendering/drawing.md#lines-inside-boxes: the program drops such lines when it saves, so the template is
        // rewritten here as another edition would have left it.
        var data = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Text", $"LinesInside{sample}.opx"));
        byte[] old = Convert.FromHexString(from), replacement = Convert.FromHexString(to);
        int replaced = 0;
        for (int i = 0; i + old.Length <= data.Length; i++)
        {
            if (data.AsSpan(i, old.Length).SequenceEqual(old))
            {
                replacement.CopyTo(data, i);
                replaced++;
            }
        }

        Assert.True(replaced > 0);
        var chart = Chart.From(new OrganizationChart(data));
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        var p = layout.Boxes[0];
        Assert.Equal((rules, width, height), (layout.Rules.Length, p.OutlineRight - p.OutlineLeft, p.OutlineBottom - p.OutlineTop));
    }

    [Theory]
    [InlineData("HorizontalInset", 121)]
    [InlineData("HorizontalTwo", 125)]
    [InlineData("VerticalOneRow", 388)]
    [InlineData("VerticalTableLastField", 389)]
    public void LinesInsideBoxes_TakeRoom(string name, int size)
    {
        // docs/rendering/text.md#several-fields-on-a-line: 4 below a ruled row, a gap of 4 after a ruled column.
        var (_, layout) = Laid("Text", $"LinesInside{name}");
        var p = layout.Boxes[0];
        Assert.Equal(size, name.StartsWith("Horizontal") ? p.OutlineBottom - p.OutlineTop : p.OutlineRight - p.OutlineLeft);
    }

    private static (Chart Chart, ChartLayout Layout) Laid(string folder, string name)
    {
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", folder, $"{name}.opx"))));
        return (chart, ChartLayout.Compute(chart, FontCatalog.Mac()));
    }

    [Theory]
    [InlineData("TitleWrapped",new[] { "Organization Chart", "Title" }, 119)]
    [InlineData("TitleWrappedInWords", new[] { "Org", "ani", "zati", "on", "Ch", "art", "Titl", "e" }, 317)]
    public void Title_WrapsToThePageLessItsInsets(string name, string[] lines, int top)
    {
        // docs/rendering/drawing.md#the-title: wrapped to the width between the margins less 4 each side, between
        // words or within a word too long on its own, and the chart starts below all its lines.
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Layout", $"{name}.opx"))));
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        Assert.Equal(lines, layout.Texts.Where(t => t.Box == -1).Select(t => t.Text));
        Assert.Equal(top, layout.Boxes[0].OutlineTop);
    }

    [Fact]
    public void Box_MeasuresItsTextAtLeast18Wide()
    {
        // A plain box holding only "x" (which shares its width and height, as boxes do by default): 18 + 16 wide.
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Text", "NarrowText.opx"))));
        var box = ChartLayout.Compute(chart, FontCatalog.Mac()).Boxes[0];
        Assert.Equal(36, box.OutlineRight - box.OutlineLeft);
    }

    [Fact]
    public void ShapedBox_MeasuresItsTextAtLeast18Wide()
    {
        // An octagonal box with only "x": its text counts as 18 wide, so the box is 34 + 2e wide with e = 4 (from 34, not
        // the 3 its text's own width gives), and the x is 4 down from its top inset: where the program prints it.
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Shape", "OctagonNarrowText.opx"))));
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        var box = layout.Boxes[0];
        Assert.Equal((44, 59), (box.OutlineRight - box.OutlineLeft, box.OutlineBottom - box.OutlineTop));
        Assert.Equal(124, Assert.Single(layout.Texts, t => t.Box == 0).Y);
    }

    [Theory]
    [InlineData("AnchoredRectangle", 100, 50)]
    [InlineData("AnchoredLine", -260, 31)] // added as -251 with the box 140 wide; the box is 158, and the line clear of it
    public void Anchor_IsSavedAsItIsDrawn(string name, int offsetX, int offsetY)
    {
        // Added by edit (no menu anchors a shape). The program saves the offsets it drew the shape at, and the box's
        // size now (its outline + the outer width), so the shape is centred on the box's centre + the saved offsets.
        var anchor = Assert.Single(Records($"Draw/{name}").OfType<AnchorRecord>());
        Assert.Equal((0, 1, offsetX, offsetY, 158, 152),
            (anchor.GroupId, anchor.BoxIndex, anchor.OffsetX, anchor.OffsetY, anchor.BoxWidth, anchor.BoxHeight));
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Draw", name + ".opx"))));
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        var (box, shape) = (layout.Boxes[chart.Shapes[0].AnchorBox], layout.Shapes![0]);
        Assert.Equal(((box.Left + box.Right) / 2 + offsetX, (box.Top + box.Bottom) / 2 + offsetY),
            ((shape.Left + shape.Right) / 2, (shape.Top + shape.Bottom) / 2));
    }

    [Theory]
    [InlineData("LineThin")]    // stored 3 tall by edit
    [InlineData("LineShallow")] // the diagonal line tool dragged 2 down
    public void ThinDiagonalLine_IsSaved10Tall(string name)
    {
        var shape = Assert.Single(Records($"Draw/{name}").OfType<ShapeRecord>());
        Assert.Equal((ShapeRecord.ShapeType.FreeLine, 300u, 190u, 490u, 310u), (shape.Type, shape.Top, shape.Left, shape.Right, shape.Bottom));
    }

    [Fact]
    public void ThinDiagonalLine_IsLaidOutAsTheProgramSavesIt()
    {
        // LineDiagonal with its bottom moved to 303, as the LineThin recipe does before the program opens it: the layout
        // makes it 10 tall, as the program's loader does (0x44803B), so it is placed where the saved LineThin is.
        byte[] data = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Draw", "LineDiagonal.opx"));
        int at = IndexOf(data, new byte[] { 0x83, 0x00, 0x16, 0x00, 0x16, 0x00, 0x05, 0x00 });
        BitConverter.GetBytes(303).CopyTo(data, at + 4 + 16);
        var thin = Chart.From(new OrganizationChart(data));
        var saved = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Draw", "LineThin.opx"))));
        Assert.Equal(303u, thin.Shapes[0].Record.Bottom);
        var (a, b) = (ChartLayout.Compute(thin, FontCatalog.Mac()).Shapes![0], ChartLayout.Compute(saved, FontCatalog.Mac()).Shapes![0]);
        Assert.Equal((b.Left, b.Top, b.Right, b.Bottom), (a.Left, a.Top, a.Right, a.Bottom));
        Assert.Equal(10, a.Bottom - a.Top);
    }

    private static int IndexOf(byte[] data, byte[] pattern)
    {
        for (int i = 0; i + pattern.Length <= data.Length; i++)
        {
            if (data.AsSpan(i, pattern.Length).SequenceEqual(pattern))
            {
                return i;
            }
        }

        throw new InvalidOperationException("pattern not found");
    }

    [Theory]
    [InlineData("LineShadowDrop", ShadowRecord.ShadowType.Drop)]
    [InlineData("LineShadowBlock", ShadowRecord.ShadowType.Block)]
    [InlineData("ConnectorShadowFrame", ShadowRecord.ShadowType.RaisedFrame)]
    public void ArrowheadsLineShadow_IsKeptThroughTheProgramsSave(string name, ShadowRecord.ShadowType expected)
    {
        // Added by edit (no menu sets a line's shadow): 3 down and 2 right, drawn under the arrowhead too.
        var shadow = Assert.Single(Records($"Arrow/{name}").OfType<ShadowRecord>(), x => x.Id == OrganizationChartRecordId.LineShadow
            && x.Type != ShadowRecord.ShadowType.None);
        Assert.Equal((expected, (short)3, (short)2), (shadow.Type, shadow.OffsetY, shadow.OffsetX));
    }

    [Theory]
    [InlineData("Rounded", BorderRecord.BoxShape.Rounded)]
    [InlineData("RoundedBorder10", BorderRecord.BoxShape.Rounded)]
    [InlineData("Octagon", BorderRecord.BoxShape.Octagon)]
    [InlineData("OctagonShadow3", BorderRecord.BoxShape.Octagon)]
    public void BoxShape_IsKeptThroughTheProgramsMenusAndSave(string name, BorderRecord.BoxShape expected)
    {
        // Set by edit (no menu makes it), then kept by the Border Style and Shadow menus and the save.
        var borders = Records($"Shape/{name}").OfType<BorderRecord>().Where(x => x.Id == OrganizationChartRecordId.Border);
        Assert.NotEmpty(borders);
        Assert.All(borders, x => Assert.Equal(expected, x.Shape));
    }

    [Theory]
    [InlineData("Solid", LineStyle.Solid)]
    [InlineData("Dotted", LineStyle.Dotted)]
    [InlineData("Dashed", LineStyle.Dashed)]
    public void BorderLineStyleMenu_IsStored(string name, LineStyle expected)
    {
        var borders = Records($"Border/BorderLine{name}").OfType<BorderRecord>().Where(x => x.Id == OrganizationChartRecordId.Border);
        Assert.All(borders, x => Assert.Equal(expected, x.LineStyle));
    }

    [Theory]
    [InlineData(1, ShadowRecord.ShadowType.None, 0, 0)]
    [InlineData(2, ShadowRecord.ShadowType.Drop, 4, -4)]
    [InlineData(3, ShadowRecord.ShadowType.Block, 4, -4)]
    [InlineData(4, ShadowRecord.ShadowType.Tapered, 4, 4)]
    [InlineData(5, ShadowRecord.ShadowType.Flared, 4, 4)]
    [InlineData(6, ShadowRecord.ShadowType.Drop, 4, 4)]
    [InlineData(7, ShadowRecord.ShadowType.Block, 4, 4)]
    [InlineData(8, ShadowRecord.ShadowType.Tapered, -4, 4)]
    public void ShadowMenu_IsStored(int menuItem, ShadowRecord.ShadowType type, short offsetY, short offsetX)
    {
        var shadow = Records($"Shadow/Shadow{menuItem}").OfType<ShadowRecord>().First(x => x.Id == OrganizationChartRecordId.Shadow);
        Assert.Equal((type, offsetY, offsetX), (shadow.Type, shadow.OffsetY, shadow.OffsetX));
    }

    [Theory]
    [InlineData("Hairline", 1)]
    [InlineData("1pt", 2)]
    [InlineData("2pt", 4)]
    [InlineData("3pt", 6)]
    [InlineData("4pt", 8)]
    [InlineData("5pt", 10)]
    [InlineData("6pt", 12)]
    public void LineThicknessMenu_IsStoredInHalfPoints(string name, int thickness)
    {
        Assert.Equal(thickness, Records($"Lines/Thickness{name}").OfType<LineRecord>().First().Thickness);
    }

    [Theory]
    [InlineData("Dotted", LineStyle.Dotted)]
    [InlineData("Dashed", LineStyle.Dashed)]
    public void LineStyleMenu_IsStoredForEachSegment(string name, LineStyle expected)
    {
        // The canvas default stays solid; each segment of the selected lines gets its own record.
        var lines = Records($"Lines/Style{name}").OfType<LineRecord>().ToList();
        Assert.Equal(LineStyle.Solid, lines[0].Style);
        Assert.All(lines.Skip(1), x => Assert.Equal(expected, x.Style));
        Assert.Equal(10, lines.Count - 1);
    }

    [Theory]
    [InlineData("Actual", 0)]
    [InlineData("Half", 500)]
    [InlineData("Double", 2000)]
    public void ViewMenu_StoresTheMagnification(string name, short magnification)
    {
        Assert.Equal(magnification, Records($"View/{name}").OfType<GlobalInfoRecord>().Single().Magnification);
    }

    [Fact]
    public void SizeToWindow_IsANegativeMagnification()
    {
        Assert.True(Records("View/SizeToWindow").OfType<GlobalInfoRecord>().Single().Magnification < 0);
    }

    [Theory]
    [InlineData(2, 0)]
    [InlineData(22, 5)]
    [InlineData(23, 2)]
    [InlineData(25, 3)]
    [InlineData(26, 6)]
    [InlineData(28, 25)]
    [InlineData(5, 4)]
    public void StylesMenu_StoresTheFileStyleCode(int menuItem, int code)
    {
        var records = Records($"Style/Style{menuItem}");
        Assert.All(records.OfType<GroupLayoutRecord>(), x => Assert.Equal(code, x.Style));
        Assert.Equal(code, records.OfType<StartGroupStyleRecord>().Single().Style);
    }

    [Fact]
    public void CoManagerStyle_IsTheDefaultGroupStyle()
    {
        var records = Records("Style/Style40");
        Assert.Equal(GlobalInfoRecord.GlobalGroupsStyle.CoManager, records.OfType<GlobalInfoRecord>().Single().GroupsStyle);
    }

    [Theory]
    [InlineData(6)]
    [InlineData(10)]
    [InlineData(72)]
    public void FontSize_IsAFontSizeProperty(int size)
    {
        Assert.Contains(Records($"Font/Size{size}").OfType<TextStyleRecord>(),
            x => x.Property == TextStyleRecord.TextStyleProperty.FontSize && x.Value == size);
    }

    [Theory]
    [InlineData("Bold", TextStyleRecord.FontStyleFlags.Bold)]
    [InlineData("Italic", TextStyleRecord.FontStyleFlags.Italic)]
    [InlineData("BoldItalic", TextStyleRecord.FontStyleFlags.Bold | TextStyleRecord.FontStyleFlags.Italic)]
    public void FontStyle_IsAFontStyleProperty(string name, TextStyleRecord.FontStyleFlags flags)
    {
        Assert.Contains(Records($"Font/Style{name}").OfType<TextStyleRecord>(),
            x => x.Property == TextStyleRecord.TextStyleProperty.FontStyle && x.Value == (uint)flags);
    }

    [Fact]
    public void NewFontFace_IsAddedToTheFontTable()
    {
        var names = Records("Font/FaceWingdings").OfType<FontNameRecord>().Select(x => x.Value).ToList();
        Assert.Equal(new[] { "Arial", "Wingdings" }, names);
    }

    [Theory]
    [InlineData("AlignLeft", TextStyleRecord.TextAlignment.Left)]
    [InlineData("AlignCenter", TextStyleRecord.TextAlignment.Center)]
    [InlineData("AlignRight", TextStyleRecord.TextAlignment.Right)]
    public void TextAlignment_IsAnAlignmentProperty(string name, TextStyleRecord.TextAlignment alignment)
    {
        Assert.Contains(Records($"Text/{name}").OfType<TextStyleRecord>(),
            x => x.Property == TextStyleRecord.TextStyleProperty.Alignment && x.Value == (uint)alignment);
    }

    [Fact]
    public void Assistant_IsAnAssistantBoxEndedBySilentPosition()
    {
        var types = Records("Structure/Assistant").OfType<BoxRecord>().Select(x => x.Type).ToList();
        Assert.Equal(new[] { BoxRecord.BoxType.Normal, BoxRecord.BoxType.Assistant, BoxRecord.BoxType.SilentPosition }, types);
    }

    [Fact]
    public void Assistant_HasNoGapAboveItsJoiningLine()
    {
        // The program writes an assistant's and a silent position's own 0x0054 with offset 10 at 0, which is what
        // puts assistants 24 below their parent (docs/rendering/assistants-and-co-managers.md).
        var layouts = Records("Structure/Assistant").OfType<BoxLayoutRecord>().ToList();
        Assert.Equal(new ushort[] { 22, 0, 0 }, layouts.Select(l => l.ParentToLineGap));
    }

    [Fact]
    public void SilentPosition_InAnOrdinaryGroup_IsKeptWithItsFlag()
    {
        // The program keeps OrgPlus 4's silent positions in an ordinary group, and the group's flag that allows them
        // (docs/format/records/0x0041-group.md).
        var records = Records("Structure/SilentPosition");
        var group = Assert.Single(records.OfType<GroupRecord>(), x => x.AllowsSilentPositionAnywhere);
        Assert.Equal(0, group.AssistantCount);
        var types = records.OfType<BoxRecord>().Select(x => x.Type).ToList();
        Assert.Equal(BoxRecord.BoxType.SilentPosition, types[2]);
    }

    [Fact]
    public void SilentPosition_StandsOnTheLineAndItsGroupsHangBelowTheRow()
    {
        // It stands in the row, its groups hanging from the lowest box's outline, and a column below it leaves its line
        // (docs/rendering/rows.md#silent-positions).
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Structure", "SilentPosition.opx"))));
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        int silent = Array.FindIndex(chart.Boxes, b => b.Type == BoxRecord.BoxType.SilentPosition);
        int below = chart.Groups[chart.Boxes[silent].ChildGroups[0]].Boxes[0];
        int beside = chart.Groups[chart.Boxes[silent].Group].Boxes[0];
        // As the program prints it: the joining line at 160, the box beside from 161, the box below from 258, and the
        // silent position's line 50 right of the box before it and 49 left of the one after.
        Assert.Equal(160, layout.Boxes[silent].Top);
        Assert.Equal(97, layout.Boxes[below].Top - layout.Boxes[beside].Top);
        int Centre(int b) => (layout.Boxes[b].Left + layout.Boxes[b].Right) / 2;
        Assert.Equal(new[] { 50, 49 }, new[] { Centre(silent) - Centre(beside), Centre(chart.Groups[chart.Boxes[silent].Group].Boxes[2]) - Centre(silent) });
    }

    [Fact]
    public void TextImport_TitlePlaceholder_IsntPrinted()
    {
        // A text import titles the chart "Chart Title", the placeholder the program doesn't print; its line still takes
        // its room, so the chart's top box starts at 86 (docs/rendering/drawing.md#the-title).
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "TextImport", "Tab.opx"))));
        Assert.Equal("Chart Title", chart.TitleParts.Single(p => p.Index == 1).Text);
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        Assert.DoesNotContain(layout.Texts, t => t.Text == "Chart Title");
        Assert.Equal(86, layout.Boxes.Min(b => b.OutlineTop));
    }

    [Fact]
    public void Org_LostBranch_HiddenBox_IsntDrawn()
    {
        // The import leaves Q hidden: it keeps its place but isn't drawn, and the line down to Z starts at its border's
        // outside, a unit below its outline (docs/rendering/drawing.md#hidden-boxes).
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Org", "LostBranch.opx"))));
        int q = Array.FindIndex(chart.Boxes, b => b.Record.IsHidden);
        Assert.Equal("Q", chart.Boxes[q].Fields[0].Text);
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        Assert.Equal(772, layout.Boxes[q].OutlineBottom);
        Assert.DoesNotContain(layout.Texts, t => t.Text == "Q");
        Assert.DoesNotContain(ChartDrawing.Draw(chart, layout).Primitives, p => p.Box == q);
        Assert.Contains(layout.Lines, l => l.X1 == 644 && l.Y1 == 773 && l.Y2 == 818);
    }

    /// <summary>A text's place in a laid-out sample, as x,y.</summary>
    private static (int X, int Y) TextAt(ChartLayout layout, string text)
    {
        var t = layout.Texts.First(t => t.Text == text);
        return (t.X, t.Y);
    }

    [Fact]
    public void LoneCoManager_IsLaidOutAsAnOrdinaryBox()
    {
        // docs/rendering/assistants-and-co-managers.md#a-lone-co-manager: no second joining line; the stem from 1 below
        // its outline (234) to the row's joining line at 257.
        var (chart, layout) = Laid("Structure", "LoneCoManager");
        Assert.False(chart.Groups.Any(g => g.IsCoManager));
        Assert.True(HasLine(layout, 612, 235, 612, 257));
        Assert.Equal((556, 314), TextAt(layout, "B3"));
    }

    /// <summary>Every group layout record in a file, sections included.</summary>
    private static IEnumerable<GroupLayoutRecord> GroupLayouts(IReadOnlyList<OrganizationChartRecord> records)
    {
        foreach (var record in records)
        {
            if (record is GroupLayoutRecord layout)
            {
                yield return layout;
            }
            else if (record is OrganizationChartSubstream section)
            {
                foreach (var inner in GroupLayouts(section.Records))
                {
                    yield return inner;
                }
            }
        }
    }

    [Theory]
    [InlineData("ChainBelowCoManager", 25, 24)]
    [InlineData("EnclosedStackBelowAssistants", 6, 19)]
    [InlineData("ChainBesideColumn", 32, 24)]
    public void TheProgramSavesTheStyleItLaysOut_AndTheirOwnStyleIsLaidOutSo(string name, int saved, int own)
    {
        // docs/format/layout-styles.md#styles-the-program-changes-as-it-lays-out: the recipe gave the group style `own`;
        // the program laid it out and saved it as `saved`. Given `own` back, the C# layout draws the same picture.
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Style", name + ".opx"));
        var file = new OrganizationChart(bytes);
        var changed = GroupLayouts(file.Records).Where(l => l.Style == saved || l.AssistantStyle == saved).ToList();
        Assert.NotEmpty(changed);
        foreach (var layout in changed)
        {
            layout.Style = layout.Style == saved ? (ushort)own : layout.Style;
            layout.AssistantStyle = layout.AssistantStyle == saved ? (ushort)own : layout.AssistantStyle;
        }

        var chart = Chart.From(file);
        Assert.Contains(chart.Groups, g => g.Style == own && g.LaidOutStyle == saved);
        var original = ChartDrawing.Draw(Chart.From(new OrganizationChart(bytes)), ChartLayout.Compute(Chart.From(new OrganizationChart(bytes)), FontCatalog.Mac()));
        var drawn = ChartDrawing.Draw(chart, ChartLayout.Compute(chart, FontCatalog.Mac()));
        Assert.Equal(original.Primitives.Select(p => (p.Kind, p.X1, p.Y1, p.X2, p.Y2)), drawn.Primitives.Select(p => (p.Kind, p.X1, p.Y1, p.X2, p.Y2)));
    }

    [Fact]
    public void ChainBesideColumn_GoesAwayFromTheLine()
    {
        // docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32: right of B2 (531), whose column's
        // line is on its left.
        var (_, layout) = Laid("Style", "ChainBesideColumn");
        Assert.Equal((608, 217), TextAt(layout, "B4"));
        Assert.Equal((685, 217), TextAt(layout, "B5"));
    }

    [Fact]
    public void ChainTallAssistant_LinksAtTheHighestMiddleAndHangsTheRowBelowTheAssistant()
    {
        // docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32: the link at the manager's middle,
        // 111; the row below at 249, below the assistant's bottom 203; its line from 1 below the manager, 138.
        var (_, layout) = Laid("Style", "ChainTallAssistant");
        Assert.True(HasLine(layout, 600, 111, 623, 111));
        Assert.True(HasLine(layout, 742, 138, 742, 249));
        Assert.Equal((724, 283), TextAt(layout, "B4"));
    }

    [Fact]
    public void ChainBesideStack_StandsTheBordersWidthLower()
    {
        // docs/rendering/assistants-and-co-managers.md#chains-styles-24-26-and-32: the assistant 2 below the stacked
        // manager's top, the link to its rectangle at 624, the line below from its rectangle's bottom, 217.
        var (_, layout) = Laid("Style", "ChainBesideStack");
        Assert.Equal((557, 219), TextAt(layout, "B3"));
        Assert.True(HasLine(layout, 601, 200, 624, 200));
        Assert.True(HasLine(layout, 649, 217, 649, 282));
    }

    [Fact]
    public void HungColumnBelowAssistants_LinesUpWithTheManager()
    {
        // docs/rendering/columns.md#styles-12-and-22: the box's left at the manager's, 610; its stem unclipped.
        var (_, layout) = Laid("Style", "HungColumnBelowAssistants");
        Assert.Equal(610, layout.Boxes.Where(b => b.Top > 250).Single().OutlineLeft);
        Assert.Contains(layout.Lines, l => (l.X1, l.Y1, l.X2, l.Y2) == (636, 186, 636, 235) && l.Part == ConnectingLinePart.Column);
    }

    [Fact]
    public void HungColumnClearanceBorder14_CountsTheRowsOutline()
    {
        // docs/rendering/columns.md#styles-12-and-22: with border 14 the line stands 26 from the row box at 549.
        var (_, layout) = Laid("Style", "HungColumnClearanceBorder14");
        Assert.True(HasLine(layout, 523, 226, 523, 414));
    }

    [Fact]
    public void SplitRowsAcrossTrunk_ClearsTheLeftSideByTheGapMore()
    {
        // docs/rendering/columns.md#trunks-styles-8-and-15: B7 46 right of B6, which is under the second box.
        var (_, layout) = Laid("Style", "SplitRowsAcrossTrunk");
        Assert.Equal(TextAt(layout, "B6").X + 53 + 46, TextAt(layout, "B7").X);
    }

    /// <summary>A Layout/HiddenBox sample's drawn lines, each as "x1,y1,x2,y2 width clip", both ways round.</summary>
    private static HashSet<string> HiddenBoxLines(string name)
    {
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Layout", name + ".opx"))));
        var drawing = ChartDrawing.Draw(chart, ChartLayout.Compute(chart, FontCatalog.Mac()));
        var lines = new HashSet<string>();
        foreach (var p in drawing.Primitives.Where(p => p.Kind == PrimitiveKind.Line))
        {
            string clip = p.Clip is { } c ? $" {c.Left},{c.Top},{c.Right},{c.Bottom}" : "";
            lines.Add($"{p.X1},{p.Y1},{p.X2},{p.Y2} {p.Width}{clip}");
            lines.Add($"{p.X2},{p.Y2},{p.X1},{p.Y1} {p.Width}{clip}");
        }

        return lines;
    }

    [Theory]
    [InlineData("HiddenBoxColumn", "574,275,623,275 2", "623,276,623,347 2 523,276,723,347")]
    [InlineData("HiddenBoxFours", "505,208,527,208 2", "554,209,554,280 2 454,209,654,280")]
    [InlineData("HiddenBoxStack", "545,183,545,232 2", "612,233,612,375 0")]
    [InlineData("HiddenBoxTrunk", "719,160,719,235 2", "543,160,543,235 2 443,60,643,235")]
    [InlineData("HiddenBoxChain", "542,111,565,111 2 542,11,565,211", "565,111,642,111 2 565,11,642,211")]
    [InlineData("HiddenBoxEncloser", "567,172,567,251 2 467,72,667,251", "541,259,594,259 1")]
    public void HiddenBox_LinesRunPastIt(string name, string first, string second)
    {
        // docs/rendering/drawing.md#hidden-boxes: a column's branch runs on, unclipped, to the hidden box's centre and the
        // line below starts at its middle rounded up; in the last row of fours it stops at the border's outside,
        // unclipped; a stack's frame is cut round the hidden box, a line of pen 0 down the cut; a trunk's drop through
        // it is unclipped right of the trunk, clipped left; a chain's link from the manager runs through it; a hidden
        // encloser keeps its hairline, the drop ending its border's whole width above it.
        var lines = HiddenBoxLines(name);
        Assert.Contains(first, lines);
        Assert.Contains(second, lines);
    }

    [Fact]
    public void HiddenBox_InAStack_CutsItsFrame()
    {
        // The frame 545 to 679 in two pieces, 183 to 232 and 376 to 553, not one (docs/rendering/drawing.md#hidden-boxes).
        var lines = HiddenBoxLines("HiddenBoxStack");
        Assert.Contains("679,232,545,232 2", lines);
        Assert.Contains("545,376,679,376 2", lines);
        Assert.DoesNotContain("545,553,545,183 2", lines);
    }

    [Fact]
    public void Org_EmptyAssistant_LineBelowTheAssistantsSilentPosition_IsUnclipped()
    {
        // A text list below the silent position after the assistants carries its line on unclipped
        // (docs/rendering/assistants-and-co-managers.md#the-silent-position-and-what-hangs-from-it).
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Org", "EmptyAssistant.opx"))));
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        var line = layout.Lines.Single(l => l.X1 == 612 && l.X2 == 612 && l.Y1 == 853);
        Assert.Equal((941, ConnectingLinePart.Column), (line.Y2, line.Part));
    }

    [Fact]
    public void SilentPosition_InAColumn_TakesARowOfItsOwn()
    {
        // Between two boxes of a column it takes a row with no height, offset 16 below the box above's outline, and the
        // next box stands offset 16 below what hangs from it (docs/rendering/rows.md#in-a-column).
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Structure", "SilentPositionInColumn.opx"))));
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        int silent = Array.FindIndex(chart.Boxes, b => b.Type == BoxRecord.BoxType.SilentPosition);
        var column = chart.Groups[chart.Boxes[silent].Group].Boxes;
        int below = chart.Groups[chart.Boxes[silent].ChildGroups[0]].Boxes[0];
        // As the program prints it: the box above's outline ends at 309, the silent position's branch is at 324, the box
        // below it ends at 420 and the next box's outline starts at 436.
        Assert.Equal(new[] { 309, 324, 420, 436 }, new[] { layout.Boxes[column[0]].OutlineBottom, layout.Boxes[silent].Top,
            layout.Boxes[below].OutlineBottom, layout.Boxes[column[2]].OutlineTop });
    }

    [Fact]
    public void SilentPositions_BesideColumns_ArePackedBoxByBox()
    {
        // The first silent position's column is packed box by box, so the second's line stands 23 from the column below
        // its middle box, which is beside the second's box rather than its line (docs/rendering/rows.md#silent-positions).
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Structure", "SilentPositionsBesideColumns.opx"))));
        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        var silents = Enumerable.Range(0, chart.Boxes.Length).Where(b => chart.Boxes[b].Type == BoxRecord.BoxType.SilentPosition).ToList();
        IEnumerable<int> Subtree(int b) => chart.Boxes[b].ChildGroups.SelectMany(g => chart.Groups[g].Boxes).SelectMany(c => Subtree(c).Prepend(c));
        Assert.Equal(23, layout.Boxes[silents[1]].Left - Subtree(silents[0]).Max(b => layout.Boxes[b].OutlineRight));
    }

    [Fact]
    public void GroupSpacing_IsItsLastBoxRecord()
    {
        // Each box's 0x0054 sets its group's spacing, so the last one's is the group's
        // (docs/format/records/0x0054-box-layout.md#a-boxs-record-sets-its-groups-spacing).
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Layout", "GroupSpacingLastBox.opx"))));
        var group = chart.Groups[chart.Boxes[1].Group];
        Assert.Equal(new ushort[] { 5, 30 }, new[] { group.Spacing!.ParentToLineGap, group.Spacing.LineToBoxGap });
        Assert.Null(chart.Groups[chart.RootGroup].Spacing);
    }

    [Fact]
    public void CoManagers_AreACoManagerGroup()
    {
        var records = Records("Structure/CoManagers");
        Assert.Contains(records.OfType<GroupRecord>(), x => x.IsCoManager);
        Assert.Contains(records.OfType<BoxRecord>(), x => x.Type == BoxRecord.BoxType.CoManager);
    }

    [Fact]
    public void ThreeSubordinates_ShareOneGroup()
    {
        var groups = Records("Structure/ThreeSubordinates").OfType<GroupRecord>().ToList();
        Assert.Equal(new[] { 1, 3 }, groups.Select(x => (int)x.Count));
        Assert.Equal(-1, groups[0].ParentGroupId);
    }

    [Theory]
    [InlineData("LineStart", new[] { ArrowRecord.ArrowEnd.Start })]
    [InlineData("LineEnd", new[] { ArrowRecord.ArrowEnd.End })]
    [InlineData("LineBoth", new[] { ArrowRecord.ArrowEnd.Start, ArrowRecord.ArrowEnd.End })]
    [InlineData("ConnectorStart", new[] { ArrowRecord.ArrowEnd.Start })]
    [InlineData("ConnectorEnd", new[] { ArrowRecord.ArrowEnd.End })]
    [InlineData("ConnectorBoth", new[] { ArrowRecord.ArrowEnd.Start, ArrowRecord.ArrowEnd.End })]
    public void Arrowheads_AreKeptOnSave(string name, ArrowRecord.ArrowEnd[] ends)
    {
        var arrows = Records($"Arrow/{name}").OfType<ArrowRecord>().ToList();
        Assert.Equal(ends, arrows.Select(x => x.End));
        Assert.All(arrows, x => Assert.Equal(14, x.Size));
    }

    [Fact]
    public void Palette_ReplacesTheColourDialogsSwatches()
    {
        var records = Records("Palette/FirstSwatch");
        var palette = records.OfType<ColorPaletteRecord>().Single();
        Assert.Equal(16, palette.Colors.Count);

        // Its first entry is what the dialog's first swatch gave the box.
        var fill = records.OfType<BoxRecord>().Single().FillColor;
        Assert.Equal(Argb(palette.Colors[0]), Argb(fill));
        Assert.Equal(Argb(Color.FromArgb(0x12, 0x56, 0x34)), Argb(fill));
    }

    [Theory]
    [InlineData("Paste1Bit", 1, 64, 32, 1)]
    [InlineData("Paste4Bit", 4, 64, 32, 1)]
    [InlineData("Paste8Bit", 8, 64, 32, 1)]
    [InlineData("Paste24Bit", 24, 64, 32, 1)]
    [InlineData("PasteLarge", 24, 400, 100, 2)]
    [InlineData("PasteScaled", 8, 1000, 800, 13)]
    public void PastedBitmap_IsAPackedBitmapInChunks(string name, int bitsPerPixel, int width, int height, int chunks)
    {
        var records = Records($"Picture/{name}");
        var data = records.OfType<PictureDataRecord>().ToList();
        Assert.Equal(chunks, data.Count);
        Assert.Equal(chunks, data[0].ChunkCount);
        Assert.All(data, x => Assert.Equal(PictureDataRecord.PictureKind.PackedBitmap, x.Kind));
        Assert.All(data.Skip(1), x => Assert.Equal(0, x.ChunkCount));
        Assert.All(data.Take(chunks - 1), x => Assert.Equal(65000, x.Data.Length));

        byte[] dib = PictureDataRecord.Combine(data);
        Assert.Equal(40, BitConverter.ToInt32(dib, 0));
        Assert.Equal((width, height, bitsPerPixel), (BitConverter.ToInt32(dib, 4), BitConverter.ToInt32(dib, 8), (int)BitConverter.ToUInt16(dib, 14)));

        int colours = bitsPerPixel == 24 ? 0 : 1 << bitsPerPixel;
        int rowSize = (width * bitsPerPixel + 31) / 32 * 4;
        Assert.Equal(40 + colours * 4 + rowSize * height, dib.Length);
    }

    [Theory]
    [InlineData("PasteBitmap1", 1, 64, 32, 1, 32)]
    [InlineData("PasteBitmap8", 8, 64, 32, 1, 32)]
    [InlineData("PasteBitmap24", 24, 64, 32, 1, 32)]
    [InlineData("PasteBitmapLarge", 24, 400, 100, 6, 17)]
    public void PastedDeviceBitmap_IsABitmapWithAPalette(string name, int bitsPerPixel, int width, int height, int chunks, int rowsPerChunk)
    {
        // docs/format/records/0x0081-0x0082-bitmap.md: a CF_BITMAP paste is a type 6 shape with 0x0081 and 0x0082
        var records = Records($"Picture/{name}");
        Assert.Equal(ShapeRecord.ShapeType.BitmapPicture, records.OfType<ShapeRecord>().Single().Type);
        Assert.Empty(records.OfType<PictureDataRecord>());

        var header = records.OfType<BitmapHeaderRecord>().Single();
        var data = records.OfType<BitmapDataRecord>().ToList();
        int colours = bitsPerPixel == 24 ? 0 : 1 << bitsPerPixel;
        int rowSize = (width * bitsPerPixel + 31) / 32 * 4;
        Assert.Equal((chunks, height, width, rowsPerChunk, colours), (data.Count, header.PixelHeight, header.PixelWidth, header.RowsPerChunk, header.ColorCount));
        Assert.Equal((uint)(rowSize * height), header.PixelDataSize);
        Assert.Equal(43 + 4 * colours, header.BitmapStart.Length);
        Assert.Equal(colours, header.Palette.Count);

        // the chunks run from the top: rows still to come falls, and only the last is short
        Assert.Equal(Enumerable.Range(1, chunks).Select(k => Math.Max(0, height - rowsPerChunk * k)), data.Select(x => (int)x.RowsRemaining));
        Assert.Equal(height, data.Sum(x => x.RowCount));
        Assert.All(data, x => Assert.Equal(rowsPerChunk * rowSize, x.Data.Length));

        byte[] dib = BitmapDataRecord.Combine(header, data);
        Assert.Equal((width, height, bitsPerPixel), (BitConverter.ToInt32(dib, 4), BitConverter.ToInt32(dib, 8), (int)BitConverter.ToUInt16(dib, 14)));
        Assert.Equal(40 + colours * 4 + rowSize * height, dib.Length);
    }

    [Fact]
    public void PastedDeviceBitmap_CombinesBottomRowFirst()
    {
        // PasteBitmapLarge has red, green and blue stripes across, the red one at the bottom.
        var records = Records("Picture/PasteBitmapLarge");
        byte[] dib = BitmapDataRecord.Combine(records.OfType<BitmapHeaderRecord>().Single(), records.OfType<BitmapDataRecord>());
        int rowSize = 400 * 3;
        byte[] Pixel(int row) => dib.Skip(40 + row * rowSize).Take(3).ToArray();
        Assert.Equal(new byte[] { 0, 0, 0xFF }, Pixel(0)); // blue, green, red: red
        Assert.Equal(new byte[] { 0, 0xFF, 0 }, Pixel(50));
        Assert.Equal(new byte[] { 0xFF, 0, 0 }, Pixel(99));
    }

    [Theory]
    [InlineData("BoxMetafile", 72, 144, 72, 200, 100)]
    [InlineData("BoxMetafileUnsized", 72, 50, 50, 100, 100)] // extents of 0 or less give 50
    [InlineData("BoxMetafileLarge", 56044, 144, 72, 200, 100)]
    public void PastedMetafile_IsOneChunkOfKindMetafile(string name, int length, int width, int height, int shownWidth, int shownHeight)
    {
        // docs/format/pictures.md#pasting-over-a-picture-in-a-box: a metafile pasted over a picture in a box
        var records = Records($"Picture/{name}");
        var chunk = records.OfType<PictureDataRecord>().Single();
        Assert.Equal(PictureDataRecord.PictureKind.Metafile, chunk.Kind);
        Assert.Equal(1, chunk.ChunkCount);
        Assert.Equal(((short)0, (short)0, (short)width, (short)height), chunk.Bounds);
        Assert.Equal(length, chunk.Data.Length);

        // a METAHEADER: type 1 (in memory), 9 words long, version 0x300, then the file's size in words
        byte[] data = PictureDataRecord.Combine([chunk]);
        Assert.Equal((1, 9, 0x300), (BitConverter.ToUInt16(data, 0), BitConverter.ToUInt16(data, 2), BitConverter.ToUInt16(data, 4)));
        Assert.Equal((uint)(length / 2), BitConverter.ToUInt32(data, 6));
        Assert.Empty(records.OfType<BitmapHeaderRecord>());

        // the box's picture is shown fitted inside the old one's 200 x 100, keeping the metafile's proportions
        var size = records.OfType<PictureSizeRecord>().Last();
        Assert.Equal((shownWidth, shownHeight), ((int)size.Width, (int)size.Height));
        Assert.Equal((size.Width, size.Height), (size.Width2, size.Height2));
    }

    [Theory]
    [InlineData("Paste24Bit", 64, 32)]
    [InlineData("PasteLarge", 400, 100)]
    [InlineData("PasteScaled", 720, 576)] // 1000 x 800, scaled down to fit 5 x 4 inches
    public void PastedPicture_IsSizedOneViewUnitPerPixel(string name, int width, int height)
    {
        var records = Records($"Picture/{name}");
        var size = records.OfType<PictureSizeRecord>().Single();
        Assert.Equal((width + 20, height + 20), ((int)size.Width, (int)size.Height));
        Assert.Equal((size.Width, size.Height), (size.Width2, size.Height2));
        Assert.Equal((size.Width, size.Height), (size.Width3, size.Height3));
        Assert.Equal((0u, 0u), (size.CropX, size.CropY));
        Assert.True(size.ScaleToFitArea);
        Assert.False(size.AllowDistortion);

        var shape = records.OfType<ShapeRecord>().Single();
        Assert.Equal((width + 8, height + 8), ((int)(shape.Right - shape.Left), (int)(shape.Bottom - shape.Top)));
    }

    [Fact]
    public void GeneratedSample_HasTheProgramsHeaderAndSettings()
    {
        var records = Records("Structure/Subordinate");
        Assert.Equal(4, records.OfType<GlobalInfoRecord>().Single().Version);
        Assert.False(records.OfType<RecalculationRecord>().Single().Automatic);

        var fit = records.OfType<FitToPagesRecord>().Single();
        Assert.Equal((false, 1, 1), (fit.Enabled, (int)fit.PagesAcross, (int)fit.PagesDown));

        var devMode = records.OfType<DevModeRecord>().Single();
        Assert.Equal((0x0400, 148), ((int)devMode.SpecVersion, (int)devMode.StructureSize));
        Assert.Equal(148 + devMode.DriverExtraSize, devMode.RecordSize);

        Assert.Single(records.OfType<CopyrightRecord>());
    }

    /// <summary>A box's first group's boxes, by the chart's structure.</summary>
    private static List<int> Below(Chart chart, int box, int index = 0) => chart.Groups[chart.Boxes[box].ChildGroups[index]].Boxes;

    private static int Root(Chart chart) => chart.Groups[chart.RootGroup].Boxes[0];

    private static GroupFrame FrameOf(ChartLayout layout, int group) => layout.Frames.Single(f => f.Group == group);

    [Fact]
    public void ColumnLine_CountsItsParentsBorderTowardABoxOnItsLeft()
    {
        // docs/rendering/columns.md#how-far-a-line-reaches: under a border of outer width 8 the second box's line counts
        // ⌊o/2⌋ − 1 = 3 further right toward the first box's column box, which stands 24 + 4 = 28 from it.
        var (chart, layout) = Laid("Style", "LineBesideRowBoxBorder14");
        var row = Below(chart, Root(chart));
        int line = StemX(chart, layout, chart.Boxes[row[1]].ChildGroups[0]);
        Assert.Equal(28, line - layout.Boxes[Below(chart, row[0])[0]].OutlineRight);
    }

    [Fact]
    public void HairlineStackUnderAPairsBox_CountsAsABoxDownThePage()
    {
        // docs/rendering/lists-and-stacks.md#down-the-page: the pairs' next row stands 15 below the stack's frame line,
        // as below a hairline box's rectangle.
        var (chart, layout) = Laid("Style", "HairlineStackOverPairsOfStack");
        var pairs = Below(chart, Root(chart));
        var frame = FrameOf(layout, chart.Boxes[pairs[0]].ChildGroups[0]);
        Assert.Equal(15, layout.Boxes[pairs[2]].OutlineTop - frame.Bottom);
    }

    [Fact]
    public void HairlineStackedBoxSettingTheRight_CountsAtItsReachBesideGroupsFurtherLeft()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: the frame's right line is on the box's right edge, and the
        // pairs' box, hanging left of it, a unit inside the frame's left line.
        var (chart, layout) = Laid("Style", "HairlineStackOverPairsLeft");
        int root = Root(chart);
        var frame = FrameOf(layout, chart.RootGroup);
        Assert.Equal((layout.Boxes[root].OutlineRight, layout.Boxes[Below(chart, root)[0]].OutlineLeft - 1), (frame.Right, frame.Left));
    }

    [Fact]
    public void HairlineFrameRoundAFrameInARow_KeepsItsNeighbour23Away()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: in a row, a hairline frame whose right is set by a frame inside
        // it counts a unit past its right line, as one round boxes does.
        var (chart, layout) = Laid("Style", "HairlineStacksNestedInRow");
        var row = Below(chart, Root(chart));
        var first = FrameOf(layout, chart.Boxes[row[0]].ChildGroups[0]);
        var second = FrameOf(layout, chart.Boxes[row[1]].ChildGroups[0]);
        Assert.Equal(23, second.Left - first.Right);
    }

    [Fact]
    public void HairlineFramesNestedThreeDeep_StandAUnitApart()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: each frame setting the right below a box it reaches past counts
        // at its line.
        var (_, layout) = Laid("Style", "HairlineStacksThreeDeep");
        var frames = layout.Frames.OrderBy(f => f.Right - f.Left).ToList();
        Assert.Equal(3, frames.Count);
        Assert.Equal(new[] { 0, 1, 2 }, frames.Select(f => frames[0].Left - f.Left));
        Assert.Equal(new[] { 0, 1, 2 }, frames.Select(f => f.Right - frames[0].Right));
    }

    [Fact]
    public void WhatHangsBelowATextListBox_StandsItsOwnBordersGapFromTheLine()
    {
        // docs/rendering/lists-and-stacks.md#place: under a border of outer width 8 the row's box stands 22 + 4 = 26 from
        // the list's line, rectangle to line.
        var (chart, layout) = Laid("Style", "TextListBoxOverRowBorder14");
        int list = chart.Boxes[Root(chart)].ChildGroups[0];
        int line = StemX(chart, layout, list);
        Assert.Equal(26, layout.Boxes[Below(chart, chart.Groups[list].Boxes[0])[0]].OutlineLeft - line);
    }

    [Fact]
    public void HairlineFrameRoundAnEvenWidthBelowATextListBox_ClearsTheLineFromItsLeftLine()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: the stack's frame is 52 wide, its outline a unit past its left
        // line, but its left line stands 22 from the list's line.
        var (chart, layout) = Laid("Style", "TextListBoxOverStackHairline");
        int list = chart.Boxes[Root(chart)].ChildGroups[0];
        var frame = FrameOf(layout, chart.Boxes[chart.Groups[list].Boxes[0]].ChildGroups[0]);
        Assert.Equal((52, 22), (frame.Right - frame.Left, frame.Left - StemX(chart, layout, list)));
    }

    [Fact]
    public void StackFrameBelowABox_CountsInTheOutlineAsABoxWould()
    {
        // docs/rendering/page.md#centred: the frame furthest right counts ⌊o/2⌋ − 1 = 3 beyond its reach in the outline
        // the chart is centred on, which puts the root at 567.
        var (chart, layout) = Laid("Style", "TextListBoxOverStackBorder14");
        Assert.Equal(567, layout.Boxes[Root(chart)].OutlineLeft);
    }

    [Fact]
    public void FrameRoundATextList_CountsWhatHangsBelowAtItsOutline()
    {
        // docs/rendering/lists-and-stacks.md#a-text-list-below: under a border of 8 the frame's right line is 5 outside
        // the row's box below the list's first box.
        var (chart, layout) = Laid("Style", "OrgPlus6OverTextListOverRowBorder14");
        int list = chart.Boxes[Root(chart)].ChildGroups[0];
        int below = Below(chart, chart.Groups[list].Boxes[0])[0];
        Assert.Equal(5, FrameOf(layout, chart.RootGroup).Right - layout.Boxes[below].OutlineRight);
    }

    [Fact]
    public void HairlineStackedBoxWiderThanItsRow_IsNarrowedTheSmallerHalfLeft()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: narrower by W = 1 in all, none of it on the left: the frame is
        // a unit outside the box on its left and a unit inside it on its right.
        var (chart, layout) = Laid("Style", "HairlineStackOverNarrowRow");
        var box = layout.Boxes[Root(chart)];
        var frame = FrameOf(layout, chart.RootGroup);
        Assert.Equal((1, -1), (box.OutlineLeft - frame.Left, frame.Right - box.OutlineRight));
    }

    [Fact]
    public void StackedBoxOverAColumnThroughARowOfOne_CountsAsOverAColumn()
    {
        // docs/rendering/lists-and-stacks.md#exceptions: the frame is ⌊W/2⌋ = 4 outside the column reaching past the box.
        var (chart, layout) = Laid("Style", "StackOverColumnThroughRowBorder14");
        var lowest = layout.Boxes.OrderBy(b => b.Bottom).Last();
        Assert.Equal(4, FrameOf(layout, chart.RootGroup).Right - lowest.OutlineRight);
    }

    // .ORG imports (docs/format/org.md): each Org/ sample keeps the .ORG file orgharness.orgfile built beside the chart
    // the program saved after importing it.

    private static OrgPlusChart Org(string name) =>
        new(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Org", name + ".org")));

    public static IEnumerable<object[]> OrgSamples()
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Generated", "manifest.json")));
        foreach (var entry in manifest.RootElement.EnumerateArray())
        {
            if (entry.TryGetProperty("org", out _))
            {
                yield return new object[] { entry.GetProperty("name").GetString()! };
            }
        }
    }

    [Theory]
    [MemberData(nameof(OrgSamples))]
    public void OrgSample_ReadsAsTheManifestBuiltIt(string name)
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Generated", "manifest.json")));
        var org = manifest.RootElement.EnumerateArray().Single(e => e.GetProperty("name").GetString() == name).GetProperty("org");
        var chart = Org(name.Substring("Org/".Length));
        Assert.Equal(org.GetProperty("version").GetString(), chart.Version);
        var items = org.GetProperty("items").EnumerateObject().ToDictionary(p => Convert.ToInt32(p.Name, 16), p => p.Value.GetString());
        for (int n = OrgPlusChart.FirstItem; n <= OrgPlusChart.LastItem; n++)
        {
            Assert.Equal(items.TryGetValue(n, out var value) ? value : "", chart.GetItem(n));
        }

        var records = org.GetProperty("records").EnumerateArray().ToList();
        Assert.Equal(records.Count, chart.Records.Count);
        for (int i = 0; i < records.Count; i++)
        {
            var fields = records[i].EnumerateObject().ToDictionary(p => int.Parse(p.Name), p => p.Value.GetString());
            for (int f = 1; f <= OrgPlusChart.FieldsPerRecord; f++)
            {
                Assert.Equal(fields.TryGetValue(f, out var value) ? value : "", chart.Records[i].GetField(f));
            }
        }
    }

    private static List<string> Texts(string name) =>
        Records(name).OfType<TextRecord>().Select(t => t.Value).Where(v => v.Length != 0).ToList();

    [Theory]
    [InlineData("Tree")]
    [InlineData("Version300")]
    [InlineData("Version499")]
    public void OrgImport_KeepsTheTreeAndTheTextOfTheFieldsShown(string name)
    {
        // docs/format/org.md#importing: items 7, 8, 9 and 0x12 show fields 0-3, which lines 0, 2, 4 and 6 fill, and the
        // program builds the tree from the manager ids.
        var org = Org(name);
        Assert.Equal(new[] { 0, 1, 1, 2, 2, 3 }, org.Records.Select(r => r.ManagerId));
        var texts = Texts("Org/" + name);
        foreach (var record in org.Records)
        {
            foreach (int line in new[] { 0, 2, 4, 6 })
            {
                string text = record.GetLine(line);
                if (text.Length != 0)
                {
                    Assert.Contains(text, texts);
                }
            }
        }

        var groups = Records("Org/" + name).OfType<GroupRecord>().ToList();
        Assert.Equal(new[] { 1, 2, 2, 1 }, groups.Select(g => (int)g.Count));
    }

    [Fact]
    public void OrgText_IsCodePage437()
    {
        Assert.Equal("Café Müller", Org("OemText").Records[0].GetLine(0));
        Assert.Contains("Café Müller", Texts("Org/OemText"));
        Assert.Contains("£5", Texts("Org/OemText"));
    }

    [Fact]
    public void OrgBoxKinds_BecomeHiddenBoxesAndAssistants()
    {
        // docs/format/org.md#importing: the importer makes the box hidden, and the conversion after it removes the box.
        Assert.Equal(OrgPlusBoxKind.Hidden, Org("HiddenBox").Records[1].Kind);
        Assert.Equal(2, Records("Org/HiddenBox").OfType<BoxRecord>().Count());
        Assert.DoesNotContain("Hidden", Texts("Org/HiddenBox"));
        Assert.Equal(OrgPlusBoxKind.Assistant, Org("Assistant").Records[1].Kind);
        Assert.Single(Records("Org/Assistant").OfType<BoxRecord>(), b => b.Type == BoxRecord.BoxType.Assistant);
    }

    [Fact]
    public void OrgLineStyles_GiveEachBoxsDrop()
    {
        // docs/format/org.md#records: field 6 = 0 saves the box's drop as a segment of style 0, no line; 1 leaves the
        // drop to the group's line, so it has no segment record; 2 saves it dotted. The drops are segments 1 to 3.
        var org = Org("LineStyles");
        Assert.Equal(new[] { OrgPlusLineStyle.None, OrgPlusLineStyle.None, OrgPlusLineStyle.Dotted, OrgPlusLineStyle.Solid },
            org.Records.Select(r => r.LineStyle));
        var drops = Records("Org/LineStyles").OfType<LineRecord>().Where(l => l.ItemIndex is >= 1 and <= 3)
            .ToDictionary(l => (int)l.ItemIndex, l => l.Style);
        Assert.Equal(new Dictionary<int, LineStyle> { [1] = LineStyle.None, [2] = LineStyle.Dotted }, drops);
    }

    [Fact]
    public void OrgBoxStyles_BecomeBordersAndShadows()
    {
        var org = Org("BoxStyles");
        Assert.All(org.Records.Skip(1), r => Assert.True(r.HasOwnBoxStyle));
        Assert.Equal(Enumerable.Range(2, 6).Select(n => (OrgPlusBoxStyle)n), org.Records.Skip(1).Select(r => r.BoxStyle));
        var records = Records("Org/BoxStyles");
        var borders = records.OfType<BorderRecord>().Where(b => b.Id == OrganizationChartRecordId.Border).ToList();
        Assert.Single(borders, b => b.LineStyle == LineStyle.Dashed);
        Assert.Equal(2, borders.Count(b => b.Style == BorderRecord.BorderStyle.Double1));
        Assert.Single(borders, b => b.Style == BorderRecord.BorderStyle.None);
        var shadows = records.OfType<ShadowRecord>().Select(s => s.Type).ToList();
        Assert.Contains(ShadowRecord.ShadowType.Block, shadows);
        Assert.Contains(ShadowRecord.ShadowType.Drop, shadows);
    }

    [Fact]
    public void OrgDefaultBoxStyle_IsEveryBoxsStyle()
    {
        Assert.Equal(OrgPlusBoxStyle.Dashed, Org("DefaultBoxStyle").DefaultBoxStyle);
        var borders = Records("Org/DefaultBoxStyle").OfType<BorderRecord>().Where(b => b.Id == OrganizationChartRecordId.Border).ToList();
        Assert.Equal(7, borders.Count);
        Assert.All(borders, b => Assert.Equal(LineStyle.Dashed, b.LineStyle));
    }

    [Fact]
    public void OrgFontStyles_StyleTheTitleField()
    {
        // docs/format/org.md#font-styles: 132 makes names bold, titles italic and other fields underlined; the conversion
        // after the import keeps the title's italic and drops the underline.
        var org = Org("FontStyles");
        Assert.Equal((TextStyleRecord.FontStyleFlags.Bold, TextStyleRecord.FontStyleFlags.Italic, TextStyleRecord.FontStyleFlags.Underline),
            (org.NameFontStyle, org.TitleFontStyle, org.OtherFontStyle));
        var records = Records("Org/FontStyles");
        int president = records.FindIndex(r => r is TextRecord { Value: "President" });
        var style = records.Skip(president + 1).TakeWhile(r => r is not TextRecord).OfType<TextStyleRecord>()
            .Single(s => s.Property == TextStyleRecord.TextStyleProperty.FontStyle);
        Assert.Equal((uint)TextStyleRecord.FontStyleFlags.Italic, style.Value);
    }

    [Fact]
    public void OrgTitle_IsOneTextOfThreeLines()
    {
        var org = Org("Title");
        Assert.Equal(new[] { "Company", "Organization", "1995" }, Enumerable.Range(0, 3).Select(org.GetTitleLine));
        Assert.Contains("Company\rOrganization\r1995", Texts("Org/Title"));
    }

    [Fact]
    public void OrgPrinterEdge_Is36()
    {
        Assert.True(Org("PrinterEdge").HasPrinterEdgeAllowance);
        Assert.Equal(36u, Records("Org/PrinterEdge").OfType<PageSetupRecord>().Single().PrinterEdgeAllowance);
        Assert.Equal(0u, Records("Org/Tree").OfType<PageSetupRecord>().Single().PrinterEdgeAllowance);
    }

    [Fact]
    public void OrgLowestLevelStyle_StylesTheTwoLowestLevels()
    {
        Assert.Equal(new[] { OrgPlusGroupStyle.Column, OrgPlusGroupStyle.TextList }, Org("LowestLevelStyle").LowestLevelStyles);
        // Groups: the root, the second level, then the third level's two.
        var styles = Records("Org/LowestLevelStyle").OfType<GroupLayoutRecord>().Select(g => (int)g.Style);
        Assert.Equal(new[] { 0, 2, 5, 5 }, styles);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 5)]
    [InlineData(3, 6)]
    [InlineData(4, 2)]
    [InlineData(5, 3)]
    [InlineData(6, 4)]
    public void OrgSubordinateStyle_StylesTheBoxsGroup(int code, int saved)
    {
        // docs/format/org.md#group-styles: the conversion after the import makes a staggered row (1) a plain row.
        var style = Org($"GroupStyle{code}").Records[1].SubordinateStyle;
        Assert.Equal((OrgPlusGroupStyle)code, style);
        Assert.Equal(code == 1 ? 1 : saved, OrgPlusCodes.ToGroupLayoutStyle(style!.Value));
        var styles = Records($"Org/GroupStyle{code}").OfType<GroupLayoutRecord>().Select(g => (int)g.Style);
        Assert.Equal(new[] { 0, 0, saved }, styles);
    }

    // Each box's texts as the converted chart is laid out, top to bottom and left to right, joined by "|" and sorted;
    // boxes with none are left out.
    private static string[] OrgBoxTexts(string name)
    {
        var (_, layout) = Laid("Org", name);
        return layout.Texts.Where(t => t.Box >= 0 && t.Text.Trim().Length != 0).GroupBy(t => t.Box)
            .Select(g => string.Join("|", g.OrderBy(t => t.Y).ThenBy(t => t.X).Select(t => t.Text.Trim())))
            .OrderBy(t => t, StringComparer.Ordinal).ToArray();
    }

    [Fact]
    public void OrgTemplateSets_GiveColumnsAndAssistantsTheirOwnFields()
    {
        // docs/format/org.md#templates: ordinary boxes show field 0, boxes in a column field 1, assistants field 2.
        var org = Org("TemplateSets");
        Assert.True(org.ShowsField(OrgPlusTemplateSet.Ordinary, 0));
        Assert.False(org.ShowsField(OrgPlusTemplateSet.Ordinary, 1));
        Assert.True(org.ShowsField(OrgPlusTemplateSet.Grouped, 1));
        Assert.True(org.ShowsField(OrgPlusTemplateSet.Assistant, 2));
        Assert.Equal(new[] { "Clerk", "Desk", "Mid", "Top", "Typist" }, OrgBoxTexts("TemplateSets"));
    }

    [Fact]
    public void OrgTextListBranch_ShowsOnlyTheName()
    {
        Assert.Equal(OrgPlusGroupStyle.TextList, Org("TextListBranch").Records[1].SubordinateStyle);
        Assert.Equal(new[] { "Low", "Lower", "Mid|Manager", "Top|President" }, OrgBoxTexts("TextListBranch"));
    }

    [Fact]
    public void OrgNameLast_PutsTheTitleFirst()
    {
        Assert.True(Org("NameLast").ShowsNameLast);
        Assert.Equal(new[] { "Di", "Ed", "Finance|Cy", "Flo", "President|Ann", "Sales|Bob" }, OrgBoxTexts("NameLast"));
    }

    [Fact]
    public void OrgAmountLevels_LeaveAmountsOutOfTheTopBoxAndTheLowestLevel()
    {
        // docs/format/org.md#amounts. The conversion keeps the fields in the order it picked them: the top box's first,
        // so amount 1 comes before amount 0 in the middle box.
        var org = Org("AmountLevels");
        Assert.Equal(OrgPlusAmountLevel.TopBox, org.GetAmountHiddenAt(0));
        Assert.Equal(OrgPlusAmountLevel.LowestLevel, org.GetAmountHiddenAt(1));
        Assert.Equal(new[] { "Asst|10", "Low|50", "Mid|40|30", "Top|200" }, OrgBoxTexts("AmountLevels"));
    }

    [Fact]
    public void OrgHidesAmounts_LeavesTheBoxsAmountsOut()
    {
        Assert.True(Org("HidesAmounts").Records[2].HidesAmounts);
        Assert.Equal(new[] { "Asst|10|20", "Low|50|60", "Mid", "Top|100|200" }, OrgBoxTexts("HidesAmounts"));
    }

    [Fact]
    public void OrgFiveFields_KeepsTheFirstFour()
    {
        // docs/format/org.md#importing: the top box's four text fields fill the four the conversion keeps.
        Assert.Equal(new[] { "Ann|President|Room 1|Ext 1", "Bob|Sales|Room 2|Ext 2" }, OrgBoxTexts("FiveFields"));
    }

    [Fact]
    public void OrgNameFormat_IsDroppedByTheConversion()
    {
        Assert.Equal(4, Org("NameFormat").NameFormat);
        Assert.Equal(new[] { "John Quincy Public, Jr.|President" }, OrgBoxTexts("NameFormat"));
    }

    [Fact]
    public void OrgLowestLevelStyle14_StylesTheThreeLowestLevels()
    {
        Assert.Equal(new[] { OrgPlusGroupStyle.Column, OrgPlusGroupStyle.Column, OrgPlusGroupStyle.Stack },
            Org("LowestLevelStyle14").LowestLevelStyles);
        var styles = Records("Org/LowestLevelStyle14").OfType<GroupLayoutRecord>().Select(g => (int)g.Style);
        Assert.Equal(new[] { 0, 2, 2, 6 }, styles);
    }
}
