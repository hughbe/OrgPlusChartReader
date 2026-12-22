using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using OrgPlusChartReader.Rendering;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Checks the text control against the program's own (<c>TENProc</c>, <c>0x4F230D</c>): Data/textcontrol.json.gz holds
/// sequences of messages sent to it, recorded as the program opened the generated samples and a coverage-chosen set
/// of charts (made by Harness/orgharness/textcontrol.py). Each keeps the control's state block and what it held, the
/// document's fonts, each message, and the object the control gave back at the end. Here the messages are sent to a
/// control set up as the program's was, and the object compared byte for byte, the program's font handles only as
/// present or not.
/// </summary>
public class TextControlTests
{
    private static readonly Lazy<JsonElement[]> s_cases = new(() =>
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Data", "textcontrol.json.gz"));
        using var stream = new GZipStream(file, CompressionMode.Decompress);
        return JsonDocument.Parse(stream).RootElement.EnumerateArray().Select(c => c.Clone()).ToArray();
    });

    private static readonly FontCatalog s_fonts = FontCatalog.Installed;

    [Fact]
    public void MatchesTheProgram()
    {
        var failures = new List<string>();
        int index = 0;
        foreach (var c in s_cases.Value)
        {
            string? failure;
            try
            {
                // A case the port doesn't finish fails by itself instead of stopping the run. The limit allows for
                // the other tests' load: each case takes milliseconds alone.
                var run = Task.Run(() => Run(c));
                failure = run.Wait(TimeSpan.FromSeconds(60)) ? run.Result : "doesn't finish";
            }
            catch (AggregateException e) when (e.InnerException is { } inner and not Xunit.Sdk.XunitException)
            {
                failure = inner.GetType().Name + ": " + inner.Message + inner.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("TextControl"));
            }
            catch (Exception e) when (e is not Xunit.Sdk.XunitException)
            {
                failure = e.GetType().Name + ": " + e.Message + e.StackTrace?.Split('\n').FirstOrDefault(l => l.Contains("TextControl"));
            }

            if (failure is not null)
                failures.Add($"case {index}: {failure}");
            index++;
        }

        Assert.True(failures.Count == 0, $"{failures.Count} of {s_cases.Value.Length} sequences differ:\n" + string.Join("\n", failures.Take(30)));
    }

    [Fact]
    public void StoresWhatItReadsInASlotAsItWouldMakeIt()
    {
        // The sizing has the control store a text's measure in the text's slot (GroupLayout.MeasureText): the object
        // there is the one Read() makes, and the collection's other objects keep their bytes.
        var read = GroupReader.Read(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Lots.opx"))));
        var layout = GroupLayout.Open(read, s_fonts);
        layout.MakeControl();
        var control = layout.Control!;
        int texts = 0;
        foreach (var box in read.Texts)
        {
            for (int slot = 0; slot < TextCollection.Slots; slot++)
            {
                if (box[slot] is not { } text)
                    continue;
                var others = Enumerable.Range(0, TextCollection.Slots).Where(s => s != slot && box.Has(s))
                    .ToDictionary(s => s, s => box[s]!.Value.Bytes.ToArray());
                control.SetWidth(60 | 32000 << 16);
                control.Load(text);
                var made = control.Read()!.Value.Bytes.ToArray();

                Assert.Equal(Stored.Stored, control.Read(box, slot, out var stored));
                Assert.Equal(made, stored.Bytes.ToArray());
                foreach (var (s, bytes) in others)
                    Assert.Equal(bytes, box[s]!.Value.Bytes.ToArray());
                texts++;
            }
        }

        Assert.True(texts > 10);
    }

    [Fact]
    public void MakesNoObjectLargerThan32767Bytes()
    {
        // The control gives back no object over 0x7FFF bytes (0x4F05E5), and a collection keeps what its slot had: a
        // text of 10,000 one-letter words a line each is 10,000 lines of 0x30 bytes.
        var layout = GroupLayout.Open(GroupReader.Read(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Lots.opx")))), s_fonts);
        layout.MakeControl();
        var control = layout.Control!;
        var words = string.Join(" ", Enumerable.Repeat("a", 10000));
        control.Flags = TextFlags.Wraps;
        control.SetWidth(30 | 32000 << 16);
        control.Load(System.Text.Encoding.ASCII.GetBytes(words), [control.Runs[0] with { Start = 0, Length = words.Length }]);
        Assert.Null(control.Read());

        var texts = new TextCollection();
        var kept = texts.Store(3, new byte[0xD0]);
        Assert.Equal(Stored.NotMade, control.Read(texts, 3, out _));
        Assert.Equal(new byte[0xD0], kept.Bytes.ToArray());
    }

    [Fact]
    public void StoresNoObjectThatTakesACollectionPast30000Bytes()
    {
        // A collection refuses a store that would make its block larger than 30,000 bytes (0x4D9D6A), and the slot
        // keeps what it had; one that leaves it at 30,000 goes in.
        var texts = new TextCollection();
        var big = new byte[30000 - 0xAC - 0x60];
        BitConverter.TryWriteBytes(big.AsSpan(0xC), big.Length);
        texts.Store(0, big);
        var kept = texts.Store(1, new byte[0x50]);
        Assert.False(texts.Fits(1, 0x62));
        Assert.True(texts.Fits(1, 0x60));
        Assert.Equal(0x50, kept.Bytes.Length);

        var layout = GroupLayout.Open(GroupReader.Read(new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Lots.opx")))), s_fonts);
        layout.MakeControl();
        var control = layout.Control!;
        control.Load("Refused"u8, [control.Runs[0] with { Start = 0, Length = 7 }]);
        Assert.Equal(Stored.Refused, control.Read(texts, 1, out _));
        Assert.Equal(new byte[0x50], texts[1]!.Value.Bytes.ToArray());
    }

    private static byte[] Bytes(JsonElement c, string name) => Convert.FromBase64String(c.GetProperty(name).GetString()!);

    private static int I(ReadOnlySpan<byte> b, int at) => BinaryPrimitives.ReadInt32LittleEndian(b[at..]);

    /// <summary>A text control set up as the program's was: its state block, and the document's font list and face
    /// map it takes face names from.</summary>
    internal static TextControl Make(byte[] state, byte[] fonts, byte[] faces) =>
        new(s_fonts, face =>
        {
            if (faces.Length >= 4)
                face = face < I(faces, 0) ? I(faces, 4 + 4 * face) : 0;
            if (fonts.Length < 4 || face >= I(fonts, 0))
                return null;
            var name = fonts.AsSpan(8 + 0x4C * face + 28, 32);
            int nul = name.IndexOf((byte)0);
            return Encoding.Latin1.GetString(nul < 0 ? name : name[..nul]);
        })
        {
            Kind = I(state, 4),
            Left = I(state, 0x20), Top = I(state, 0x24), Right = I(state, 0x28), Bottom = I(state, 0x2C),
            Field44 = I(state, 0x44), Flags = (TextFlags)I(state, 0x48), Width = I(state, 0x4C), Limit = I(state, 0x50),
            Alignment = I(state, 0x54), NameFormat = I(state, 0x58),
        };

    private static string? Run(JsonElement c)
    {
        var state = Bytes(c, "state");
        var control = Make(state, Bytes(c, "fonts"), Bytes(c, "faces"));
        control.Restore(Held(state, Bytes(c, "text"), Bytes(c, "runs"), Bytes(c, "lines")));

        TextObject? read = null;
        // The name formatter's sequence: its editing messages are the formatter's own steps.
        bool named = c.TryGetProperty("format", out var format);
        if (named)
            control.FormatName(format.GetInt32());
        foreach (var m in c.GetProperty("messages").EnumerateArray())
        {
            int message = m.GetProperty("message").GetInt32(), wparam = m.GetProperty("wparam").GetInt32(), lparam = m.GetProperty("lparam").GetInt32();
            switch (message)
            {
                case 0x478 or 0x47A or 0x47B or 0x471 when named && (message != 0x471 || (wparam & 0x400) == 0):
                    break;
                case 0x46A when (wparam & 1) == 0:
                    control.Align(lparam);
                    break;
                case 0x472:
                    control.SetWidth(lparam);
                    break;
                case 0x470:
                    control.Load(lparam == 0 ? null : TextObject.Copy(Bytes(m, "object")));
                    break;
                case 0x471 when (wparam & 0x400) != 0:
                    read = control.Read();
                    break;
                default:
                    return $"message 0x{message:X} ({wparam:X}, {lparam:X}) isn't ported";
            }
        }

        var program = Bytes(c, "object");
        return read is not { } made ? "nothing read back" : Diff(made.Bytes.ToArray(), program);
    }

    /// <summary>What the control held, as an object: its runs, lines and text from its state's counts.</summary>
    private static TextObject Held(byte[] state, byte[] text, byte[] runs, byte[] lines)
    {
        int length = I(state, 0xEC), runCount = I(state, 0xF0), lineCount = I(state, 0xF4);
        var bytes = new byte[0x50 + 0x30 * lineCount + 0x50 * runCount + length];
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0), I(state, 4));
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0x10), runCount);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0x14), lineCount);
        BinaryPrimitives.WriteInt32LittleEndian(bytes.AsSpan(0x18), length);
        lines.AsSpan(0, Math.Min(lines.Length, 0x30 * lineCount)).CopyTo(bytes.AsSpan(0x50));
        runs.AsSpan(0, Math.Min(runs.Length, 0x50 * runCount)).CopyTo(bytes.AsSpan(0x50 + 0x30 * lineCount));
        text.AsSpan(0, Math.Min(text.Length, length)).CopyTo(bytes.AsSpan(0x50 + 0x30 * lineCount + 0x50 * runCount));
        return TextObject.Copy(bytes);
    }

    /// <summary>Where an object differs from the program's, the fonts' handles compared only as present or not.</summary>
    internal static string? Diff(byte[] mine, byte[] program)
    {
        if (mine.Length != program.Length)
            return $"{mine.Length} bytes, the program {program.Length}: " + Describe(mine) + ", the program " + Describe(program);
        int lines = I(program, 0x14), runs = I(program, 0x10);
        int runsAt = 0x50 + 0x30 * lines;
        var differences = new List<string>();
        for (int at = 0; at + 4 <= program.Length && differences.Count < 6; at += 4)
        {
            int a = I(mine, at), p = I(program, at);
            bool handle = at >= runsAt && at < runsAt + 0x50 * runs && (at - runsAt) % 0x50 is 0x34 or 0x38;
            if (handle ? (a != 0) != (p != 0) : a != p)
                differences.Add($"{Name(at, lines, runs)} {a}, the program {p}");
        }
        return differences.Count == 0 ? null : string.Join("; ", differences) + " | " + Describe(mine) + ", the program " + Describe(program);
    }

    private static string Name(int at, int lines, int runs)
    {
        if (at < 0x50)
            return $"+0x{at:X}";
        if (at < 0x50 + 0x30 * lines)
            return $"line {(at - 0x50) / 0x30} +0x{(at - 0x50) % 0x30:X}";
        if (at < 0x50 + 0x30 * lines + 0x50 * runs)
            return $"run {(at - 0x50 - 0x30 * lines) / 0x50} +0x{(at - 0x50 - 0x30 * lines) % 0x50:X}";
        return $"text +0x{at - 0x50 - 0x30 * lines - 0x50 * runs:X}";
    }

    private static string Describe(byte[] o)
    {
        int lines = I(o, 0x14), runs = I(o, 0x10), length = I(o, 0x18);
        int textAt = 0x50 + 0x30 * lines + 0x50 * runs;
        string text = textAt + length <= o.Length ? Encoding.Latin1.GetString(o, textAt, length).Replace("\r", "\\r") : "?";
        return $"\"{text}\" at {I(o, 0x3C)}, {lines} lines, {runs} runs, flags {I(o, 0x20):X}";
    }
}
