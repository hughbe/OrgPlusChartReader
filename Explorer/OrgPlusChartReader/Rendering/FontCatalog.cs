using System.Text;

namespace OrgPlusChartReader.Rendering;

/// <summary>
/// Finds the TrueType face Windows would use for a face name, bold and italic, from font files on disk,
/// as Windows 95 with the core fonts would: proportional faces it doesn't have become Arial, fixed-pitch ones
/// (Courier, Fixedsys, Terminal) Courier New. Faces are read once and cached, so one catalog serves every chart.
/// </summary>
/// <remarks>
/// A file is found by the name macOS, Windows or Linux's <c>ttf-mscorefonts-installer</c> gives it, whatever its case.
/// Where Arial, Times New Roman or Courier New is missing, the Liberation font made to its widths stands in for it, and
/// Arial stands in for any other missing family. <see cref="MissingFamilies"/> lists the families whose own files
/// weren't found: a chart that uses one isn't laid out exactly as the program lays it out.
/// </remarks>
public sealed partial class FontCatalog
{
    internal static readonly Encoding Encoding = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    // Windows-1252 byte for each character up to U+2122 (the highest it encodes).
    private static readonly byte[] s_toWindows1252 = BuildWindows1252Table();

    private static readonly (string Name, bool Fixed)[] s_families =
    {
        ("Arial", false), ("Arial Black", false), ("Arial Narrow", false), ("Comic Sans MS", false),
        ("Courier New", true), ("Georgia", false), ("Impact", false), ("Tahoma", false), ("Times New Roman", false),
        ("Trebuchet MS", false), ("Verdana", false), ("Wingdings", false),
    };

    private static readonly HashSet<string> s_fixed =
        new(StringComparer.OrdinalIgnoreCase) { "COURIER", "COURIER NEW", "FIXEDSYS", "TERMINAL", "LUCIDA CONSOLE" };

    private readonly IReadOnlyList<string> _directories;
    private readonly Lazy<Dictionary<string, string>[]> _files;
    private readonly Dictionary<(string, bool, bool), FontFace> _cache = new();
    private readonly Dictionary<(string, bool, bool), FontFace> _byRequest = new();

    /// <summary>A catalog of the TrueType files in these directories, searched in order. Their subdirectories aren't searched.</summary>
    public FontCatalog(params IReadOnlyList<string> directories)
    {
        _directories = directories ?? throw new ArgumentNullException(nameof(directories));
        _files = new(() => ListFiles(_directories));
    }

    /// <summary>The font families offered to the program, in the order GDI lists them: the program's list of fonts.</summary>
    public static IReadOnlyList<string> Families { get; } = Array.ConvertAll(s_families, f => f.Name);

    /// <summary>The font families offered to the program, as Windows-1252 bytes.</summary>
    internal static byte[][] InstalledFamilyNames { get; } = Array.ConvertAll(s_families, f => Encoding.GetBytes(f.Name));

    /// <summary>The character set of an installed family (<c>LOGFONT.lfCharSet</c>): 2 for the symbol font, else 0.</summary>
    internal static int CharacterSet(int family) => s_families[family].Name == "Wingdings" ? 2 : 0;

    /// <summary>Whether a family is offered.</summary>
    internal static bool HasFamily(string name)
    {
        foreach (var (family, _) in s_families)
        {
            if (string.Equals(family, name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The face the program puts in place of one that isn't installed: the last family listed that isn't a symbol
    /// font (docs/rendering/text.md).
    /// </summary>
    internal static string Substitute => Array.FindLast(s_families, f => f.Name != "Wingdings").Name;

    /// <summary>The face the program draws text in for a face name, bold and italic.</summary>
    /// <exception cref="FileNotFoundException">Neither the family's file nor one for Arial was found.</exception>
    public FontFace GetFace(string name, bool bold, bool italic)
    {
        name ??= "";
        lock (_byRequest)
        {
            if (_byRequest.TryGetValue((name, bold, italic), out var known))
            {
                return known;
            }
        }

        var face = ResolveFace(name, bold, italic);
        lock (_byRequest)
        {
            _byRequest[(name, bold, italic)] = face;
        }

        return face;
    }

    /// <summary>The Windows-1252 byte GDI would draw a character as.</summary>
    internal static byte ToWindows1252(char c)
    {
        if (c < s_toWindows1252.Length)
        {
            byte b = s_toWindows1252[c];
            if (b != 0 || c == 0)
            {
                return b;
            }
        }

        return Encoding.GetBytes(new[] { c })[0];
    }

    private static byte[] BuildWindows1252Table()
    {
        var table = new byte[0x2123];
        var bytes = new byte[1];
        for (int b = 1; b < 256; b++)
        {
            bytes[0] = (byte)b;
            char c = Encoding.GetChars(bytes)[0];
            if (c < table.Length && table[c] == 0)
            {
                table[c] = (byte)b;
            }
        }

        return table;
    }

    private FontFace ResolveFace(string name, bool bold, bool italic)
    {
        string key = name.Trim();
        string family = "Arial";
        bool found = false;
        foreach (var (familyName, _) in s_families)
        {
            if (string.Equals(familyName, key, StringComparison.OrdinalIgnoreCase))
            {
                family = familyName;
                found = true;
                break;
            }
        }

        if (!found && s_fixed.Contains(key))
        {
            family = "Courier New";
        }

        lock (_cache)
        {
            if (_cache.TryGetValue((family, bold, italic), out var face))
            {
                return face;
            }

            string path = FindFile(family, bold, italic) ?? FindFile("Arial", bold, italic)
                ?? throw new FileNotFoundException(NotFoundMessage(family));
            bool fixedPitch = Array.Find(s_families, f => f.Name == family).Fixed;
            face = TrueType.Read(File.ReadAllBytes(path), family, fixedPitch, family == "Wingdings");
            _cache[(family, bold, italic)] = face;
            return face;
        }
    }
}
