using System.Text;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Byte-level tests of the <c>.ORG</c> reader against docs/format/org.md.
/// </summary>
public class OrgPlusChartTests
{
    private static readonly Encoding s_oem = CodePagesEncodingProvider.Instance.GetEncoding(437)!;

    /// <summary>A .ORG file as orgharness.orgfile.build makes one: the items by number, then the records.</summary>
    internal static byte[] Build(Dictionary<int, string>? items = null, IEnumerable<string[]>? records = null,
        string version = "400", IEnumerable<string>? extra = null)
    {
        var strings = new List<string> { "ORG", version };
        for (int n = OrgPlusChart.FirstItem; n <= OrgPlusChart.LastItem; n++)
        {
            if (version == "300" && (n is >= 0x6A and <= 0x7A || n >= 0xAE))
            {
                continue;
            }

            strings.Add(items != null && items.TryGetValue(n, out var value) ? value : "");
        }

        strings.AddRange(extra ?? Array.Empty<string>());
        strings.Add("");
        foreach (var record in records ?? Array.Empty<string[]>())
        {
            strings.AddRange(record);
            strings.AddRange(Enumerable.Repeat("", OrgPlusChart.FieldsPerRecord - record.Length));
        }

        var bytes = new List<byte>();
        foreach (var s in strings)
        {
            bytes.AddRange(s_oem.GetBytes(s));
            bytes.Add(0);
        }

        return bytes.ToArray();
    }

    /// <summary>A record's fields: the numbered ones, then the text lines from field 22 and the amounts from field 34.</summary>
    internal static string[] Record(Dictionary<int, string>? fields = null, string[]? lines = null, string[]? amounts = null)
    {
        var record = Enumerable.Repeat("", OrgPlusChart.FieldsPerRecord).ToArray();
        foreach (var (number, value) in fields ?? new Dictionary<int, string>())
        {
            record[number - 1] = value;
        }

        for (int i = 0; i < (lines?.Length ?? 0); i++)
        {
            record[OrgPlusRecord.FirstLineField - 1 + i] = lines![i];
        }

        for (int i = 0; i < (amounts?.Length ?? 0); i++)
        {
            record[OrgPlusRecord.FirstAmountField - 1 + i] = amounts![i];
        }

        return record;
    }

    [Fact]
    public void Header_ItemsAreNumberedFromThree()
    {
        // docs/format/org.md#the-header: "ORG" is item 1, the version item 2, and the first string after them item 3.
        var chart = new OrgPlusChart(Build(new() { [3] = "three", [0x22] = "2", [0xBF] = "last" }));
        Assert.Equal("400", chart.Version);
        Assert.Equal("three", chart.GetItem(3));
        Assert.Equal("2", chart.GetItem(0x22));
        Assert.Equal("last", chart.GetItem(0xBF));
        Assert.Equal("", chart.GetItem(4));
        Assert.True(chart.HasItem(0x7B));
        Assert.Empty(chart.Records);
    }

    [Fact]
    public void Version300_HasNoItems6AToTheEndOf7AOrFromAE()
    {
        // docs/format/org.md#versions: the reader jumps from item 0x69 to 0x7B and stops after 0xAD.
        var chart = new OrgPlusChart(Build(new() { [0x69] = "a", [0x7B] = "b", [0xAD] = "c" },
            new[] { Record(new() { [1] = "1" }, new[] { "Ann" }) }, "300"));
        Assert.Equal("300", chart.Version);
        Assert.Equal("a", chart.GetItem(0x69));
        Assert.Equal("b", chart.GetItem(0x7B));
        Assert.Equal("c", chart.GetItem(0xAD));
        Assert.False(chart.HasItem(0x6A));
        Assert.False(chart.HasItem(0x7A));
        Assert.False(chart.HasItem(0xAE));
        Assert.Equal("", chart.GetFieldName(0));
        Assert.Equal("Ann", Assert.Single(chart.Records).GetLine(0));
    }

    [Theory]
    [InlineData("ORG", "499")]
    [InlineData("org", "400")]
    [InlineData("Org", "300")]
    public void Signature_IsMatchedInAnyCase(string signature, string version)
    {
        byte[] data = Build(version: version);
        Encoding.ASCII.GetBytes(signature).CopyTo(data, 0);
        Assert.True(OrgPlusChart.IsOrgPlusChart(data));
        Assert.Equal(version, new OrgPlusChart(data).Version);
    }

