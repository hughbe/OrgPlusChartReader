namespace OrgPlusChartReader.Rendering.Layout;

/// <summary>
/// The name formatter (<c>0x444E40</c>), which rebuilds a Name field's text in the control in its name format:
/// docs/format/name-formats.md. It splits a copy of the text into first name, middle, last name and suffix, then copies
/// each part the format shows, with its runs, to the end of the text, puts a separator after it in the run before it,
/// and deletes the name from the start.
/// </summary>
public sealed partial class TextControl
{
    /// <summary>How much of the text the formatter copies to split (<c>0x105</c> characters); the rest stays
    /// before the parts.</summary>
    private const int NameCopy = 0x105;

    /// <summary>The first <c>0x80</c>–<c>0xFF</c> bytes the formatter takes as letters: its table of character
    /// classes (<c>0x531170</c>) is read with a signed character, so these read what lies before the table.</summary>
    private const ulong HighLetters80 = 0xC757501000000000, HighLettersC0 = 0x05801887BE600020;

    private readonly record struct NamePart(int Start, int Length);

    private byte[] _composedText = new byte[64];
    private TextRun[] _composedRuns = new TextRun[4];
    private int _composedLength, _composedRunCount;

    /// <summary>
    /// Puts the text in a name format, 1 to 28 (<c>0x444E40</c>), and lays it out again. Formats 8 to 14 and 22 to
    /// 28 first put the last name in capitals; formats 6 and 13 change nothing else.
    /// </summary>
    public void FormatName(int format)
    {
        int n = Math.Min(_length, NameCopy);
        if (n == 0)
            return;
        Span<byte> copy = stackalloc byte[NameCopy + 8];
        copy.Clear();
        _text.AsSpan(0, n).CopyTo(copy);
        SplitName(copy, out var first, out var middle, out var last, out var suffix);
        if (format is > 7 and < 15 or > 21 and < 29)
        {
            // toupper in the C locale: a to z only.
            foreach (ref byte c in _text.AsSpan(last.Start, last.Length))
            {
                if (c - (uint)'a' < 26)
                    c -= 0x20;
            }
        }

        switch (format)
        {
            case 1 or 8:
                Compose(n, first, middle, last, suffix, 0, 0, 0);
                break;
            case 2 or 9:
                Compose(n, first, middle, last, suffix, 0, 0, 2);
                break;
            case 3 or 10:
                Compose(n, first, last, suffix, default, 0, 0, 0);
                break;
            case 4 or 11:
                Compose(n, first, middle, last, suffix, 1, 0, 2);
                break;
            case 5 or 12 when last.Length == 0:
                Compose(n, first, suffix, default, default, 0, 0, 0);
                break;
            case 5 or 12:
                Compose(n, first, last, suffix, default, 1, 0, 0);
                break;
            case 7 or 14 or 21 or 28:
                Compose(n, last, default, default, default, 0, 0, 0);
                break;
            case 15 or 22:
                Compose(n, last, first, middle, suffix, 0, 1, 0);
                break;
            case 16 or 23:
                Compose(n, last, first, middle, suffix, 0, 1, 3);
                break;
            case 17 or 24:
                Compose(n, last, first, suffix, default, 0, 1, 0);
                break;
            case 18 or 25:
                Compose(n, last, first, middle, suffix, 2, 1, 3);
                break;
            case 19 or 26:
                Compose(n, last, first, suffix, default, 2, 1, 0);
                break;
            case 20 or 27:
                Compose(n, last, suffix, default, default, 0, 1, 0);
                break;
        }
    }

