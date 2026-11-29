namespace OrgPlusChartReader.Rendering;

public sealed partial class ChartLayout
{
    // ----- text ----------------------------------------------------------------------------------------------------

    private TextPlacement[] PlaceTexts()
    {
        var texts = new List<TextPlacement>();
        PlaceTitle(texts);
        for (int b = 0; b < _chart.Boxes.Length; b++)
        {
            var box = _chart.Boxes[b];
            if (!_chart.Templates.TryGetValue(box.Record.TemplateId, out var template))
            {
                continue;
            }

            var p = Boxes[b];
            // A text list's text starts one below its top and an inset less one from its left.
            bool textList = IsTextList(b);
            int top = textList ? 1 : template.Margins[0], left = template.Margins[1] - (textList ? 1 : 0);
            int right = template.Margins[3];
            int y = p.Top + top;
            TemplateLines(b);
            for (int k = 0; k < _lineCount; k++)
            {
                var line = _lines[k];

                // The line's height and baseline come from its tallest font; it is aligned as its first field says.
                int width = 0, ascent = 0, height = 0;
                foreach (var field in line)
                {
                    var size = FontFor(field.Style);
                    width += size.TextWidth(field.Text);
                    ascent = Math.Max(ascent, size.Ascent);
                    height = Math.Max(height, size.Height + 2);
                }

                int space = p.Right - p.Left - left - right;
                int x = p.Left + left + Align(line[0].Style.Alignment, space, width);
                foreach (var field in line)
                {
                    var size = FontFor(field.Style);
                    texts.Add(Text(b, x, y + ascent, field.Text, field.Style));
                    x += size.TextWidth(field.Text);
                }

                y += height;
            }
        }

        return texts.ToArray();
    }

    /// <summary>
    /// Part 1 of the title, centred between the margins, across as many pages as the chart is, with its baseline
    /// 4 + its ascent below the top margin.
    /// </summary>
    private void PlaceTitle(List<TextPlacement> texts)
    {
        int at = Array.FindIndex(_chart.TitleParts, p => p.Index == 1);
        if (at < 0 || _chart.TitleParts[at].Text.Length == 0)
        {
            return;
        }

        var part = _chart.TitleParts[at];
        var page = _chart.PageSetup;
        int y = (int)page.TopMargin + 4;
        foreach (string line in part.Text.Split('\r'))
        {
            var size = FontFor(part.Style);
            int space = _pagesAcross * _pageWidth - (int)page.LeftMargin - (int)page.RightMargin;
            if (line.Length > 0)
            {
                int x = (int)page.LeftMargin + Align(part.Style.Alignment, space, size.TextWidth(line));
                texts.Add(Text(-1, x, y + size.Ascent, line, part.Style));
            }

            y += size.Height + 2;
        }
    }

    /// <summary>Where a line of the given width starts in a space, for alignment property 7: 1 centre, 2 right, else left.</summary>
    private static int Align(int alignment, int space, int width) => alignment switch
    {
        1 => FloorHalf(space - width),
        2 => space - width,
        _ => 0,
    };

    private TextPlacement Text(int box, int x, int y, string text, TextStyle style) =>
        new(box, x, y, text, FaceName(style), -2 * style.PointSize, style.Bold, style.Italic, style.Underline,
            style.Colour);
}
