using System.IO.Compression;
using System.Text.Json;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Checks the box measure against the program's own (<c>0x440DAD</c>): Data/measures.json.gz holds calls of it,
/// recorded as the program opened the generated samples and a coverage-chosen set of charts (made by
/// Harness/orgharness/measures.py). Each call keeps the group block, table of levels, compiled template and the box's
/// texts as they were before; each text object the text control measured, in order, with the width it measured at;
/// each label's width; and the block, table, template and texts as the measure left them. Here the box is measured
/// with the text control and labels taken from the recording, and the rest compared byte for byte.
/// </summary>
public class MeasureTests
{
    private static readonly Lazy<JsonElement[]> s_cases = new(() =>
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "measures.json.gz"));
        using var stream = new GZipStream(file, CompressionMode.Decompress);
        return JsonDocument.Parse(stream).RootElement.EnumerateArray().Select(c => c.Clone()).ToArray();
    });

    [Fact]
    public void MatchesTheProgram()
    {
        var failures = new List<string>();
        foreach (var c in s_cases.Value)
        {
            string? failure;
            try
            {
                failure = Run(c);
            }
            catch (Exception e) when (e is not Xunit.Sdk.XunitException)
            {
                failure = e.GetType().Name + ": " + e.Message + e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("GroupLayout") || l.Contains("Blocks"));
            }

            if (failure is not null)
                failures.Add($"group {c.GetProperty("group")} entry {c.GetProperty("index")}: {failure}");
        }

        Assert.True(failures.Count == 0, $"{failures.Count} of {s_cases.Value.Length} measures differ:\n"
            + string.Join("\n", failures.Take(25)));
    }

    private static byte[] Bytes(JsonElement c, string name) => Convert.FromBase64String(c.GetProperty(name).GetString()!);

    private static string? Run(JsonElement c)
    {
        var handed = Bytes(c, "handed");
        var group = Blocks.Read(handed);
        int fieldsBefore = group.Entries[c.GetProperty("index").GetInt32()].FieldCount;
        var groups = new Group?[group.Id + 1];
        groups[group.Id] = group;
        var texts = Blocks.ReadTexts(Bytes(c, "texts"));
        var layout = new RecordedLayout(groups, c, texts, Blocks.ReadTemplate(Bytes(c, "template")))
        {
            Levels = Blocks.ReadLevels(Bytes(c, "levelsHanded")),
            Fields = c.GetProperty("fields").ValueKind == JsonValueKind.Null ? null : Blocks.ReadTexts(Bytes(c, "fields")),
            Blank = c.GetProperty("blank").ValueKind == JsonValueKind.Null ? null : new TextObject(Bytes(c, "blank")),
            TextWidth = c.GetProperty("width").GetInt32(),
        };
        var result = layout.Measure(group, c.GetProperty("index").GetInt32());

        if (layout.Failure is not null)
            return layout.Failure;
        if (layout.Left != 0)
            return $"{layout.Left} of the program's text measures not made";
        int want = c.GetProperty("result").GetInt32();
        if ((int)result != want)
            return $"result {result}, the program {want:X}";

        var left = Bytes(c, "left");
        var mine = (byte[])left.Clone();
        Blocks.Write(group, mine);
        int index = c.GetProperty("index").GetInt32();
        Blocks.CopyUnplaced(group.Entries[index], index, fieldsBefore, left, mine);
        Blocks.CopyUnsetFrameTop(group.Entries[index], index, layout.Template, left, mine);
        return Blocks.Diff(mine, left, group) is { } diff ? "block: " + diff
            : Blocks.DiffLevels(layout.Levels!, Bytes(c, "levelsLeft")) is { } levels ? "levels: " + levels
            : Blocks.DiffTemplate(layout.Template, Bytes(c, "templateLeft")) is { } template ? "template: " + template
            : Blocks.DiffTexts(texts, Bytes(c, "textsLeft")) is { } text ? "texts: " + text
            : null;
    }

    /// <summary>Measures a box, the text control's measures and the labels' widths taken from the recording.</summary>
    private sealed class RecordedLayout(Group?[] groups, JsonElement c, TextObject?[] texts, TemplateLayout template) : GroupLayout(groups)
    {
        private readonly JsonElement[] _stores = c.GetProperty("stores").EnumerateArray().Where(s => s.GetProperty("where").GetString() != "blank").ToArray();
        private readonly JsonElement[] _labels = c.GetProperty("labels").EnumerateArray().ToArray();
        private int _store, _label;

        public TemplateLayout Template { get; } = template;

        public string? Failure { get; private set; }

        public int Left => _stores.Length - _store + _labels.Length - _label;

        public LayoutResult Measure(Group group, int index) => MeasureBox(group, index);

        protected override TemplateLayout? TemplateOf(in BoxEntry entry) => Template;

        protected override TextObject?[]? TextsOf(int box) => texts;

        protected override TextObject MeasureText(TextObject text, int width) => Next("measured|wrapped", width);

        protected override TextObject NameText(TextObject text, int format, int width) => Next("named", width);

        protected override int LabelWidth(int field, TextObject text)
        {
            if (_label < _labels.Length)
                return _labels[_label++].GetInt32();
            Failure ??= $"a label (field {field}) the program didn't measure";
            return 0;
        }

        private TextObject Next(string where, int width)
        {
            if (_store >= _stores.Length)
            {
                Failure ??= $"a text measure ({where} at {width}) the program didn't make";
                return new TextObject(new byte[0xD0]);
            }
            var store = _stores[_store++];
            if (!where.Split('|').Contains(store.GetProperty("where").GetString()) || store.GetProperty("width").GetInt32() != width)
                Failure ??= $"text measure {_store}: {where} at {width}, the program {store.GetProperty("where")} at {store.GetProperty("width")}";
            return new TextObject(Convert.FromBase64String(store.GetProperty("object").GetString()!));
        }
    }
}