    /// <summary>
    /// Builds the text from parts (<c>0x444CF5</c>): each part in turn (<c>0x44486D</c>) copied to the end of the
    /// text, the part at <paramref name="initialAt"/> as an initial, the one at <paramref name="capitalAt"/> as an
    /// initial only when it is a capital, and a comma after the one at <paramref name="commaAt"/> (each 1 to 4, or 0
    /// for none); then the formatter's copy deleted from the start. A part's positions are in the text as it has
    /// grown, so one that runs past the name's end takes in what was copied before it.
    /// </summary>
    private void Compose(int n, NamePart a, NamePart b, NamePart c, NamePart d, int initialAt, int commaAt, int capitalAt)
    {
        if (_composedText.Length < _length)
            _composedText = new byte[Math.Max(_length, 2 * _composedText.Length)];
        _text.AsSpan(0, _length).CopyTo(_composedText);
        _composedLength = _length;
        if (_composedRuns.Length < _runCount)
            _composedRuns = new TextRun[Math.Max(_runCount, 2 * _composedRuns.Length)];
        _runs.AsSpan(0, _runCount).CopyTo(_composedRuns);
        _composedRunCount = _runCount;
        _composedRuns[_runCount - 1].Length = _length - _composedRuns[_runCount - 1].Start;

        AddPart(a, b, c, d, initialAt == 1, commaAt == 1, capitalAt == 1);
        AddPart(b, c, d, default, initialAt == 2, commaAt == 2, capitalAt == 2);
        AddPart(c, d, default, default, initialAt == 3, commaAt == 3, capitalAt == 3);
        AddPart(d, default, default, default, initialAt == 4, commaAt == 4, capitalAt == 4);

        // The formatter's copy deleted: the runs cut at its end, and the first kept, empty, when none is left.
        int kept = 0;
        for (int r = 0; r < _composedRunCount; r++)
        {
            ref readonly var run = ref _composedRuns[r];
            int from = Math.Max(run.Start, n), to = run.Start + run.Length;
            if (to <= from)
                continue;
            var cut = run;
            cut.Start = from - n;
            cut.Length = to - from;
            _composedRuns[kept++] = cut;
        }
        if (kept == 0)
        {
            _composedRuns[0].Start = _composedRuns[0].Length = 0;
            kept = 1;
        }

        _length = _composedLength - n;
        if (_text.Length < _length)
            _text = new byte[Math.Max(_length, 2 * _text.Length)];
        _composedText.AsSpan(n, _length).CopyTo(_text);
        (_runs, _composedRuns) = (_composedRuns, _runs);
        _runCount = kept;
        MergeRuns();
        Wrap();
    }

    /// <summary>One part (<c>0x44486D</c>): copied whole and followed by a space (and a comma first if asked) when a
    /// later part follows that doesn't start with a comma; or its first letter followed by "." and the space.</summary>
    private void AddPart(NamePart part, NamePart next1, NamePart next2, NamePart next3, bool initial, bool comma, bool capital)
    {
        if (part.Length == 0)
            return;
        var next = next1.Length != 0 ? next1 : next2.Length != 0 ? next2 : next3.Length != 0 ? next3 : next1;
        bool separated = next.Length != 0 && Composed(next.Start) != ',';
        if (!initial && !capital)
        {
            // A part of negative length (a middle when the first word runs past where the first name may end) is
            // copied backwards, which crashes the program (docs/format/name-formats.md#slips); here it is left out.
            if (part.Length < 0)
                return;
            Append(part.Start, part.Length);
            if (separated)
            {
                if (comma)
                    Append((byte)',');
                Append((byte)' ');
            }
            return;
        }

        int k = 0;
        while (!IsNameLetter(Composed(part.Start + k)) && k < part.Length)
            k++;
        if (k >= part.Length || capital && !char.IsUpper((char)Composed(part.Start + k)))
            return;
        Append(part.Start + k, 1);
        Append((byte)'.');
        if (separated)
            Append((byte)' ');
    }

    /// <summary>A character of the text as the formatter has built it so far; past its end, which the program reads
    /// from the text's memory, 0.</summary>
    private byte Composed(int at) => at < _composedLength ? _composedText[at] : (byte)0;

    /// <summary>Copies a selection of the text to its end with its runs (messages <c>0x478</c>, <c>0x471</c> and
    /// <c>0x47B</c>), the selection cut at the text's end.</summary>
    private void Append(int start, int count)
    {
        start = Math.Min(start, _composedLength);
        count = Math.Min(count, _composedLength - start);
        if (count <= 0)
            return;
        EnsureComposed(count);
        int at = _composedLength;
        _composedText.AsSpan(start, count).CopyTo(_composedText.AsSpan(at));
        _composedLength += count;
        int stop = start + count, runs = _composedRunCount;
        for (int r = 0; r < runs; r++)
        {
            var run = _composedRuns[r];
            int from = Math.Max(start, run.Start), to = Math.Min(stop, run.Start + run.Length);
            if (to <= from)
                continue;
            run.Start = at + from - start;
            run.Length = to - from;
            if (_composedRuns.Length == _composedRunCount)
                Array.Resize(ref _composedRuns, 2 * _composedRunCount);
            _composedRuns[_composedRunCount++] = run;
        }
    }

    /// <summary>A separator, in the run of the character before it.</summary>
    private void Append(byte separator)
    {
        EnsureComposed(1);
        _composedText[_composedLength++] = separator;
        _composedRuns[_composedRunCount - 1].Length++;
    }

    private void EnsureComposed(int more)
    {
        if (_composedText.Length < _composedLength + more)
            Array.Resize(ref _composedText, Math.Max(_composedLength + more, 2 * _composedText.Length));
    }

