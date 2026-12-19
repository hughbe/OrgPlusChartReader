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
                    groups[^1].Names.Add(Encoding.ASCII.GetString(record.Payload.ToArray(), 0, record.Payload.ToArray().Length - 1));
                    box = false;
                    break;
                case OrganizationChartRecordId.Line when groups.Count > 0 && BitConverter.ToUInt16(record.Payload.ToArray(), 6) > 0:
                    groups[^1].Lines.Add($"{BitConverter.ToUInt16(record.Payload.ToArray(), 6)}={BitConverter.ToUInt16(record.Payload.ToArray(), 2)}");
                    break;
            }
        }

        return groups.Select(g => string.Join(" ", g.Names) + (g.Lines.Count > 0 ? " | " + string.Join(" ", g.Lines) : ""))
            .OrderBy(g => g, StringComparer.Ordinal).ToList();
    }

    [Theory]
    // docs/format/org.md#moving-lines: a row moves the group below's lines down over the assistants.
    [InlineData("", "A:1::0:0,S:2:1:2:2,C:3:1:0:0,D:4:1:0:1", "A;C D | 1=0;S | 1=3")]
    // Branches below make no difference: each side keeps its own boxes' lines.
    [InlineData("", "A:1::0:0,S:2:1:2:2,C:3:1:0:0,D:4:1:0:1,X:9:2:0:1", "A;C D | 1=0;S | 1=3;X")]
    [InlineData("", "A:1::0:0,C:3:1:0:2,D:4:1:0:0,S:2:1:2:1,X:9:3:0:1", "A;C D | 1=3 2=0;S;X")]
    // A stack moves nothing.
    [InlineData("3", "A:1::0:0,B:7:1:0:1,S:2:7:2:2,C:3:7:0:0,D:4:7:0:1", "A;B;C D | 1=3 2=0;S | 1=3")]
    [InlineData("3", "A:1::0:0,B:7:1:0:1,C:3:7:0:2,D:4:7:0:0,S:2:7:2:1", "A;B;C D | 1=3 2=0;S | 1=3")]
    // Pairs lay out 1 + k + (k - 1) / 2 segments, so the lines past those stay where they were.
    [InlineData("5", "A:1::0:1,M:2:1:0:1,B:3:2:0:2,S:4:2:2:0", "A;B | 1=3 2=0;M;S | 1=0")]
    [InlineData("5", "A:1::0:1,M:2:1:0:1,S:4:2:2:0,B:3:2:0:2", "A;B | 1=3 2=3;M;S | 1=0")]
    [InlineData("5", "A:1::0:1,M:2:1:0:1,B:3:2:0:2,S:4:2:2:0,T:5:2:2:2,U:6:2:2:0", "A;B | 1=3 3=3 4=0;M;S T U | 1=0 2=3 3=0")]
    [InlineData("5", "A:1::0:1,M:2:1:0:1,B:3:2:0:2,S:4:2:2:0,C:5:2:0:0", "A;B C | 1=3 2=0;M;S | 1=0")]
    // docs/format/org.md#hidden-boxes: an only subordinate takes the place with the default line; a stack keeps the
    // hidden box's line; a hidden box's assistant below assistants joins them.
    [InlineData("", "A:1::0:1,H:4:1:1:0,C:6:1:0:0,O:8:4:0:0,P:9:4:0:2", "A;O P C | 1=0 2=3 3=0")]
    [InlineData("", "A:1::0:1,C:6:1:0:0,H:4:1:1:0,O:8:4:0:0", "A;C O | 1=0")]
    [InlineData("3", "A:1::0:1,B:2:1:0:1,H:3:2:1:0,C:4:2:0:0,D:5:2:0:2", "A;B;C D | 1=0 2=0 3=3")]
    [InlineData("", "A:1::0:1,S:2:1:2:0,H:3:1:1:0,T:4:3:2:2", "A;S T | 1=0")]
    // Subordinates take the lines their own group's layout gave them.
    [InlineData("", "A:2,B:3:2,C:4:3,D:5:3:1,E:6:5,F:7:5", "A;B | 1=0;C E F | 1=0 2=0 3=0")]
    // In a group whose boxes are all hidden, the first one's subordinates take its place, the later ones go at their end ...
    [InlineData("", "A:1,C:3:1,D:4:3:1,E:5:3:1,H:8:4,J:9:5", "A;C | 1=0;H J | 1=0")]
    [InlineData("", "A:1,C:3:1,D:4:3:1,E:5:3:1,H:8:4,K:7:4,J:9:5,L:10:5", "A;C | 1=0;H K J L | 1=0 2=0 3=0 4=0")]
    // ... below an assistant group's silent position ...
    [InlineData("", "A:2,B:3:2,C:5:3:1,D:6:5:2,E:8:3:1,F:9:8,H:10:8", "A;B | 1=0;D | 1=0;F H | 1=0 2=0")]
    [InlineData("", "A:2,B:3:2,C:5:3:1,D:6:5:2,G:7:5,E:8:3:1,F:9:8,K:4:3:1,L:11:4", "A;B | 1=0;D | 1=0;G F L | 1=0")]
    // ... and later assistants are lost.
    [InlineData("", "A:2,B:3:2,E:8:3:1,F:9:8,H:10:8,C:5:3:1,D:6:5:2", "A;B | 1=0;F H | 1=0 2=0")]
    // Assistants joining assistants take their own group's laid-out lines.
    [InlineData("", "A:2,B:3:2,C:4:3:2,G:9:3:2,D:5:3:1,E:6:5:2,F:7:5:2,H:8:5:2", "A;B | 1=0;C G E F H | 1=0 2=0 3=0 4=0")]
    // The hidden boxes go before the assistants move.
    [InlineData("", "A:2,B:3:2,C:4:3:2,D:5:3:1,E:7:5,F:8:5:2,G:9:3", "A;B | 1=0;C F | 1=0;G E | 1=0")]
    // Ordinary subordinates go in before another hidden box's assistants move.
    [InlineData("", "A:2,B:3:2:1,C:4:3:2,D:10:2,E:13:2:1,F:14:13,G:18:13", "A;C | 1=0;D F G | 1=0 2=0")]
    // A hidden box has assistants when its subordinates are assistants once the branches below it are done.
    [InlineData("", "A:2,B:3:2:1,C:4:3:2,D:10:2,E:13:2:1,F:14:13:1,G:15:14:2", "A;C G | 1=0;D | 1=0")]
    // In a group whose boxes are all hidden with a target that isn't an assistant group, the branch is lost when the
    // first later hidden box with assistants has other subordinates too; when the group's manager isn't hidden, or is a
    // silent position, the pass then stops, ...
    [InlineData("", "A:2,B:3:2:1,C:4:3,D:12:2:1,E:13:12:2,F:15:12", "A")]
    [InlineData("", "A:2,P:3:2,H:4:3:1,C:5:4,D:6:3:1,E:7:6:2,F:8:6,Q:9:2:1,Z:10:9", "A;P Q | 1=0 2=0;Z | 1=0")]
    [InlineData("", "A:2,R:11:2,P:3:11,H:4:3:1,C:5:4,D:6:3:1,E:7:6:2,F:8:6,Q:9:11:1", "A;R | 1=0;P Q | 1=0 2=0")]
    [InlineData("", "A:2,R:11:2,Q:9:11:1,Z:10:9,P:3:2,H:4:3:1,C:5:4,D:6:3:1,E:7:6:2,F:8:6", "A;R P | 1=0 2=0;Z | 1=0")]
    [InlineData("", "A:2,P:3:2,K:13:3:1,M:14:13,H:4:3:1,C:5:4,D:6:3:1,E:7:6:2,F:8:6", "A;P | 1=0")]
    [InlineData("", "A:2,H1:18:2:1,H2:19:18:1,X:20:19,S:21:18:2,H3:25:18:1,T:26:25:2,U:27:25", "A;H1 | 1=0;S | 1=0")]
    // ... and when it is hidden the pass goes on, the manager having no subordinates.
    [InlineData("", "A:2,P:3:2:1,H:4:3:1,C:5:4,D:6:3:1,E:7:6:2,F:8:6,Q:9:2:1,Z:10:9", "A;Z | 1=0")]
    [InlineData("", "A:2,Q:9:2:1,Z:10:9,P:3:2:1,H:4:3:1,C:5:4,D:6:3:1,E:7:6:2,F:8:6,W:30:2:1,V:31:30", "A;Z V | 1=0")]
    [InlineData("", "A:2,Q:9:2:1,Z:10:9,R:11:2,P:3:11:1,H:4:3:1,C:5:4,D:6:3:1,E:7:6:2,F:8:6", "A;Z R | 2=0")]
    // ... but only that box's assistants once it has lost assistants alone.
    [InlineData("", "A:2,B:3:2:1,C:4:3,H:8:2:1,O:10:8:2,D:12:2:1,E:13:12:2,F:15:12", "A;C F | 1=0")]
    // Below an assistant group's silent position, the target gathers the later hidden boxes' subordinates before it
    // joins the assistants above.
    [InlineData("", "A:2,B:3:2,C:4:3:2,D:5:3:1,E:6:5:2,F:7:5,G:8:3:1,H:9:8", "A;B | 1=0;C E | 1=0;F H | 1=0")]
    [InlineData("", "A:2,B:4:2:1,O:6:4:2,X:10:2:2,D:16:2:1,E:18:16:2,E2:19:16:2", "A;X O E E2 | 1=0 2=0 3=0")]
    // In a group not all hidden, the first hidden box with assistants makes its subordinates the target for the later
    // ones'; the group's other boxes go in ahead of those below the target's silent position.
    [InlineData("", "A:2,B:3:2:1,C:4:3,S:8:3:2,K:14:2,H:15:2:1,T:16:15:2,U:17:15", "A;S T | 1=0;K C U | 1=0 2=0")]
    [InlineData("", "A:2,B:3:2:1:1,C:4:3:0:2,S:8:3:2:1,K:14:2:0:1,H:15:2:1:1,T:16:15:2:1,U:17:15:0:1", "A;S T;K C U | 2=3")]
    // docs/format/org.md#the-tree: orphans go under the first box without subordinates in the reader's group order ...
    [InlineData("", "A:1::0:1,B:2:1:0:1,C:3:1:0:1,X:5:3:0:1,D:4:9:0:1", "A;B C;D;X")]
    // ... a group for each missing manager id, one at a time, so a later one can go under an earlier one.
    [InlineData("", "A:2::0:0,B:6:5:2:0,C:18:16:2:0", "A;B | 1=0;C | 1=0")]
    [InlineData("", "A:2::0:0,X:3:2:0:0,Y:4:2:0:0,B:6:5:0:0,C:18:16:0:0", "A;B | 1=0;C | 1=0;X Y | 1=0 2=0")]
    [InlineData("", "A:2::0:0,B:6:5:2:0,C:18:16:0:0,D:20:16:0:0", "A;B | 1=0;C D | 1=0 2=0")]
    [InlineData("", "A:2::0:0,B:21:18:2:0,C:30:21:0:0", "A;B | 1=0;C | 1=0")]
    [InlineData("", "A:2::0:0,C:30:21:0:0,X:3:2:0:0,B:6:5:2:0,D:21:18:2:0", "A;B | 1=0;C | 1=0;D | 1=0;X | 1=0")]
    public void Import_GroupsAndLines(string lowest, string spec, string expected)
    {
        var items = lowest.Length > 0 ? new Dictionary<int, string> { [0x0F] = lowest } : null;
        Assert.Equal(expected.Split(';').OrderBy(g => g, StringComparer.Ordinal), Groups(Import(spec, items)));
    }

    [Theory]
    // docs/format/org.md#group-styles: box 2 makes its subordinates' group a text list and each box below is under the one
    // before. A group joins the branch its manager's group is in once the manager is read and the group made; box 2's text
    // list starts one only if 2 is read before its first subordinate. Groups are listed top down.
    [InlineData("1234", new ushort[] { 0, 0, 5, 5 })]
    [InlineData("1423", new ushort[] { 0, 0, 5, 5 })]
    [InlineData("1432", new ushort[] { 0, 0, 5, 0 })]
    [InlineData("18723456", new ushort[] { 0, 0, 5, 5, 5, 5, 5, 0 })]
    [InlineData("18765432", new ushort[] { 0, 0, 5, 0, 0, 0, 0, 0 })]
    [InlineData("1324", new ushort[] { 0, 0, 5, 0 })]
    [InlineData("13245", new ushort[] { 0, 0, 5, 0, 0 })]
    public void Import_TextListBranchFollowsRecordOrder(string order, ushort[] expected)
    {
        var records = order.Select(c => c - '0').Select(i => i switch
        {
            1 => OrgPlusChartTests.Record(new Dictionary<int, string> { [1] = "1" }, new[] { "A" }),
            2 => OrgPlusChartTests.Record(new Dictionary<int, string> { [1] = "2", [2] = "1", [12] = "2", [13] = "1" }, new[] { "B" }),
            _ => OrgPlusChartTests.Record(new Dictionary<int, string> { [1] = $"{i}", [2] = $"{i - 1}" }, new[] { $"N{i}" }),
        });
        var styles = Walk(Import(records).Records).Where(r => r.Id == OrganizationChartRecordId.GroupLayout)
            .Select(r => BitConverter.ToUInt16(r.Payload.ToArray(), 12));
        Assert.Equal(expected, styles);
    }

    [Theory]
    // docs/format/org.md#the-tree: the program refuses a chart in which an orphan has subordinates, wherever they are in
    // the file, even when the first box without subordinates is one of them.
    [InlineData("XBC")]
    [InlineData("XCB")]
    [InlineData("BC")]
    [InlineData("CBX")]
    public void Import_OrphanWithSubordinatesIsRefused(string order)
    {
        var named = new Dictionary<char, string[]>
        {
            ['X'] = OrgPlusChartTests.Record(new Dictionary<int, string> { [1] = "2", [2] = "1" }, new[] { "X" }),
            ['B'] = OrgPlusChartTests.Record(new Dictionary<int, string> { [1] = "21", [2] = "18" }, new[] { "B" }),
            ['C'] = OrgPlusChartTests.Record(new Dictionary<int, string> { [1] = "30", [2] = "21" }, new[] { "C" }),
        };
        var records = new List<string[]> { OrgPlusChartTests.Record(new Dictionary<int, string> { [1] = "1" }, new[] { "A" }) };
        records.AddRange(order.Select(n => named[n]));
        Assert.Throws<InvalidDataException>(() => Import(records));
    }

    [Theory]
    // docs/format/org.md#the-tree: the program refuses a chart in which an orphan group with any box but assistants gets
    // subordinates from a later orphan group, or in which the first box without subordinates is the orphan's own.
    [InlineData("A:2::0:0,B:6:5:0:0,C:18:16:0:0")]
    [InlineData("A:2::0:0,B:6:5:2:0,E:7:5:0:0,C:18:16:0:0")]
    [InlineData("A:2::0:0,B:6:5:2:0,X:3:2:0:0")]
    [InlineData("A:2::0:0,X:3:2:0:0,C:18:16:2:0,Y:4:3:0:0,B:6:5:2:0")]
    // An orphan sharing another box's id: the first box without subordinates is the orphan, or its manager id names it.
    [InlineData("A:1::0:0,N:21:1:0:0,B:21:18:0:0,C:30:21:0:0")]
    [InlineData("A:1::0:0,B:21:18:0:0,N:21:1:0:0,C:30:21:0:0")]
    public void Import_OrphanGroupIsRefused(string spec)
    {
        Assert.Throws<InvalidDataException>(() => Import(spec, null));
    }

    [Theory]
    // docs/format/org.md#a-lost-branch: the program refuses a chart whose hidden-box pass stops in a group that had
    // already come to a hidden box.
    [InlineData("A:2,Q:9:2:1,Z:10:9,P:3:2,H:4:3:1,C:5:4,D:6:3:1,E:7:6:2,F:8:6")]
    [InlineData("A:2,Q:9:2:1,P:3:2,H:4:3:1,C:5:4,D:6:3:1,E:7:6:2,F:8:6")]
    [InlineData("A:2,Q:9:2:1,Z:10:9,R:11:2,P:3:11,H:4:3:1,C:5:4,D:6:3:1,E:7:6:2,F:8:6")]
    [InlineData("A:2,Q:9:2:1,Z:10:9,R:11:2:1,P:3:11,H:4:3:1,C:5:4,D:6:3:1,E:7:6:2,F:8:6")]
    public void Import_StoppedPassIsRefused(string spec)
    {
        Assert.Throws<InvalidDataException>(() => Import(spec, null));
    }

    [Theory]
    // docs/format/org.md#the-tree: an orphan's group is a row, whatever its new manager's fields 12 and 13 or item 0x0F
    // say, and still counts as a level for the groups above it.
    [InlineData("", "12=3,13=1", false, new ushort[] { 0, 0 })]
    [InlineData("2", "", false, new ushort[] { 0, 0 })]
    [InlineData("2", "", true, new ushort[] { 0, 0, 0 })]
    public void Import_OrphanGroupIsARow(string lowest, string topFields, bool middle, ushort[] expected)
    {
        var top = new Dictionary<int, string> { [1] = "1" };
        foreach (var pair in topFields.Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            top[int.Parse(pair.Split('=')[0])] = pair.Split('=')[1];
        }

        var records = new List<string[]> { OrgPlusChartTests.Record(top, new[] { "A" }) };
        if (middle)
        {
            records.Add(OrgPlusChartTests.Record(new Dictionary<int, string> { [1] = "2", [2] = "1" }, new[] { "B" }));
        }

        records.Add(OrgPlusChartTests.Record(new Dictionary<int, string> { [1] = "9", [2] = "3" }, new[] { "O" }));
        var items = lowest.Length > 0 ? new Dictionary<int, string> { [0x0F] = lowest } : null;
        var styles = Walk(Import(records, items).Records).Where(r => r.Id == OrganizationChartRecordId.GroupLayout)
            .Select(r => BitConverter.ToUInt16(r.Payload.ToArray(), 12));
        Assert.Equal(expected, styles);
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
            .Where(r => r.Id == OrganizationChartRecordId.Border).Select(r => (int)BitConverter.ToUInt16(r.Payload.ToArray(), 8)).ToList();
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
                text = Encoding.ASCII.GetString(record.Payload.ToArray(), 0, record.Payload.ToArray().Length - 1);
            }
            else if (record.Id == OrganizationChartRecordId.TextStyle && BitConverter.ToUInt16(record.Payload.ToArray(), 0) == 7 && text != null)
            {
                alignment[text] = BitConverter.ToUInt16(record.Payload.ToArray(), 2);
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
        return CompareCharts(OrgPlusImport.ToOpx(new OrgPlusChart(org)), saved);
    }

    /// <summary>Our chart against the program's, record by record, less what the program leaves to chance.</summary>
    internal static List<string> CompareCharts(byte[] opx, byte[] saved)
    {
        var ours = new OrganizationChart(opx);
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
        var bytes = (byte[])record.Payload.ToArray().Clone();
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
            case OrganizationChartRecordId.GlobalInfo:
                // 26-29 are never written, and 30-33 are where the program's window is scrolled, which depends on the
                // window's size (docs/format/records/0x0ffd-global-info.md).
                Clear(26, 8);
                break;
            case OrganizationChartRecordId.BoxLayout when index > 2 && siblings[index - 3] is BoxRecord { Type: BoxRecord.BoxType.SilentPosition }:
                Clear(6, 4);
                break;
        }

        return bytes;
    }

    private static string Describe(OrganizationChartRecord? record) => record == null
        ? "nothing"
        : record is OrganizationChartSubstream ? $"section {(int)record.Id:X4}" : $"{(int)record.Id:X4} {Hex(record.Payload.ToArray())}";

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
