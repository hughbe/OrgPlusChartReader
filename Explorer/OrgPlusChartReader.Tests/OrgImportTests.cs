using System.Text;
using OrgPlusChartReader.Rendering;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// <see cref="OrgPlusImport"/> against the program: each <c>.ORG</c> file in Samples/Generated/Org beside the chart the
/// program saved after importing it, record by record. Set ORGPLUS_ORG_CORPUS to a folder Harness/orgharness/orgcorpus.py
/// filled to run the same comparison over it, and ORGPLUS_ORG_CORPUS_REPORT to a file path to have every difference
/// written there.
/// </summary>
public class OrgImportTests
{
    public static IEnumerable<object[]> Samples() =>
        Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Generated", "Org"), "*.org")
            .Where(p => !Path.GetFileName(p).Contains(" 2."))
            .Select(p => new object[] { Path.GetFileNameWithoutExtension(p) })
            .OrderBy(p => (string)p[0], StringComparer.Ordinal);

    [Theory]
    [MemberData(nameof(Samples))]
    public void Import_WritesWhatTheProgramSaves(string name)
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "Generated", "Org");
        var differences = Differences(File.ReadAllBytes(Path.Combine(folder, name + ".org")),
            File.ReadAllBytes(Path.Combine(folder, name + ".opx")));
        Assert.True(differences.Count == 0, string.Join("\n", differences.Take(20)));
    }

    [Fact]
    public void Corpus_MatchesTheProgram()
    {
        string? folder = Environment.GetEnvironmentVariable("ORGPLUS_ORG_CORPUS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        var report = new List<string>();
        int count = 0;
        foreach (string org in Directory.EnumerateFiles(folder, "*.org").OrderBy(p => p, StringComparer.Ordinal))
        {
            string opx = Path.ChangeExtension(org, ".opx");
            if (!File.Exists(opx) || Path.GetFileName(org).Contains(" 2."))
            {
                continue;
            }

            count++;
            List<string> differences;
            try
            {
                differences = Differences(File.ReadAllBytes(org), File.ReadAllBytes(opx));
            }
            catch (Exception e)
            {
                differences = new List<string> { e.GetType().Name + ": " + e.Message };
            }

            if (differences.Count > 0)
            {
                report.Add($"{Path.GetFileName(org)}: {differences.Count} differences, first {differences[0]}");
                report.AddRange(differences.Skip(1).Take(5).Select(d => "    " + d));
            }
        }

        string? reportPath = Environment.GetEnvironmentVariable("ORGPLUS_ORG_CORPUS_REPORT");
        if (!string.IsNullOrEmpty(reportPath))
        {
            File.WriteAllLines(reportPath, report);
        }

        Assert.True(count > 0);
        Assert.True(report.Count == 0, string.Join("\n", report.Take(60)));
    }

    // The cases below are the harness's (Harness/tests/test_findings.py), each measured on the program.
    private static readonly Dictionary<int, string> s_shown = new()
    {
        [0x2E] = "1", [0x07] = "1", [0x08] = "1", [0x09] = "1", [0x12] = "1", [0x15] = "1", [0x1B] = "1",
    };

    /// <summary>Records from "name:id:manager:kind:drop,…", empty parts left out.</summary>
    private static IEnumerable<string[]> Spec(string spec) => spec.Split(',').Select(part =>
    {
        var p = part.Split(':').Concat(Enumerable.Repeat("", 4)).ToArray();
        var fields = new Dictionary<int, string> { [1] = p[1], [2] = p[2], [5] = p[3], [6] = p[4] }
            .Where(f => f.Value.Length > 0).ToDictionary(f => f.Key, f => f.Value);
        return OrgPlusChartTests.Record(fields, new[] { p[0] });
    });

    private static OrganizationChart Import(string spec, Dictionary<int, string>? items = null) =>
        Import(Spec(spec), items);

    private static OrganizationChart Import(IEnumerable<string[]> records, Dictionary<int, string>? items = null)
    {
        var all = new Dictionary<int, string>(s_shown);
        foreach (var (k, v) in items ?? new Dictionary<int, string>())
        {
            all[k] = v;
        }

        return new OrganizationChart(OrgPlusImport.ToOpx(new OrgPlusChart(OrgPlusChartTests.Build(all, records))));
    }

    private static IEnumerable<OrganizationChartRecord> Walk(IEnumerable<OrganizationChartRecord> records)
    {
        foreach (var record in records)
        {
            yield return record;
            if (record is OrganizationChartSubstream section)
            {
                foreach (var inner in Walk(section.Records))
                {
                    yield return inner;
                }
            }
        }
    }

    /// <summary>Each group as its boxes' first texts and its line records, "segment=style", in file order.</summary>
    private static List<string> Groups(OrganizationChart chart)
    {
        var groups = new List<(List<string> Names, List<string> Lines)>();
        bool box = false;
        foreach (var record in Walk(chart.Records))
        {
            switch (record.Id)
            {
                case OrganizationChartRecordId.Group:
                    groups.Add((new List<string>(), new List<string>()));
                    break;
                case OrganizationChartRecordId.Box:
                    box = true;
                    break;
                case OrganizationChartRecordId.Text when box && groups.Count > 0:
                    groups[^1].Names.Add(Encoding.ASCII.GetString(record.Bytes, 0, record.Bytes.Length - 1));
                    box = false;
                    break;
                case OrganizationChartRecordId.Line when groups.Count > 0 && BitConverter.ToUInt16(record.Bytes, 6) > 0:
                    groups[^1].Lines.Add($"{BitConverter.ToUInt16(record.Bytes, 6)}={BitConverter.ToUInt16(record.Bytes, 2)}");
                    break;
            }
        }

        return groups.Select(g => string.Join(" ", g.Names) + (g.Lines.Count > 0 ? " | " + string.Join(" ", g.Lines) : ""))
            .OrderBy(g => g, StringComparer.Ordinal).ToList();
    }

    [Theory]
    // docs/format/org.md#assistants: a row re-numbers the lines when neither side's branches reach deeper.
    [InlineData("", "A:1::0:0,S:2:1:2:2,C:3:1:0:0,D:4:1:0:1", "A;C D | 1=0;S | 1=3")]
    // The assistant's branch reaches deeper: the group below keeps the whole group's lines.
    [InlineData("", "A:1::0:0,S:2:1:2:2,C:3:1:0:0,D:4:1:0:1,X:9:2:0:1", "A;C D | 1=3 2=0;S | 1=3;X")]
    // The other boxes' branches reach deeper: the assistant keeps the first line.
    [InlineData("", "A:1::0:0,C:3:1:0:2,D:4:1:0:0,S:2:1:2:1,X:9:3:0:1", "A;C D | 1=3 2=0;S | 1=3;X")]
    // A stack moves nothing.
    [InlineData("3", "A:1::0:0,B:7:1:0:1,S:2:7:2:2,C:3:7:0:0,D:4:7:0:1", "A;B;C D | 1=3 2=0;S | 1=3")]
    [InlineData("3", "A:1::0:0,B:7:1:0:1,C:3:7:0:2,D:4:7:0:0,S:2:7:2:1", "A;B;C D | 1=3 2=0;S | 1=3")]
    // docs/format/org.md#hidden-boxes: an only subordinate takes the place with no line of its own; a stack keeps the
    // hidden box's line; a hidden box's assistant below assistants joins them.
    [InlineData("", "A:1::0:1,H:4:1:1:0,C:6:1:0:0,O:8:4:0:0,P:9:4:0:2", "A;O P C | 1=0 2=3 3=0")]
    [InlineData("", "A:1::0:1,C:6:1:0:0,H:4:1:1:0,O:8:4:0:0", "A;C O | 1=0")]
    [InlineData("3", "A:1::0:1,B:2:1:0:1,H:3:2:1:0,C:4:2:0:0,D:5:2:0:2", "A;B;C D | 1=0 2=0 3=3")]
    [InlineData("", "A:1::0:1,S:2:1:2:0,H:3:1:1:0,T:4:3:2:2", "A;S T | 1=0")]
    // docs/format/org.md#the-tree: orphans go under the first box without subordinates in the reader's group order.
    [InlineData("", "A:1::0:1,B:2:1:0:1,C:3:1:0:1,X:5:3:0:1,D:4:9:0:1", "A;B C;D;X")]
    public void Import_GroupsAndLines(string lowest, string spec, string expected)
    {
        var items = lowest.Length > 0 ? new Dictionary<int, string> { [0x0F] = lowest } : null;
        Assert.Equal(expected.Split(';').OrderBy(g => g, StringComparer.Ordinal), Groups(Import(spec, items)));
    }

    [Fact]
    public void Import_OrphanTakesNoStyleFromItsNewManager()
    {
        var records = new[]
        {
            OrgPlusChartTests.Record(new Dictionary<int, string> { [1] = "1", [12] = "3", [13] = "1" }, new[] { "A" }),
            OrgPlusChartTests.Record(new Dictionary<int, string> { [1] = "9", [2] = "3" }, new[] { "O" }),
        };
        var styles = Walk(Import(records).Records).Where(r => r.Id == OrganizationChartRecordId.GroupLayout)
            .Select(r => BitConverter.ToUInt16(r.Bytes, 12));
        Assert.Equal(new ushort[] { 0, 0 }, styles);
    }

    [Theory]
    // docs/format/org.md#box-styles: a box with no border keeps the dashed line of the record before it.
    [InlineData("0", new[] { 0, 2, 0, 1, 0 }, new[] { 1, 4, 1, 1, 1 })]
    [InlineData("0", new[] { 0, 2, 7, 0, 3, 0 }, new[] { 1, 4, 4, 1, 1, 1 })]
    [InlineData("7", new[] { 0, 2, 0, 6, 0 }, new[] { 1, 4, 4, 1, 1 })]
    public void Import_NoBorderKeepsTheDashedLine(string chartStyle, int[] styles, int[] lines)
    {
        var records = styles.Select((style, i) => OrgPlusChartTests.Record(new Dictionary<int, string>
        {
            [1] = (i + 1).ToString(), [2] = i == 0 ? "0" : "1", [7] = style.ToString(), [8] = style == 0 ? "0" : "1",
        }, new[] { "B" + i }));
        var borders = Walk(Import(records, new Dictionary<int, string> { [0x22] = chartStyle }).Records)
            .Where(r => r.Id == OrganizationChartRecordId.Border).Select(r => (int)BitConverter.ToUInt16(r.Bytes, 8)).ToList();
        Assert.Equal(lines, borders.Skip(borders.Count - lines.Length));
    }

    [Fact]
    public void Import_FieldsOutsideTheMarkersAlignBySide()
    {
        // docs/format/org.md#text-alignment: item 0x29 puts fields 6 and 7 on one line, 6 on the left and 7 on the right.
        var records = new[] { OrgPlusChartTests.Record(new Dictionary<int, string> { [1] = "1" }, new[] { "Ann", "Six", "", "Seven" }) };
        var alignment = new Dictionary<string, int>();
        string? text = null;
        foreach (var record in Walk(Import(records, new Dictionary<int, string> { [0x29] = "1", [0x28] = "1" }).Records))
        {
            if (record.Id == OrganizationChartRecordId.Text)
            {
                text = Encoding.ASCII.GetString(record.Bytes, 0, record.Bytes.Length - 1);
            }
            else if (record.Id == OrganizationChartRecordId.TextStyle && BitConverter.ToUInt16(record.Bytes, 0) == 7 && text != null)
            {
                alignment[text] = BitConverter.ToUInt16(record.Bytes, 2);
            }
        }

        Assert.Equal((0, 2, 1), (alignment["Six"], alignment["Seven"], alignment["Ann"]));
    }

    [Fact]
    public void KeptFields_SkipFieldsNoBoxFillsAndNumberNewOnesLowestFirst()
    {
        // docs/format/versions.md#the-four-fields-kept: fields 0-3 are shown but only 0 and 2 are filled.
        var chart = new OrgPlusChart(OrgPlusChartTests.Build(s_shown,
            new[] { OrgPlusChartTests.Record(new Dictionary<int, string> { [1] = "1" }, new[] { "Ann", "", "", "", "Clerk" }) }));
        var kept = OrgPlusImport.GetKeptFields(chart);
        Assert.Equal(new[] { (0, "Name", false), (2, "Title", false), (1, "Comment 1", true), (3, "Comment 2", true) },
            kept.Select(k => (k.Field, k.Name, k.IsNew)));
    }

    /// <summary>
    /// The differences between the chart <see cref="OrgPlusImport"/> writes for <paramref name="org"/> and the chart the
    /// program saved: every record compared byte for byte but those the program works out when it lays the chart out (the
    /// page anchor in 0x0022 and the segment count in 0x0042) and a silent position's leftover box size.
    /// </summary>
    internal static List<string> Differences(byte[] org, byte[] saved)
    {
        var ours = new OrganizationChart(OrgPlusImport.ToOpx(new OrgPlusChart(org)));
        Assert.True(ours.IsChecksumValid);
        var theirs = new OrganizationChart(saved);
        var differences = new List<string>();
        Compare(ours.Records, theirs.Records, "", differences);
        return differences;
    }

    private static void Compare(IReadOnlyList<OrganizationChartRecord> ours, IReadOnlyList<OrganizationChartRecord> theirs,
        string path, List<string> differences)
    {
        for (int i = 0; i < Math.Max(ours.Count, theirs.Count); i++)
        {
            if (differences.Count > 40)
            {
                return;
            }

            var a = i < ours.Count ? ours[i] : null;
            var b = i < theirs.Count ? theirs[i] : null;
            string here = $"{path}/{i}:{(int)(b ?? a)!.Id:X4}";
            if (a == null || b == null || a.Id != b.Id)
            {
                differences.Add($"{here}: ours {Describe(a)}, the program's {Describe(b)}");
                if (a?.Id != b?.Id)
                {
                    return; // the rest of the section is out of step
                }

                continue;
            }

            if (a is OrganizationChartSubstream sa && b is OrganizationChartSubstream sb)
            {
                Compare(sa.Records, sb.Records, here, differences);
                continue;
            }

            if (a.Id == OrganizationChartRecordId.Footer)
            {
                continue;
            }

            byte[] x = Masked(a, i, ours), y = Masked(b, i, theirs);
            if (!x.AsSpan().SequenceEqual(y))
            {
                differences.Add($"{here}: ours {Hex(x)}, the program's {Hex(y)}");
            }
        }
    }

    private static byte[] Masked(OrganizationChartRecord record, int index, IReadOnlyList<OrganizationChartRecord> siblings)
    {
        var bytes = (byte[])record.Bytes.Clone();
        void Clear(int from, int count)
        {
            for (int i = from; i < Math.Min(bytes.Length, from + count); i++)
            {
                bytes[i] = 0;
            }
        }

        switch (record.Id)
        {
            case OrganizationChartRecordId.PageSetup:
                Clear(36, 8);
                break;
            case OrganizationChartRecordId.GroupLayout:
                Clear(10, 2);
                break;
            case OrganizationChartRecordId.BoxLayout when index > 2 && siblings[index - 3] is BoxRecord { Type: BoxRecord.BoxType.SilentPosition }:
                Clear(6, 4);
                break;
        }

        return bytes;
    }

    private static string Describe(OrganizationChartRecord? record) => record == null
        ? "nothing"
        : record is OrganizationChartSubstream ? $"section {(int)record.Id:X4}" : $"{(int)record.Id:X4} {Hex(record.Bytes)}";

    private static string Hex(byte[] bytes)
    {
        var text = new StringBuilder();
        foreach (byte b in bytes.Take(48))
        {
            text.Append(b.ToString("x2"));
        }

        if (bytes.Length > 48)
        {
            text.Append('…');
        }

        if (bytes.Length >= 3 && bytes.Take(bytes.Length - 1).All(c => c >= 0x20 && c < 0x7F) && bytes[^1] == 0)
        {
            text.Append(" \"").Append(Encoding.ASCII.GetString(bytes, 0, bytes.Length - 1)).Append('"');
        }

        return text.ToString();
    }
}