    /// <summary>A letter by the formatter's table of character classes: A to Z, a to z, and some bytes from 0x80.</summary>
    private static bool IsNameLetter(byte c) => c < 0x80
        ? (uint)((c | 0x20) - 'a') < 26
        : ((c < 0xC0 ? HighLetters80 >> (c - 0x80) : HighLettersC0 >> (c - 0xC0)) & 1) != 0;

    /// <summary>Whether a byte is the letter <paramref name="upper"/> in either case.</summary>
    private static bool Is(byte c, char upper) => c < 0x80 && (c | 0x20) == (upper | 0x20);

    /// <summary>
    /// Splits the formatter's copy of a name into its parts (<c>0x444283</c> and <c>0x44448F</c>):
    /// docs/format/name-formats.md#step-1-split-the-name. The copy ends with a NUL and has room after it.
    /// </summary>
    private static void SplitName(ReadOnlySpan<byte> t, out NamePart first, out NamePart middle, out NamePart last, out NamePart suffix)
    {
        // The byte before the copy, which the program reads in places, is never a space or comma.
        byte At(ReadOnlySpan<byte> s, int i) => i < 0 ? (byte)0 : s[i];

        // The words before the first comma, at most 25: separated by spaces, or by backslashes around a group.
        Span<int> words = stackalloc int[25];
        words[0] = 0;
        int count = 0, c = 0;
        byte separator = (byte)' ';
        bool inWord = false;
        for (; t[c] != 0 && t[c] != ','; c++)
        {
            byte b = t[c];
            if (b == separator)
            {
                inWord = false;
                if (separator == '\\')
                    separator = (byte)' ';
            }
            else if (b == '\\')
            {
                separator = (byte)'\\';
                inWord = false;
            }
            else if (!inWord)
            {
                inWord = true;
                if (count < 25)
                    words[count++] = c;
            }
        }
        if (count > 0 && IsRoman(t, words[count - 1]))
        {
            count--;
            c = words[count] - 1;
        }

        int lastWord = count < 2 ? 0
            : count == 2 ? (IsParticle(t, words[0], 2) ? 0 : 1)
            : IsTwoWordParticle(t, words[count - 3], words[count - 2]) ? count - 3
            : IsParticle(t, words[count - 2], count) ? count - 2
            : count - 1;
        int lastAt = words[lastWord];
        int endAt = c - (At(t, c) == ',' ? 1 : 0);

        // The last name: from its word to the comma or the suffix, without spaces either side.
        int p = lastAt, left = endAt - lastAt + 1;
        int ls = lastAt, ll = 0;
        while (At(t, p) == ' ' && left > 0)
        {
            p++;
            ls++;
            left--;
        }
        while (left > 0 && t[p] != 0)
        {
            left--;
            p++;
            ll++;
        }
        for (int q = p; At(t, q - 1) == ' ' && ll > 0; q--)
            ll--;

        // The first name and middle: before the last name, or after it and its comma when it comes first (40
        // characters at most then), up to a backslash.
        int fs, fl = 0;
        if (lastAt == 0)
        {
            left = 0x28;
            fs = p;
        }
        else
        {
            fs = 0;
            left = lastAt;
            p = 0;
        }
        if (t[p] == ',')
        {
            p++;
            left--;
            fs++;
        }
        while (t[p] == ' ' && left > 0)
        {
            p++;
            left--;
            fs++;
        }
        while (left > 0 && t[p] != 0 && t[p] != '\\')
        {
            left--;
            p++;
            fl++;
        }
        for (int q = p; At(t, q - 1) == ' ' && fl > 0; q--)
            fl--;

        // The suffix: the rest, from the comma or the Roman numeral.
        int ss, sl = 0;
        if (lastAt == 0)
        {
            ss = p;
        }
        else
        {
            p = endAt;
            ss = endAt;
            if (t[p] != 0)
            {
                p++;
                ss++;
            }
        }
        while (t[p] == ' ')
        {
            p++;
            ss++;
        }
        while (t[p] != 0)
        {
            p++;
            sl++;
        }
        for (int q = p; At(t, q - 1) == ' ' && sl > 0; q--)
            sl--;

        // The middle: the first name's words after its first.
        int ms = fs;
        p = ms;
        while (t[p] is not (0 or (byte)' ' or (byte)',' or (byte)'\\'))
        {
            p++;
            ms++;
        }
        int ml = fl - (ms - fs);
        fl -= ml;
        ms++;
        for (int q = p + 1; At(t, q - 1) == ' ' && ml > 0; q--)
            ml--;

        // A last name closed by a backslash leaves it out.
        int k = ll + ls - 1;
        if (k >= 0 && t[k] == '\\' && ll > 0)
            ll--;

        first = new NamePart(fs, fl);
        middle = new NamePart(ms, ml);
        last = new NamePart(ls, ll);
        suffix = new NamePart(ss, sl);
    }

