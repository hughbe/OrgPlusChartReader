namespace OrgPlusChartReader;

/// <summary>
/// Comparing strings in code page 1252 as Windows NT does (CompareStringA, and lstrcmpA and lstrcmpiA, which call it):
/// by sort keys built from each character's weights in Microsoft's "Windows NT 4.0 through Windows Server 2003 Sorting
/// Weight Table", with word sort (docs/format/text.md#with-names). ../WindowsHarness/windowsharness/collation.py is the same comparison.
/// </summary>
public static class WindowsCollation
{
    /// <summary>
    /// Compares two strings as CompareStringA does with word sort: negative, zero or positive. With
    /// <paramref name="ignoreCase"/> it is lstrcmpiA's comparison, without it lstrcmpA's.
    /// </summary>
    public static int Compare(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, bool ignoreCase = false)
    {
        Span<byte> x = a.Length <= 128 ? stackalloc byte[MaxKeyLength(a.Length)] : new byte[MaxKeyLength(a.Length)];
        Span<byte> y = b.Length <= 128 ? stackalloc byte[MaxKeyLength(b.Length)] : new byte[MaxKeyLength(b.Length)];
        return x.Slice(0, SortKey(a, ignoreCase, x)).SequenceCompareTo(y.Slice(0, SortKey(b, ignoreCase, y)));
    }

    /// <summary>
    /// The most bytes a sort key of <paramref name="characters"/> characters takes: a character expands into at most
    /// two, each with two primary bytes, a diacritic and a case byte; punctuation takes four special bytes; and there
    /// are three separators.
    /// </summary>
    public static int MaxKeyLength(int characters) => 8 * characters + 3;

    private const byte Unsortable = 0, NonspaceMark = 1, Expansion = 2, Punctuation = 6;

    // NORM_IGNORECASE zeroes the case weight's case bits, 3 and 4 ([MS-UCODEREF] 3.1.5.2.4, CASE_UPPER_MASK): a
    // superscript's bits 1 and 2 stay, so ² is not 2.
    private const byte IgnoreCaseMask = 0xE7;

