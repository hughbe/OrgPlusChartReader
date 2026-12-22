namespace OrgPlusChartReader.Rendering;

public sealed partial class FontCatalog
{
    /// <summary>
    /// What the files of a family are called, without spaces, underscores, hyphens or the extension: its plain, bold,
    /// italic and bold italic files on Windows, and the Liberation font with its widths. macOS and Linux's
    /// <c>ttf-mscorefonts-installer</c> name a file after its family and style, which needs no table.
    /// </summary>
    private static readonly Dictionary<string, (string[] Windows, string? Liberation)> s_fileNames = new()
    {
        ["Arial"] = (["arial", "arialbd", "ariali", "arialbi"], "liberationsans"),
        ["Arial Black"] = (["ariblk"], null),
        ["Arial Narrow"] = (["arialn", "arialnb", "arialni", "arialnbi"], "liberationsansnarrow"),
        ["Comic Sans MS"] = (["comic", "comicbd"], null),
        ["Courier New"] = (["cour", "courbd", "couri", "courbi"], "liberationmono"),
        ["Georgia"] = (["georgia", "georgiab", "georgiai", "georgiaz"], null),
        ["Impact"] = (["impact"], null),
        ["Tahoma"] = (["tahoma", "tahomabd"], null),
        ["Times New Roman"] = (["times", "timesbd", "timesi", "timesbi"], "liberationserif"),
        ["Trebuchet MS"] = (["trebuc", "trebucbd", "trebucit", "trebucbi"], null),
        ["Verdana"] = (["verdana", "verdanab", "verdanai", "verdanaz"], null),
        ["Wingdings"] = (["wingding"], null),
    };

    private static readonly string[] s_styles = ["", "bold", "italic", "bolditalic"];

    /// <summary>
    /// The fonts installed on this computer: from macOS's font directories, from Windows's for the computer and for the
    /// user, or from Linux's <c>/usr/share/fonts</c>, <c>/usr/local/share/fonts</c>, <c>~/.local/share/fonts</c> and
    /// <c>~/.fonts</c> with their subdirectories. The files are listed when the first face is asked for.
    /// </summary>
    public static FontCatalog Installed => InstalledCatalog.Instance;

    private static class InstalledCatalog
    {
        internal static readonly FontCatalog Instance = new(InstalledDirectories());
    }

    /// <summary>The families of <see cref="Families"/> with no file of their own here. Another font stands in for each.</summary>
    public IReadOnlyList<string> MissingFamilies =>
        Array.FindAll([.. Families], family => FindOwnFile(family, bold: false, italic: false) is null);

    private static List<string> InstalledDirectories()
    {
        if (OperatingSystem.IsMacOS())
        {
            return ["/System/Library/Fonts/Supplemental", "/Library/Fonts", "/System/Library/Fonts"];
        }

        if (OperatingSystem.IsWindows())
        {
            return
            [
                Environment.GetFolderPath(Environment.SpecialFolder.Fonts),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Microsoft", "Windows", "Fonts"),
            ];
        }

        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var directories = new List<string>();
        foreach (string root in new[]
        {
            "/usr/share/fonts", "/usr/local/share/fonts", Path.Combine(home, ".local/share/fonts"), Path.Combine(home, ".fonts"),
        })
        {
            directories.Add(root);
            if (Directory.Exists(root))
            {
                directories.AddRange(Directory.EnumerateDirectories(root, "*",
                    new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true })
                    .Order(StringComparer.Ordinal));
            }
        }

        return directories;
    }

    /// <summary>Each directory's TrueType files by <see cref="Simplify">simplified name</see>.</summary>
    private static Dictionary<string, string>[] ListFiles(IReadOnlyList<string> directories)
    {
        var options = new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive, IgnoreInaccessible = true };
        var files = new Dictionary<string, string>[directories.Count];
        for (int i = 0; i < files.Length; i++)
        {
            files[i] = new(StringComparer.OrdinalIgnoreCase);
            if (Directory.Exists(directories[i]))
            {
                foreach (string path in Directory.EnumerateFiles(directories[i], "*.ttf", options))
                {
                    files[i].TryAdd(Simplify(Path.GetFileNameWithoutExtension(path)), path);
                }
            }
        }

        return files;
    }

    private static string Simplify(string name) => name.Replace(" ", "").Replace("_", "").Replace("-", "");

    private string? FindFile(string family, bool bold, bool italic) =>
        FindOwnFile(family, bold, italic) ?? FindStandIn(family, bold, italic);

    /// <summary>The family's own file for a style or, where it has none, for the style without italic, then its plain one.</summary>
    private string? FindOwnFile(string family, bool bold, bool italic)
    {
        string name = Simplify(family);
        string[] windows = s_fileNames[family].Windows;
        int style = (bold ? 1 : 0) + (italic ? 2 : 0);
        return Find(style) ?? Find(style & 1) ?? Find(0);

        string? Find(int style)
        {
            foreach (var files in _files.Value)
            {
                if (files.TryGetValue(name + s_styles[style], out string? path)
                    || (style < windows.Length && files.TryGetValue(windows[style], out path)))
                {
                    return path;
                }
            }

            return null;
        }
    }

    private string? FindStandIn(string family, bool bold, bool italic)
    {
        if (s_fileNames[family].Liberation is { } name)
        {
            name += bold || italic ? s_styles[(bold ? 1 : 0) + (italic ? 2 : 0)] : "regular";
            foreach (var files in _files.Value)
            {
                if (files.TryGetValue(name, out string? path))
                {
                    return path;
                }
            }
        }

        return null;
    }

    private string NotFoundMessage(string family) =>
        $"No TrueType file was found for {family}, or for Arial, which stands in for a missing family. Install " +
        "Microsoft's core fonts, or the Liberation fonts, or give the directory that holds them to " +
        $"new FontCatalog(directory). Searched: {string.Join(", ", _directories)}.";
}
