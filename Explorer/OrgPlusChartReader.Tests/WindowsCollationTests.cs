namespace OrgPlusChartReader.Tests;

/// <summary>
/// WindowsCollation against Windows: the CompareStringA cases Wine's tests check on Windows (dlls/kernel32/tests/locale.c),
/// and names as lstrcmpiA compares them (docs/format/text.md#with-names).
/// </summary>
public class WindowsCollationTests
{
    private static int Compare(string a, string b, bool ignoreCase = false) =>
        Math.Sign(WindowsCollation.Compare(Ansi(a), Ansi(b), ignoreCase));

    private static byte[] Ansi(string text) => text.Select(c => (byte)c).ToArray();

    [Theory]
    [InlineData("-o", "/m", 1)]
    [InlineData("/m", "-o", -1)]
    [InlineData("'o", "/m", 1)]
    [InlineData("'o", "-o", -1)]
    [InlineData("'", "-", -1)]
    [InlineData("a-", "a", 1)]
    [InlineData("a'", "a", 1)]
    [InlineData("`o", "/m", 1)]
    [InlineData("`o", "-m", -1)]
    [InlineData("-m", "`o", 1)]
    [InlineData("Æ", "AE", 0)]
    [InlineData("ABCî", "ABCÿ", -1)]
    public void WordSort_MatchesWindows(string a, string b, int expected) => Assert.Equal(expected, Compare(a, b));

    [Theory]
    [InlineData("#", ".", -1)]
    [InlineData("_", ".", 1)]
    [InlineData("\u0002", "\u0001", 1)]
    public void IgnoringCase_MatchesWindows(string a, string b, int expected) => Assert.Equal(expected, Compare(a, b, ignoreCase: true));

    [Theory]
    [InlineData("Straße", "STRASSE")]
    [InlineData("Émile", "éMILE")]
    [InlineData("Þor", "THOR")]
    [InlineData("\u008Aarka", "\u009AARKA")] // Š and š
    [InlineData("\u008Cuvre", "oeUVRE")] // Œ
    [InlineData("ÿ", "\u009F")] // ÿ and Ÿ
    public void Names_Equal(string a, string b) => Assert.Equal(0, Compare(a, b, ignoreCase: true));

    [Theory]
    [InlineData("émile", "emile")] // accents count
    [InlineData("Anne-Marie", "AnneMarie")] // so do hyphens and apostrophes, after the letters
    [InlineData("O'Neil", "ONeil")]
    [InlineData("a­b", "ab")] // and the soft hyphen
    [InlineData("ª", "a")]
    [InlineData("ð", "d")]
    [InlineData("Ann ", "Ann")]
    [InlineData("Jo²", "jo2")] // ignoring case keeps a superscript's case bits 1 and 2 ([MS-UCODEREF] CASE_UPPER_MASK)
    public void Names_Differ(string a, string b) => Assert.NotEqual(0, Compare(a, b, ignoreCase: true));
}
