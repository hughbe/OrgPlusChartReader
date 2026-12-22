using System.Diagnostics.CodeAnalysis;
using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace OrgPlusChartReader.Rendering.Layout;

/// <summary>
/// The program's text control (window class <c>TENClass</c>, procedure <c>0x4F230D</c>), as the box measure and the
/// chart title use it: it is handed a text object, lays the text out in lines across its width, and gives the object
/// back measured (docs/rendering/text-control.md). Its text is measured with <see cref="FontCatalog"/>'s faces, as the
/// program's GDI measures it.
/// </summary>
[Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
public sealed partial class TextControl
{
    private const int Header = 0x50, LineSize = 0x30, RunSize = 0x50;

    private readonly FontCatalog _catalog;
    private Func<int, string?> _faceName;
    private readonly List<(int Face, int Size, int Style, FontSize Font)> _fonts = [];

    private TextLine[] _lines = new TextLine[4];
    private TextRun[] _runs = new TextRun[1];
    private byte[] _text = new byte[64];
    private int _lineCount, _runCount = 1, _length;
    private FontSize? _selected; // the font last selected to measure with: kept when a run's face has none
    private FontSize? _labelFont; // the same for the layout's DC, which labels are measured in
    private readonly int[] _data = new int[8]; // a kind 2 object's data (+0x20E)

    /// <param name="catalog">The faces to measure with.</param>
    /// <param name="faceName">The face name of a run's face index, from the document's fonts, or null when it has
    /// none; the program then measures with the font it had.</param>
    public TextControl(FontCatalog catalog, Func<int, string?> faceName)
    {
        _catalog = catalog;
        _faceName = faceName;
    }

    /// <summary>The catalog the control measures with.</summary>
    internal FontCatalog Catalog => _catalog;

    /// <summary>
    /// Makes the control as a new one with <paramref name="faceName"/> would be, keeping its buffers, and the fonts it
    /// found for each face when <paramref name="sameFaces"/> says the face names are those it had: a layout that takes
    /// over another layout's control.
    /// </summary>
    internal void Reset(Func<int, string?> faceName, bool sameFaces)
    {
        _faceName = faceName;
        _fonts.Clear();
        if (!sameFaces)
            _resolved.Clear();
        _lastResolved = (-1, -1, -1);
        _lastFont = null;
        _selected = null;
        _labelFont = null;
        _lineCount = 0;
        _runCount = 1;
        _length = 0;
        _runs[0] = default;
        Array.Clear(_data);
        Left = Top = Right = Bottom = 0;
        Width = Limit = 32000;
        Kind = 0;
        Flags = 0;
        Alignment = 0;
        NameFormat = 0;
        Field44 = 0;
    }

    /// <summary>The space between the control's edges and its text (<c>+0x20</c>..<c>+0x2C</c>).</summary>
    public int Left, Top, Right, Bottom;

    /// <summary>Its width, and the limit given with it (message <c>0x472</c>, <c>+0x4C</c> and <c>+0x50</c>).</summary>
    public int Width = 32000, Limit = 32000;

    /// <summary>The kind of the object it holds (<c>+4</c>).</summary>
    public int Kind;

    /// <summary>The flags of the object it holds (<c>+0x48</c>): 2 it wraps, 4 it doesn't.</summary>
    public TextFlags Flags;

    /// <summary>0 left, 2 right, 6 centred (<c>+0x54</c>).</summary>
    public int Alignment;

    public int NameFormat;

    /// <summary>❓ <c>+0x44</c>: an object made with another value has its fonts made again.</summary>
    public int Field44;

    /// <summary>Sets the alignment (message <c>0x46A</c> without its flags, <c>0x4F125F</c>).</summary>
    public void Align(int alignment) => Alignment = alignment;

    /// <summary>Takes an object's runs, lines and text as they are, without laying them out: what the control held
    /// before a message, for replaying the program's messages from where it was.</summary>
    public void Restore(TextObject text)
    {
        Kind = text.Kind;
        _runCount = text.RunCount;
        if (_runs.Length < _runCount)
            _runs = new TextRun[_runCount];
        text.Runs.CopyTo(_runs);
        _lineCount = text.LineCount;
        if (_lines.Length < _lineCount)
            _lines = new TextLine[_lineCount];
        text.Lines.CopyTo(_lines);
        _length = text.Length;
        if (_text.Length < _length)
            _text = new byte[_length];
        text.Text.CopyTo(_text);
    }

    /// <summary>
    /// Makes the control with no text (<c>WM_CREATE</c>, <c>0x4E6261</c>), as the sizing driver does
    /// (docs/rendering/text-control.md#making-the-control): one empty run in <paramref name="format"/>'s face, size,
    /// style, colour and shadow, its fonts fetched, and the control as wide as its window, 8,888 by 8, with no
    /// insets, flags or name format.
    /// </summary>
    public void Create(in TextRun format, int kind, int alignment)
    {
        Kind = kind;
        Alignment = alignment;
        NameFormat = 0;
        Flags = 0;
        Field44 = 0;
        Left = Top = Right = Bottom = 0;
        Width = 8888;
        Limit = 8;
        _selected = null; // a new DC
        _runCount = 1;
        ref var run = ref _runs[0];
        run = format;
        run.Start = run.Length = 0;
        run.Font = run.SecondFont = 0;
        FetchFonts(ref run);
        _length = 0;
        Array.Clear(_data);
        Wrap();
    }

    /// <summary>Sets the width and its limit (message <c>0x472</c>, <c>0x4F1D4F</c>): the low and high halves.</summary>
    public void SetWidth(int lparam)
    {
        Width = (short)lparam;
        Limit = (short)(lparam >> 16);
    }

    /// <summary>
    /// Takes a text object (message <c>0x470</c>, <c>0x4E59F0</c>): its runs, fetching the fonts of any that have none
    /// and merging neighbours of one format, its text, alignment, flags and name format; then lays the text out.
    /// </summary>
    public void Load(TextObject? loaded)
    {
        if (loaded is not { } text)
        {
            _runCount = 1;
            _runs[0].Length = 0;
            _length = 0;
            Kind = 0;
        }
        else
        {
            Kind = text.Kind;
            var runs = text.Runs;
            _runCount = runs.Length;
            if (_runs.Length < _runCount)
                _runs = new TextRun[_runCount];
            runs.CopyTo(_runs);
            for (int r = 0; r < _runCount; r++)
            {
                ref var run = ref _runs[r];
                if (run.SecondFont == 0 || run.Font == 0)
                    FetchFonts(ref run);
                else if (Field44 != text.Field44)
                {
                    // Made again from its format: the same fonts, which the handles stand for here.
                    run.Font = FontToken(run.Face, 2 * run.Size, run.Style, 0);
                    run.SecondFont = FontToken(run.Face, 2 * run.Size, run.Style, run.AverageWidth);
                }
            }
            MergeRuns();
            _length = text.Length;
            if (_text.Length < _length)
                _text = new byte[Math.Max(_length, 2 * _text.Length)];
            text.Text.CopyTo(_text);
            Alignment = text.Alignment;
            NameFormat = text.NameFormat;
            Flags = text.Flags;
            if (Kind == 2 && text.Field04 != 0)
            {
                var data = text.Data;
                data[..8].CopyTo(_data);
                bool shown = (data[4] & 0x20) != 0;
                Flags = shown ? Flags | (TextFlags)0x20 : Flags & ~(TextFlags)0x20;
                Flags = (data[4] & 1) != 0 || shown ? Flags | (TextFlags)4 : Flags & ~(TextFlags)4;
            }
        }

        Wrap();
        Flags &= ~(TextFlags)1;
    }

    /// <summary>
    /// Takes a text and its runs as the document holds them, each run with its format, start and length; fetches the
    /// runs' fonts, merges neighbours of one format and lays the text out.
    /// </summary>
    public void Load(ReadOnlySpan<byte> text, ReadOnlySpan<TextRun> runs)
    {
        Kind = 0;
        _runCount = Math.Max(runs.Length, 1);
        if (_runs.Length < _runCount)
            _runs = new TextRun[_runCount];
        if (runs.IsEmpty)
            _runs[0] = default;
        else
            runs.CopyTo(_runs);
        for (int r = 0; r < _runCount; r++)
            FetchFonts(ref _runs[r]);
        MergeRuns();
        _length = text.Length;
        if (_text.Length < _length)
            _text = new byte[Math.Max(_length, 2 * _text.Length)];
        text.CopyTo(_text);
        Wrap();
        Flags &= ~(TextFlags)1;
    }

    /// <summary>The text the control holds.</summary>
    public ReadOnlySpan<byte> Text => _text.AsSpan(0, _length);

    /// <summary>The text's runs, each with its format, start and length.</summary>
    public ReadOnlySpan<TextRun> Runs => _runs.AsSpan(0, _runCount);

    /// <summary>The largest object the control gives back, 32,767 bytes (<c>0x4F05E5</c>): for a text that would make
    /// a larger one it gives none.</summary>
    public const int LargestObject = 0x7FFF;

    /// <summary>
    /// The text as an object (message <c>0x471</c> with <c>0x400</c>, <c>0x4F05E5</c>): its lines, runs and text,
    /// its width (its widest line's), its height, its widest word, the width it was measured at and its format; or
    /// none when it would be larger than <see cref="LargestObject"/>.
    /// </summary>
    public TextObject? Read()
    {
        var texts = new TextCollection();
        return Size > LargestObject ? null : Write(texts, 0);
    }

    /// <summary>
    /// The text as an object, as <see cref="Read()"/> gives it, stored in <paramref name="slot"/> of
    /// <paramref name="into"/> (<c>0x4D9D6A</c>): the sizing stores a field's measure in place of its text. The
    /// control makes no object larger than <see cref="LargestObject"/>, and the collection takes none that would
    /// make its block larger than <see cref="TextCollection.Limit"/>; either way the slot keeps what it had.
    /// </summary>
    public Stored Read(TextCollection into, int slot, out TextObject text)
    {
        text = default;
        int size = Size;
        if (size > LargestObject)
            return Stored.NotMade;
        if (!into.Fits(slot, size))
            return Stored.Refused;
        text = Write(into, slot);
        return Stored.Stored;
    }

    /// <summary>The size of the object the text makes: its header, lines, runs and characters (padded to even), a
    /// special text's padding and a picture's data.</summary>
    private int Size
    {
        get
        {
            int even = (_length + 1) & ~1;
            int extra = Kind == 1 ? 0x28 : Kind == 2 ? 0x20 : 0;
            int padding = Kind is >= 30000 and <= 30002 ? Math.Max(0, 0x50 - even) : 0;
            return Header + LineSize * _lineCount + RunSize * _runCount + even + padding + extra;
        }
    }

    private TextObject Write(TextCollection into, int slot)
    {
        int even = (_length + 1) & ~1;
        int dataAt = LineSize * _lineCount + RunSize * _runCount + even;
        int extra = Kind == 1 ? 0x28 : Kind == 2 ? 0x20 : 0;
        int padding = Kind is >= 30000 and <= 30002 ? Math.Max(0, 0x50 - even) : 0;
        var bytes = into.Overwrite(slot, Header + dataAt + padding + extra);
        var header = MemoryMarshal.Cast<byte, int>(bytes[..Header]);
        header[0] = Kind;
        header[1] = extra;
        header[2] = dataAt + padding;
        header[3] = bytes.Length;
        header[4] = _runCount;
        header[5] = _lineCount;
        header[6] = _length;
        header[7] = Alignment;
        header[8] = (int)Flags;

        int width = 0;
        for (int l = 0; l < _lineCount; l++)
            width = Math.Max(width, _lines[l].TextWidth);
        if (_lineCount == 1 && _runCount == 1)
        {
            // A shadow beside the text widens it by its offset across, on the side it falls.
            ref readonly var run = ref _runs[0];
            int across = run.ShadowAcross;
            switch (run.Shadow)
            {
                case 1 or 2 when Alignment is 0 or 6:
                    if (across > 0)
                        width += across;
                    break;
                case 1 or 2 when Alignment == 2:
                    if (across < 0)
                        width -= across;
                    break;
                case 3 or 4 when Alignment is 0 or 2 or 6:
                    width += Math.Abs(across);
                    break;
            }
        }
        ref readonly var last = ref _lines[_lineCount - 1];
        header[9] = width;
        header[10] = last.Y - _lines[0].Y + last.Height;
        header[11] = Left;
        header[12] = Top;
        header[13] = Right;
        header[14] = Bottom;
        header[15] = Width - Left - Right;
        header[16] = Math.Min(WidestWord(), 30000);
        header[17] = Field44;
        header[18] = 0;
        header[19] = NameFormat;

        var body = bytes[Header..];
        MemoryMarshal.AsBytes(_lines.AsSpan(0, _lineCount)).CopyTo(body);
        var runs = MemoryMarshal.Cast<byte, TextRun>(body.Slice(LineSize * _lineCount, RunSize * _runCount));
        _runs.AsSpan(0, _runCount).CopyTo(runs);
        runs[^1].Length = _length - runs[^1].Start;
        int textAt = LineSize * _lineCount + RunSize * _runCount;
        _text.AsSpan(0, _length).CopyTo(body[textAt..]);
        body[(textAt + _length)..].Clear();
        if (Kind == 2 && extra != 0)
            _data.CopyTo(MemoryMarshal.Cast<byte, int>(body[(dataAt + padding)..]));
        return new TextObject(into, slot);
    }

    /// <summary>
    /// The width of a field's label followed by ": " (<c>0x44092D</c>), in the font of the first run of
    /// <paramref name="text"/>, and its shadow's offset across: once for a shadow of kind 1 or 2, twice for 3 or 4.
    /// The label is the text at <c>+0xD0</c> of the field's object, the place of the text of one line and one run, up
    /// to 258 characters. The program measures it in the layout's own DC.
    /// </summary>
    public int LabelWidth(TextObject label, TextObject text)
    {
        ref readonly var run = ref text.Runs[0];
        _labelFont = Resolve(run.Face, 2 * run.Size, run.Style) ?? _labelFont ?? _catalog.GetFace("System", false, false).AtHeight(-13);
        int width = _labelFont.TextWidth(label.Bytes.Slice(0xD0, Math.Min(label.Length, 0x102))) + _labelFont.TextWidth(": "u8);
        return run.Shadow switch
        {
            1 or 2 => width + Math.Abs(run.ShadowAcross),
            3 or 4 => width + 2 * Math.Abs(run.ShadowAcross),
            _ => width,
        };
    }

    /// <summary>Fetches a run's two fonts and their metrics (<c>0x4E794D</c>): its font twice its size in points, and
    /// a second at that font's cell height in points, or at its size when that is less than 2 above it, as wide as the
    /// first's average character.</summary>
    private void FetchFonts(ref TextRun run)
    {
        run.Font = FontToken(run.Face, 2 * run.Size, run.Style, 0);
        var font = Select(run.Face, 2 * run.Size, run.Style);
        int above, extra;
        switch (run.Shadow)
        {
            case 1 or 2:
                above = run.ShadowDown < 0 ? -run.ShadowDown : 0;
                extra = Math.Abs(run.ShadowDown);
                break;
            case 3 or 4:
                above = Math.Abs(run.ShadowDown);
                extra = 2 * Math.Abs(run.ShadowDown);
                break;
            default:
                above = extra = 0;
                break;
        }
        run.Height = font.Height + extra;
        run.AverageWidth = font.AverageWidth;
        run.Ascent = font.Ascent + above;
        run.Overhang = 0; // tmOverhang: none for a TrueType face
        int second = run.Height * 72 / 144;
        if (run.Size - 2 < second)
            second = run.Size;
        run.SecondFont = FontToken(run.Face, 2 * second, run.Style, run.AverageWidth);
        var secondFont = Select(run.Face, 2 * second, run.Style);
        run.SecondAscent = secondFont.Ascent + above;
        run.SecondOverhang = run.Overhang;
        run.Height += 2;
    }

    /// <summary>A stand-in for the program's font handle: one more than the font's place in this control's list.</summary>
    private int FontToken(int face, int height, int style, int width)
    {
        _ = width; // GDI here ignores a font's width when it measures
        for (int i = 0; i < _fonts.Count; i++)
        {
            var f = _fonts[i];
            if (f.Face == face && f.Size == height && f.Style == (style & 3))
                return i + 1;
        }
        _fonts.Add((face, height, style & 3, Resolve(face, height, style)!));
        return _fonts.Count;
    }

    /// <summary>The font a run is drawn in (<c>0x4DEB14</c>): its face at
    /// twice its size in points and in its style, or null when the document names no installed face for it.</summary>
    public FontSize? FontOf(in TextRun run) => Resolve(run.Face, 2 * run.Size, run.Style);

    /// <summary>The face name a run's face index is drawn in, or null.</summary>
    public string? FaceName(int face) => _faceName(face);

    private FontSize? Resolve(int face, int height, int style)
    {
        // The same few fonts are asked for again and again as text is wrapped and measured: the control keeps what
        // each face, height and style came to.
        var key = (face, height, style & 3);
        if (key == _lastResolved && _lastFont is { } last)
            return last;
        if (!_resolved.TryGetValue(key, out var font))
        {
            font = _faceName(face) is { } name ? _catalog.GetFace(name, (style & 1) != 0, (style & 2) != 0).AtHeight(-height) : null;
            _resolved[key] = font;
        }

        _lastResolved = key;
        _lastFont = font;
        return font;
    }

    private readonly Dictionary<(int Face, int Height, int Style), FontSize?> _resolved = [];
    private (int Face, int Height, int Style) _lastResolved = (-1, -1, -1);
    private FontSize? _lastFont;

    /// <summary>Selects a font to measure with, as <c>SelectObject</c> does: a face the document hasn't leaves the last.</summary>
    private FontSize Select(int face, int height, int style) =>
        _selected = Resolve(face, height, style) ?? _selected ?? _catalog.GetFace("System", false, false).AtHeight(-13);

    private FontSize Select(in TextRun run) => Select(run.Face, 2 * run.Size, run.Style);

    /// <summary>Merges each run into the one before when they share a format, and drops an empty last run
    /// (<c>0x4ED09F</c>).</summary>
    private void MergeRuns()
    {
        for (int r = _runCount - 2; r >= 0; r--)
        {
            ref var run = ref _runs[r];
            ref var next = ref _runs[r + 1];
            if (next.Length < 1 && _runCount > 1 && r == _runCount - 2)
            {
                _runCount--;
            }
            else if (run.Face == next.Face && run.Size == next.Size && run.Style == next.Style && run.Colour == next.Colour
                     && run.Shadow == next.Shadow && run.Field40 == next.Field40 && run.Field44 == next.Field44
                     && run.ShadowAcross == next.ShadowAcross && run.ShadowDown == next.ShadowDown)
            {
                run.Length += next.Length;
                _runs.AsSpan(r + 2, _runCount - r - 2).CopyTo(_runs.AsSpan(r + 1));
                _runCount--;
            }
        }
    }

    private int Extent(int from, int count) => count <= 0 ? 0 : _selected!.TextWidth(_text.AsSpan(from, count));

    private void WriteLine(int index, in TextLine line)
    {
        if (_lines.Length <= index)
            Array.Resize(ref _lines, 2 * _lines.Length);
        _lines[index] = line;
    }

    /// <summary>
    /// Lays the text out in lines (<c>0x4E7BE0</c>, all of it): word by word, run by run, each line broken at the
    /// last space that fits the width, or within a word too long for a line of its own, and at each carriage return;
    /// each line aligned in the width.
    /// </summary>
    private void Wrap()
    {
        var text = _text;
        int end = _length - 1;
        int available = Width - Left - Right;
        bool noWrap = (Flags & TextFlags.Wraps) == 0 || (Flags & (TextFlags)4) != 0;
        // A long stretch is measured no further than the width's worth of average characters, and ten more.
        int stretch = available < 1001 ? 1000 : available < 8000 ? 2 * available : 16000;

        int runIndex = 0;
        ref var run = ref _runs[0];
        int pos = 0;
        int runLeft = run.Length - (pos - run.Start);
        int from = pos;
        Select(run);
        int secondOverhang = run.SecondOverhang, overhang = run.Overhang, average = run.AverageWidth;

        var line = new TextLine
        {
            Ascent = run.Ascent, Height = run.Height, X = Left, Left = Left, Y = Top, FirstRun = runIndex, Start = pos,
        };
        int lineIndex = 0;
        int committed = 0;        // local_10: the line's width up to its last break
        int pending = 0;          // local_48: the width since the last break
        int pendingExtent = 0;    // local_44
        int wordStart = pos, wordRun = runIndex, wordOverhang = overhang, wordSecondOverhang = secondOverhang;
        bool crossing = false;    // the word goes on into the next run
        int crossAscent = 0, crossHeight = 0;
        int toReturn = IndexOf(text, (byte)'\r', pos, _length - pos) is var cr and >= 0 ? cr - pos : _length - pos;

        while (pos <= end)
        {
            int span = Math.Min(toReturn, runLeft);
            for (; span != 0 && text[pos] == ' '; span--)
            {
                pos++;
                toReturn--;
                runLeft--;
                crossing = false;
            }

            int breakAt = 0;
            if (runLeft != 0 && toReturn != 0)
            {
                if (!crossing)
                {
                    wordStart = pos;
                    wordRun = runIndex;
                    wordOverhang = overhang;
                    wordSecondOverhang = secondOverhang;
                }
                crossing = false;
                int space = IndexOf(text, (byte)' ', pos, span);
                if (space < 0)
                {
                    if (span == toReturn)
                        breakAt = pos + toReturn;
                    else if (text[pos + span] == ' ')
                        breakAt = runLeft + pos;
                    else
                    {
                        // The word goes on into the next run: break here only if the line would overflow.
                        breakAt = 0;
                        if (line.Break == 0)
                        {
                            breakAt = runLeft + pos;
                            if (pending + committed + Extent(from, breakAt - from) <= available || noWrap)
                                breakAt = 0;
                        }
                        if (breakAt == 0)
                        {
                            pos += span;
                            runLeft = 0;
                            toReturn -= span;
                            crossHeight = Math.Max(crossHeight, run.Height);
                            crossAscent = Math.Max(crossAscent, run.Ascent);
                            crossing = true;
                        }
                    }
                }
                else
                {
                    breakAt = space;
                }
            }

            if (breakAt == 0)
            {
                if (runLeft == 0 && toReturn != 0)
                {
                    int cx = Extent(from, pos - from);
                    pending += cx;
                    pendingExtent += cx;
                    from = pos;
                }
            }
            else
            {
                int guard = average * (breakAt - from);
                if (stretch < guard && (guard = from + available / average + 10) < breakAt)
                    breakAt = guard;
                int segment = from;
                int measured = Extent(segment, breakAt - segment);
                pending += measured;
                pendingExtent += measured;
                from = breakAt;
                if ((available < pending + committed && line.Break != 0 && !noWrap) || (available < pending + committed && guard == 1))
                {
                    // The word overflows a line that has one already: the line ends before it.
                    toReturn = 0;
                    pos = wordStart;
                    if (wordRun == runIndex)
                    {
                        from = wordStart;
                        runLeft = run.Length - (wordStart - run.Start);
                    }
                    else
                    {
                        runIndex = wordRun - 1;
                        runLeft = 0;
                        overhang = wordOverhang;
                        secondOverhang = wordSecondOverhang;
                    }
                    pending -= overhang;
                    pendingExtent -= secondOverhang;
                }
                else
                {
                    if (available < pending + committed && !noWrap)
                    {
                        // A word too long for a line of its own is broken where the width runs out.
                        pending -= measured;
                        int fitted;
                        int keep = measured;
                        breakAt = segment + Fit(segment, breakAt - segment, available - pending, out fitted);
                        if (fitted < keep || keep < 0)
                        {
                            if (available < fitted)
                            {
                                breakAt--;
                                keep = -1;
                            }
                        }
                        else
                        {
                            breakAt--;
                            keep = -1;
                        }
                        if (breakAt <= segment)
                        {
                            breakAt++;
                            keep = keep < 0 ? 0 : -1;
                        }
                        if (breakAt <= segment)
                        {
                            // At a negative width the program takes nothing and loops forever, so it can't open the
                            // chart (docs/rendering/text-control.md#laying-out-the-lines); one character is taken.
                            breakAt = segment + 1;
                            keep = -1;
                        }
                        if (keep < 0)
                            fitted = Extent(segment, breakAt - segment);
                        pending = pending + fitted - overhang;
                        pendingExtent = pendingExtent - measured + fitted - secondOverhang;
                    }
                    else if (breakAt - segment > 0)
                    {
                        pending -= overhang;
                        pendingExtent -= secondOverhang;
                    }
                    line.Extent += pendingExtent;
                    line.TextWidth = committed + pending;
                    pending = 0;
                    pendingExtent = 0;
                    line.Break = breakAt - line.Start;
                    line.Height = Math.Max(line.Height, crossHeight);
                    line.Ascent = Math.Max(line.Ascent, crossAscent);
                    crossHeight = crossAscent = 0;
                    line.Height = Math.Max(line.Height, run.Height);
                    line.Ascent = Math.Max(line.Ascent, run.Ascent);
                    runLeft -= breakAt - pos;
                    toReturn -= breakAt - pos;
                    pos = breakAt;
                    from = breakAt;
                    line.Width = line.Extent;
                    committed = line.TextWidth;
                }
            }

            if (toReturn == 0)
            {
                // The line ends: aligned, and with the spaces after its last word in its extent.
                line.Length = pos - line.Start;
                line.Extent += secondOverhang;
                line.TextWidth += overhang;
                line.Width += secondOverhang;
                int shift = Alignment == 2 ? available - line.Width : Alignment == 6 ? (available - line.Width) / 2 : 0;
                line.X += Math.Max(shift, 0);
                line.Left = line.X;
                line.Extent += Extent(line.Start + line.Break, line.Length - line.Break);
                WriteLine(lineIndex, line);
                // At the text's end the program reads the byte after it, which ends the loop either way.
                if (pos < _length && text[pos] == '\r')
                {
                    pos++;
                    runLeft--;
                }
                from = pos;
                lineIndex++;
                line = new TextLine { X = Left, Left = Left, Y = line.Y + line.Height, FirstRun = -1, Start = pos };
                committed = 0;
                if (999 < lineIndex)
                    pos = _length;
                int rest = _length - pos;
                int next = rest < 1 ? -1 : IndexOf(text, (byte)'\r', pos, rest);
                toReturn = next < 0 ? _length - pos : next - pos;
                crossHeight = crossAscent = 0;
                pending = pendingExtent = 0;
            }

            while (runLeft < 1 && runIndex < _runCount - 1)
            {
                runIndex++;
                run = ref _runs[runIndex];
                Select(run);
                secondOverhang = run.SecondOverhang;
                overhang = run.Overhang;
                average = run.AverageWidth;
                runLeft = run.Length - (pos - run.Start);
                from = pos;
            }
            if (line.FirstRun < 0)
            {
                line.FirstRun = runIndex;
                line.Height = run.Height;
                line.Ascent = run.Ascent;
            }
        }

        if (end < 0 || text[end] == '\r')
        {
            // An empty text, or one ending in a carriage return, has an empty last line.
            int shift = Alignment == 2 ? available - line.Width : Alignment == 6 ? (available - line.Width) / 2 : 0;
            line.X += Math.Max(shift, 0);
            line.Left = line.X;
            WriteLine(lineIndex, line);
            lineIndex++;
        }
        _lineCount = lineIndex;
    }

    /// <summary>How many characters from <paramref name="start"/> fit <paramref name="room"/> (<c>0x4E74BD</c>): a
    /// binary search over their widths, then one more when it fits better than one fewer.</summary>
    private int Fit(int start, int count, int room, out int width)
    {
        int low = 0, high = count - 1, mid = 0, measured = 0, over = 0;
        while (low <= high)
        {
            mid = (low + high) / 2;
            measured = Extent(start, mid);
            if (room < measured)
                high = mid - 1;
            else if (room <= measured)
                break;
            else
                low = mid + 1;
        }
        if (measured < room)
        {
            over = Extent(start, mid + 1);
        }
        else if (room < measured)
        {
            over = measured;
            if (mid != 0)
                mid--;
            measured = mid == 0 ? 0 : Extent(start, mid);
        }
        if (measured < room && (over + measured) / 2 < room)
        {
            measured = over;
            mid++;
        }
        width = measured;
        return mid;
    }

    /// <summary>
    /// The text's widest word (<c>0x4F03B0</c>): the least width it wraps to. Each word is measured with the spaces
    /// after it, in its runs' fonts; the last is measured to the text's end, and one more is added to it, the
    /// program adding <c>GetTextExtentPointA</c>'s result of 1 to its width.
    /// </summary>
    private int WidestWord()
    {
        int widest = 0, partial = 0, start = 0, runIndex = 0;
        bool inWord = false;
        Select(_runs[0]);
        int boundary = _runCount == 1 ? _length : _runs[1].Start;
        for (int i = 0; i < _length;)
        {
            byte c = _text[i];
            if (c is (byte)'\r' or (byte)' ')
            {
                if (inWord)
                {
                    int wordEnd = c == ' ' ? i + 1 : i;
                    widest = Math.Max(widest, partial + Extent(start, wordEnd - start));
                    partial = 0;
                    inWord = false;
                }
            }
            else if (!inWord)
            {
                inWord = true;
                start = i;
                partial = 0;
            }
            i++;
            if (_length <= i)
                break;
            if (boundary <= i && inWord)
            {
                partial += Extent(start, i - start);
                runIndex++;
                boundary = runIndex < _runCount - 1 ? _runs[runIndex + 1].Start : _length;
                start = i;
                if (runIndex < _runCount)
                    Select(_runs[runIndex]);
            }
        }
        if (inWord)
            widest = Math.Max(widest, partial + 1 + Extent(start, _length - start));
        return widest;
    }

    private static int IndexOf(byte[] text, byte value, int start, int count) =>
        count <= 0 ? -1 : Array.IndexOf(text, value, start, count);
}

/// <summary>What became of a text the control was to store in a collection (<c>0x471</c>, then <c>0x4D9D6A</c>).</summary>
[Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
public enum Stored
{
    /// <summary>The object is in the slot.</summary>
    Stored,

    /// <summary>The control made no object: it would have been larger than <see cref="TextControl.LargestObject"/>.</summary>
    NotMade,

    /// <summary>The collection refused it: its block would have been larger than <see cref="TextCollection.Limit"/>.</summary>
    Refused,
}
