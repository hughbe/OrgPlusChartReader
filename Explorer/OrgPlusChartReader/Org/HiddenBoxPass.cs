namespace OrgPlusChartReader;

/// <summary>A box as the pass that takes out hidden boxes sees it (docs/format/org.md#hidden-boxes).</summary>
internal interface IHiddenPassBox<TBox>
    where TBox : class, IHiddenPassBox<TBox>
{
    bool IsHidden { get; }

    bool IsAssistant { get; }

    /// <summary>The box's manager: the box its group hangs from, or the one above an assistant group's silent position.</summary>
    TBox? Manager { get; }

    /// <summary>The box's subordinates, assistants included, in the order the program goes through them.</summary>
    List<TBox> Children { get; }
}

/// <summary>A group as the pass that takes out hidden boxes sees it.</summary>
internal class HiddenPassGroup<TBox, TGroup>
    where TBox : class, IHiddenPassBox<TBox>
    where TGroup : HiddenPassGroup<TBox, TGroup>
{
    public int Id { get; set; }

    /// <summary>The box the group hangs from: a box, or an assistant group's silent position (null with <see cref="FromSilent"/>).</summary>
    public TBox? ParentBox { get; set; }

    public TGroup? FromSilent { get; set; }

    public List<TBox> Boxes { get; } = [];

    /// <summary>What each of the group's line segments after the first holds, by position; null for <see cref="Boxes"/>.</summary>
    public List<object?>? LineBoxes { get; set; }

    public bool IsAssistantGroup { get; set; }

    // Whether the group's box count has changed since the program last laid it out, so that it counts all its
    // segments as laid out (docs/format/org.md#moving-lines).
    public bool CountsAll { get; set; }

    public int Style { get; set; }
}

    // docs/format/org.md#assistants: a group's line segments, as the program moves them when it takes boxes out
    // (0x426956, from 0x4294D2). A group of n boxes has a segment from above and one per box, then the segments its
    // layout adds (a row's or a column's joining lines, the lines between pairs' rows), then spare ones up to
    // 4n + n / 2 + 4. Taking out a run of boxes resets the segments past the laid-out ones, then shifts the box
    // segments, and the layout's, down over the run, but only as far as the laid-out count. The group isn't laid out
    // again until the program is done with it, so after the first run that count is every segment; lines left past
    // the boxes stay where they are. A stack's segments never move. An assistant group's silent position counts as
    // its last box, and its assistants are laid out as pairs.
    internal sealed class MovedSegments
    {
        private readonly bool _moves;
        private object?[] _segments;
        private int _boxes, _total, _laidOut;

        public MovedSegments(int style, IReadOnlyList<object> boxes, List<object?>? lines, bool assistants = false, bool countsAll = false)
        {
            _moves = assistants || Moves(style);
            _boxes = boxes.Count + (assistants ? 1 : 0);
            _total = Count(_boxes);
            _laidOut = countsAll ? _total : assistants ? LaidOut(3, boxes.Count) : LaidOut(style, _boxes);
            _segments = new object?[_total];
            if (lines != null)
            {
                lines.CopyTo(0, _segments, 1, Math.Min(lines.Count, _total - 1));
            }
            else
            {
                for (int i = 0; i < boxes.Count && i + 1 < _total; i++)
            {
                _segments[i + 1] = boxes[i];
            }
            }
        }

        public static bool Moves(int style) => style != 6;

        public void Remove(int at, int run)
        {
            if (_moves)
            {
                Array.Clear(_segments, _laidOut, _total - _laidOut);
                Shift(at + 1, at + 1 + run);
                Shift(at + _boxes + 1, at + _boxes + 1 + run);
            }

            _boxes -= run;
            if (Count(_boxes) != _total)
            {
                _total = _laidOut = Count(_boxes);
            }
        }

        // Puts `count` boxes in at `at` (0x426956 with a source group, from 0x4194BA). In each area the segments from
        // there up to the laid-out count move up, and the new boxes' segments are default unless the source group's
        // layout gave its first boxes theirs. In the first area the program tests the new segment's own place against
        // the source's laid-out count, in the second the source segment's. A stack's segments are never taken. The
        // group then grows by default segments, and its layout uses them all.
        public void Insert(int at, int count, MovedSegments? source)
        {
            var segments = new object?[_total + count];
            Array.Copy(_segments, segments, _total);
            _boxes += count;
            if (_moves)
            {
                Open(segments, at + 1, count);
                Open(segments, at + _boxes + 1, count);
            }

            if (_moves && source is { _moves: true })
            {
                for (int i = 0; i < count && at + 1 + i < source._laidOut; i++)
                {
                    segments[at + 1 + i] = source._segments[1 + i];
                }

                for (int i = 0; i < count && source._boxes + 1 + i < source._laidOut; i++)
                {
                    segments[at + _boxes + 1 + i] = source._segments[source._boxes + 1 + i];
                }
            }

            _total = _laidOut = Count(_boxes);
            _segments = new object?[_total];
            Array.Copy(segments, _segments, Math.Min(_total, segments.Length));
        }

        private void Open(object?[] segments, int at, int count)
        {
            if (_laidOut > at)
            {
                Array.Copy(segments, at, segments, at + count, _laidOut - at);
            }

            Array.Clear(segments, at, count);
        }

        public List<object?> Lines()
        {
            var lines = new List<object?>(_total - 1);
            for (int i = 1; i < _total; i++)
            {
                lines.Add(_segments[i]);
            }

            return lines;
        }

        private static int Count(int boxes) => 4 * boxes + boxes / 2 + 4;

        // The segments a layout uses (docs/format/org.md#assistants), by the group's style.
        private static int LaidOut(int style, int boxes) => style switch
        {
            6 => 1,
            2 or 5 => 2 * boxes,
            3 => 1 + boxes + (boxes - 1) / 2,
            4 => boxes == 1 ? 2 : boxes == 2 ? 6 : boxes + 3 + 2 * ((boxes + 3) / 4),
            _ => boxes == 1 ? 1 : 2 * boxes + 1,
        };

        // Moves the segments from `from` up to the laid-out count down to `to`, as memmove does.
        private void Shift(int to, int from)
        {
            if (_laidOut > from)
            {
                Array.Copy(_segments, from, _segments, to, _laidOut - from);
            }
        }
    }

