using System.Drawing;
using System.Text.Json;
using OrgPlusChartReader.Rendering;
using OrgPlusChartReader.Rendering.Layout;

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
        LayoutTests.Charts().Where(c => ((string)c[0]).StartsWith("Generated/", StringComparison.Ordinal));

    private static readonly HashSet<string> s_savedAsAssistants =
    [
        "Generated/Style/OrgPlus24OnBoxAlone.opx", "Generated/Style/OrgPlus26OnOrdinaryGroup.opx",
        "Generated/Style/OrgPlus32OnBoxAlone.opx",
    ];

    [Theory]
    [MemberData(nameof(LaidOutGeneratedCharts))]
    public void TheSavedAnchorX_IsWhereTheTopBoxEndedUp(string path)
    {
        // docs/rendering/page.md: when it saves, the program writes the anchor x (0x0022 offset 36) the chart ended up with:
        // where the top-level boxes' stem ended up, on the page (the margins aren't taken off).
        // The samples whose recipe gives an ordinary group a chained style aren't the chart the program laid out: it
        // saved the group as assistants, with the anchor it had found before (docs/format/layout-styles.md#an-assistant-style-on-an-ordinary-group).
        if (s_savedAsAssistants.Contains(path))
        {
            return;
        }

        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, path))));
        if (!chart.PageSetup.CenterHorizontally || chart.RootGroup < 0)
        {
            return;
        }

        var layout = ChartLayout.Compute(chart, FontCatalog.Mac());
        Assert.Equal((int)chart.PageSetup.AnchorX, layout.Pages.AnchorX);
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
    [InlineData("WrapTooLong")]
    [InlineData("WrapRefused")]
    public void WrappingTextTooLongToStore_KeepsTheNameOnOneLine(string name)
    {
        // 10,000 one-letter words at 1 point wrap to an object over 32,767 bytes, which the text control doesn't make;
        // 8,000 to one the box's texts can't take, past 30,000 bytes. The box keeps the name's first, one-line measure
        // (docs/rendering/box-size.md).
        var layout = Layout($"Text/{name}");
        var box = Assert.Single(layout.Boxes);
        Assert.Equal(LayoutResult.Done, layout.Result);
        Assert.Equal(53, box.Bottom - box.Top);
        Assert.Single(Texts(layout), t => t.Box == 0 && t.Text.StartsWith("a a"));
    }

    [Theory]
    [InlineData("NameFormatInitials", "J. Q. Public, Jr.")]
    [InlineData("NameFormatLastFirst", "PUBLIC, John Quincy, Jr.")]
    public void NameFormat_IsShownInTheBox(string name, string shown)
    {
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Text", name + ".opx"))));
        Assert.Equal("John Quincy Public, Jr.", chart.Boxes[0].Fields[0].Text); // stored as typed
        Assert.Contains(Texts(ChartLayout.Compute(chart, FontCatalog.Mac())), t => t.Box == 0 && t.Text == shown);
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
        Assert.Equal(lines, Texts(layout).Where(t => t.Box == 0).OrderBy(t => t.Y).Select(t => t.Text));
        var root = layout.Boxes[0];
        Assert.Equal((width, height), (root.OutlineRight - root.OutlineLeft, root.OutlineBottom - root.OutlineTop));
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

    /// <summary>
    /// The lines drawn inside the boxes (docs/rendering/drawing.md#lines-inside-boxes): a box's lines that don't run
    /// along its outline.
    /// </summary>
    private static IEnumerable<Primitive> LinesInside(ChartLayout layout) => ChartDrawing.Draw(layout).Primitives
        .Where(p => p.Kind == PrimitiveKind.Line && p.Box >= 0 && layout.Boxes[p.Box] is var b
            && !(p.X1 == p.X2 && (p.X1 == b.OutlineLeft || p.X1 == b.OutlineRight))
            && !(p.Y1 == p.Y2 && (p.Y1 == b.OutlineTop || p.Y1 == b.OutlineBottom)));

    /// <summary>The strings the chart is drawn with: the title's, the boxes' and the text boxes'.</summary>
    private static TextPlacement[] Texts(ChartLayout layout) => ChartDrawing.Draw(layout).Texts;

    /// <summary>The lines the groups are connected by, as drawn.</summary>
    private static IEnumerable<Primitive> ConnectingLines(ChartLayout layout) => ChartDrawing.Draw(layout).Primitives
        .Where(p => p.Kind == PrimitiveKind.Line && p.Box < 0 && p.Shape < 0 && p.Connector < 0);

    /// <summary>The x of the stem down from a group's parent box: the vertical line that leaves its bottom.</summary>
    private static int StemX(Chart chart, ChartLayout layout, int group)
    {
        var parent = layout.Boxes[chart.Groups[group].ParentBox];
        return ConnectingLines(layout).First(l => l.X1 == l.X2 && l.X1 > parent.OutlineLeft && l.X1 < parent.OutlineRight
            && Math.Min(l.Y1, l.Y2) >= parent.OutlineBottom - 1 && Math.Min(l.Y1, l.Y2) <= parent.OutlineBottom + 2).X1;
    }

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
    public void TrailingSpaces_AreNeitherMeasuredNorDrawn()
    {
        // docs/rendering/text.md#which-lines-a-box-has: the file keeps "Box ", but the box is sized and drawn as "Box".
        var (chart, layout) = Laid("Text", "TrailingSpaces");
        int root = chart.Groups[chart.RootGroup].Boxes[0];
        Assert.Contains(chart.Boxes[root].Fields, f => f.Text == "Box ");
        Assert.Contains(Texts(layout), t => t.Box == root && t.Text == "Box");
        Assert.DoesNotContain(Texts(layout), t => t.Text.EndsWith(" "));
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
            ? ConnectingLines(layout).Where(l => l.Y1 == l.Y2 && Math.Min(l.X1, l.X2) == box.OutlineRight).Max(l => Math.Max(l.X1, l.X2))
            : ConnectingLines(layout).Where(l => l.Y1 == l.Y2 && Math.Max(l.X1, l.X2) == box.OutlineLeft).Min(l => Math.Min(l.X1, l.X2));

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
    public void TopTextListOverEnclosure_CountsNoFurtherUnitRight()
    {
        // docs/rendering/page.md#centred: a top-level text list of one box enclosing a group counts its outline at the
        // box's own rectangle without the unit further right, so the chart is centred half a unit further left.
        var (chart, layout) = Laid("Style", "TopTextListOverEnclosure");
        int enclosed = chart.Groups[chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0]].Boxes[0];
        Assert.Equal(606, layout.Boxes[enclosed].Left);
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
    public void EnclosedOddReach_StandsTheEnclosureAUnitLeft()
    {
        // docs/rendering/lists-and-stacks.md#across-1: F 315, k 3: the enclosed box's rectangle −3 + 8 + 102 = 107
        // from the frame's left, a unit left of the enclosure's centring in its box.
        var (chart, layout) = Laid("Style", "EnclosedOddReach");
        var parent = chart.Groups[chart.Boxes[chart.Groups[chart.RootGroup].Boxes[0]].ChildGroups[0]].Boxes[0];
        Assert.Equal(593, layout.Boxes[chart.Groups[chart.Boxes[parent].ChildGroups[0]].Boxes[0]].Left);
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

    [Theory]
    [InlineData("NestedEnclosuresWidenRoot", "580,185,643,234 580,238,643,287 580,290,614,323 593,86,629,137 606,368,642,419")]
    [InlineData("EnclosedLeafInColumn", "575,89,617,146 590,257,616,282 602,198,644,247 615,334,657,391")]
    [InlineData("EnclosedHairlineFrame", "405,231,597,280 467,298,493,323 492,375,534,432 516,89,708,179 627,231,819,288")]
    public void Style33OnAGroupOfOneBox_TakesAStrayLinkAndIsLaidOutAgain(string sample, string fills)
    {
        // docs/rendering/groups.md#slips-the-program-makes: the column routine writes the link past the group's one box
        // into its block's header, clearing its style, and fails to find the group the link names; the open lays the
        // group out again as a row, and the program accepts the chart. The fills are the program's.
        var file = new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Style", sample + ".opx")));
        Flatten(file.Records).OfType<GroupLayoutRecord>().ElementAt(2).Style = 33;
        var layout = ChartLayout.Compute(Chart.From(file), FontCatalog.Mac());
        Assert.Equal(LayoutResult.Done, layout.Result);
        Assert.Equal(0, layout.Read.Groups[2]!.Style);
        var drawn = new List<string>();
        foreach (var p in ChartDrawing.Draw(layout).Primitives)
        {
            if (p.Kind == PrimitiveKind.FillRectangle)
                drawn.Add($"{p.X1},{p.Y1},{p.X2},{p.Y2}");
        }
        drawn.Sort(StringComparer.Ordinal);
        Assert.Equal(fills, string.Join(' ', drawn));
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
        var drawing = ChartDrawing.Draw(layout);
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

    [Fact]
    public void MarkersSecondLineFirstTextList_ShowsNothing()
    {
        // docs/rendering/text.md#lines-outside-the-markers: a text list ends at 05's line, before 04's.
        var (_, layout) = Laid("Style", "MarkersSecondLineFirstTextList");
        Assert.Equal(new[] { "Organization Chart Title" }, Texts(layout).Select(t => t.Text));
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
        Assert.Equal(xs, fields.Select(f => Texts(layout).First(t => t.Text == f).X).ToArray());
    }

    [Theory]
    [InlineData("MarkersRowPackedFromJoiningLine", 443)]
    [InlineData("MarkersRowPackedToRunBottom", 476)]
    public void MarkersRowPacked_StandsTheRowClearOfTheBoxBeside(string name, int top)
    {
        // docs/rendering/text.md#lines-outside-the-markers: a row is packed from its joining line down, and a box down
        // to the lowest of its run, so the row below N7 stands 24 right of N6.
        var (_, layout) = Laid("Style", name);
        int box = Texts(layout).First(t => t.Text == "N9").Box;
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
            Texts(layout).Where(t => t.Box == root).OrderBy(t => t.Y).Select(t => t.Text));
        Assert.Equal((542, 218, 682, 281), (layout.Boxes[root].OutlineLeft, layout.Boxes[root].OutlineTop,
            layout.Boxes[root].OutlineRight, layout.Boxes[root].OutlineBottom));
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
    public void LinesInsideBoxes_UnderEmptyRowsOfTheFrame_LeaveItNineTall()
    {
        // docs/rendering/text.md#lines-outside-the-markers: the frame's rows are all empty, kept only for their lines:
        // the frame counts 9 tall between its insets, as with no rows.
        var (_, layout) = Laid("Text", "LinesInsideEmptyFrame");
        Assert.Equal((123, 150), (layout.Boxes[0].OutlineTop, layout.Boxes[0].OutlineBottom));
        Assert.Equal((233, 260), (layout.Boxes[1].OutlineTop, layout.Boxes[1].OutlineBottom));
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
        var placed = Texts(layout).Single(t => t.Text == text);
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
        Assert.Equal(729, Texts(layout).Single(t => t.Text == "Note").X);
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
        Assert.Empty(LinesInside(layout));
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
        Assert.Equal((rules, width, height), (LinesInside(layout).Count(), p.OutlineRight - p.OutlineLeft, p.OutlineBottom - p.OutlineTop));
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
        Assert.Equal(lines, Texts(layout).Where(t => t.Box == -1).Select(t => t.Text));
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
        Assert.Equal(124, Assert.Single(Texts(layout), t => t.Box == 0).Y);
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
        Assert.DoesNotContain(Texts(layout), t => t.Text == "Chart Title");
        Assert.Equal(86, layout.Boxes.Min(b => b.OutlineTop));
    }

    /// <summary>A text's place in a laid-out sample, as x,y.</summary>
    private static (int X, int Y) TextAt(ChartLayout layout, string text)
    {
        var t = Texts(layout).First(t => t.Text == text);
        return (t.X, t.Y);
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
        var original = ChartDrawing.Draw(ChartLayout.Compute(Chart.From(new OrganizationChart(bytes)), FontCatalog.Mac()));
        var drawn = ChartDrawing.Draw(ChartLayout.Compute(chart, FontCatalog.Mac()));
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
        var drawing = ChartDrawing.Draw(ChartLayout.Compute(chart, FontCatalog.Mac()));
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

    [Theory]
    [InlineData("BoxBitmap", 24, 0)]
    [InlineData("BoxBitmap8", 8, 256)]
    public void DeviceBitmapPastedIntoABox_IsABitmapInTheField(string name, int bitsPerPixel, int colours)
    {
        // docs/format/pictures.md#pasting-over-a-picture-in-a-box: a CF_BITMAP pasted over a box's picture replaces
        // its 0x0085s with a 0x0081 and its 0x0082s, and keeps the size it was shown at
        var records = Records($"Picture/{name}");
        Assert.Empty(records.OfType<PictureDataRecord>());
        var header = records.OfType<BitmapHeaderRecord>().Single();
        Assert.Equal((64, 32, colours), ((int)header.PixelWidth, (int)header.PixelHeight, (int)header.ColorCount));
        Assert.Equal(bitsPerPixel, BitConverter.ToUInt16(header.BitmapStart.Span[14..]));
        var size = records.OfType<PictureSizeRecord>().Last();
        Assert.Equal((200u, 100u), (size.Width, size.Height));

        var layout = Layout($"Picture/{name}");
        var picture = Assert.Single(layout.Read.Pictures!.Values);
        Assert.Equal((PictureFormat.Bitmap, 64, 32), (picture.Format, picture.Width, picture.Height));
        Assert.Equal(32, picture.Bands.Sum(b => b.Rows));
    }

    [Theory]
    [InlineData("Paste24Bit", PictureFormat.PackedBitmap, 64, 32, 0)]
    [InlineData("PasteBitmap8", PictureFormat.Bitmap, 64, 32, 1)]
    [InlineData("PasteBitmapLarge", PictureFormat.Bitmap, 400, 100, 6)]
    public void PictureShape_HasItsPicture(string name, PictureFormat format, int width, int height, int bands)
    {
        var chart = Chart.From(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Picture", name + ".opx"))));
        var picture = chart.Shapes.Single().Picture!;
        Assert.Equal((format, width, height, bands), (picture.Format, picture.Width, picture.Height, picture.Bands.Count));
    }

    [Fact]
    public void PictureShape_IsDrawnBeforeTheOtherShapes()
    {
        // docs/rendering/shapes.md#pictures: Picture/AfterRectangle stores its picture after its rectangle
        var drawing = ChartDrawing.Draw(Layout("Picture/AfterRectangle"));
        var primitives = drawing.Primitives.ToList();
        int image = primitives.FindIndex(p => p.Kind == PrimitiveKind.Image);
        int rectangle = primitives.FindIndex(p => p.Shape == 0);
        Assert.Equal(1, primitives[image].Shape);
        Assert.True(image < rectangle);
        Assert.All(primitives.Take(image), p => Assert.Equal(PrimitiveKind.Text, p.Kind));
    }

    [Fact]
    public void PictureShape_IsDrawnABandAtATime()
    {
        // docs/rendering/shapes.md#pictures: PasteBitmapLarge's 100 rows in bands of 17, over 100 view units from the
        // shape's top less its inset, the last band taking the rest
        var drawing = ChartDrawing.Draw(Layout("Picture/PasteBitmapLarge"));
        var images = drawing.Primitives.Where(p => p.Kind == PrimitiveKind.Image).ToList();
        Assert.Equal([150, 167, 184, 201, 218, 235], images.Select(p => p.Y1));
        Assert.Equal(250, images[^1].Y2);
        Assert.All(images, p => Assert.Equal((150, 550), (p.X1, p.X2)));

        // the top band is the blue stripe, the bottom one the red
        Assert.Equal(new byte[] { 0, 0, 0xFF }, drawing.Images[images[0].Item].ToRgb()[..3]);
        Assert.Equal(new byte[] { 0xFF, 0, 0 }, drawing.Images[images[^1].Item].ToRgb()[^3..]);
    }

    [Theory]
    [InlineData("BoxDibActualSize", 0)]
    [InlineData("BoxDibCentred", 32)] // (105 - 40) / 2
    [InlineData("BoxDibRight", 65)]
    public void PictureField_IsDrawnByItsAlignmentInAFrame(string name, int offset)
    {
        // docs/rendering/drawing.md#pictures-in-boxes: the picture at its shown size, moved across by its alignment,
        // then a frame one unit wide round it in the box's border colour
        var drawing = ChartDrawing.Draw(Layout($"Picture/{name}"));
        var frame = drawing.Primitives.Single(p => p.Kind == PrimitiveKind.Rectangle);
        Assert.Equal(1, frame.Width);
        var image = Assert.Single(drawing.Primitives, p => p.Kind == PrimitiveKind.Image);
        Assert.Equal((frame.X1, frame.Y1, frame.X2, frame.Y2), (image.X1, image.Y1, image.X2, image.Y2));
        int fieldLeft = ChartDrawing.Draw(Layout("Picture/BoxDibActualSize")).Primitives.Single(p => p.Kind == PrimitiveKind.Rectangle).X1;
        Assert.Equal(fieldLeft + offset, frame.X1);
    }

    [Theory]
    [InlineData("BoxMetafile")]
    [InlineData("BoxMetafileUnsized")]
    public void MetafileInABox_IsOnlyItsFrame(string name)
    {
        // docs/rendering/drawing.md#pictures-in-boxes: the program plays no metafile into the metafile it prints to
        var drawing = ChartDrawing.Draw(Layout($"Picture/{name}"));
        Assert.Single(drawing.Primitives, p => p.Kind == PrimitiveKind.Rectangle);
        Assert.DoesNotContain(drawing.Primitives, p => p.Kind == PrimitiveKind.Image);
    }

    [Theory]
    [InlineData("BoxDib1Bit")]
    [InlineData("BoxDib4Bit")]
    [InlineData("BoxDib8Bit")]
    [InlineData("BoxDib32Bit")]
    [InlineData("BoxDibRle8")]
    [InlineData("BoxDibTopDown")]
    public void PackedBitmap_DecodesAsWindowsDoes(string name)
    {
        var image = ChartDrawing.Draw(Layout($"Picture/{name}")).Images.Single();
        var rgb = image.ToRgb();
        Assert.Equal(3 * 64 * 32, rgb.Length);
        byte[] info = image.Info.ToArray();
        int bits = BitConverter.ToUInt16(info, 14);
        (byte, byte, byte) Pixel(int x, int y) => (rgb[3 * (y * 64 + x)], rgb[3 * (y * 64 + x) + 1], rgb[3 * (y * 64 + x) + 2]);
        switch (name)
        {
            case "BoxDib32Bit":
                // blue across, green down from the bottom row, red 128 (generate.py's _dib32)
                Assert.Equal(((byte)128, (byte)(31 * 255 / 32), (byte)0), Pixel(0, 0));
                Assert.Equal(((byte)128, (byte)0, (byte)(63 * 255 / 64)), Pixel(63, 31));
                break;
            case "BoxDibRle8":
            {
                // each row's left half one run of colour y * 8, counted from the bottom row; the right half colours x
                (byte, byte, byte) Entry(int i) => (info[40 + 4 * i + 2], info[40 + 4 * i + 1], info[40 + 4 * i]);
                Assert.Equal(Entry(31 * 8), Pixel(0, 0));
                Assert.Equal(Entry(0), Pixel(31, 31));
                Assert.Equal(Entry(40), Pixel(40, 5));
                break;
            }

            case "BoxDibTopDown":
            {
                // stored top row first: its first stored row is the top one
                Assert.True(image.Height < 0);
                var first = image.Pixels.Span;
                Assert.Equal((first[2], first[1], first[0]), Pixel(0, 0));
                break;
            }

            default:
            {
                // every pixel one of the colour table's 2, 16 or 256 entries
                var table = Enumerable.Range(0, 1 << bits).Select(i => (info[40 + 4 * i + 2], info[40 + 4 * i + 1], info[40 + 4 * i])).ToHashSet();
                for (int y = 0; y < 32; y++)
                    for (int x = 0; x < 64; x++)
                        Assert.Contains(Pixel(x, y), table);
                Assert.True(Enumerable.Range(0, 64).Select(x => Pixel(x, 0)).Distinct().Count() > 1);
                break;
            }
        }
    }

    private static ChartLayout Layout(string sample) => ChartLayout.Compute(Chart.From(new OrganizationChart(
        File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", sample + ".opx")))), FontCatalog.Mac());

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
    public void StackFrameBelowABox_CountsInTheOutlineAsABoxWould()
    {
        // docs/rendering/page.md#centred: the frame furthest right counts ⌊o/2⌋ − 1 = 3 beyond its reach in the outline
        // the chart is centred on, which puts the root at 567.
        var (chart, layout) = Laid("Style", "TextListBoxOverStackBorder14");
        Assert.Equal(567, layout.Boxes[Root(chart)].OutlineLeft);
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
        return Texts(layout).Where(t => t.Box >= 0 && t.Text.Trim().Length != 0).GroupBy(t => t.Box)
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
        // docs/format/org.md#the-header-items. The conversion keeps the fields in the order it picked them: the top box's first,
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
