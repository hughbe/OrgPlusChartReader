using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices;

namespace OrgPlusChartReader.Rendering.Layout;

/// <summary>A step of a contour's side: a height, and how far the subtree reaches on that side over it.</summary>
[StructLayout(LayoutKind.Sequential)]
[Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
public struct Step(int height, int reach)
{
    public int Height = height;
    public int Reach = reach;
}

/// <summary>
/// One side of a contour: a header, holding the side's total height and the last step in use, then its steps from
/// the top. A view over the side's storage, header first.
/// </summary>
[Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
public readonly ref struct ContourSide(Span<Step> slots)
{
    private readonly Span<Step> _slots = slots;

    /// <summary>The side's total height.</summary>
    public ref int Height => ref _slots[0].Height;

    /// <summary>The last step in use.</summary>
    public ref int Last => ref _slots[0].Reach;

    /// <summary>A step, counted from the top.</summary>
    public ref Step this[int step] => ref _slots[1 + step];

    /// <summary>The steps, the header left out.</summary>
    public Span<Step> Steps => _slots[1..];
}

/// <summary>
/// A subtree's contour, kept as the program keeps it (docs/rendering/contours.md): a left and a right side, each
/// <see cref="Depth"/> + 7 steps down from the top, a step a height and how far the subtree reaches on that side
/// over it, measured outward from the subtree's origin. Depth is how many levels the subtree goes down. A view over
/// <see cref="Slots"/> steps of storage, the left side's header and steps followed by the right side's.
/// </summary>
/// <remarks>
/// A row is packed by starting its contour with its first subtree's (<see cref="Start"/>), then for each next
/// subtree finding the least offset that clears the row so far (<see cref="Clearance"/>) and merging it in there
/// (<see cref="Merge"/>). Each side has fixed room, so steps that would pass it are folded into the last one, which
/// keeps the larger reach.
/// </remarks>
[Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
public readonly ref struct Contour
{
    /// <summary>How far a contour may reach, the width of the program's page in view units; a reach past it is held
    /// one more.</summary>
    public const int MaxReach = 2880;

    private readonly Span<Step> _storage;

    public Contour(Span<Step> storage, int depth)
    {
        Depth = depth;
        _storage = storage[..Slots(depth)];
    }

    /// <summary>The storage a contour of the depth takes: two sides of a header and depth + 7 steps.</summary>
    public static int Slots(int depth) => 2 * (depth + 8);

    /// <summary>How many levels the subtree goes down.</summary>
    public int Depth { get; }

    /// <summary>The steps each side has room for.</summary>
    public int Room => Depth + 7;

    public ContourSide Left => new(_storage[..(Depth + 8)]);

    public ContourSide Right => new(_storage[(Depth + 8)..]);

    /// <summary>
    /// The least offset at which <paramref name="next"/> clears this row: wherever a step of the row's right side
    /// (its first step, the stem, aside) and a step of next's left side overlap, next must stand their reaches
    /// apart, and <paramref name="offset"/> further (<c>0x4358DA</c>). Never less than zero.
    /// </summary>
    public int Clearance(scoped in Contour next, int offset)
    {
        ContourSide row = Right, theirs = next.Left;
        int clearance = 0, rowBottom = 0, passed = 0, from = 0;
        for (int r = 1; r <= Depth + 6; r++)
        {
            ref Step step = ref row[r];
            if (step.Height == 0)
            {
                continue;
            }

            rowBottom += step.Height;

            // Next's steps from the first that may still overlap; those wholly above this step's bottom are passed
            // for good.
            int bottom = passed, top = passed;
            for (int s = from; s < next.Room; s++)
            {
                ref Step their = ref theirs[s];
                bottom += their.Height;
                if (bottom <= rowBottom)
                {
                    from++;
                    passed = bottom;
                }

                if (rowBottom <= top)
                {
                    break;
                }

                if (their.Height != 0)
                {
                    clearance = Math.Max(clearance, their.Reach + step.Reach + offset);
                    top = bottom;
                }
            }
        }

        return clearance;
    }

    /// <summary>
    /// Starts a row with its first subtree, which stands <paramref name="offset"/> right of the row's origin: both
    /// sides take its steps from their second, the first left for the row's stem (<c>0x4367DB</c>).
    /// </summary>
    public void Start(scoped in Contour first, int offset)
    {
        ContourSide left = Left, right = Right, firstLeft = first.Left, firstRight = first.Right;
        left.Height = firstLeft.Height;
        left.Last = firstLeft.Last + 1;
        right.Last = firstRight.Last + 1;
        for (int s = 0; s < Depth + 6; s++)
        {
            if (s < first.Room)
            {
                left[s + 1] = new Step(firstLeft[s].Height, Clamp(firstLeft[s].Reach - offset));
                right[s + 1] = new Step(firstRight[s].Height, Clamp(firstRight[s].Reach + offset));
            }
            else
            {
                left[s + 1] = default;
                right[s + 1] = default;
            }
        }
    }

    /// <summary>
    /// Merges <paramref name="next"/> into this row at <paramref name="offset"/> (<c>0x435A1E</c>). Below the row,
    /// the left side goes on down next's left side; the right side becomes next's right side, and goes on down the
    /// row's own where the row is the deeper.
    /// </summary>
    public void Merge(scoped in Contour next, int offset)
    {
        ContourSide left = Left, right = Right, nextLeft = next.Left, nextRight = next.Right;
        int room = Depth + 6;

        // Where next is the deeper, the left side goes on down next's steps from where the row ends.
        if (left.Height < nextLeft.Height)
        {
            int ends = 0, part = 0, t = 0;
            for (; t < next.Room; t++)
            {
                ends += nextLeft[t].Height;
                if (left.Height < ends)
                {
                    part = ends - left.Height;
                    break;
                }
            }

            int n = t;
            for (int s = left.Last; s < room; s++)
            {
                ref Step step = ref left[s + 1];
                step.Height = part;
                if (part != 0)
                {
                    step.Reach = nextLeft[n].Reach - offset;
                    left.Last++;
                }

                t++;
                if (t < next.Room)
                {
                    part = nextLeft[++n].Height;
                }
                else
                {
                    part = 0;
                }
            }

            // Next's steps that don't fit are folded into the last.
            int foldHeight = 0, foldReach = 0;
            for (int s = t; s < next.Room && nextLeft[n].Height != 0; s++, n++)
            {
                foldReach = Math.Max(foldReach, nextLeft[n].Reach);
                foldHeight += nextLeft[n].Height;
            }

            ref Step last = ref left[left.Last];
            last.Height += foldHeight;
            if (foldReach != 0 && last.Reach < foldReach - offset)
            {
                last.Reach = foldReach - offset;
            }
        }

        // Where the row is the deeper, its right side's steps below next are kept, moved to follow next's.
        int folded = 0;
        if (nextLeft.Height < left.Height)
        {
            int ends = 0, part = 0, t = 0;
            for (; t < room; t++)
            {
                ends += right[t + 1].Height;
                if (nextLeft.Height < ends)
                {
                    part = ends - nextLeft.Height;
                    break;
                }
            }

            int nextSteps = nextRight.Last + 1;
            if (room < nextSteps || room <= t)
            {
                right.Last = room;
            }
            else
            {
                right[t + 1].Height = part;
                int shift = nextSteps - t;
                if (shift < 0)
                {
                    Move(right.Steps, t + 1, nextSteps + 1, room - t);
                    for (int s = room + shift; s < room; s++)
                    {
                        right[s + 1].Height = 0;
                    }

                    right.Last += shift;
                }
                else if (shift > 0)
                {
                    int excess = right.Last + shift - room;
                    if (excess < 1)
                    {
                        right.Last += shift;
                    }
                    else
                    {
                        for (int s = right.Last; s > right.Last - excess; s--)
                        {
                            folded = Math.Max(folded, right[s].Reach);
                        }

                        right.Last = room;
                    }

                    Move(right.Steps, t + 1, nextSteps + 1, room - nextSteps);
                }
            }
        }
        else
        {
            right.Last = nextRight.Last + 1;
            left.Height = nextLeft.Height;
        }

        int copied = Math.Min(nextRight.Last + 1, room);
        for (int s = 0; s < copied; s++)
        {
            ref Step step = ref right[s + 1];
            step.Height = nextRight[s].Height;
            if (step.Height != 0)
            {
                step.Reach = Math.Min(nextRight[s].Reach + offset, MaxReach + 1);
            }
        }

        if (left.Height < nextLeft.Height || folded != 0)
        {
            ref Step last = ref right[right.Last];
            int deeper = nextLeft.Height - left.Height;
            if (deeper > 0)
            {
                last.Height += deeper;
                left.Height += deeper;
            }

            if (folded != 0 && last.Reach < folded)
            {
                last.Reach = folded;
            }
        }
    }

    /// <summary>Empties both sides: no steps, and no height (<c>0x436768</c>). The reaches stay.</summary>
    public void Clear()
    {
        ContourSide left = Left, right = Right;
        left.Last = 0;
        right.Last = 0;
        for (int s = -1; s < Room; s++)
        {
            left[s].Height = 0;
            right[s].Height = 0;
        }
    }

    /// <summary>
    /// Makes room for a new step below the first, moving the others down one (<c>0x435F7C</c>). A side already full
    /// folds its last step into the one above.
    /// </summary>
    public void InsertStep()
    {
        int room = Depth + 6;
        InsertStep(Left, room);
        InsertStep(Right, room);

        static void InsertStep(ContourSide side, int room)
        {
            Step overflow = side.Last == room ? side[side.Last] : default;
            int moved = (ushort)(room - 1);
            if (moved == 0)
            {
                return;
            }

            side.Steps.Slice(1, moved).CopyTo(side.Steps[2..]);
            if (side.Last < room)
            {
                side.Last++;
            }
            else
            {
                ref Step last = ref side[side.Last];
                last.Height += overflow.Height;
                last.Reach = Math.Max(last.Reach, overflow.Reach);
            }
        }
    }

    /// <summary>
    /// Takes the first step off both sides, the steps below moving up one (<c>0x436D8E</c>). The program then clears
    /// the left side's step after the right side's last, not the left's own: a slip kept here.
    /// </summary>
    public void DropFirstStep()
    {
        ContourSide left = Left, right = Right;
        int leftLast = left.Last, rightLast = right.Last;
        left.Height -= left[0].Height;
        right.Height -= right[0].Height;
        left.Last--;
        right.Last--;
        left.Steps.Slice(1, leftLast).CopyTo(left.Steps);
        left[leftLast].Height = 0;
        right.Steps.Slice(1, rightLast).CopyTo(right.Steps);
        left[rightLast].Height = 0;
    }

    /// <summary>
    /// The rectangle the contour encloses, its origin <paramref name="lineY"/> below its top: as wide as each side's
    /// widest step reaches, never inside the origin (<c>0x436BF7</c>).
    /// </summary>
    public (int Left, int Top, int Right, int Bottom) Outline(int lineY)
    {
        ContourSide left = Left, right = Right;
        int widestLeft = 0, widestRight = 0;
        for (int s = 0; s <= left.Last; s++)
        {
            widestLeft = Math.Max(widestLeft, left[s].Reach);
        }

        for (int s = 0; s <= right.Last; s++)
        {
            widestRight = Math.Max(widestRight, right[s].Reach);
        }

        return (-widestLeft, -lineY, widestRight, left.Height - lineY);
    }

    private static int Clamp(int reach) => reach > MaxReach ? MaxReach + 1 : reach;

    // The program moves steps with its C library's memcpy, which copies overlapping memory as memmove does; it
    // counts them in 13 bits.
    private static void Move(Span<Step> steps, int from, int to, int count)
    {
        count &= 0x1FFF;
        if (count != 0)
        {
            steps.Slice(from, count).CopyTo(steps[to..]);
        }
    }
}