    /// <summary>
    /// Each byte's script member, alphabetic, diacritic and case weights; for an expansion (script member 2) the two
    /// bytes it expands into. Generated from ../WindowsHarness/windowsharness/collation.py.
    /// </summary>
    private static ReadOnlySpan<byte> Weights =>
    [
        0, 0, 0, 0, 6, 3, 2, 2, 6, 4, 2, 2, 6, 5, 2, 2, // 0x00
        6, 6, 2, 2, 6, 7, 2, 2, 6, 8, 2, 2, 6, 9, 2, 2, // 0x04
        6, 10, 2, 2, 7, 5, 2, 2, 7, 6, 2, 2, 7, 7, 2, 2, // 0x08
        7, 8, 2, 2, 7, 9, 2, 2, 6, 11, 2, 2, 6, 12, 2, 2, // 0x0c
        6, 13, 2, 2, 6, 14, 2, 2, 6, 15, 2, 2, 6, 16, 2, 2, // 0x10
        6, 17, 2, 2, 6, 18, 2, 2, 6, 19, 2, 2, 6, 20, 2, 2, // 0x14
        6, 21, 2, 2, 6, 22, 2, 2, 6, 23, 2, 2, 6, 24, 2, 2, // 0x18
        6, 25, 2, 2, 6, 26, 2, 2, 6, 27, 2, 2, 6, 28, 2, 2, // 0x1c
        7, 2, 2, 2, 7, 28, 2, 2, 7, 29, 2, 2, 7, 31, 2, 2, // 0x20
        7, 33, 2, 2, 7, 35, 2, 2, 7, 37, 2, 2, 6, 128, 2, 2, // 0x24
        7, 39, 2, 2, 7, 42, 2, 2, 7, 45, 2, 2, 8, 3, 2, 2, // 0x28
        7, 47, 2, 2, 6, 130, 2, 2, 7, 51, 2, 2, 7, 53, 2, 2, // 0x2c
        12, 3, 2, 2, 12, 33, 2, 2, 12, 51, 2, 2, 12, 70, 2, 2, // 0x30
        12, 88, 2, 2, 12, 106, 2, 2, 12, 125, 2, 2, 12, 144, 2, 2, // 0x34
        12, 162, 2, 2, 12, 180, 2, 2, 7, 55, 2, 2, 7, 58, 2, 2, // 0x38
        8, 14, 2, 2, 8, 18, 2, 2, 8, 20, 2, 2, 7, 60, 2, 2, // 0x3c
        7, 62, 2, 2, 14, 2, 2, 18, 14, 9, 2, 18, 14, 10, 2, 18, // 0x40
        14, 26, 2, 18, 14, 33, 2, 18, 14, 35, 2, 18, 14, 37, 2, 18, // 0x44
        14, 44, 2, 18, 14, 50, 2, 18, 14, 53, 2, 18, 14, 54, 2, 18, // 0x48
        14, 72, 2, 18, 14, 81, 2, 18, 14, 112, 2, 18, 14, 124, 2, 18, // 0x4c
        14, 126, 2, 18, 14, 137, 2, 18, 14, 138, 2, 18, 14, 145, 2, 18, // 0x50
        14, 153, 2, 18, 14, 159, 2, 18, 14, 162, 2, 18, 14, 164, 2, 18, // 0x54
        14, 166, 2, 18, 14, 167, 2, 18, 14, 169, 2, 18, 7, 63, 2, 2, // 0x58
        7, 65, 2, 2, 7, 66, 2, 2, 7, 67, 2, 2, 7, 68, 2, 2, // 0x5c
        7, 72, 2, 2, 14, 2, 2, 2, 14, 9, 2, 2, 14, 10, 2, 2, // 0x60
        14, 26, 2, 2, 14, 33, 2, 2, 14, 35, 2, 2, 14, 37, 2, 2, // 0x64
        14, 44, 2, 2, 14, 50, 2, 2, 14, 53, 2, 2, 14, 54, 2, 2, // 0x68
        14, 72, 2, 2, 14, 81, 2, 2, 14, 112, 2, 2, 14, 124, 2, 2, // 0x6c
        14, 126, 2, 2, 14, 137, 2, 2, 14, 138, 2, 2, 14, 145, 2, 2, // 0x70
        14, 153, 2, 2, 14, 159, 2, 2, 14, 162, 2, 2, 14, 164, 2, 2, // 0x74
        14, 166, 2, 2, 14, 167, 2, 2, 14, 169, 2, 2, 7, 74, 2, 2, // 0x78
        7, 76, 2, 2, 7, 78, 2, 2, 7, 80, 2, 2, 6, 29, 2, 2, // 0x7c
        10, 251, 2, 2, 6, 31, 2, 2, 7, 123, 2, 2, 14, 35, 123, 2, // 0x80
        7, 127, 2, 2, 10, 21, 2, 2, 10, 15, 2, 2, 10, 16, 2, 2, // 0x84
        7, 67, 3, 2, 10, 22, 2, 2, 14, 145, 20, 18, 7, 136, 2, 2, // 0x88
        2, 79, 69, 0, 6, 43, 2, 2, 14, 169, 20, 18, 6, 45, 2, 2, // 0x8c
        6, 46, 2, 2, 7, 121, 2, 2, 7, 122, 2, 2, 7, 125, 2, 2, // 0x90
        7, 126, 2, 2, 10, 17, 2, 2, 6, 137, 2, 2, 6, 139, 2, 2, // 0x94
        7, 93, 2, 2, 14, 156, 2, 18, 14, 145, 20, 2, 7, 137, 2, 2, // 0x98
        2, 111, 101, 0, 6, 59, 2, 2, 14, 169, 20, 2, 14, 167, 19, 18, // 0x9c
        7, 4, 2, 2, 7, 81, 2, 2, 10, 2, 2, 2, 10, 3, 2, 2, // 0xa0
        10, 4, 2, 2, 10, 5, 2, 2, 7, 82, 2, 2, 10, 6, 2, 2, // 0xa4
        7, 83, 2, 2, 10, 7, 2, 2, 14, 2, 3, 14, 8, 24, 2, 2, // 0xa8
        10, 8, 2, 2, 6, 131, 2, 2, 10, 9, 2, 2, 7, 84, 2, 2, // 0xac
        10, 10, 2, 2, 8, 23, 2, 2, 12, 51, 2, 14, 12, 70, 2, 14, // 0xb0
        7, 85, 2, 2, 10, 11, 2, 2, 10, 12, 2, 2, 10, 13, 2, 2, // 0xb4
        7, 86, 2, 2, 12, 33, 2, 14, 14, 124, 3, 14, 8, 26, 2, 2, // 0xb8
        12, 21, 2, 2, 12, 25, 2, 2, 12, 29, 2, 2, 7, 87, 2, 2, // 0xbc
        14, 2, 15, 18, 14, 2, 14, 18, 14, 2, 18, 18, 14, 2, 25, 18, // 0xc0
        14, 2, 19, 18, 14, 2, 26, 18, 2, 65, 69, 0, 14, 10, 28, 18, // 0xc4
        14, 33, 15, 18, 14, 33, 14, 18, 14, 33, 18, 18, 14, 33, 19, 18, // 0xc8
        14, 50, 15, 18, 14, 50, 14, 18, 14, 50, 18, 18, 14, 50, 19, 18, // 0xcc
        14, 26, 104, 18, 14, 112, 25, 18, 14, 124, 15, 18, 14, 124, 14, 18, // 0xd0
        14, 124, 18, 18, 14, 124, 25, 18, 14, 124, 19, 18, 8, 28, 2, 2, // 0xd4
        14, 124, 33, 18, 14, 159, 15, 18, 14, 159, 14, 18, 14, 159, 18, 18, // 0xd8
        2, 85, 69, 0, 14, 167, 14, 18, 2, 84, 72, 0, 2, 115, 115, 0, // 0xdc
        14, 2, 15, 2, 14, 2, 14, 2, 14, 2, 18, 2, 14, 2, 25, 2, // 0xe0
        14, 2, 19, 2, 14, 2, 26, 2, 2, 97, 101, 0, 14, 10, 28, 2, // 0xe4
        14, 33, 15, 2, 14, 33, 14, 2, 14, 33, 18, 2, 14, 33, 19, 2, // 0xe8
        14, 50, 15, 2, 14, 50, 14, 2, 14, 50, 18, 2, 14, 50, 19, 2, // 0xec
        14, 26, 104, 2, 14, 112, 25, 2, 14, 124, 15, 2, 14, 124, 14, 2, // 0xf0
        14, 124, 18, 2, 14, 124, 25, 2, 14, 124, 19, 2, 8, 29, 2, 2, // 0xf4
        14, 124, 33, 2, 14, 159, 15, 2, 14, 159, 14, 2, 14, 159, 18, 2, // 0xf8
        2, 117, 101, 0, 14, 167, 14, 2, 2, 116, 104, 0, 14, 167, 19, 2, // 0xfc
    ];