    [Theory]
    [InlineData("299")]
    [InlineData("401")]
    [InlineData("500")]
    [InlineData("")]
    public void OtherVersions_AreRefused(string version)
    {
        // docs/format/org.md#versions: the program refuses them as "Invalid file format".
        Assert.Throws<InvalidDataException>(() => new OrgPlusChart(Build(version: version)));
    }

    [Fact]
    public void NotAnOrgFile_IsRefused()
    {
        Assert.False(OrgPlusChart.IsOrgPlusChart(Encoding.ASCII.GetBytes("UOCF\0\0")));
        Assert.Throws<InvalidDataException>(() => new OrgPlusChart(Encoding.ASCII.GetBytes("ORX\0400\0")));
    }

    [Fact]
    public void StringsAfterTheLastItem_AreSkippedUpToAnEmptyOne()
    {
        var chart = new OrgPlusChart(Build(records: new[] { Record(new() { [1] = "7" }) }, extra: new[] { "junk", "more" }));
        Assert.Equal(7, Assert.Single(chart.Records).Id);
    }

    [Fact]
    public void Records_Are39Strings_AndAShortLastOneReadsAsEmptyFields()
    {
        byte[] full = Build(records: new[]
        {
            Record(new() { [1] = "1" }, new[] { "Ann", "", "Chief" }, new[] { "12.5" }),
            Record(new() { [1] = "2", [2] = "1", [5] = "2" }, new[] { "Bob" }),
        });
        // Cut the second record after its line 0.
        int cut = Array.LastIndexOf(full, (byte)'b') + 2;
        var chart = new OrgPlusChart(full.Take(cut).ToArray());
        Assert.Equal(2, chart.Records.Count);
        var first = chart.Records[0];
        Assert.Equal(1, first.Id);
        Assert.Equal(0, first.ManagerId);
        Assert.Equal("Ann", first.GetLine(0));
        Assert.Equal("Chief", first.GetLine(2));
        Assert.Equal("12.5", first.GetAmount(0));
        Assert.Equal("Chief", first.GetField(24));
        var second = chart.Records[1];
        Assert.Equal(1, second.ManagerId);
        Assert.Equal(OrgPlusBoxKind.Assistant, second.Kind);
        Assert.Equal("Bob", second.GetLine(0));
        Assert.Equal("", second.GetLine(1));
        Assert.Equal("", second.GetAmount(5));
    }

    [Theory]
    [InlineData("12", 12)]
    [InlineData("  7x", 7)]
    [InlineData("-3", -3)]
    [InlineData("+4", 4)]
    [InlineData("x9", 0)]
    [InlineData("", 0)]
    public void Numbers_AreReadAsAtoiReadsThem(string text, int value)
    {
        var chart = new OrgPlusChart(Build(new() { [0x22] = text }, new[] { Record(new() { [1] = text }) }));
        Assert.Equal(value, chart.GetItemNumber(0x22));
        Assert.Equal(value, chart.Records[0].Id);
    }

    [Fact]
    public void Text_IsCodePage437()
    {
        byte[] data = Build(records: new[] { Record(lines: new[] { "Café Müller £" }) });
        Assert.Contains((byte)0x82, data);
        Assert.Equal("Café Müller £", new OrgPlusChart(data).Records[0].GetLine(0));
    }

    [Fact]
    public void FieldNames_LoseTheirAngleBrackets_AndKeepTenCharacters()
    {
        var chart = new OrgPlusChart(Build(new() { [0xB4] = "<Name>", [0xBF] = "<Twelfth>", [0xA1] = "<ABCDEFGHIJKL>", [0xA6] = "Last" }));
        Assert.Equal("Name", chart.GetFieldName(0));
        Assert.Equal("Twelfth", chart.GetFieldName(11));
        Assert.Equal("ABCDEFGHIJ", chart.GetFieldName(12));
        Assert.Equal("Last", chart.GetFieldName(17));
        Assert.Equal("", chart.GetFieldName(1));
    }

    [Theory]
    [InlineData("132", TextStyleRecord.FontStyleFlags.Bold, TextStyleRecord.FontStyleFlags.Italic, TextStyleRecord.FontStyleFlags.Underline)]
    [InlineData("20", TextStyleRecord.FontStyleFlags.Normal, TextStyleRecord.FontStyleFlags.Underline, TextStyleRecord.FontStyleFlags.Normal)]
    [InlineData("1", TextStyleRecord.FontStyleFlags.Normal, TextStyleRecord.FontStyleFlags.Normal, TextStyleRecord.FontStyleFlags.Bold)]
    public void Item70_GivesTheFontStyleOfTheNameTitleAndOtherFields(string value, TextStyleRecord.FontStyleFlags name,
        TextStyleRecord.FontStyleFlags title, TextStyleRecord.FontStyleFlags other)
    {
        var chart = new OrgPlusChart(Build(new() { [0x70] = value }));
        Assert.Equal(name, chart.NameFontStyle);
        Assert.Equal(title, chart.TitleFontStyle);
        Assert.Equal(other, chart.OtherFontStyle);
    }

