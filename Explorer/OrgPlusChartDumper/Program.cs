using OrgPlusChartReader;
using OrgPlusChartReader.Embedding;
using OrgPlusChartReader.Rendering;

if (args.Length == 0)
{
    Console.Error.WriteLine("Usage: OrgPlusChartDumper <path-to-chart.opx|.org|document> [--embedded <n>] [--png <out.png> [--dpi <n>]] [--svg <out.svg>] [--opx <out.opx>]");
    return 1;
}

// The value given after an option, or null when the option isn't given.
string? Option(string name)
{
    int at = Array.IndexOf(args, name);
    return at > 0 && at + 1 < args.Length ? args[at + 1] : null;
}

try
{
    byte[] data = File.ReadAllBytes(args[0]);
    OrganizationChart chart;
    if (OrgPlusChart.IsOrgPlusChart(data))
    {
        // A .ORG chart is printed as it is, or converted to the chart the program makes of it (docs/format/org.md#importing)
        // to be written as an OPX file or drawn.
        var org = new OrgPlusChart(data);
        if (Option("--opx") is { } opxPath)
        {
            File.WriteAllBytes(opxPath, OrgPlusImport.ToOpx(org));
            Console.WriteLine($"Wrote the imported chart to {opxPath}");
            return 0;
        }

        if (Option("--png") is null && Option("--svg") is null)
        {
            DumpOrg(org);
            return 0;
        }

        chart = OrgPlusImport.ToChart(org);
    }
    else if (data.Length >= 4 && data[0] == (byte)'U' && data[1] == (byte)'O' && data[2] == (byte)'C' && data[3] == (byte)'F')
    {
        chart = new OrganizationChart(data);
        if (Option("--opx") is { } opxPath)
        {
            // A chart from another Org Plus edition is converted as Microsoft's edition converts it when it opens it
            // (docs/format/versions.md#opening-a-chart-from-another-edition).
            if (!OtherEditionConversion.Applies(chart))
            {
                Console.Error.WriteLine("The chart was written by Microsoft's edition: the program doesn't convert it.");
                return 1;
            }

            File.WriteAllBytes(opxPath, OtherEditionConversion.ToOpx(chart, out var changes));
            foreach (var line in OtherEditionConversion.Messages(changes))
            {
                Console.WriteLine(line);
            }

            Console.WriteLine($"Wrote the converted chart to {opxPath}");
            return 0;
        }
    }
    else
    {
        // A Word, Excel or PowerPoint document, or an object's storage: list its charts, and take the one asked for
        // (docs/format/embedding.md).
        var embedded = EmbeddedChart.Find(data);
        if (embedded.Count == 0)
        {
            Console.Error.WriteLine($"'{args[0]}' holds no chart.");
            return 1;
        }

        int which = Option("--embedded") is { } n ? int.Parse(n, System.Globalization.CultureInfo.InvariantCulture) : 0;
        for (int i = 0; i < embedded.Count; i++)
        {
            var e = embedded[i];
            Console.Error.WriteLine($"{(i == which ? '>' : ' ')} {i}: {e.Path.Replace("\u0001", "\\x01")} ({e.Stream}, {e.Data.Length} bytes{(e.IsOpx ? "" : ", not a chart of this format")})");
        }

        if (which < 0 || which >= embedded.Count || !embedded[which].IsOpx)
        {
            Console.Error.WriteLine($"No chart {which} to read.");
            return 1;
        }

        chart = embedded[which].Open();
    }

    if (Option("--svg") is not null || Option("--png") is not null)
    {
        // Lay the chart out and draw it as the program prints it (docs/library.md#rendering), measuring text with the
        // fonts macOS has; write it as SVG, as a PNG painted as GDI would, or both.
        var drawing = ChartLayout.Compute(chart, FontCatalog.Installed).Draw();
        if (Option("--svg") is { } svgPath)
        {
            using (var file = File.Create(svgPath))
            {
                drawing.WriteSvg(file);
            }

            Console.WriteLine($"Wrote {svgPath}");
        }

        if (Option("--png") is { } pngPath)
        {
            double dpi = Option("--dpi") is { } d ? double.Parse(d, System.Globalization.CultureInfo.InvariantCulture) : 96;
            var raster = drawing.Rasterize(dpi);
            File.WriteAllBytes(pngPath, raster.ToPng());
            Console.WriteLine($"Wrote {raster.Width} x {raster.Height} pixels to {pngPath}");
        }

        return 0;
    }

    foreach (var record in chart.Records)
    {
        Dump(record, 0);
    }

    if (chart.SlackBytes.Length != 0)
    {
        Console.WriteLine($"Slack bytes before footer: {chart.SlackBytes.Length}");
    }

    if (!chart.IsChecksumValid)
    {
        Console.WriteLine("Warning: the footer checksums do not match; the file was probably modified after it was saved.");
    }

    return 0;
}
catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"Could not read '{args[0]}': {e.Message}");
    return 1;
}