    /// <summary>
    /// Writes the sort key of <paramref name="text"/> to <paramref name="key"/> and returns its length. Two strings
    /// compare equal exactly when their keys are equal, and the keys' byte order is the strings' order.
    /// </summary>
    /// <param name="text">The string, without its terminating NUL.</param>
    /// <param name="ignoreCase">NORM_IGNORECASE, as lstrcmpiA passes.</param>
    /// <param name="key">At least <see cref="MaxKeyLength"/> bytes.</param>
    public static int SortKey(ReadOnlySpan<byte> text, bool ignoreCase, Span<byte> key)
    {
        int max = MaxKeyLength(text.Length);
        Span<byte> diacritic = max <= 1024 ? stackalloc byte[max] : new byte[max];
        Span<byte> casing = max <= 1024 ? stackalloc byte[max] : new byte[max];
        Span<byte> special = max <= 1024 ? stackalloc byte[max] : new byte[max];
        int primary = 0, diacritics = 0, cases = 0, specials = 0;
        byte caseMask = ignoreCase ? IgnoreCaseMask : (byte)0xFF;
        var weights = Weights;
        foreach (byte b in text)
        {
            // An expansion is the two characters it expands into.
            bool expands = weights[4 * b] == Expansion;
            for (int k = 0; k < (expands ? 2 : 1); k++)
            {
                int c = 4 * (expands ? weights[4 * b + 1 + k] : b);
                byte script = weights[c], alpha = weights[c + 1], dw = weights[c + 2], cw = weights[c + 3];
                if (script == Unsortable)
                {
                    continue;
                }

                if (script == NonspaceMark)
                {
                    if (diacritics > 0)
                    {
                        diacritic[diacritics - 1] += dw;
                    }
                    else
                    {
                        diacritic[diacritics++] = dw;
                    }
                }
                else if (script == Punctuation)
                {
                    // Word sort: set apart, with its place, in the special level.
                    ushort place = (ushort)(-(primary / 2) - 1);
                    special[specials++] = (byte)(place >> 8);
                    special[specials++] = (byte)place;
                    special[specials++] = alpha;
                    special[specials++] = (byte)((cw & caseMask) | (dw << 3));
                }
                else
                {
                    key[primary++] = script;
                    key[primary++] = alpha;
                    diacritic[diacritics++] = dw;
                    casing[cases++] = (byte)(cw & caseMask);
                }
            }
        }

        // Trailing minimum weights say nothing.
        while (diacritics > 0 && diacritic[diacritics - 1] <= 2)
        {
            diacritics--;
        }

        while (cases > 0 && casing[cases - 1] <= 2)
        {
            cases--;
        }

        int length = primary;
        key[length++] = 1;
        diacritic.Slice(0, diacritics).CopyTo(key.Slice(length));
        length += diacritics;
        key[length++] = 1;
        casing.Slice(0, cases).CopyTo(key.Slice(length));
        length += cases;
        key[length++] = 1;
        special.Slice(0, specials).CopyTo(key.Slice(length));
        return length + specials;
    }
}