    /// <summary>A word of I and V alone, ending the name or followed by its comma (<c>0x443AC0</c>).</summary>
    private static bool IsRoman(ReadOnlySpan<byte> t, int at)
    {
        while (Is(t[at], 'I') || Is(t[at], 'V'))
            at++;
        return t[at] is 0 or (byte)',';
    }

    /// <summary>"de la", "de los", and "van" or "von" followed by "de", "den" or "der" (<c>0x443B4C</c>).</summary>
    private static bool IsTwoWordParticle(ReadOnlySpan<byte> t, int a, int b)
    {
        if (Is(t[a], 'D'))
        {
            if (Is(t[a + 1], 'E') && t[a + 2] == ' ' && Is(t[b], 'L'))
            {
                if (Is(t[b + 1], 'A') && t[b + 2] == ' ')
                    return true;
                if (Is(t[b + 1], 'O') && Is(t[b + 2], 'S') && t[b + 3] == ' ')
                    return true;
            }
        }
        else if (Is(t[a], 'V') && (Is(t[a + 1], 'A') || Is(t[a + 1], 'O')) && Is(t[a + 2], 'N') && t[a + 3] == ' '
                 && Is(t[b], 'D') && Is(t[b + 1], 'E'))
        {
            if (t[b + 2] == ' ')
                return true;
            if ((Is(t[b + 2], 'N') || Is(t[b + 2], 'R')) && t[b + 3] == ' ')
                return true;
        }
        return false;
    }

    /// <summary>
    /// A one-word particle in front of the last name (<c>0x443D1C</c>), for a name of <paramref name="words"/> words:
    /// D', D/, Da, Dal, De, Del, Dela, Delos, Des, Den, Di, Du, La, Le, Los, O', Mc, Mac, St, St., San, Santa, Saint,
    /// Van, Von, and Van or Von followed by De, Den or Der in one word. Del, Mac, Santa and Van count only in a name
    /// of three words or more.
    /// </summary>
    private static bool IsParticle(ReadOnlySpan<byte> t, int at, int words)
    {
        byte c0 = t[at], c1 = t[at + 1], c2 = t[at + 2], c3 = t[at + 3], c4 = t[at + 4], c5 = t[at + 5];
        if (Is(c0, 'D'))
        {
            if (c1 == '\'' && c2 == ' ')
                return true;
            if (Is(c1, 'A'))
                return c2 == ' ' || Is(c2, 'L') && c3 == ' ';
            if (Is(c1, 'E'))
            {
                if (c2 == ' ')
                    return true;
                if (Is(c2, 'L'))
                    return c3 == ' ' && words > 2 || Is(c3, 'A') && c4 == ' ' || Is(c3, 'O') && Is(c4, 'S') && c5 == ' ';
                return (Is(c2, 'S') || Is(c2, 'N')) && c3 == ' ';
            }
            if (Is(c1, 'I') || Is(c1, 'U'))
                return c2 == ' ';
            return c1 == '/' && c2 == ' ';
        }
        if (Is(c0, 'L'))
            return (Is(c1, 'A') || Is(c1, 'E')) && c2 == ' ' || Is(c1, 'O') && Is(c2, 'S') && c3 == ' ';
        if (Is(c0, 'O'))
            return c1 == '\'' && c2 == ' ';
        if (Is(c0, 'M'))
            return Is(c1, 'C') && c2 == ' ' || Is(c1, 'A') && Is(c2, 'C') && c3 == ' ' && words > 2;
        if (Is(c0, 'S'))
        {
            if (Is(c1, 'T') && (c2 == ' ' || c2 == '.'))
                return true;
            if (Is(c1, 'A'))
            {
                if (Is(c2, 'N'))
                    return c3 == ' ' || Is(c3, 'T') && Is(c4, 'A') && c5 == ' ' && words > 2;
                return Is(c2, 'I') && Is(c3, 'N') && Is(c4, 'T') && c5 == ' ';
            }
            return false;
        }
        if (Is(c0, 'V') && (Is(c1, 'A') || Is(c1, 'O')) && Is(c2, 'N'))
        {
            if (c3 == ' ' && (Is(c1, 'O') || words > 2))
                return true;
            return Is(c3, 'D') && Is(c4, 'E') && (c5 == ' ' || (Is(c5, 'N') || Is(c5, 'R')) && t[at + 6] == ' ');
        }
        return false;
    }
}
