using System.Text;
using OrgPlusChartReader.Rendering.Layout;

namespace OrgPlusChartReader.Rendering;

/// <summary>
/// The text of a box's fields as the box painter (<c>DrawPosition</c>, <c>0x431EDC</c>) prints it: each field's text
/// object through the text painter (<c>0x4ABFC1</c>, <c>0x4F3525</c>), then its label (<c>0x430FA4</c>)
/// (docs/rendering/drawing.md#text).
/// </summary>
public sealed partial class ChartDrawing
{
    private static readonly Encoding s_ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

    // The separator the program puts after a label (0x531084).
    private static ReadOnlySpan<byte> LabelEnd => ": "u8;

    // A label is at most this many characters (0x430FA4).
    private const int LongestLabel = 0x102;

    private List<TextPlacement>? _groupTexts;

    // The font the DC holds, which a run whose face isn't installed leaves as it is.
    private FontSize? _font;
    private string _face = "";
    private int _fontSize, _fontStyle;

    /// <summary>
    /// A field's text and label, as <c>DrawPosition</c> draws them with the DC's origin at the field's place in the
    /// box: the field's text, or the text of its name format when it is shown in one; a picture's frame; then, when
    /// the field is labelled, its label left of it by the label's width.
    /// </summary>
    private void PaintFieldText(in BoxEntry e, in FieldPlace place, int index, int ox, int oy, ClipRectangle within)
    {
        var text = TextOf(e.Box, index);
        if (text != null && place.NameFormat != 0 && text.Formatted >= 0)
            text = TextOf(e.Box, text.Formatted);
        if (text == null)
            return;

        int x = ox + e.Rect.Left + place.X, y = oy + e.Rect.Top + place.Y;
        if (text.Kind == 1)
            PaintFieldPicture(e, text, x, y, place.Room, within);
        else
            PaintText(e.Box, text, x, y, place.Room, within);
        if (place.Labelled != 0)
            PaintLabel(e.Box, index, text, x - place.LabelWidth, y, within);
    }

    /// <summary>
    /// A picture field (DrawPosition, <c>0x432A9F</c> to <c>0x432BB0</c>, docs/rendering/drawing.md#pictures-in-boxes):
    /// its picture at its shown size, at the field's left, its right edge at the field's room, or halfway between by
    /// its alignment, then a frame round it one unit wide in the box's border colour, whether or not there is a
    /// picture to draw.
    /// </summary>
    private void PaintFieldPicture(in BoxEntry e, TextObject text, int x, int y, int room, ClipRectangle within)
    {
        ReadOnlySpan<int> data = text.Data;
        // An empty picture field's object can end before its last words: the program reads what follows it in
        // memory, which the harness has as 0 (docs/rendering/drawing.md#pictures-in-boxes).
        data = data[..Math.Min(data.Length, Math.Max(0, (text.Size - 0x50 - text.DataAt) / 4))];
        int width = Word(data, 3), height = Word(data, 4);
        int left = x + Word(data, 8) switch
        {
            0 => 0,
            6 => (room - width) / 2,
            _ => room - width,
        };
        if (Word(data, 1) >= 0 && _layout.Read.Pictures is { } pictures
            && pictures.TryGetValue((Word(data, 0), Word(data, 1)), out var picture))
            DrawPicture(picture, left, y, left + width, y + height, within);
        _primitives.Add(new Primitive(PrimitiveKind.Rectangle, e.Box, left, y, left + width, y + height, 1, e.BorderColour,
            clip: within));
    }

    private static int Word(ReadOnlySpan<int> data, int k) => k < data.Length ? data[k] : 0;

    /// <summary>
    /// The title's parts (<c>0x4AAC0D</c>, <c>0x4AC1DE</c>, docs/rendering/drawing.md#the-title): each part whose
    /// rectangle, with its right and bottom edges, meets <paramref name="area"/>, its text drawn by the text painter
    /// from the rectangle's corner with the rectangle's width as its room, unclipped in a metafile. A centre title
    /// that is the placeholder "Chart Title" (string 720), in any case, is drawn with no characters in its first line.
    /// The title's reader skips pictures, so a part is never one.
    /// </summary>
    private void PaintTitle(Pages pages, TextObject?[] title, in Bounds area)
    {
        for (int p = 0; p < pages.Parts.Length; p++)
        {
            var r = pages.Parts[p];
            int right = r.Right + 1, bottom = r.Bottom + 1;
            if (Math.Max(r.Left, area.Left) >= Math.Min(right, area.Right) || Math.Max(r.Top, area.Top) >= Math.Min(bottom, area.Bottom))
                continue;
            if ((uint)p >= (uint)title.Length || title[p] is not { Kind: not 1 } text)
                continue;
            if (p == 1 && IsPlaceholder(text.Text) && text.LineCount > 0)
            {
                text = text.Clone();
                text.Lines[0].Break = 0;
            }

            PaintText(-1, text, r.Left, r.Top, right - r.Left - 1, null);
        }
    }

