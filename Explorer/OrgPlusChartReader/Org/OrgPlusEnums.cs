namespace OrgPlusChartReader;

/// <summary>What a <c>.ORG</c> record's field 5 makes the box (docs/format/org.md#records).</summary>
public enum OrgPlusBoxKind
{
    Normal = 0,
    Hidden = 1,
    Assistant = 2,
}

/// <summary>
/// A <c>.ORG</c> record's field 6: the line down to the box from the joining line (docs/format/org.md#records).
/// </summary>
public enum OrgPlusLineStyle
{
    /// <summary>No line: 0 and every value but 1 and 2.</summary>
    None = 0,

    /// <summary>The group's own line.</summary>
    Solid = 1,
    Dotted = 2,
}

/// <summary>
/// A box style code, of item 0x22 or a record's field 7 (docs/format/org.md#box-styles). The names say what the program
/// gives the box's border and shadow.
/// </summary>
public enum OrgPlusBoxStyle
{
    Plain = 0,

    /// <summary>The same as <see cref="Plain"/>.</summary>
    Plain1 = 1,
    Dashed = 2,
    Double = 3,

    /// <summary>The same as <see cref="Double"/> in what the program saves.</summary>
    Double4 = 4,
    BlockShadow = 5,
    DropShadow = 6,
    NoBorder = 7,
}

/// <summary>
/// A group style code, of item 0xF or 0x74 or a record's field 12 (docs/format/org.md#group-styles).
/// </summary>
public enum OrgPlusGroupStyle
{
    /// <summary>No style is set: the group keeps the program's default, a row.</summary>
    Unset = 0,

    /// <summary>A staggered row, group layout style 1.</summary>
    StaggeredRow = 1,

    /// <summary>A text list, group layout style 5.</summary>
    TextList = 2,

    /// <summary>A stack, group layout style 6.</summary>
    Stack = 3,

    /// <summary>A column, group layout style 2.</summary>
    Column = 4,

    /// <summary>Pairs, group layout style 3.</summary>
    Pairs = 5,

    /// <summary>Fours, group layout style 4.</summary>
    Fours = 6,
}

/// <summary>Item 0x4C's title fonts (docs/format/org.md#the-header-items).</summary>
public enum OrgPlusTitleStyle
{
    /// <summary>The program's 14-point default.</summary>
    Plain = 0,
    Bold = 1,

    /// <summary>Bold at 18 points.</summary>
    Large = 2,
}

/// <summary>Item 0x6C's paper sizes (docs/format/org.md#the-header-items).</summary>
public enum OrgPlusPaperSize
{
    /// <summary>8½ × 11 in.</summary>
    Letter = 0,

    /// <summary>8½ × 14 in.</summary>
    Legal = 1,

    /// <summary>210 × 297 mm.</summary>
    A4 = 2,

    /// <summary>182 × 257 mm.</summary>
    B5 = 3,

    /// <summary>14 × 11 in, US standard fanfold.</summary>
    Fanfold = 4,

    /// <summary>11 × 17 in.</summary>
    Tabloid = 5,

    /// <summary>17 × 22 in, C size.</summary>
    CSheet = 6,

    /// <summary>22 × 34 in, D size.</summary>
    DSheet = 7,

    /// <summary>34 × 44 in, E size.</summary>
    ESheet = 8,
}

/// <summary>Conversions between <c>.ORG</c> codes and the OPX values the program turns them into.</summary>
public static class OrgPlusCodes
{
    /// <summary>The group layout style (<c>0x0042</c> offset 10) a group style code becomes, or 0 for <see cref="OrgPlusGroupStyle.Unset"/>.</summary>
    public static ushort ToGroupLayoutStyle(OrgPlusGroupStyle style) => style switch
    {
        OrgPlusGroupStyle.StaggeredRow => 1,
        OrgPlusGroupStyle.TextList => 5,
        OrgPlusGroupStyle.Stack => 6,
        OrgPlusGroupStyle.Column => 2,
        OrgPlusGroupStyle.Pairs => 3,
        OrgPlusGroupStyle.Fours => 4,
        _ => 0,
    };
}

/// <summary>The three sets of templates a <c>.ORG</c> chart's items make (docs/format/org.md#templates).</summary>
public enum OrgPlusTemplateSet
{
    /// <summary>Items 7, 8, 9, 0x12, 0x13 and 0x14: every box no other set is for.</summary>
    Ordinary,

    /// <summary>Items 0x15–0x1A: boxes in a column, pairs or fours group.</summary>
    Grouped,

    /// <summary>Items 0x1B–0x20: assistants.</summary>
    Assistant,
}

/// <summary>Items 0x75–0x7A: the boxes that leave out an amount the chart shows (docs/format/org.md#amounts).</summary>
public enum OrgPlusAmountLevel
{
    /// <summary>Every box shows it.</summary>
    None = 0,

    /// <summary>The top box (the record with id 1) doesn't.</summary>
    TopBox = 1,

    /// <summary>The boxes at the chart's lowest level, and every assistant, don't.</summary>
    LowestLevel = 2,
}
