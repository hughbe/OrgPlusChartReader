namespace OrgPlusChartReader.Rendering;

/// <summary>What laying out a group came to.</summary>
public enum LayoutResult
{
    Done = 0,

    /// <summary>A box's measure of a text didn't fit in the box's texts, 30,000 bytes (<c>0x4D9D6A</c>), and was the
    /// last the measure stored.</summary>
    Refused = 1,

    /// <summary>A group the layout looks up isn't there: the program refuses the chart (a style 33 encloser shorter than
    /// its row, say).</summary>
    NotFound = 0x0B,

    /// <summary>The group is too big: taller than 2,160 or wider than 2,880 view units.</summary>
    TooBig = 0x67,

    /// <summary>A box that encloses its group wants another width: the boxes are to be sized again.</summary>
    EnclosureGrew = 0x6B,

    /// <summary>A group below slid, or a chain below changed: the group is to be laid out again.</summary>
    Again = 0x6C,
}