    /// <summary>Whether a title is "Chart Title", as <c>lstrcmpiA</c> compares it.</summary>
    private static bool IsPlaceholder(ReadOnlySpan<byte> text)
    {
        var placeholder = "Chart Title"u8;
        if (text.Length != placeholder.Length)
            return false;
        for (int i = 0; i < text.Length; i++)
        {
            if ((text[i] | 0x20) != (placeholder[i] | 0x20) || (text[i] | 0x20) is < (byte)'a' or > (byte)'z' && text[i] != placeholder[i])
                return false;
        }

        return true;
    }

    private TextObject? TextOf(int box, int index) =>
        _groups.Texts is { } all && (uint)box < (uint)all.Length && all[box] is { } texts && (uint)index < (uint)texts.Length
            ? texts[index]
            : null;

    /// <summary>
    /// A text object's lines (<c>0x4ABFC1</c>, then <c>0x4F3525</c>), from (<paramref name="x"/>, <paramref name="y"/>):
    /// all of them when the text wraps, otherwise only the first. Each line is drawn in passes: a first in the shadow
    /// colour at the shadow's offset when a run on it has a shadow, a second in the highlight the other way when one
    /// is raised or sunken, then the text itself; each pass piece by piece, a piece running to the end of its run or
    /// to the line's last break, from the line's left, each after the last by its width.
    /// </summary>
    private void PaintText(int box, TextObject text, int x, int y, int room, ClipRectangle? within)
    {
        var lines = text.Lines;
        var runs = text.Runs;
        var chars = text.Text;
        // The painter is asked for one line unless the text wraps (0x4ABFC1's sixth argument).
        int end = Math.Min((text.Flags & TextFlags.Wraps) != 0 ? lines.Length : 1, lines.Length);
        if (end == 0 || runs.Length == 0)
            return;

        int line = 0, run = lines[0].FirstRun, lineRun = run, pos = lines[0].Start;
        int colour = runs[run].Colour;
        Select(runs[run]);
        // Into a metafile (0x53367C set) the run's second font is selected, with its overhang.
        int overhang = runs[run].SecondOverhang;
        int passes = Passes(lines, runs, 0), pass = 1;
        bool reselect = passes > 1;
        // A line starts at its left (+0x10; its x, +8, only with no room on a screen), its baseline its ascent below
        // its top.
        int left = lines[0].Left, baseline = lines[0].Y + lines[0].Ascent;
        int across = 0, down = 0;
        while (line < end)
        {
            int count = lines[line].Break - (pos - lines[line].Start);
            if (count < 1)
            {
                if (pass < passes)
                {
                    reselect = true;
                    pass++;
                }
                else
                {
                    if (++line >= end)
                        break;
                    passes = Passes(lines, runs, line);
                    pass = 1;
                    if (passes > 1)
                        reselect = true;
                    // The next line starts from the run the last ended in, not its own first.
                    lineRun = run;
                }

                run = lineRun;
                pos = lines[line].Start;
                count = lines[line].Break;
                left = lines[line].Left;
                baseline = lines[line].Y + lines[line].Ascent;
            }

            bool skip = false;
            while (run < runs.Length - 1 && runs[run + 1].Start <= pos)
            {
                run++;
                reselect = true;
            }

            ref readonly var r = ref runs[run];
            if (reselect)
            {
                Select(r);
                overhang = r.SecondOverhang;
                reselect = false;
                if (pass == 1 && passes > 1)
                {
                    // The first pass draws each run in its shadow's colour, the highlight for a sunken one, at its
                    // offsets; a run without a shadow isn't drawn.
                    if (r.Shadow == 0)
                        skip = true;
                    else
                        colour = r.Shadow == 4 ? r.Field44 : r.Field40;
                    (across, down) = (r.ShadowAcross, r.ShadowDown);
                }
                else if (pass == 2 && passes == 3)
                {
                    // The second, for raised and sunken runs only, the other colour the other way.
                    if (r.Shadow == 3)
                        colour = r.Field44;
                    else if (r.Shadow == 4)
                        colour = r.Field40;
                    else
                        skip = true;
                    (across, down) = (-r.ShadowAcross, -r.ShadowDown);
                }
                else
                {
                    colour = r.Colour;
                    (across, down) = (0, 0);
                }
            }

            int rest = r.Length - (pos - r.Start);
            if (rest < count)
                count = rest;
            var piece = chars.Slice(pos, count);
            if (!skip)
            {
                if (r.Shadow == 1)
                {
                    Out(box, x + left + across, y + baseline + down, piece, r, colour, room, within);
                }
                else if (r.Shadow is < 2 or > 4)
                {
                    Out(box, x + left - overhang, y + baseline, piece, r, colour, room, within);
                }
                else
                {
                    // A block, raised or sunken shadow is n copies stepped towards its offsets, n the larger; the
                    // text itself one.
                    int n = Math.Max(Math.Abs(down), Math.Abs(across));
                    if (pass == passes)
                        n = 1;
                    for (int k = 0; k < n; k++)
                        Out(box, x + left + Step(across, n, k), y + baseline + Step(down, n, k), piece, r, colour, room, within);
                }
            }

            left += _font?.TextWidth(piece) ?? 0;
            pos += count;
        }
    }

