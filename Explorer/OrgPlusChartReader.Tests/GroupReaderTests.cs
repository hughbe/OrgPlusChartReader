using System.Buffers.Binary;
using System.Text;
using OrgPlusChartReader.Rendering;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// <see cref="GroupReader"/> on charts made by editing a sample's records, for what the recorded charts don't show.
/// </summary>
public class GroupReaderTests
{
    private static byte[] Lots => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Lots.opx"));

    [Fact]
    public void LooksAFaceThatIsntInstalledUpAsTheProgramDoes()
    {
        // docs/rendering/text.md#faces: Helvetica is looked up as Arial; Courier and a made-up face take the last
        // ANSI font; Symbol takes the last symbol font though its 0x009C says ANSI; names ignore case; index 3 is
        // missing.
        var file = WithFonts(Lots, (0, "Helvetica"), (1, "Courier"), (2, "Nonesuch"), (4, "Symbol"), (5, "times new roman"));
        var read = GroupReader.Read(new OrganizationChart(file));

        var families = FontCatalog.InstalledFamilies;
        Assert.Equal(new[] { "Arial", "Verdana", "Verdana", null, "Wingdings", "Times New Roman" },
            read.Faces.Select(f => f < 0 ? null : families[f]));
    }

    [Fact]
    public void TakesTheCharacterSetOfTheFontIndexBeforeAName()
    {
        // Wingdings is looked up with the symbol character set its 0x009C gives, then by name, so a wrong set is no
        // matter; a 0x009C for another index is ignored.
        var file = WithFonts(Lots, (0, "Wingdings"), (1, "Arial"));
        var read = GroupReader.Read(new OrganizationChart(file));

        Assert.Equal(new[] { 11, 0 }, read.Faces);
    }

    [Fact]
    public void MakesTheSizingDriversBlankInTheDocumentsFormat()
    {
        // docs/rendering/text-control.md#making-the-control: font 0 at 14 points, measured 32,000 wide.
        var read = GroupReader.Read(new OrganizationChart(Lots));
        var layout = GroupLayout.Open(read, FontCatalog.Mac());
        layout.MakeControl();

        var blank = layout.Blank!.Value;
        Assert.Equal((0, 0, 1, 1, 0), (blank.Kind, blank.Field04, blank.RunCount, blank.LineCount, blank.Length));
        Assert.Equal((0, 14, 0), (blank.Runs[0].Face, blank.Runs[0].Size, blank.Runs[0].Style));
    }

    [Theory]
    [InlineData("PasteLarge")]
    [InlineData("PasteScaled")]
    public void RefusesAPictureChunkOf32768BytesOrMore(string name)
    {
        // docs/format/records/0x0085-picture-data.md: the program reads the chunk's length as signed and refuses
        // the chart. These pictures are drawing shapes.
        var file = new OrganizationChart(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Generated", "Picture", name + ".opx")));
        Assert.Throws<InvalidDataException>(() => GroupReader.Read(file));
    }

    [Theory]
    [InlineData("Times", 0)]
    [InlineData("Arial", 1)]
    public void AFaceRenamedThroughAnAliasIsWhatALaterTemplateReadsOn(string face, int fields)
    {
        // docs/rendering/text.md#faces: the program copies an alias over the face record it renames, in its record
        // buffer, and a template with no program reads on into what the record before it left there. With the font
        // table before the templates, a first template of no program reads "w Roman" after "Times" becomes
        // "Times New Roman", and places no field; after "Arial", which is installed, it reads the 01 00 06 00 the
        // face record carries after its name, and places field 0. Recorded with orgharness.templates.
        byte[] file = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Lots.opx"));
        var fontTable = new List<byte>();
        Record(fontTable, 0x009C, [0, 0, 0, 0]);
        Record(fontTable, 0x0025, [0, 0, .. Encoding.Latin1.GetBytes(face), 0, .. Enumerable.Repeat((byte)7, 8 - face.Length), 1, 0, 6, 0]);
        var (templates, templatesEnd) = Section(file, 0x400A);
        var (fonts, fontsEnd) = Section(file, 0x400B);
        int first = 4 + BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(templates + 2));
        var noProgram = new List<byte>();
        Record(noProgram, 0x0023, [0, 0, 8, 0, 8, 0, 8, 0, 8, 0]);
        byte[] edited =
        [
            .. file.AsSpan(0, templates - 2), 0x0B, 0x40, .. fontTable, 0x0B, 0x60,
            0x0A, 0x40, .. noProgram, .. file.AsSpan(templates + first, templatesEnd + 2 - templates - first),
            .. file.AsSpan(templatesEnd + 2, fonts - 2 - templatesEnd - 2), .. file.AsSpan(fontsEnd + 2),
        ];
        BinaryPrimitives.WriteInt32LittleEndian(edited.AsSpan(edited.Length - 4), edited.Length - 14);

        var read = GroupReader.Read(new OrganizationChart(edited));
        Assert.Equal(fields, read.Templates[(TemplateLayout.Class, 0)].Fields.Length);
    }

    /// <summary>The chart with its font table (<c>0x400B</c>) replaced by a <c>0x009C</c> of ANSI and a <c>0x0025</c>
    /// for each font.</summary>
    private static byte[] WithFonts(byte[] file, params (int Index, string Name)[] fonts)
    {
        var table = new List<byte>();
        foreach (var (index, name) in fonts)
        {
            Record(table, 0x009C, [(byte)index, (byte)(index >> 8), 0, 0]);
            Record(table, 0x0025, [(byte)index, (byte)(index >> 8), .. Encoding.Latin1.GetBytes(name), 0]);
        }

        var (start, end) = Section(file, 0x400B);
        byte[] edited = [.. file.AsSpan(0, start), .. table, .. file.AsSpan(end)];
        // The footer's last field is the length of the file before it.
        BinaryPrimitives.WriteInt32LittleEndian(edited.AsSpan(edited.Length - 4), edited.Length - 14);
        return edited;
    }

    private static void Record(List<byte> into, ushort id, byte[] payload)
    {
        into.AddRange([(byte)id, (byte)(id >> 8), (byte)payload.Length, (byte)(payload.Length >> 8)]);
        into.AddRange(payload);
    }

    /// <summary>Where a section's items start and its end marker is.</summary>
    private static (int Start, int End) Section(byte[] file, ushort id)
    {
        int at = 4, start = -1, depth = 0, startDepth = 0;
        while (at + 2 <= file.Length)
        {
            ushort item = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(at));
            if (item is >= 0x4000 and < 0x6000)
            {
                depth++;
                at += 2;
                if (item == id && start < 0)
                    (start, startDepth) = (at, depth);
                continue;
            }

            if (item is >= 0x6000 and < 0x8000)
            {
                if (item == id + 0x2000 && start >= 0 && depth == startDepth)
                    return (start, at);
                depth--;
                at += 2;
                continue;
            }

            int length = BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(at + 2));
            at += 4;
            if (length == 0xFFFF)
            {
                length = BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(at));
                at += 4;
            }

            at += length;
        }

        throw new InvalidDataException($"The chart has no section {id:X4}.");
    }
}
