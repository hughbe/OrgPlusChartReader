namespace OrgPlusChartReader.Rendering.Layout;

/// <summary>Where a level's shared size stands in the sizing (docs/rendering/box-size.md#shared-sizes).</summary>
[Flags]
public enum LevelFlags : uint
{
    None = 0,

    /// <summary>The size changed: the level's boxes that share it are to be measured again.</summary>
    Changed = 0x1,

    /// <summary>The size is a width a level below gave it, not one of its own boxes'.</summary>
    FromBelow = 0x2,

    /// <summary>The box that set the size shrank: the size is to be worked out again from the level's boxes.</summary>
    Shrank = 0x4,

    /// <summary>The size changed in this pass: the boxes that share it are measured again once the pass is done.</summary>
    ChangedAgain = 0x8,
}

/// <summary>One of a level's two shared sizes, its width or its height, and the box that set it.</summary>
public struct LevelSize
{
    /// <summary>❓ Nonzero for a level that takes part: mostly how many boxes the level has.</summary>
    public int Boxes;

    /// <summary>The box that set the size: its group's id and its entry there.</summary>
    public int Group, Entry;

    public int Value;

    public LevelFlags Flags;

    public override readonly string ToString() => $"{Value} by {Group}:{Entry} ({Boxes}) {Flags}";
}

/// <summary>
/// The table the sizing shares widths and heights through (the document's object 100, <c>0x68</c>): for each level of
/// the chart, the widest and the tallest of the boxes that share them. A chart whose boxes are all top-level counts
/// no levels but has room for one: its boxes share through it, but the sizing never measures them again, so each box
/// takes only the sizes of the boxes measured before it (docs/rendering/box-size.md#a-chart-of-top-level-boxes-only).
/// </summary>
public sealed class Levels(int count, int room)
{
    public LevelSize[] Width = new LevelSize[Math.Max(count, room)];

    public LevelSize[] Height = new LevelSize[Math.Max(count, room)];

    /// <summary>How many levels the sizing looks at.</summary>
    public int Count { get; set; } = count;

    /// <summary>A level's width (side 0) or height (side 1).</summary>
    public ref LevelSize Size(int level, int side) => ref side == 0 ? ref Width[level] : ref Height[level];
}