    [Theory]
    [InlineData("0", "", new OrgPlusGroupStyle[0])]
    [InlineData("4", "", new[] { OrgPlusGroupStyle.Column })]
    [InlineData("7", "", new[] { OrgPlusGroupStyle.Column, OrgPlusGroupStyle.Column })]
    [InlineData("8", "", new[] { OrgPlusGroupStyle.Column, OrgPlusGroupStyle.TextList })]
    [InlineData("12", "", new[] { OrgPlusGroupStyle.Pairs, OrgPlusGroupStyle.Stack })]
    [InlineData("13", "", new[] { OrgPlusGroupStyle.Fours, OrgPlusGroupStyle.Column })]
    [InlineData("14", "", new[] { OrgPlusGroupStyle.Column, OrgPlusGroupStyle.Column, OrgPlusGroupStyle.Stack })]
    [InlineData("15", "", new[] { OrgPlusGroupStyle.Pairs, OrgPlusGroupStyle.Column, OrgPlusGroupStyle.Stack })]
    [InlineData("16", "", new OrgPlusGroupStyle[0])]
    [InlineData("2", "5", new[] { OrgPlusGroupStyle.Pairs })]
    public void LowestLevelStyle_IsItem74OrElseItemF(string itemF, string item74, OrgPlusGroupStyle[] styles)
    {
        var chart = new OrgPlusChart(Build(new() { [0x0F] = itemF, [0x74] = item74 }));
        Assert.Equal(styles, chart.LowestLevelStyles);
    }

    [Fact]
    public void TemplateItems_NameTheFieldsEachSetShows()
    {
        var chart = new OrgPlusChart(Build(new()
        {
            [0x07] = "1", [0x12] = "1", [0x16] = "1", [0x20] = "1", [0x29] = "1", [0x2B] = "1", [0x2C] = "1",
        }));
        Assert.Equal(new[] { 0, 3 }, Enumerable.Range(0, 6).Where(f => chart.ShowsField(OrgPlusTemplateSet.Ordinary, f)));
        Assert.Equal(new[] { 1 }, Enumerable.Range(0, 6).Where(f => chart.ShowsField(OrgPlusTemplateSet.Grouped, f)));
        Assert.Equal(new[] { 5 }, Enumerable.Range(0, 6).Where(f => chart.ShowsField(OrgPlusTemplateSet.Assistant, f)));
        Assert.True(chart.ShowsFieldsSixToNine);
        Assert.False(chart.ShowsFieldTen);
        Assert.True(chart.ShowsFieldEleven);
        Assert.True(chart.ShowsNameLast);
        Assert.Throws<ArgumentOutOfRangeException>(() => chart.ShowsField(OrgPlusTemplateSet.Ordinary, 6));
    }

    [Theory]
    [InlineData("0", OrgPlusAmountLevel.None)]
    [InlineData("1", OrgPlusAmountLevel.TopBox)]
    [InlineData("2", OrgPlusAmountLevel.LowestLevel)]
    [InlineData("3", OrgPlusAmountLevel.None)]
    public void Items75To7A_HideAnAmountAtALevel(string value, OrgPlusAmountLevel level)
    {
        var chart = new OrgPlusChart(Build(new() { [0x76] = value }));
        Assert.Equal(level, chart.GetAmountHiddenAt(1));
        Assert.Equal(OrgPlusAmountLevel.None, chart.GetAmountHiddenAt(0));
    }

    [Theory]
    [InlineData("499", 4)]
    [InlineData("400", 0)]
    public void Item55_IsTheNameFormatInVersion499(string version, int format)
    {
        Assert.Equal(format, new OrgPlusChart(Build(new() { [0x55] = "4" }, version: version)).NameFormat);
    }

    [Theory]
    [InlineData("2", true)]
    [InlineData("1", false)]
    [InlineData("", false)]
    public void Item6B_IsPortraitWhenItIs2(string value, bool portrait)
    {
        Assert.Equal(portrait, new OrgPlusChart(Build(new() { [0x6B] = value })).IsPortrait);
    }