// A .ORG chart (docs/format/org.md): its non-empty header items by number, the settings they name, then each record's
// non-empty fields.
static void DumpOrg(OrgPlusChart chart)
{
    Console.WriteLine($"ORG version {chart.Version}");
    for (int n = OrgPlusChart.FirstItem; n <= OrgPlusChart.LastItem; n++)
    {
        string item = chart.GetItem(n);
        if (item.Length != 0)
        {
            Console.WriteLine($"  Item 0x{n:X2}: {item}");
        }
    }

    Console.WriteLine($"  DefaultBoxStyle={chart.DefaultBoxStyle}, LowestLevelStyle={chart.LowestLevelStyle} " +
                      $"[{string.Join(", ", chart.LowestLevelStyles)}], " +
                      $"HalvesGaps={chart.HalvesGaps}, HasPrinterEdgeAllowance={chart.HasPrinterEdgeAllowance}, " +
                      $"AmountsNeedRecalculating={chart.AmountsNeedRecalculating}, PaperSize={chart.PaperSize}, IsPortrait={chart.IsPortrait}, " +
                      $"FontStyles=[{chart.NameFontStyle}, {chart.TitleFontStyle}, {chart.OtherFontStyle}], " +
                      $"UsesThousandsSeparators={chart.UsesThousandsSeparators}, TextAlignment={chart.TextAlignment}, " +
                      $"AmountAlignment={chart.AmountAlignment}, ShowsTextLabels={chart.ShowsTextLabels}, " +
                      $"ShowsAmountLabels={chart.ShowsAmountLabels}, TitleStyle={chart.TitleStyle}, " +
                      $"ShowsNameLast={chart.ShowsNameLast}, NameFormat={chart.NameFormat}");
    foreach (var set in new[] { OrgPlusTemplateSet.Ordinary, OrgPlusTemplateSet.Grouped, OrgPlusTemplateSet.Assistant })
    {
        var shown = Enumerable.Range(0, 6).Where(f => chart.ShowsField(set, f));
        Console.WriteLine($"  {set} template: fields [{string.Join(", ", shown)}]");
    }

    Console.WriteLine($"  Every template: ShowsFieldsSixToNine={chart.ShowsFieldsSixToNine}, ShowsFieldTen={chart.ShowsFieldTen}, " +
                      $"ShowsFieldEleven={chart.ShowsFieldEleven}");
    for (int a = 0; a < OrgPlusRecord.AmountCount; a++)
    {
        if (chart.ShowsAmount(a) || chart.IsAmountConsolidated(a))
        {
            Console.WriteLine($"  Amount {a}: Shown={chart.ShowsAmount(a)}, Consolidated={chart.IsAmountConsolidated(a)}, " +
                              $"CurrencySign={chart.HasCurrencySign(a)}, DecimalPlaces={chart.GetDecimalPlaces(a)}, " +
                              $"HiddenAt={chart.GetAmountHiddenAt(a)}");
        }
    }

    Console.WriteLine($"  Kept fields: {string.Join(", ", OrgPlusImport.GetKeptFields(chart))}");
    for (int i = 0; i < chart.Records.Count; i++)
    {
        var record = chart.Records[i];
        Console.WriteLine($"Record {i}: Id={record.Id}, ManagerId={record.ManagerId}, Kind={record.Kind}, LineStyle={record.LineStyle}, " +
                          $"BoxStyle={(record.HasOwnBoxStyle ? record.BoxStyle.ToString() : "chart's")}, " +
                          $"ShowsOnlyAmounts={record.ShowsOnlyAmounts}, HidesAmounts={record.HidesAmounts}, " +
                          $"SubordinateStyle={record.SubordinateStyle}");
        for (int f = 1; f <= OrgPlusChart.FieldsPerRecord; f++)
        {
            string field = record.GetField(f);
            if (field.Length == 0)
            {
                continue;
            }

            string what = f >= OrgPlusRecord.FirstAmountField ? $"amount {f - OrgPlusRecord.FirstAmountField}"
                : f >= OrgPlusRecord.FirstLineField ? $"line {f - OrgPlusRecord.FirstLineField}"
                : "";
            Console.WriteLine($"  Field {f}{(what.Length != 0 ? " (" + what + ")" : "")}: {field}");
        }
    }
}