    /// <summary>
    /// How many passes a line takes (<c>0x4F340A</c>): 3 when a run on it is raised or sunken, 2 when one has a shadow
    /// beside it, otherwise 1. Its runs are its first to the next line's first, and that one too when the next line
    /// starts inside it.
    /// </summary>
    private static int Passes(Span<TextLine> lines, Span<TextRun> runs, int line)
    {
        int end;
        if (line < lines.Length - 1)
        {
            end = lines[line + 1].FirstRun;
            if (end < runs.Length && runs[end].Start < lines[line + 1].Start)
                end++;
        }
        else
        {
            end = runs.Length;
        }

        int passes = 1;
        for (int r = lines[line].FirstRun; r < end; r++)
        {
            int shadow = runs[r].Shadow;
            if (shadow is 1 or 2 && passes < 2)
                passes = 2;
            else if (shadow is 3 or 4)
                passes = 3;
        }

        return passes;
    }

    /// <summary>
    /// A field's label (<c>0x430FA4</c>): the document field's label and ": ", in the font, colour and shadow of the
    /// text's first run, on the text's first baseline, from (<paramref name="x"/>, <paramref name="y"/>) or, when
    /// its shadow reaches left, right of it by the shadow's offset.
    /// </summary>
    private void PaintLabel(int box, int field, TextObject text, int x, int y, ClipRectangle within)
    {
        if (field < 0 || _groups.Fields is not { } fields || field >= fields.Length || fields[field] is not { } definition)
            return;
        ref readonly var r = ref text.Runs[0];
        Select(r);
        int length = Math.Min(definition.Length, LongestLabel);
        Span<byte> label = stackalloc byte[LongestLabel + 2];
        definition.Bytes.AsSpan(0xD0, length).CopyTo(label);
        LabelEnd.CopyTo(label[length..]);
        label = label[..(length + LabelEnd.Length)];

        int baseline = y + text.Lines[0].Ascent;
        int across = r.ShadowAcross, down = r.ShadowDown, n = Math.Max(Math.Abs(down), Math.Abs(across)), at = 0;
        switch (r.Shadow)
        {
            case 1:
                if (across < 0)
                    at = -across;
                if (down != 0 || across != 0)
                    Out(box, x + across + at, baseline + down, label, r, r.Field40, 1, within);
                break;
            case 2:
                if (across < 0)
                    at = -across;
                for (int k = 0; k < n; k++)
                    Out(box, x + Step(across, n, k) + at, baseline + Step(down, n, k), label, r, r.Field40, 1, within);
                break;
            case 3:
            case 4:
                at = Math.Abs(across);
                int near = r.Shadow == 3 ? r.Field40 : r.Field44, far = r.Shadow == 3 ? r.Field44 : r.Field40;
                for (int k = 0; k < n; k++)
                    Out(box, x + Step(across, n, k) + at, baseline + Step(down, n, k), label, r, near, 1, within);
                for (int k = 0; k < n; k++)
                    Out(box, x + at - Step(across, n, k), baseline - Step(down, n, k), label, r, far, 1, within);
                break;
        }

        Out(box, x + at, baseline, label, r, r.Colour, 1, within);
    }

    /// <summary>
    /// Selects a run's font, as <c>SelectObject</c> does: a face the document hasn't leaves the last. Into a metafile
    /// the program selects the run's second font (<c>+0x34</c>, made by <c>0x4E7B63</c> at the run's size and as wide as
    /// its average character) and measures with its first on the measuring DC; both are the face at twice the size.
    /// </summary>
    private void Select(in TextRun run)
    {
        if (_groups.Control is not { } control || control.FontOf(run) is not { } font)
            return;
        _font = font;
        _face = control.FaceName(run.Face) ?? _face;
        (_fontSize, _fontStyle) = (run.Size, run.Style);
    }

    /// <summary>
    /// Draws a piece of text (<c>0x4F3110</c>) with its baseline's left at (<paramref name="x"/>, <paramref name="y"/>):
    /// with <c>TextOut</c> when it has no room, otherwise with <c>ExtTextOut</c> and each character's width less the
    /// overhang of the measuring DC's font, from half that overhang (at most half the average width) to the left.
    /// Nothing for no characters.
    /// </summary>
    private void Out(int box, int x, int y, ReadOnlySpan<byte> piece, in TextRun run, int colour, int room, ClipRectangle? within)
    {
        if (piece.IsEmpty)
            return;
        if (room >= 1)
            x -= Math.Min(run.Overhang, run.AverageWidth / 2) / 2;
        var texts = _groupTexts ??= [];
        texts.Add(new TextPlacement(box, x, y, s_ansi.GetString(piece), _face, -2 * _fontSize, (_fontStyle & 1) != 0,
            (_fontStyle & 2) != 0, (_fontStyle & 4) != 0, colour & 0xFFFFFF));
        _primitives.Add(new Primitive(PrimitiveKind.Text, box, x, y, 0, 0, 0, colour & 0xFFFFFF, item: texts.Count - 1,
            clip: within));
    }
}