/// <summary>
/// The pass that takes hidden boxes out of a chart (0x40C548, from 0x40D3EA), which the conversion of a chart from another
/// edition runs, and so the <c>.ORG</c> import too (docs/format/org.md#hidden-boxes).
/// </summary>
internal static class HiddenBoxPass<TBox, TGroup>
    where TBox : class, IHiddenPassBox<TBox>
    where TGroup : HiddenPassGroup<TBox, TGroup>
{
    /// <summary>
    /// Takes the hidden boxes out of <paramref name="groups"/>, moving their subordinates and the groups' line segments
    /// as the program does. <paramref name="roots"/> are the top group's boxes, whose hidden boxes stay unless
    /// <paramref name="topGroup"/> is set. Where the program refuses the chart, throws what <paramref name="refuse"/>
    /// makes of the box the pass stopped at and the hidden box before it.
    /// </summary>
    public static void Run(List<TGroup> groups, TGroup? root, List<TBox> roots, bool topGroup, Func<TBox, TBox, Exception> refuse)
    {
        // A hidden box's subordinates take its place in its group; when it was alone there, their group takes the
        // place of its group. The hidden boxes go a branch at a time, each after the boxes below it.
        // The program goes through a group's boxes, finishing each one's branch first and putting a hidden box's
        // subordinates in its place, then deletes the hidden boxes, then moves the assistants of hidden boxes
        // (0x40C548, 0x408ED3); in a group whose boxes are all hidden it takes them all in order. So a box's hidden
        // subordinates come after all their branches, those below the assistants' silent position first, and in each
        // group those with assistants last unless all are hidden.
        var hiddenBoxes = new List<TBox>();
        void AddHidden(List<TBox> children, bool assistants)
        {
            bool all = true;
            foreach (var child in children)
            {
                all &= child.IsAssistant != assistants || child.IsHidden;
            }

            for (int pass = 0; pass < 2; pass++)
            {
                foreach (var child in children)
                {
                    if (child.IsAssistant == assistants && child.IsHidden &&
                        (all ? pass == 0 : EndsWithAssistants(child) == (pass == 1)))
                    {
                        hiddenBoxes.Add(child);
                    }
                }
            }
        }

        // Whether a box's subordinates are assistants once the boxes below it are done with: its own assistants, or
        // a hidden subordinate's that take its group's place (the first with subordinates when they are all hidden).
        static bool EndsWithAssistants(TBox box)
        {
            if (box.Children.Exists(static c => c.IsAssistant))
            {
                return true;
            }

            bool all = box.Children.TrueForAll(static c => c.IsHidden);
            foreach (var child in box.Children)
            {
                if (child.IsHidden && child.Children.Count > 0)
                {
                    if (EndsWithAssistants(child))
                    {
                        return true;
                    }

                    if (all)
                    {
                        return false;
                    }
                }
            }

            return false;
        }

        void PostOrder(TBox box)
        {
            foreach (var child in box.Children)
            {
                PostOrder(child);
            }

            AddHidden(box.Children, assistants: false);
            AddHidden(box.Children, assistants: true);
        }

        roots.ForEach(PostOrder);
        if (topGroup)
        {
            // The top boxes come last, as the subordinates of a box above them would.
            AddHidden(roots, assistants: false);
            AddHidden(roots, assistants: true);
        }

        if (hiddenBoxes.Count > 0)
        {
            // A group's segments as the program moves them in this pass, and the hidden boxes it takes out of a group
            // once it has been through the group's boxes, a run at a time from the last (0x40C548).
            var segmentsOf = new Dictionary<TGroup, MovedSegments>();
            var leaving = new Dictionary<TGroup, List<TBox>>();
            var replacing = new Dictionary<TGroup, TGroup>();
            TBox? aborted = null;
            var droppedAssistants = new HashSet<TGroup>();

            // Whether all of a group's boxes were hidden when the pass reached it (0x40C548 looks once, before it changes
            // the group).
            var allHidden = new Dictionary<TGroup, bool>();
            bool AllHidden(TGroup group)
            {
                if (!allHidden.TryGetValue(group, out bool all))
                {
                    allHidden[group] = all = group.Boxes.TrueForAll(static b => b.IsHidden);
                }

                return all;
            }
            MovedSegments SegmentsOf(TGroup group)
            {
                if (!segmentsOf.TryGetValue(group, out var segments))
                {
                    segmentsOf[group] = segments = new MovedSegments(group.Style, group.Boxes, group.LineBoxes, group.IsAssistantGroup, group.CountsAll);
                }

                return segments;
            }

            void Leave(TGroup group, TBox hidden)
            {
                if (!leaving.TryGetValue(group, out var boxes))
                {
                    leaving[group] = boxes = [];
                }

                boxes.Add(hidden);
            }

            // A group, and every group below it, leaves the chart.
            void Drop(TGroup group)
            {
                groups.Remove(group);
                foreach (var below in groups.FindAll(g => g.FromSilent == group || (g.ParentBox != null && group.Boxes.Contains(g.ParentBox))))
                {
                    Drop(below);
                }
            }

            // A group's boxes go in at the end of another's, taking lines as any inserted boxes do.
            void Append(TGroup target, TGroup group)
            {
                var segments = SegmentsOf(target);
                segments.Insert(target.Boxes.Count, group.Boxes.Count, SegmentsOf(group));
                target.Boxes.AddRange(group.Boxes);
                target.LineBoxes = segments.Lines();
            }

            // The boxes left in a hidden box's group go in ahead of those below a silent position, taking lines as any
            // inserted boxes do (0x4191F5, from 0x408ED3).
            void JoinAhead(TGroup group, TGroup lower)
            {
                var segments = SegmentsOf(lower);
                segments.Insert(0, group.Boxes.Count, SegmentsOf(group));
                lower.Boxes.InsertRange(0, group.Boxes);
                lower.LineBoxes = segments.Lines();
            }

            void TakeOut(TGroup group)
            {
                if (!leaving.TryGetValue(group, out var boxes))
                {
                    return;
                }

                leaving.Remove(group);
                var segments = SegmentsOf(group);
                RemoveHidden(group, segments, boxes);
                group.LineBoxes = segments.Lines();
                if (group.Boxes.Count == 0)
                {
                    // An assistant group that has lost all its assistants goes too, and the groups below its silent
                    // position hang where it hung. Only a chart from another edition can hide an assistant, or have
                    // co-managers, whose group has a silent position though it isn't an assistant group
                    // (docs/format/versions.md#the-hidden-boxes).
                    groups.Remove(group);
                    foreach (var below in groups)
                    {
                        if (below.FromSilent == group)
                        {
                            below.ParentBox = group.ParentBox;
                            below.FromSilent = group.FromSilent;
                        }
                    }
                }
            }

            // A group's assistants join those above them, after the others; the boxes below their silent position join
            // the others below theirs. They take lines as any inserted boxes do.
            void JoinAssistants(TGroup group, TGroup above)
            {
                var aboveSegments = SegmentsOf(above);
                aboveSegments.Insert(above.Boxes.Count, group.Boxes.Count, SegmentsOf(group));
                above.Boxes.AddRange(group.Boxes);
                above.LineBoxes = aboveSegments.Lines();
                groups.Remove(group);
                MoveBelowSilent(groups, group, above);
            }

            (TGroup TGroup, TGroup? Above)? joining = null;
            void Join()
            {
                if (joining is not { } join)
                {
                    return;
                }

                joining = null;
                var group = join.TGroup;
                if (!replacing.TryGetValue(group, out var target) || !groups.Contains(target))
                {
                    return;
                }

                // The assistants above lose their hidden boxes first, and when that leaves none, the target takes their
                // group's place (docs/format/versions.md#the-hidden-boxes).
                if (join.Above is { } first && leaving.ContainsKey(first))
                {
                    TakeOut(first);
                }

                TakeOut(group);
                if (join.Above is { } above && groups.Contains(above))
                {
                    // The target's assistants go in after those above, and the group's other boxes ahead of those
                    // below the target's silent position.
                    var lowerOfTarget = BelowSilent(groups, target, null);
                    JoinAssistants(target, above);
                    if (lowerOfTarget != null && group.Boxes.Count > 0)
                    {
                        JoinAhead(group, lowerOfTarget);
                        group.Boxes.Clear();
                        MoveBelowSilent(groups, group, lowerOfTarget);
                    }

                    if (group.Boxes.Count == 0)
                    {
                        groups.Remove(group);
                    }
                }
                else
                {
                    // The target takes the group's place, and the group's other boxes go below its silent position,
                    // ahead of the boxes already there.
                    target.ParentBox = group.ParentBox;
                    target.FromSilent = group.FromSilent;
                    MoveBelowSilent(groups, group, target);
                    var lower = BelowSilent(groups, target, group);
                    if (group.Boxes.Count == 0)
                    {
                        groups.Remove(group);
                    }
                    else if (lower != null)
                    {
                        JoinAhead(group, lower);
                        groups.Remove(group);
                    }
                    else
                    {
                        group.ParentBox = null;
                        group.FromSilent = target;
                    }
                }
            }

            foreach (var hidden in hiddenBoxes)
            {
                var group = Containing(groups, hidden);
                if (joining is { } pending && pending.TGroup != group && pending.Above != group)
                {
                    Join();
                    group = Containing(groups, hidden);
                }

                if (group == null || group == root && !topGroup)
                {
                    continue;
                }

                // The program has finished with the groups below the hidden box, its subordinates' group and the one
                // below their silent position, before it comes back to the box.
                var subordinates = Below(groups, hidden);
                if (subordinates != null && leaving.Count > 0)
                {
                    foreach (var lower in groups.FindAll(g => g.FromSilent == subordinates && leaving.ContainsKey(g)))
                    {
                        TakeOut(lower);
                    }

                    if (leaving.ContainsKey(subordinates))
                    {
                        TakeOut(subordinates);
                        subordinates = Below(groups, hidden);
                    }
                }

                if (subordinates == null)
                {
                    // A stack keeps the hidden box's line, and the others' places.
                    if (group.Style == 6)
                    {
                        group.LineBoxes ??= new List<object?>(group.Boxes);
                        group.Boxes.Remove(hidden);
                        if (group.Boxes.Count == 0 && !group.IsAssistantGroup)
                        {
                            groups.Remove(group);
                        }
                    }
                    else
                    {
                        Leave(group, hidden);
                    }
                }
                else if (subordinates.IsAssistantGroup && !group.IsAssistantGroup && !replacing.ContainsKey(group) &&
                         (group.FromSilent is { IsAssistantGroup: true } || !AllHidden(group)))
                {
                    // The first hidden box with assistants makes its subordinates the target for the later ones' (as in a
                    // group whose boxes are all hidden, below; 0x40CAD4 when [ebp-0xc] is set). Once the program is done
                    // with the group's boxes and has deleted its hidden ones, the target takes the group's place, or joins
                    // the assistants above when the group is below an assistant group's silent position (Join, below).
                    replacing[group] = subordinates;
                    joining = (group, group.FromSilent is { IsAssistantGroup: true } above ? above : null);
                    subordinates.ParentBox = null;
                    subordinates.FromSilent = null;
                    Leave(group, hidden);
                }
                else if (!group.IsAssistantGroup && (AllHidden(group) || replacing.ContainsKey(group)))
                {
                    // In a group whose boxes are all hidden, the first hidden box's subordinates' group takes the group's
                    // place with its own lines, and the later ones' subordinates go in at its end (0x4191F5, from
                    // 0x40CAD4). When it is an assistant group, assistants join its assistants and other boxes go at the
                    // end of those below its silent position. When it is not, the program loses the later hidden
                    // boxes' assistants. When the first of them to have assistants has other subordinates too, it loses
                    // the whole branch: the target, what joined it, and the later hidden boxes' subordinates, so the
                    // group goes; when its manager isn't hidden, the pass then stops (below). Once it has lost
                    // assistants alone, a later hidden box's other subordinates join the target.
                    if (replacing.TryGetValue(group, out var target))
                    {
                        if (!target.IsAssistantGroup)
                        {
                            if (subordinates.IsAssistantGroup)
                            {
                                var others = BelowSilent(groups, subordinates, null);
                                if (others != null && !droppedAssistants.Contains(group))
                                {
                                    Drop(subordinates);
                                    Drop(target);
                                    Drop(group);
                                    // A silent position is never hidden: below one, the pass stops at the group above.
                                    var above = group;
                                    while (above.ParentBox == null && above.FromSilent != null)
                                    {
                                        above = above.FromSilent;
                                    }

                                    if (above != group || above.ParentBox is { IsHidden: false })
                                    {
                                        aborted = above.ParentBox;
                                        break;
                                    }

                                    continue;
                                }
                                else
                                {
                                    if (others != null)
                                    {
                                        groups.Remove(others);
                                        Append(target, others);
                                        MoveBelowSilent(groups, others, target);
                                    }

                                    Drop(subordinates);
                                    droppedAssistants.Add(group);
                                }
                            }
                            else
                            {
                                groups.Remove(subordinates);
                                Append(target, subordinates);
                                MoveBelowSilent(groups, subordinates, target);
                            }
                        }
                        else
                        {
                            var others = subordinates;
                            if (subordinates.IsAssistantGroup)
                            {
                                groups.Remove(subordinates);
                                Append(target, subordinates);
                                others = BelowSilent(groups, subordinates, null);
                            }

                            if (others != null && BelowSilent(groups, target, others) is { } lower)
                            {
                                groups.Remove(others);
                                Append(lower, others);
                                MoveBelowSilent(groups, others, lower);
                            }
                            else if (others != null)
                            {
                                others.ParentBox = null;
                                others.FromSilent = target;
                            }
                        }
                    }
                    else
                    {
                        replacing[group] = subordinates;
                        subordinates.ParentBox = group.ParentBox;
                        subordinates.FromSilent = group.FromSilent;
                    }

                    Leave(group, hidden);
                }
                else
                {
                    // The subordinates go in after the hidden box, which leaves with the group's other hidden boxes. They
                    // take the lines their own group's layout gave them, so an only subordinate in a row, and every box
                    // from a stack, has no line of its own.
                    int at = group.Boxes.IndexOf(hidden);
                    var segments = SegmentsOf(group);
                    segments.Insert(at + 1, subordinates.Boxes.Count, SegmentsOf(subordinates));
                    group.Boxes.InsertRange(at + 1, subordinates.Boxes);
                    group.LineBoxes = segments.Lines();
                    Leave(group, hidden);
                    groups.Remove(subordinates);
                    MoveBelowSilent(groups, subordinates, group);
                }
            }

            // When a box that isn't hidden has lost its subordinates' group that way, looking the group up fails
            // (0x476B89 from 0x40CC22) and every group the pass is in returns at once, without its deletes
            // (0x40C548 checks [ebp-0x34] after each call). The program refuses the chart if one of those groups had
            // come to a hidden box, and otherwise leaves the hidden boxes it hasn't come to where they are.
            if (aborted != null)
            {
                for (var box = aborted; box != null; box = box.Manager)
                {
                    foreach (var before in box.Manager?.Children ?? roots)
                    {
                        if (before == box)
                        {
                            break;
                        }

                        if (before.IsHidden && !box.IsAssistant)
                        {
                            throw refuse(aborted, before);
                        }
                    }
                }
            }

            Join();
            foreach (var group in new List<TGroup>(leaving.Keys))
            {
                TakeOut(group);
            }
        }
    }

    // A group loses its hidden boxes run by run, from the last (0x40C548).
    private static void RemoveHidden(TGroup group, MovedSegments segments, List<TBox> leaves)
    {
        var boxes = group.Boxes;
        for (int end = boxes.Count; end > 0;)
        {
            int last = end - 1;
            while (last >= 0 && !leaves.Contains(boxes[last]))
            {
                last--;
            }

            if (last < 0)
            {
                break;
            }

            int start = last;
            while (start > 0 && leaves.Contains(boxes[start - 1]))
            {
                start--;
            }

            segments.Remove(start, last + 1 - start);
            boxes.RemoveRange(start, last + 1 - start);
            end = start;
        }

        group.LineBoxes = segments.Lines();
    }

    // The first group holding the box.
    private static TGroup? Containing(List<TGroup> groups, TBox box)
    {
        foreach (var group in groups)
        {
            if (group.Boxes.Contains(box))
            {
                return group;
            }
        }

        return null;
    }

    // The first group below the box.
    private static TGroup? Below(List<TGroup> groups, TBox box)
    {
        foreach (var group in groups)
        {
            if (group.ParentBox == box)
            {
                return group;
            }
        }

        return null;
    }

    // The first group below a group's silent position, other than `except`.
    private static TGroup? BelowSilent(List<TGroup> groups, TGroup silent, TGroup? except)
    {
        foreach (var group in groups)
        {
            if (group.FromSilent == silent && group != except)
            {
                return group;
            }
        }

        return null;
    }

    // Moves the groups below one group's silent position to below another's.
    private static void MoveBelowSilent(List<TGroup> groups, TGroup from, TGroup to)
    {
        foreach (var group in groups)
        {
            if (group.FromSilent == from)
            {
                group.FromSilent = to;
            }
        }
    }
}
