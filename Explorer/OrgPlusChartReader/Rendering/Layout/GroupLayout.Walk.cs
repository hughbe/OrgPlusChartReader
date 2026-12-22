using System.Diagnostics.CodeAnalysis;

namespace OrgPlusChartReader.Rendering.Layout;

/// <summary>
/// What the paint walk (<see cref="GroupLayout.Walk{TPainter}(Group, int, int, in Bounds, ref TPainter)"/>) calls: a group's lines and each of its boxes, with the
/// group's origin on the page. A group's rectangles and segments are measured from its origin.
/// </summary>
[Experimental(LayoutEngine.DiagnosticId, UrlFormat = LayoutEngine.Url)]
public interface IGroupPainter
{
    /// <summary>Draws a group's lines (<c>CHFDrawPGLines</c>, <c>0x4347A6</c>).</summary>
    /// <param name="whole">Whether the whole subtree is inside the area being drawn.</param>
    void Lines(Group group, int x, int y, bool whole);

    /// <summary>Draws one of a group's boxes (<c>DrawPosition</c>, <c>0x431EDC</c>).</summary>
    void Box(Group group, int entry, int x, int y, bool whole);
}

public partial class GroupLayout
{
    /// <summary>
    /// Walks a laid-out chart to draw it, as the program paints and prints (<c>0x42BA58</c>,
    /// docs/rendering/groups.md#drawing-the-groups). A group's origin is its parent group's origin plus where the line
    /// leaves its parent box, less its stem, and down by its joining line and its level's top. The top group's parent
    /// origin is the chart's anchor. Each group's lines are drawn first, except in the stacked styles 4, 9, 14 and 33,
    /// whose lines are drawn after their boxes; then, box by box, the subtree below the box and then the box itself.
    /// A silent position isn't drawn, and nothing outside <paramref name="area"/> is.
    /// </summary>
    /// <param name="top">The top group.</param>
    /// <param name="x">The anchor: where the top group's stem stands across the page (the document's <c>+0x6E</c>).</param>
    /// <param name="y">The anchor's y: the top of the top group's level (<c>+0x72</c>).</param>
    /// <param name="area">The part of the page to draw.</param>
    /// <param name="painter">What draws the lines and boxes.</param>
    public void Walk<TPainter>(Group top, int x, int y, in Bounds area, ref TPainter painter)
        where TPainter : struct, IGroupPainter =>
        Walk(top, x, y, 0, 0, area, false, ref painter);

    private void Walk<TPainter>(Group group, int x, int y, int parentX, int parentY, in Bounds area, bool whole,
        ref TPainter painter) where TPainter : struct, IGroupPainter
    {
        int originX = parentX + x - group.StemX;
        int originY = parentY + y + group.LineY + group.LevelTop;
        // The area as the group measures it.
        var inside = area;
        inside.Offset(-originX, -originY);

        bool visible = false, linesVisible = false;
        if (!whole)
        {
            ref readonly var rect = ref group.Rect;
            visible = Intersects(rect, inside);
            if (visible)
            {
                whole = Contains(inside, rect.Left, rect.Top) && Contains(inside, rect.Right, rect.Bottom);
                if (!whole)
                {
                    // The row with its lines: down to the row's bottom, two further in style 34.
                    var row = new Bounds(rect.Left, rect.Top, rect.Right, group.RowHeight - group.LineY);
                    if (group.Style == 34)
                        row.Bottom += 2;
                    linesVisible = Intersects(row, inside);
                }
            }
        }

        if (!visible && !whole)
            return;

        bool linesLast = group.Style is 4 or 9 or 14 or 33;
        bool lines = whole || linesVisible;
        if (lines && !linesLast)
            painter.Lines(group, originX, originY, whole);

        var entries = group.Entries;
        for (int i = 0; i < entries.Length; i++)
        {
            ref readonly var entry = ref entries[i];
            int below = group.GroupBelow(entry);
            if (below != -1)
                Walk(this[below], entry.Rect.Left + entry.LineX, 0, originX, originY, area, whole, ref painter);

            // A box that encloses its group is drawn down to the group's bottom.
            var box = entry.Rect;
            if ((entry.Kind & EntryKind.Encloses) != 0 && (entry.Flags & EntryFlags.GroupsHidden) == 0)
                box.Bottom += entry.Field100;
            if (Intersects(box, inside) && (entry.Flags & EntryFlags.Silent) == 0)
                painter.Box(group, i, originX, originY, whole);
        }

        if (lines && linesLast)
            painter.Lines(group, originX, originY, whole);
    }

    // IntersectRect: whether two rectangles overlap, an empty one overlapping nothing.
    private static bool Intersects(in Bounds a, in Bounds b) =>
        Math.Max(a.Left, b.Left) < Math.Min(a.Right, b.Right) && Math.Max(a.Top, b.Top) < Math.Min(a.Bottom, b.Bottom);

    // PtInRect: the right and bottom edges are outside.
    private static bool Contains(in Bounds r, int x, int y) => x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom;
}
