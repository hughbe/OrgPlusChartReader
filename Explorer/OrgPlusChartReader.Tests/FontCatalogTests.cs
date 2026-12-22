using OrgPlusChartReader.Rendering;

namespace OrgPlusChartReader.Tests;

/// <summary>Finding the fonts by the names each system gives their files (docs/library.md#fonts).</summary>
public sealed class FontCatalogTests : IDisposable
{
    private static readonly string[] s_styles = ["", " Bold", " Italic", " Bold Italic"];

    private readonly string _directory = Directory.CreateTempSubdirectory("orgplus-fonts").FullName;

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    /// <summary>Copies an installed face under another file name, and gives its widths to compare with.</summary>
    private FontFace Copy(string family, int style, string fileName)
    {
        string source = Path.Combine("/System/Library/Fonts/Supplemental", family + s_styles[style] + ".ttf");
        File.Copy(source, Path.Combine(_directory, fileName));
        return FontCatalog.Installed.GetFace(family, (style & 1) != 0, (style & 2) != 0);
    }

    private static void AssertSame(FontFace expected, FontFace actual)
    {
        for (int b = 0; b < 256; b++)
        {
            Assert.Equal(expected.AdvanceWidth((byte)b), actual.AdvanceWidth((byte)b));
        }

        Assert.Equal((expected.WinAscent, expected.WinDescent, expected.AverageWidth),
            (actual.WinAscent, actual.WinDescent, actual.AverageWidth));
    }

    public static TheoryData<string, int, string> FileNames => new()
    {
        // Windows
        { "Arial", 0, "arial.ttf" }, { "Arial", 1, "arialbd.ttf" }, { "Arial", 2, "ariali.ttf" }, { "Arial", 3, "arialbi.ttf" },
        { "Arial Black", 0, "ariblk.ttf" }, { "Arial Narrow", 1, "ARIALNB.TTF" }, { "Comic Sans MS", 1, "comicbd.ttf" },
        { "Courier New", 0, "cour.ttf" }, { "Courier New", 3, "courbi.ttf" }, { "Georgia", 3, "georgiaz.ttf" },
        { "Impact", 0, "impact.ttf" }, { "Tahoma", 1, "tahomabd.ttf" }, { "Times New Roman", 1, "timesbd.ttf" },
        { "Trebuchet MS", 2, "trebucit.ttf" }, { "Verdana", 3, "verdanaz.ttf" }, { "Wingdings", 0, "wingding.ttf" },

        // Linux's ttf-mscorefonts-installer
        { "Arial", 3, "Arial_Bold_Italic.ttf" }, { "Times New Roman", 0, "Times_New_Roman.ttf" },
        { "Courier New", 1, "Courier_New_Bold.ttf" },

        // The Liberation fonts, which stand in
        { "Arial", 0, "LiberationSans-Regular.ttf" }, { "Times New Roman", 3, "LiberationSerif-BoldItalic.ttf" },
        { "Courier New", 1, "LiberationMono-Bold.ttf" },
    };

    [Theory]
    [MemberData(nameof(FileNames))]
    public void FindsAFaceByItsFileName(string family, int style, string fileName)
    {
        if (!OperatingSystem.IsMacOS())
        {
            return; // The files copied are macOS's.
        }

        var expected = Copy(family, style, fileName);

        AssertSame(expected, new FontCatalog(_directory).GetFace(family, (style & 1) != 0, (style & 2) != 0));
    }

    [Fact]
    public void AFamilysOwnFileComesBeforeItsStandIn()
    {
        if (!OperatingSystem.IsMacOS())
        {
            return;
        }

        Copy("Verdana", 0, "LiberationSans-Regular.ttf");
        var arial = Copy("Arial", 0, "arial.ttf");

        var catalog = new FontCatalog(_directory);

        AssertSame(arial, catalog.GetFace("Arial", bold: false, italic: false));
        AssertSame(arial, catalog.GetFace("Verdana", bold: false, italic: false));
        Assert.DoesNotContain("Arial", catalog.MissingFamilies);
        Assert.Contains("Verdana", catalog.MissingFamilies);
    }

    [Fact]
    public void SaysWhereItLookedWhenThereAreNoFonts()
    {
        var catalog = new FontCatalog(_directory);

        Assert.Equal(FontCatalog.Families, catalog.MissingFamilies);
        var error = Assert.Throws<FileNotFoundException>(() => catalog.GetFace("Georgia", bold: false, italic: false));
        Assert.Contains("Georgia", error.Message);
        Assert.Contains(_directory, error.Message);
    }

    /// <summary>The fonts of the computer the tests run on. macOS has every family; Windows may lack Arial Narrow.</summary>
    [Fact]
    public void Installed_FindsTheFamilies()
    {
        if (OperatingSystem.IsMacOS())
        {
            Assert.Empty(FontCatalog.Installed.MissingFamilies);
        }
        else if (OperatingSystem.IsWindows())
        {
            Assert.DoesNotContain("Arial", FontCatalog.Installed.MissingFamilies);
            Assert.DoesNotContain("Times New Roman", FontCatalog.Installed.MissingFamilies);
        }
        else if (!Directory.Exists("/usr/share/fonts/truetype/liberation"))
        {
            return; // CI installs the Liberation fonts on Linux.
        }

        var face = FontCatalog.Installed.GetFace("Arial", bold: false, italic: false);
        Assert.Equal((2048, 1366), (face.UnitsPerEm, face.AdvanceWidth((byte)'A')));
        var chart = OrganizationChart.New();
        chart.TopBox!.Name = "Ann Lee";
        ProgramSave.Apply(chart, FontCatalog.Installed);
        Assert.NotEmpty(ChartLayout.Compute(chart, FontCatalog.Installed).Draw().ToPng(dpi: 96));
    }
}
