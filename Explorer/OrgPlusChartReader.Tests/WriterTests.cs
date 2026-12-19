using System.Drawing;
using System.Reflection;

namespace OrgPlusChartReader.Tests;

/// <summary>
/// Writing a chart back (<see cref="OrganizationChart.ToBytes"/>): every sample comes back as the file it was read from,
/// and every record property writes the bytes it reads.
/// </summary>
public class WriterTests
{
    public static IEnumerable<object[]> SampleFiles() => OrganizationChartTests.SampleFiles();

    private static byte[] Read(string path) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, path));

    [Theory]
    [MemberData(nameof(SampleFiles))]
    public void EverySample_IsWrittenBackAsItWasRead(string path)
    {
        var data = Read(path);
        Assert.Equal(data, new OrganizationChart(data).ToBytes());
    }

    [Theory]
    [MemberData(nameof(SampleFiles))]
    public void EveryProperty_WritesWhatItReads(string path)
    {
        var chart = new OrganizationChart(Read(path));
        foreach (var record in Flatten(chart.Records))
        {
            foreach (var property in Settable(record.GetType()))
            {
                var before = record.Payload.ToArray();
                object? value = property.GetValue(record);

                // Setting a property to what it holds changes nothing.
                property.SetValue(record, value);
                Assert.True(before.AsSpan().SequenceEqual(record.Payload.Span), $"{record.GetType().Name}.{property.Name} = itself changed the record");

                // Setting it to something else reads back as that, and setting it back restores the record.
                if (Other(value) is { } other && !Derived(record, property))
                {
                    try
                    {
                        property.SetValue(record, other);
                    }
                    catch (TargetInvocationException e) when (e.InnerException is OverflowException or ArgumentException)
                    {
                        // A value too large for its field is refused, and the record is left as it was.
                        Assert.True(before.AsSpan().SequenceEqual(record.Payload.Span));
                        continue;
                    }

                    Assert.Equal(other, property.GetValue(record));
                    property.SetValue(record, value);
                    Assert.True(before.AsSpan().SequenceEqual(record.Payload.Span), $"{record.GetType().Name}.{property.Name} wasn't restored");
                }
            }
        }

        // What was changed and put back writes the file it was read from.
        Assert.Equal(Read(path), chart.ToBytes());
    }

    [Fact]
    public void ChangingARecord_ChangesTheFileWritten_NotTheArrayItWasReadFrom()
    {
        var data = Read("Lots.opx");
        var copy = data.ToArray();
        var chart = new OrganizationChart(data);
        var name = Flatten(chart.Records).OfType<FontNameRecord>().First();
        name.Value = "Times New Roman";

        Assert.Equal(copy, data);
        var written = new OrganizationChart(chart.ToBytes());
        Assert.True(written.IsChecksumValid);
        Assert.Equal("Times New Roman", Flatten(written.Records).OfType<FontNameRecord>().First().Value);
    }

    [Fact]
    public void ALongerString_ResizesItsRecord()
    {
        var chart = new OrganizationChart(Read("Lots.opx"));
        var text = Flatten(chart.Records).OfType<TextRecord>().First(t => t.Value.Length > 0);
        int size = text.RecordSize;
        text.Value += " and more";

        Assert.Equal(size + " and more".Length, text.RecordSize);
        var written = new OrganizationChart(chart.ToBytes());
        var reread = Flatten(written.Records).OfType<TextRecord>().ToList();
        Assert.Contains(reread, t => t.Value == text.Value);
        Assert.Equal(Flatten(chart.Records).Count(), Flatten(written.Records).Count());
    }

    [Fact]
    public void ARemovedSection_IsLeftOut()
    {
        var chart = new OrganizationChart(Read("Lots.opx"));
        var root = chart.Records.OfType<OrganizationChartSubstream>().First();
        var title = Find(root, OrganizationChartRecordId.TitleSection);
        Assert.NotNull(title);
        Remove(root, title!);

        var written = new OrganizationChart(chart.ToBytes());
        Assert.Null(Find(written.Records.OfType<OrganizationChartSubstream>().First(), OrganizationChartRecordId.TitleSection));
    }

    private static OrganizationChartSubstream? Find(OrganizationChartSubstream section, OrganizationChartRecordId id)
    {
        foreach (var record in section.Records)
        {
            if (record is OrganizationChartSubstream inner)
            {
                if (inner.Id == id)
                {
                    return inner;
                }

                if (Find(inner, id) is { } found)
                {
                    return found;
                }
            }
        }

        return null;
    }

    private static bool Remove(OrganizationChartSubstream section, OrganizationChartRecord record) =>
        section.Records.Remove(record) || section.Records.OfType<OrganizationChartSubstream>().Any(inner => Remove(inner, record));

    private static IEnumerable<OrganizationChartRecord> Flatten(IEnumerable<OrganizationChartRecord> records)
    {
        foreach (var record in records)
        {
            yield return record;
            if (record is OrganizationChartSubstream section)
            {
                foreach (var inner in Flatten(section.Records))
                {
                    yield return inner;
                }
            }
        }
    }

    private static IEnumerable<PropertyInfo> Settable(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.CanRead && p.SetMethod is { IsPublic: true } && p.GetIndexParameters().Length == 0);

    // Properties whose reading is more than their bytes: a box of the hidden type reads as hidden whatever its flag.
    private static bool Derived(OrganizationChartRecord record, PropertyInfo property) =>
        record is BoxRecord { Type: BoxRecord.BoxType.Hidden } && property.Name == nameof(BoxRecord.IsHidden)
        // A formula's text is null for a predefined code, whatever its bytes.
        || record is FormulaRecord { PredefinedCode: not 0 } && property.Name == nameof(FormulaRecord.Text)
        // A text style's colour is null for the properties that aren't colours.
        || record is TextStyleRecord && property.Name == nameof(TextStyleRecord.Color)
        // A currency symbol is cut at four characters.
        || property.Name == "CurrencySymbol";

    // Another value of the same type, or null where there's no simple one.
    private static object? Other(object? value) => value switch
    {
        bool b => !b,
        byte b => (byte)(b ^ 0x5A),
        ushort u => (ushort)(u ^ 0x5A5A),
        short s => (short)(s ^ 0x5A5A),
        uint u => u ^ 0x5A5A5A5A,
        int i => i ^ 0x5A5A5A5A,
        long l => l ^ 0x5A5A5A5A5A5A,
        double d => d + 1,
        char c => (char)(c ^ 0x1F),
        string s => s + "x",
        Color c => Color.FromArgb(c.R ^ 0x5A, c.G ^ 0x3C, c.B ^ 0x0F),
        Enum e => Enum.ToObject(e.GetType(), Convert.ToUInt64(e) ^ 1),
        _ => null,
    };
}
