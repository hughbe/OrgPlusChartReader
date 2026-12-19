using System.Text;
using System.Text.Json;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// <see cref="OrgPlusText"/> and <see cref="OrgPlusTextImport"/> against the program: each text file in
/// Samples/Generated/TextImport beside the chart the program saved after importing it, record by record. Set
/// ORGPLUS_TEXT_CORPUS to a folder Harness/orgharness/textcorpus.py filled to run the same comparison over it, and
/// ORGPLUS_TEXT_CORPUS_REPORT to a file path to have every difference written there.
/// </summary>
public class TextImportTests
{
    private static readonly Encoding s_ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    private static OrgPlusText Read(string text, OrgPlusTextSeparator separator = OrgPlusTextSeparator.Comma) =>
        new(s_ansi.GetBytes(text), separator);

    private static List<string> Row(OrgPlusText text, int record) =>
        Enumerable.Range(0, text.ColumnCount).Select(c => text.HasField(record, c) ? text.GetField(record, c) : "<lost>").ToList();

    // The cases below are the harness's (Harness/tests/test_findings.py), each measured on the program.

    [Fact]
    public void Records_EndAtCarriageReturns()
    {
        var text = Read("a,b\r\nc,d\re,f\n\r\nlast,line");
        Assert.Equal(3, text.RecordCount);
        Assert.Equal(["a", "b"], Row(text, 0));
        Assert.Equal(["c", "d"], Row(text, 1));
        Assert.Equal(["e", "f"], Row(text, 2)); // the line feed is dropped; the line with no carriage return is no record
    }

    [Fact]
    public void NoCarriageReturn_IsRefused()
    {
        Assert.Throws<InvalidDataException>(() => Read(""));
        Assert.Throws<InvalidDataException>(() => Read("a,b\nc,d\n"));
    }

    [Fact]
    public void Quotes_QuoteInACommaFileOnly()
    {
        var text = Read("\"Smith, John\",\"B\"\"C\",ab\"c,d\"e\r\n");
        Assert.Equal(["Smith, John", "BC", "abc,de"], Row(text, 0));
        var tab = Read("\"a,b\"\t\"c\"\r\n", OrgPlusTextSeparator.Tab);
        Assert.Equal(["\"a,b\"", "\"c\""], Row(tab, 0));
        // A tab is text in a comma file; a quote left open takes in the separators after it, to the line's end.
        var open = Read("a\tb,\"c,d\r\ne,f\r\n");
        Assert.Equal(["a\tb", "c,d"], Row(open, 0));
        Assert.Equal(["e", "f"], Row(open, 1));
    }

    [Fact]
    public void Nul_EndsAFieldsText()
    {
        var text = Read("a\0b,c\r\n");
        Assert.Equal(["a", "c"], Row(text, 0));
    }

    [Fact]
    public void FirstRecord_SetsTheFieldCount()
    {
        var text = Read("a,b\r\nc,d\r\ne\r\nf,g\r\n");
        Assert.Equal(2, text.FieldCount);
        Assert.Equal(2, text.RecordCount);
        Assert.Equal(2, text.DifferentRecord);
        Assert.True(text.AsksBeforeImporting);
        var silent = Read("a,b\r\nc,d,e\r\nf\r\n");
        Assert.Equal(1, silent.RecordCount);
        Assert.False(silent.AsksBeforeImporting);
    }

    [Fact]
    public void Record_KeepsItsFieldsWithin3000Bytes()
    {
        // A field is kept while the bytes of the fields up to it, one more at each field's end, are at most 3000.
        Assert.Equal(2999, Read(new string('x', 2999) + "\r\n").GetField(0, 0).Length);
        Assert.False(Read(new string('x', 3000) + "\r\nB\r\n").HasField(0, 0));
        var two = Read(new string('x', 1500) + "," + new string('y', 1499) + "\r\n");
        Assert.Equal(1500, two.GetField(0, 0).Length);
        Assert.False(two.HasField(0, 1));
        var next = Read("A,B\r\n" + new string('x', 3100) + ",z\r\nC,D\r\n");
        Assert.Equal(["<lost>", "<lost>"], Row(next, 1));
        Assert.Equal(["C", "D"], Row(next, 2));
    }

