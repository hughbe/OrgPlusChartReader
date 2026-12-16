using System.Text;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader.Rendering;

public sealed partial class ChartLayout
{
    // ----- the fields a box shows ----------------------------------------------------------------------------------

    private static readonly Encoding s_windows1252 = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    private ChartField[]?[]? _shownFields; // made for the boxes that show a name in a format, when one does
    private TextControl? _control;

    /// <summary>
    /// A box's fields as it shows them: its Name field put through the name format its style has, each part keeping
    /// its runs (docs/rendering/text.md#name-formats); the rest as stored.
    /// </summary>
    private ChartField[] ShownFields(int b)
    {
        if (_shownFields?[b] is { } shown)
        {
            return shown;
        }

        var fields = _chart.Boxes[b].Fields;
        for (int i = 0; i < fields.Length; i++)
        {
            if (fields[i].Style.NameFormat != 0 && IsNameField(fields[i].Index))
            {
                fields = (ChartField[])fields.Clone();
                fields[i] = InNameFormat(fields[i]);
                _shownFields ??= new ChartField[]?[_chart.Boxes.Length];
                _shownFields[b] = fields;
            }
        }

        return fields;
    }

    /// <summary>Whether the document's field at <paramref name="index"/> is a Name field.</summary>
    private bool IsNameField(int index)
    {
        foreach (var definition in _chart.FieldDefinitions)
        {
            if (definition.Index == index)
            {
                return definition.Kind == BoxTextPartTypeRecord.BoxTextPartType.Name;
            }
        }

        return false;
    }

    private string?[]? _labels;

    /// <summary>The label drawn before the field at <paramref name="index"/>: the document's label for it and ": ", or
    /// null when the document has no such field.</summary>
    private string? LabelOf(int index)
    {
        if (_labels == null)
        {
            _labels = new string?[30];
            foreach (var definition in _chart.FieldDefinitions)
            {
                _labels[definition.Index] = definition.Label + ": ";
            }
        }

        return (uint)index < 30 ? _labels[index] : null;
    }

    /// <summary>Whether a field is drawn after its label: its style shows it and the document has the field.</summary>
    private bool Labelled(in ChartField field) => field.Style.ShowsLabel && LabelOf(field.Index) != null;

    /// <summary>A line's piece that draws a field's label, in the style of the field's first run.</summary>
    private ChartField LabelPiece(in ChartField field) => new(field.Index, LabelOf(field.Index)!, field.Style, ChartField.LabelRuns);

    /// <summary>
    /// A label's width (<c>0x44092D</c>): its text in its font, with the shadow's offset across added once for a drop or
    /// block shadow and twice for a 3D one (docs/rendering/text-control.md#field-labels).
    /// </summary>
    private int LabelWidth(in ChartField label)
    {
        int width = FontFor(label.Style).TextWidth(label.Text);
        return label.Style.ShadowType switch
        {
            1 or 2 => width + Math.Abs(label.Style.ShadowX),
            7 or 8 => width + 2 * Math.Abs(label.Style.ShadowX),
            _ => width,
        };
    }

    /// <summary>How wide a piece of a line is: a label's width, or its text's.</summary>
    private int PieceWidth(in ChartField piece) => piece.IsLabel ? LabelWidth(piece) : TextWidth(FontFor(piece.Style), piece.Text);

    /// <summary>
    /// A Name field in its name format, as the program's formatter (<c>0x444E40</c>) rebuilds it in the text control
    /// (docs/rendering/text-control.md): each run carries the style it came from.
    /// </summary>
    private ChartField InNameFormat(in ChartField field)
    {
        var text = s_windows1252.GetBytes(field.Text);
        var styles = new TextStyle[field.Runs.Length + 1];
        var runs = new TextRun[styles.Length];
        int count = 0;
        for (int r = 0; r < styles.Length; r++)
        {
            int start = r == 0 ? 0 : Math.Min(field.Runs[r - 1].Start, text.Length);
            int end = r == styles.Length - 1 ? text.Length : Math.Min(field.Runs[r].Start, text.Length);
            if (r > 0 && end <= start)
            {
                continue;
            }

            styles[count] = r == 0 ? field.Style : field.Runs[r - 1].Style;
            runs[count] = Run(styles[count], start, Math.Max(end - start, 0), count);
            count++;
        }

        _control ??= new TextControl(_fonts, face => _chart.Fonts.TryGetValue(face, out var name) ? name : null);
        _control.Load(text, runs.AsSpan(0, count));
        _control.FormatName(field.Style.NameFormat);

        var formatted = _control.Runs;
        var after = formatted.Length > 1 ? new (int, TextStyle)[formatted.Length - 1] : null;
        for (int r = 1; r < formatted.Length; r++)
        {
            after![r - 1] = (formatted[r].Start, styles[formatted[r].Field28]);
        }

        return new ChartField(field.Index, s_windows1252.GetString(_control.Text), styles[formatted[0].Field28], after);

        // A run in the control's form: its face, size, style, colour and shadow, and which of the field's styles it
        // has, kept where the control keeps nothing of its own.
        static TextRun Run(in TextStyle style, int start, int length, int index) => new()
        {
            Face = style.FontIndex,
            Size = style.PointSize,
            Style = (style.Bold ? 1 : 0) | (style.Italic ? 2 : 0) | (style.Underline ? 4 : 0),
            Colour = style.Colour,
            Shadow = style.ShadowType switch { 1 => 1, 2 => 2, 7 => 3, 8 => 4, _ => 0 },
            ShadowAcross = style.ShadowX,
            ShadowDown = style.ShadowY,
            Start = start,
            Length = length,
            Field28 = index,
        };
    }
}