static void Dump(OrganizationChartRecord record, int indent)
{
    string padding = new(' ', indent * 2);
    if (record is OrganizationChartSubstream substream)
    {
        Console.WriteLine($"{padding}{record.Id} {{");
        foreach (var child in substream.Records)
        {
            Dump(child, indent + 1);
        }

        // OrgPlus 4's stored background and OrgPlus 5's document are spread over chunks: show them decoded
        // (docs/format/records/0x4016-backgrounds.md, docs/format/records/0x4023-embedded-document.md).
        if (record.Id == OrganizationChartRecordId.BackgroundSection)
        {
            var background = Background.Read(substream.Records.OfType<BackgroundDataRecord>());
            Console.WriteLine($"{padding}  = Background: {Fields(background)}");
        }
        else if (record.Id == OrganizationChartRecordId.EmbeddedDocumentSection)
        {
            try
            {
                var document = new OrgPlus5Document(substream.Records.OfType<EmbeddedDocumentDataRecord>().SelectMany(c => c.Data.ToArray()).ToArray());
                Console.WriteLine($"{padding}  = Document: Signature={document.Signature}, BodyLength={document.BodyLength}, " +
                                  $"Body={Bytes(document.Body)}");
                if (document.Header != null)
                {
                    Console.WriteLine($"{padding}    Header: {Describe(document.Header)}");
                }

                Print(document.Project.Root, padding + "    ");
            }
            catch (InvalidDataException e)
            {
                Console.WriteLine($"{padding}  = Document: {e.Message}");
            }
        }

        Console.WriteLine($"{padding}}}");
        return;
    }

    Console.WriteLine($"{padding}{record.Id}: {Describe(record)}");
}

// A record's fields, as the generator lists them (Explorer/OrgPlusChartReader.Generators), or its bytes when it has none.
static string Describe(OrganizationChartRecord record) => record.Properties.Count != 0
    ? string.Join(", ", record.Properties)
    : Convert.ToHexString(record.Payload.Span);

static string Fields(Background b) =>
    $"Key={b.Key}, Version={b.Version}, Style={b.Style}, BoxAlign={b.BoxAlign}, SolidColor={b.SolidColor}, " +
    $"IsTransparent={b.IsTransparent}, GradientColor1={b.GradientColor1}, GradientColor2={b.GradientColor2}, " +
    $"GradientType={b.GradientType}, GradientStyle={b.GradientStyle}, GradientVariant={b.GradientVariant}, " +
    $"TextureFile={b.TextureFile}, PictureFile={b.PictureFile}, AspectRatio={b.AspectRatio}, PatternColor={b.PatternColor}, " +
    $"Picture={(b.Picture is { } p ? Bytes(p) : "null")}, Texture={(b.Texture is { } t ? Bytes(t) : "null")}";

// An OrgPlus 5 object, its properties and the objects inside it (docs/format/property-stream.md).
static void Print(OrgPlus5Object item, string padding)
{
    Console.WriteLine($"{padding}{item}: {string.Join(", ", item.Properties.Select(property => $"{property.Name ?? $"{property.Key}"}={Value(property)}"))}");
    foreach (var child in item.Children)
    {
        Print(child, padding + "  ");
    }
}

static string Value(OrgPlus5Property property) => property.Type switch
{
    OrgPlus5PropertyType.Int64 => $"{property.Money}",
    OrgPlus5PropertyType.Double => $"{property.Double}",
    OrgPlus5PropertyType.Doubles => $"({string.Join(", ", property.Doubles)})",
    OrgPlus5PropertyType.Empty => "",
    _ when property.IsText => $"\"{string.Concat(property.Text!.Select(c => char.IsControl(c) ? $"\\x{(int)c:X2}" : $"{c}"))}\"",
    _ => property.Int32?.ToString() ?? Bytes(property.Data.ToArray()),
};

static string Bytes(byte[] bytes) =>
    $"{bytes.Length} bytes: {Convert.ToHexString(bytes, 0, Math.Min(bytes.Length, 16))}{(bytes.Length > 16 ? "..." : "")}";