    [Fact]
    public void RecordFields_NameTheBoxStyleLineAndSubordinateStyle()
    {
        var chart = new OrgPlusChart(Build(records: new[]
        {
            Record(new() { [6] = "2", [7] = "5", [8] = "1", [9] = "1", [12] = "4", [13] = "1" }),
            Record(new() { [6] = "1", [7] = "5", [12] = "4", [17] = "1" }),
            Record(new() { [6] = "3", [12] = "9", [13] = "1" }),
        }));
        var a = chart.Records[0];
        Assert.Equal(OrgPlusLineStyle.Dotted, a.LineStyle);
        Assert.True(a.HasOwnBoxStyle);
        Assert.Equal(OrgPlusBoxStyle.BlockShadow, a.BoxStyle);
        Assert.True(a.ShowsOnlyAmounts);
        Assert.False(a.HidesAmounts);
        Assert.Equal(OrgPlusGroupStyle.Column, a.SubordinateStyle);
        var b = chart.Records[1];
        Assert.True(b.HidesAmounts);
        Assert.Equal(OrgPlusLineStyle.Solid, b.LineStyle);
        Assert.False(b.HasOwnBoxStyle);
        Assert.Null(b.SubordinateStyle);

        // With field 13 set, a code above 6 is a row.
        Assert.Equal(OrgPlusGroupStyle.Row, chart.Records[2].SubordinateStyle);
        // Field 6 = 3 keeps the record before's line style.
        Assert.Equal(OrgPlusLineStyle.Solid, chart.Records[2].LineStyle);
    }

    [Fact]
    public void Lines_FillFieldsInPairs()
    {
        // docs/format/org.md#records: line 2i fills field i, line 2i + 1 field 6 + i.
        Assert.Equal(new[] { 0, 6, 1, 7, 2, 8, 3, 9, 4, 10, 5, 11 }, Enumerable.Range(0, 12).Select(OrgPlusRecord.FieldOfLine));
        Assert.Equal(1, OrgPlusCodes.ToGroupLayoutStyle(OrgPlusGroupStyle.StaggeredRow));
        Assert.Equal(5, OrgPlusCodes.ToGroupLayoutStyle(OrgPlusGroupStyle.TextList));
        Assert.Equal(2, OrgPlusCodes.ToGroupLayoutStyle(OrgPlusGroupStyle.Column));
    }

    [Fact]
    public void AmountItems_SayHowEachAmountIsShown()
    {
        var chart = new OrgPlusChart(Build(new()
        {
            [0x41] = "1", [0x42] = "2", [0x43] = "3", [0x35] = "1", [0x3C] = "2", [0x4B] = "1",
        }));
        Assert.Equal(new[] { true, false, true, false }, Enumerable.Range(0, 4).Select(chart.ShowsAmount));
        Assert.Equal(new[] { false, true, true, false }, Enumerable.Range(0, 4).Select(chart.IsAmountConsolidated));
        Assert.True(chart.HasCurrencySign(0));
        Assert.False(chart.HasCurrencySign(1));
        Assert.Equal(2, chart.GetDecimalPlaces(1));
        Assert.True(chart.UsesThousandsSeparators);
    }

    [Theory]
    [InlineData("", "", TextStyleRecord.TextAlignment.Left, TextStyleRecord.TextAlignment.Left)]
    [InlineData("1", "", TextStyleRecord.TextAlignment.Center, TextStyleRecord.TextAlignment.Center)]
    [InlineData("2", "", TextStyleRecord.TextAlignment.Right, TextStyleRecord.TextAlignment.Right)]
    [InlineData("3", "1", TextStyleRecord.TextAlignment.Center, TextStyleRecord.TextAlignment.Right)]
    public void Items28And48_AlignTheTextAndTheAmounts(string text, string amounts, TextStyleRecord.TextAlignment textAlignment,
        TextStyleRecord.TextAlignment amountAlignment)
    {
        var chart = new OrgPlusChart(Build(new() { [0x28] = text, [0x48] = amounts }));
        Assert.Equal(textAlignment, chart.TextAlignment);
        Assert.Equal(amountAlignment, chart.AmountAlignment);
    }

    [Fact]
    public void LabelAndTitleItems()
    {
        var chart = new OrgPlusChart(Build(new() { [0x49] = "1", [0x4C] = "2" }));
        Assert.True(chart.ShowsTextLabels);
        Assert.False(chart.ShowsAmountLabels);
        Assert.Equal(OrgPlusTitleStyle.Large, chart.TitleStyle);
        Assert.Equal(OrgPlusTitleStyle.Plain, new OrgPlusChart(Build(new() { [0x4C] = "3" })).TitleStyle);
    }
}