    [Fact]
    public void Columns_PastThirtyAreNotRead()
    {
        var text = Read(string.Join(",", Enumerable.Range(0, 31).Select(i => $"a{i}")) + "\r\n");
        Assert.Equal(31, text.FieldCount);
        Assert.Equal(30, text.ColumnCount);
        Assert.Equal("a29", text.GetField(0, 29));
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

    /// <summary>Each group as "id<parent.box sStyle: " and its boxes' non-empty texts, in file order, as the harness gives them.</summary>
    private static List<string> Groups(OrganizationChart chart)
    {
        var groups = new List<(string Head, int Style, List<List<string>> Boxes)>();
        foreach (var record in Walk(chart.Records))
        {
            switch (record)
            {
                case GroupRecord group:
                    groups.Add(($"{group.GroupId}<{group.ParentGroupId}.{group.ParentBoxNumber}", 0, []));
                    break;
                case GroupLayoutRecord layout when groups.Count > 0:
                    groups[^1] = (groups[^1].Head, layout.Style, groups[^1].Boxes);
                    break;
                case BoxRecord when groups.Count > 0:
                    groups[^1].Boxes.Add([]);
                    break;
                case TextRecord text when groups.Count > 0 && groups[^1].Boxes.Count > 0:
                    groups[^1].Boxes[^1].Add(s_ansi.GetString(text.Payload.ToArray(), 0, text.Payload.ToArray().Length - 1));
                    break;
            }
        }

        return groups.Select(g => $"{g.Head} s{g.Style}: " +
            string.Join(" / ", g.Boxes.Select(b => string.Join(",", b.Where(t => t.Length > 0))))).ToList();
    }

    private static List<string> Import(string text, int[]? employee = null, int[]? manager = null) =>
        Groups(OrgPlusTextImport.ToChart(Read(text), employee, manager));

    [Fact]
    public void Tree_TopIsTheFirstGroupNotPlaced()
    {
        Assert.Equal(["3<-1.0 s0: w,Z", "1<3.1 s0: t,Ann", "2<1.2 s3: u,Bob / v,Cy"],
            Import("t,Ann,Z\r\nu,Bob,Ann\r\nv,Cy,Ann\r\nw,Z,\r\n", [1], [2]));
    }

    [Fact]
    public void Tree_ComparesNamesAsWindowsDoes()
    {
        // What the program makes (test_text_names_compare_as_windows_compares_them): ß is ss and Þ is TH in any case, but
        // an accent, a hyphen and a superscript count, so Cy's, Þor's and Ed's managers are no one and their groups go
        // below the first box with no subordinates.
        Assert.Equal(["1<-1.0 s0: Straße", "2<1.1 s0: Ann", "3<2.2 s3: Émile / Jo2", "4<3.3 s2: Bob", "6<4.5 s2: Þor",
            "7<6.6 s2: Di", "5<3.4 s2: Cy", "8<5.8 s2: Ed"],
            Import("Straße,\r\nAnn,STRASSE\r\nÉmile,ann\r\nBob,éMILE\r\nCy,Emile\r\nÞor,Anne-Marie\r\nDi,THOR\r\nEd,Jo²\r\nJo2,Ann\r\n",
                [0], [1]));
    }

    [Fact]
    public void Tree_MatchesNamesOfColumnsInAnyCase()
    {
        Assert.Equal(["1<-1.0 s0: John Smith,Boss", "2<1.1 s0: Ann Roe,VP / Cy Day,VP", "3<2.2 s3: Bo Lee,Clerk"],
            Import("Smith,John,,Boss\r\nRoe,Ann,JOHN SMITH,VP\r\nDay,Cy,john smith,VP\r\nLee,Bo,Cy Day ,Clerk\r\n", [1, 0], [2]));
        Assert.Equal(["1<-1.0 s0: Alexander Maximilian Worthington III", "2<1.1 s0: Bob", "3<2.2 s3: Cat"],
            Import("Alexander Maximilian Worthington III,\r\nBob,Alexander Maximilian WorthingtQQ\r\nCat,Alexander Maximilian Worthing\r\n", [0], [1]));
    }

    [Fact]
    public void Tree_GroupsTake100Boxes()
    {
        var text = "Boss,\r\n" + string.Concat(Enumerable.Range(0, 150).Select(i => $"S{i},Boss\r\n"));
        var groups = Import(text, [0], [1]).Select(g => (g.Split(": ")[0], g.Split(": ")[1].Split(" / ").Length)).ToList();
        Assert.Equal([("1<-1.0 s0", 1), ("2<1.1 s0", 100), ("3<2.2 s3", 50)], groups);
    }

    [Fact]
    public void Tree_WithNoNames_FillsALevelAtATime()
    {
        var text = string.Concat(Enumerable.Range(0, 25).Select(i => $"B{i}\r\n"));
        Assert.Equal(["1<-1.0 s0: B0", "2<1.1 s0: " + string.Join(" / ", Enumerable.Range(1, 10).Select(i => $"B{i}")),
            "3<2.2 s3: " + string.Join(" / ", Enumerable.Range(11, 10).Select(i => $"B{i}")),
            "4<2.3 s3: " + string.Join(" / ", Enumerable.Range(21, 4).Select(i => $"B{i}"))], Import(text));
        Assert.Equal(["1<-1.0 s0: A,x", "2<1.1 s0: B,y"], Import("A,x\r\nB,y\r\n", [0], []));
    }

    [Fact]
    public void Tree_StyleGoesByDepth()
    {
        Assert.Equal(["1<-1.0 s0: A", "2<1.1 s0: B", "3<2.2 s3: C", "4<3.3 s2: D", "5<4.4 s2: E"],
            Import("A,\r\nB,A\r\nC,B\r\nD,C\r\nE,D\r\n", [0], [1]));
    }

    [Theory]
    [InlineData("A,A\r\n")]
    [InlineData("R,\r\nA,B\r\nB,A\r\n")]
    [InlineData("R,\r\nB,Z\r\nA,R\r\n")]
    public void Tree_Loops_AreRefused(string text)
    {
        Assert.Throws<InvalidDataException>(() => OrgPlusTextImport.ToOpx(Read(text), [0], [1]));
    }

    [Fact]
    public void KeptFields_AreTheFirstFourDefined()
    {
        var kept = OrgPlusTextImport.GetKeptFields(Read("Ann,,Boss,x\r\n"), [0], [1]);
        Assert.Equal([new(0, "Name", false), new(2, "Title", false), new(3, "Comment 1", false), new(1, "Comment 2", true)], kept);
        var three = OrgPlusTextImport.GetKeptFields(Read("John,Q,Smith,,T1\r\n"), [0, 1, 2], [3]);
        Assert.Equal([0, 4, 1, 2], three.Select(k => k.Field));
        // With no employee's columns the manager's column still makes a field, with no text.
        Assert.Equal([0, 1, 2, 3], OrgPlusTextImport.GetKeptFields(Read("A,x,p\r\n"), [], [1]).Select(k => k.Field));
        Assert.Equal(["1<-1.0 s0: A,p", "2<1.1 s0: B,q"], Import("A,x,p\r\nB,y,q\r\n", [], [1]));
    }

    [Fact]
    public void Columns_AreChecked()
    {
        var text = Read("a,b\r\n");
        Assert.Throws<ArgumentException>(() => OrgPlusTextImport.ToOpx(text, [2], [0]));
        Assert.Throws<ArgumentException>(() => OrgPlusTextImport.ToOpx(text, [0], [0]));
    }

    public static IEnumerable<object[]> Samples()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "Generated", "TextImport");
        return !Directory.Exists(folder) ? [] : Directory.EnumerateFiles(folder, "*.json")
            .Where(p => !Path.GetFileName(p).Contains(" 2."))
            .Select(p => new object[] { Path.GetFileNameWithoutExtension(p) })
            .OrderBy(p => (string)p[0], StringComparer.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Samples))]
    public void Import_WritesWhatTheProgramSaves(string name)
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "Generated", "TextImport");
        var differences = Differences(Path.Combine(folder, name));
        Assert.True(differences.Count == 0, string.Join("\n", differences.Take(20)));
    }

    [Fact]
    public void Corpus_MatchesTheProgram()
    {
        string? folder = Environment.GetEnvironmentVariable("ORGPLUS_TEXT_CORPUS");
        if (string.IsNullOrEmpty(folder))
        {
            return;
        }

        // Files the emulation failed on, rather than the program refusing them, are left out, and so are those the
        // program refused for running out of memory: a group's block past 64 KB, a limit we don't copy
        // (docs/format/text.md#the-programs-limits).
        var failed = new HashSet<string>();
        foreach (string verdicts in Directory.EnumerateFiles(folder, "verdicts-*.json"))
        {
            using var document = JsonDocument.Parse(File.ReadAllText(verdicts));
            foreach (var verdict in document.RootElement.EnumerateObject())
            {
                if (verdict.Value.GetProperty("error").ValueKind != JsonValueKind.Null
                    || (verdict.Value.TryGetProperty("shown", out var shown)
                        && shown.EnumerateArray().Any(m => m.GetString()!.StartsWith("Unable to complete operation. You may be out of memory", StringComparison.Ordinal))))
                {
                    failed.Add(verdict.Name);
                }
            }
        }

        var report = new List<string>();
        int count = 0;
        foreach (string json in Directory.EnumerateFiles(folder, "*.json").OrderBy(p => p, StringComparer.Ordinal))
        {
            string name = Path.GetFileNameWithoutExtension(json);
            if (name.Contains(" 2") || name.StartsWith("verdicts", StringComparison.Ordinal) || failed.Contains(name))
            {
                continue;
            }

            count++;
            List<string> differences;
            try
            {
                differences = Differences(Path.ChangeExtension(json, null));
            }
            catch (Exception e)
            {
                differences = [e.GetType().Name + ": " + e.Message];
            }

            if (differences.Count > 0)
            {
                report.Add($"{Path.GetFileName(json)}: {differences.Count} differences, first {differences[0]}");
                report.AddRange(differences.Skip(1).Take(5).Select(d => "    " + d));
            }
        }

        string? reportPath = Environment.GetEnvironmentVariable("ORGPLUS_TEXT_CORPUS_REPORT");
        if (!string.IsNullOrEmpty(reportPath))
        {
            File.WriteAllLines(reportPath, report);
        }

        Assert.True(count > 0);
        Assert.True(report.Count == 0, string.Join("\n", report.Take(60)));
    }

    /// <summary>
    /// How our import of the file at <paramref name="stem"/> (.txt or .tab, matched as its .json says) differs from the
    /// chart the program saved (.opx); with no .opx, the program refused the file, and so must we.
    /// </summary>
    private static List<string> Differences(string stem)
    {
        string path = File.Exists(stem + ".tab") ? stem + ".tab" : stem + ".txt";
        using var match = JsonDocument.Parse(File.ReadAllText(stem + ".json"));
        int[]? Columns(string name) => match.RootElement.GetProperty(name) is { ValueKind: JsonValueKind.Array } list
            ? list.EnumerateArray().Select(e => e.GetInt32()).ToArray()
            : null;

        var text = OrgPlusText.Load(path);
        if (!File.Exists(stem + ".opx"))
        {
            try
            {
                OrgPlusTextImport.ToOpx(text, Columns("employee"), Columns("manager"));
            }
            catch (InvalidDataException)
            {
                return [];
            }

            return ["the program refused the file; we didn't"];
        }

        return OrgImportTests.CompareCharts(OrgPlusTextImport.ToOpx(text, Columns("employee"), Columns("manager")),
            File.ReadAllBytes(stem + ".opx"));
    }
}
