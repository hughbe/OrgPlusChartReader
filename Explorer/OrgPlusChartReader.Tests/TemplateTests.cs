using System.Buffers.Binary;
using System.IO.Compression;
using System.Text.Json;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Checks the template compiler against the program's (<c>0x49424E</c>, and <c>0x42B674</c> for the copy without
/// picture fields): Data/templates.json.gz holds each template the program compiled as it opened the samples and
/// charts of random templates, with each field's type and the blocks it made (Harness/orgharness/templates.py).
/// The rows' heights, ascents and gaps are left out: the compiler leaves in them what was on its stack.
/// </summary>
public class TemplateTests
{
    private static readonly Lazy<JsonElement[]> s_cases = new(() =>
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "templates.json.gz"));
        using var stream = new GZipStream(file, CompressionMode.Decompress);
        return JsonDocument.Parse(stream).RootElement.EnumerateArray().Select(c => c.Clone()).ToArray();
    });

    [Fact]
    public void CompilesAsTheProgramDoes()
    {
        var failures = new List<string>();
        int pictures = 0, crashes = 0;
        foreach (var c in s_cases.Value)
        {
            // The record and what the program's record buffer held after it.
            var buffer = Convert.FromBase64String(c.GetProperty("record").GetString()!);
            int length = c.GetProperty("length").GetInt32();
            // The field definitions' block, or one made from their types: a slot for each field, and its type.
            var definitions = c.TryGetProperty("definitions", out var block) ? Convert.FromBase64String(block.GetString()!) : Definitions(c.GetProperty("kinds"));
            var picture = c.GetProperty("picture");
            TemplateLayout mine;
            TemplateLayout? withoutPictures;
            try
            {
                mine = TemplateLayout.Compile(buffer, length, definitions, out withoutPictures);
            }
            catch (InvalidDataException)
            {
                // The program crashed making the copy, after it had compiled the template.
                crashes++;
                if (picture.ValueKind != JsonValueKind.Null)
                    failures.Add($"{Convert.ToHexString(buffer, 0, length)}: a crash, where the program made a copy without pictures");
                continue;
            }
            var failure = Diff(mine, Convert.FromBase64String(c.GetProperty("compiled").GetString()!));
            if (failure is null && (picture.ValueKind == JsonValueKind.Null) != (withoutPictures is null))
                failure = withoutPictures is null ? "no copy without pictures" : "a copy without pictures the program doesn't make";
            if (failure is null && withoutPictures is not null)
            {
                pictures++;
                failure = Diff(withoutPictures, Convert.FromBase64String(picture.GetString()!)) is { } d ? "without pictures: " + d : null;
            }

            if (failure is not null)
                failures.Add($"{Convert.ToHexString(buffer, 0, length)}: {failure}");
        }

        Assert.True(failures.Count == 0, $"{failures.Count} of {s_cases.Value.Length} templates differ:\n" + string.Join("\n", failures.Take(20)));
        Assert.True(pictures > 0 && crashes > 0);
    }

    [Fact]
    public void TheDefaultTemplate_IsFourRowsOfOneFieldInTheFrame()
    {
        var template = TemplateLayout.Compile(Convert.FromHexString("00000800080008000800040100060101060102060103060000"));

        Assert.Equal((8, 8, 8, 8), (template.Left, template.Top, template.Right, template.Bottom));
        Assert.Equal((0, 4), (template.FrameFirstRow, template.FrameEndRow));
        Assert.Equal([0, 1, 2, 3], template.Fields.Select(f => f.Text));
        Assert.All(template.Fields, f => Assert.Equal(0, f.Gap));
        Assert.Equal([(0, 1), (1, 1), (2, 1), (3, 1)], template.Rows.Select(r => (r.First, r.Count)));
    }

    [Fact]
    public void APictureField_IsLeftOutOfTheCopyAndItsRowWithIt()
    {
        // Name, then Title alone on the second line; field 1 is a picture.
        var template = TemplateLayout.Compile(Convert.FromHexString("03000800080008000800040100060101060000"), 1u << 1, out var copy);

        Assert.Equal(2, template.Rows.Length);
        Assert.NotNull(copy);
        Assert.Equal([0], copy.Fields.Select(f => f.Text));
        Assert.Single(copy.Rows);
        Assert.Equal((0, 1), (copy.FrameFirstRow, copy.FrameEndRow));
    }

    private static byte[] Definitions(JsonElement kinds)
    {
        var block = new byte[0xAC + 4 * 31];
        int field = 0;
        foreach (var kind in kinds.EnumerateArray())
        {
            BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(0x30 + 4 * field), kind.GetInt32() < 0 ? -1 : 4 * field);
            BinaryPrimitives.WriteInt32LittleEndian(block.AsSpan(0xAC + 4 * field), kind.GetInt32());
            field++;
        }

        return block;
    }

    /// <summary>Where a compiled template differs from the program's block, or null.</summary>
    private static string? Diff(TemplateLayout mine, byte[] block)
    {
        int I(int at) => at >= 0 && at + 4 <= block.Length ? BinaryPrimitives.ReadInt32LittleEndian(block.AsSpan(at)) : 0;

        var diffs = new List<string>();
        var header = (mine.Left, mine.Top, mine.Right, mine.Bottom, mine.FrameFirstRow, mine.FrameEndRow, mine.Fields.Length, mine.Rows.Length);
        var theirs = (I(0x14), I(0x18), I(0x1C), I(0x20), I(0x24), I(0x28), I(0x2C), I(0x30));
        if (header != theirs)
            diffs.Add($"header {header}, the program {theirs}");
        for (int k = 0; k < Math.Min(mine.Fields.Length, I(0x2C)); k++)
        {
            int at = I(0x34) + 0x14 * k;
            var f = mine.Fields[k];
            var a = (f.Gap, f.LineUnder, f.LineAfter, f.Text, (int)f.Flags);
            var b = (I(at), I(at + 4), I(at + 8), I(at + 12), I(at + 16));
            if (a != b)
                diffs.Add($"field {k} {a}, the program {b}");
        }

        for (int r = 0; r < Math.Min(mine.Rows.Length, I(0x30)); r++)
        {
            int at = I(0x38) + 0x18 * r;
            var row = mine.Rows[r];
            var a = (row.Room, row.First, row.Count);
            var b = (I(at), I(at + 4), I(at + 8));
            if (a != b)
                diffs.Add($"row {r} {a}, the program {b}");
        }

        return diffs.Count == 0 ? null : string.Join("; ", diffs.Take(4));
    }
}
