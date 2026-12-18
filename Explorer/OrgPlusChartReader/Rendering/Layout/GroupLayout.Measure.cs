namespace OrgPlusChartReader.Rendering.Layout;

public partial class GroupLayout
{

    /// <summary>The width the text control measures at: 32,000 when the sizing starts, and then the width a wrapping
    /// field was last wrapped to, which it keeps for the fields measured after it.</summary>
    public int TextWidth { get; set; } = 32000;

    /// <summary>The text control the measure uses to measure each field (docs/rendering/text-control.md).</summary>
    public TextControl? Control { get; set; }

    /// <summary>The document's fields (its object 100, <c>0x67</c>): each field's defaults, by index.</summary>
    public TextCollection? Fields { get; set; }

    /// <summary>The text a missing field is made from: the text control's, empty.</summary>
    public TextObject? Blank { get; set; }

    /// <summary>The document's compiled templates by class and id: each template record's
    /// (<see cref="TemplateLayout.Class"/>), and its copy without picture fields (<see cref="TemplateLayout.PictureClass"/>)
    /// when it places one (<see cref="TemplateLayout.Compile(ReadOnlySpan{byte}, uint, out TemplateLayout?)"/>).</summary>
    public Dictionary<(int Class, int Id), TemplateLayout>? Templates { get; set; }

    /// <summary>A box's compiled template: the document object the entry names, or null when there is none, which the
    /// measure reports as the program does.</summary>
    protected virtual TemplateLayout? TemplateOf(in BoxEntry entry) =>
        Templates?.GetValueOrDefault((entry.TemplateKind, entry.Template));

    /// <summary>A box's texts by field index (its document object <c>0x66</c>), or null when it has none.</summary>
    protected virtual TextCollection? TextsOf(int box) =>
        Texts is { } texts && (uint)box < (uint)texts.Length ? texts[box] : null;

    /// <summary>The text control's measure of a text at <paramref name="width"/> (messages <c>0x472</c> with a limit
    /// of 32,000, <c>0x470</c> and <c>0x471</c>), stored in the text's slot in place of the text, unless the control
    /// makes no object or the collection refuses it (<see cref="TextControl.Read(TextCollection, int, out TextObject)"/>).</summary>
    protected virtual Stored MeasureText(TextObject text, int width, out TextObject measured)
    {
        var control = TheControl;
        control.SetWidth(width | 32000 << 16);
        control.Load(text);
        return control.Read(text.Collection, text.Slot, out measured);
    }

    /// <summary>The text the control measured last, put through a name format (<c>0x444E40</c>), measured again and
    /// stored in <paramref name="slot"/> of <paramref name="texts"/>, unless the control makes no object or the
    /// collection refuses it.</summary>
    protected virtual Stored NameText(TextCollection texts, int slot, int format, out TextObject named)
    {
        var control = TheControl;
        control.FormatName(format);
        return control.Read(texts, slot, out named);
    }

    /// <summary>The width of a field's label (<c>0x44092D</c>): the label of the document's field
    /// <paramref name="field"/>, in the font of the text's first run.</summary>
    protected virtual int LabelWidth(int field, TextObject text) =>
        Fields?[field] is { } label
            ? TheControl.LabelWidth(label, text)
            : 0;

    /// <summary>A box's field places, as new: the ones its entry had in the layout before when they are as many,
    /// cleared, or else new ones.</summary>
    private static FieldPlace[] NewPlaces(ref BoxEntry entry, int count)
    {
        if (entry.SparePlaces is { } spare && spare.Length == count)
        {
            entry.SparePlaces = null;
            Array.Clear(spare);
            return spare;
        }

        return new FieldPlace[count];
    }

    private TextControl TheControl => Control ?? throw new InvalidOperationException("The measure needs a text control.");

    /// <summary>
    /// Measures a box (<c>0x440DAD</c>): has each field measured that needs it, places the fields row by row, gives
    /// the box's width and height to its level and takes the level's back, then places the fields again in that
    /// width. When a field wraps, it does so a second time, the fields wrapped in the room they were given. The box
    /// keeps where it placed each field, and the text of the fields it shows the same (docs/rendering/box-size.md).
    /// </summary>
    protected virtual LayoutResult MeasureBox(Group group, int index)
    {
        if (TextsOf(group.Entries[index].Box) is not { } texts)
            return LayoutResult.NotFound;
        if (TemplateOf(group.Entries[index]) is not { } template)
            return LayoutResult.NotFound;
        ref var entry = ref group.Entries[index];
        int left = template.Left, top = template.Top, right = template.Right, bottom = template.Bottom;
        var fields = template.Fields;
        var rows = template.Rows;
        int shape = ShapeOf(group, entry);
        if (Blank is { } blank)
            blank.Alignment = group.Style switch { 13 => 2, 18 => 0, _ => 6 };

        bool listed = (entry.Kind & EntryKind.Listed) != 0;
        if (listed && (entry.Kind & EntryKind.Encloses) == 0)
        {
            top = 0;
            bottom = 0;
        }
        bool stacked = group.Style is 4 or 9 or 14 or 19 or 28 or 33;
        var previous = entry.FieldCount == 0 ? null : entry.Places;
        // Measured again with as many fields, a box places them in the array it has: each field's place is read only
        // for its own field, before it is written.
        var places = previous?.Length == fields.Length ? previous : NewPlaces(ref entry, fields.Length);
        // The program keeps the result of the last store it made (its local at -0x5BC): when the last was refused, the
        // measure ends with that, unless the box's field places changed size, whose reallocation gives the result.
        bool refused = false;

        bool shown = false;        // a field shows text or a label
        bool allWrap = false;      // every field wraps
        bool sized = false;        // a field was sized
        bool rewrap = false;       // a field wraps: the fields are measured a second time
        bool unstyled = true;      // every field's text is plain so far
        bool firstField = true;
        bool ignoresStored = false; // the box shows something and shares a size: its stored size isn't its least
        int textWidth = 0, frameBottom = 0, added = 0;
        int? frameTop = null;     // set only when the frame's first row shows fields
        int firstRow = 0, endRow = rows.Length, total = 0, framed = 0;
        Bounds room = default;

        for (int pass = 0; pass < 2; pass++)
        {
            total = 0;
            framed = 0;
            if (pass == 0)
                textWidth = 0;
            firstRow = 0;
            endRow = rows.Length;
            if (listed)
            {
                if (pass == 0)
                {
                    // A stacked or listed box shows only its frame's rows: the fields outside keep what they had.
                    int before = rows[template.FrameFirstRow].First;
                    int after = template.FrameEndRow < rows.Length ? rows[template.FrameEndRow].First : fields.Length;
                    if (previous != null)
                    {
                        for (int k = 0; k < before; k++)
                        {
                            if (k >= entry.FieldCount)
                            {
                                previous = null;
                                break;
                            }
                            CopyKept(ref places[k], previous[k]);
                        }
                    }
                    if (previous != null)
                    {
                        for (int k = after; k < fields.Length; k++)
                        {
                            if (k >= entry.FieldCount)
                                previous = null;
                            if (previous == null)
                                CopyKept(ref places[k], default);
                            else
                                CopyKept(ref places[k], previous[k]);
                        }
                    }
                }
                firstRow = template.FrameFirstRow;
                endRow = Math.Min(template.FrameEndRow, rows.Length);
            }

            for (int r = firstRow; r < endRow; r++)
            {
                ref var row = ref rows[r];
                int rowWidest = 0, rowHeight = 0, rowAscent = 0, gaps = 0;
                for (int k = row.First; k < row.First + row.Count; k++)
                {
                    ref var place = ref places[k];
                    ref var field = ref fields[k];
                    if (k >= entry.FieldCount)
                        previous = null;
                    bool measured = true;
                    int textIndex = field.Text;
                    bool fromBlank = textIndex < 0;
                    TextObject text;
                    if (!fromBlank)
                    {
                        text = TextAt(texts, textIndex) ?? default;
                    }
                    else
                    {
                        text = Blank ?? default;
                        place.LabelWidth = 0;
                    }

                    int formatted = -1, named = textIndex, format = 0;
                    if (!text.IsNone && (text.Flags & TextFlags.Named) != 0)
                    {
                        format = text.NameFormat;
                        if (format > 28 || format < 0)
                            format = 0;
                    }
                    if (format != 0 && named >= 0)
                    {
                        // A name format shows the field through another of the box's texts, which the document's field
                        // names.
                        var definition = TextAt(Fields, named);
                        if (definition != null && (definition.Value.Flags & TextFlags.Named) != 0)
                            formatted = named = definition.Value.Formatted;
                        if (formatted < 0)
                        {
                            format = 0;
                            if (!text.IsNone)
                            {
                                text.NameFormat = 0;
                                text.Flags &= ~TextFlags.Named;
                            }
                        }
                        else if (TextAt(texts, formatted) == null && !text.IsNone)
                        {
                            text.MeasuredAt = -1;
                        }
                    }

                    if (text.IsNone || (text.Flags & TextFlags.Labelled) == 0 || pass != 0)
                    {
                        if (pass == 0)
                        {
                            place.Labelled = 0;
                            place.LabelWidth = 0;
                        }
                    }
                    else
                    {
                        place.Labelled = 1;
                        place.LabelWidth = previous == null ? 0 : previous[k].LabelWidth;
                    }
                    place.NameFormat = format;

                    if (text.IsNone)
                    {
                        // A field the box has no text for: made from the blank one, and shown as the document's field
                        // has it.
                        // A refused store of the blank text ends the measure (0x4417AD, 0x441817).
                        var blankBytes = Blank!.Value.Bytes;
                        if (!texts.Fits(field.Text, blankBytes.Length))
                            return LayoutResult.Refused;
                        text = texts.Store(field.Text, blankBytes);
                        if (formatted >= 0)
                        {
                            text.Formatted = formatted;
                            if (!texts.Fits(formatted, blankBytes.Length))
                                return LayoutResult.Refused;
                            text = texts.Store(formatted, blankBytes);
                        }
                        measured = true;
                        var definition = TextAt(Fields, named);
                        if (definition is { Kind: 1 })
                        {
                            text = text.WithData(10);
                            text.Kind = 1;
                            text.Field04 = 0x28;
                            definition.Value.Data[..10].CopyTo(text.Data);
                            text.Data[1] = -1;
                            text.Data[8] = text.Alignment;
                        }
                        else if (definition is { Kind: 2 })
                        {
                            text = text.WithData(8);
                            text.Kind = 2;
                            text.Field04 = 0x20;
                            definition.Value.Data[..8].CopyTo(text.Data);
                        }
                        else
                        {
                            text.Kind = 0;
                            text.Field04 = 0;
                        }
                    }
                    else if (!fromBlank)
                    {
                        if (text.Kind == 1)
                        {
                            shown = true;
                        }
                        else if (text.MeasuredAt < 0)
                        {
                            // When the measure isn't stored, the field keeps its text as it was.
                            var stored = MeasureText(text, TextWidth, out _);
                            if (stored != Stored.NotMade)
                                refused = stored == Stored.Refused;
                            if (formatted >= 0)
                            {
                                text.Formatted = formatted;
                                switch (NameText(texts, formatted, format, out var namedText))
                                {
                                    case Stored.Stored:
                                        text = namedText;
                                        refused = false;
                                        break;
                                    case Stored.Refused:
                                        // The program goes on with what the slot has, and reads a slot with none.
                                        text = texts[formatted] ?? throw new InvalidDataException(
                                            "A name format's text didn't fit in its box's texts, and the box had none before.");
                                        refused = true;
                                        break;
                                }
                            }
                            measured = true;
                        }
                        else if ((text.Flags & TextFlags.Wraps) == 0 || pass != 1 || textIndex < 0)
                        {
                            if (formatted >= 0)
                            {
                                if (textIndex >= 0)
                                    text.Formatted = formatted;
                                text = TextAt(texts, formatted)!.Value;
                            }
                        }
                        else
                        {
                            // The second pass wraps a field in the room its row gave it.
                            if (formatted < 0)
                            {
                                named = textIndex;
                            }
                            else
                            {
                                text = TextAt(texts, formatted)!.Value;
                                named = formatted;
                            }
                            if (place.Room != text.MeasuredAt)
                            {
                                TextWidth = place.Room & 0xFFFF;
                                text.MeasuredAt = -1;
                                var stored = MeasureText(text, TextWidth, out _);
                                if (stored != Stored.NotMade)
                                    refused = stored == Stored.Refused;
                            }
                            place.Height = text.Height;
                            place.Ascent = text.LineAscent(0);
                        }
                    }

                    if (pass == 0)
                    {
                        if (previous == null)
                        {
                            if (!fromBlank && (field.Flags & 0x1000) != 0)
                            {
                                place.Labelled = 1;
                                field.Flags &= ~0x1000u;
                            }
                            place.LabelWidth = 0;
                        }

                        if (!firstField || fromBlank)
                        {
                            if (!fromBlank)
                            {
                                // The box's text shows one value of each attribute only when every field has it.
                                if (place.NameFormat != entry.NameFormat)
                                    entry.NameFormat = -1;
                                if (place.Labelled != entry.Labelled)
                                    entry.Labelled = 0;
                                if (text.Alignment != entry.Alignment)
                                    entry.Alignment = -1;
                                if ((text.Flags & TextFlags.Wraps) == 0)
                                    allWrap = false;
                                var (face, size, style, colour) = Format(text);
                                if (entry.TextFace != face)
                                    entry.TextFace = -1;
                                if (entry.TextSize != size)
                                    entry.TextSize = -1;
                                if (entry.TextColour != colour)
                                    entry.TextColour = -0x1000000;
                                if (style != 0)
                                    unstyled = false;
                                if ((style == 0) == unstyled)
                                {
                                    if (entry.TextStyle != style)
                                        entry.TextStyle &= style;
                                }
                                else
                                {
                                    entry.TextStyle = 0x4000;
                                }
                            }
                        }
                        else
                        {
                            entry.NameFormat = place.NameFormat;
                            entry.Alignment = text.Alignment;
                            allWrap = (text.Flags & TextFlags.Wraps) != 0;
                            entry.Kind &= ~EntryKind.AllWrap;
                            entry.Labelled = place.Labelled;
                            (entry.TextFace, entry.TextSize, entry.TextStyle, entry.TextColour) = Format(text);
                            unstyled = entry.TextStyle == 0;
                        }

                        if (place.Labelled == 0 || fromBlank)
                            place.LabelWidth = 0;
                        else if (measured || place.LabelWidth == 0)
                            place.LabelWidth = LabelWidth(field.Text, text!);
                        gaps += field.Gap;

                        if (text.Kind == 1)
                        {
                            // A picture: its own size.
                            var data = text.Data;
                            place.Height = data[4];
                            place.Ascent = 0;
                            place.Width = data[3];
                            text.Width = data[3];
                            text.Height = data[4];
                            place.Empty = data[1] < 0 ? 1 : 0;
                            if (place.Empty != 0 && TextAt(Fields, named) is { Kind: 1 } definition)
                            {
                                definition.Data.Slice(3, 4).CopyTo(data[3..]);
                                text.Width = data[3];
                                text.Height = data[4];
                            }
                        }
                        else if (!fromBlank)
                        {
                            if (text.Length != 0)
                            {
                                place.Height = text.LineHeight(0);
                                place.Ascent = text.LineAscent(0);
                            }
                            else
                            {
                                place.Height = 0;
                                place.Ascent = 0;
                            }
                            place.Width = 10;
                            place.Empty = text.Length == 0 ? 1 : 0;
                        }
                        else
                        {
                            place.Height = 0;
                            place.Ascent = 0;
                            place.Width = 10;
                            place.Empty = 1;
                        }
                        sized = true;
                    }

                    if (named >= 0)
                    {
                        if (text.Length != 0 || place.Labelled != 0)
                            shown = true;
                        if ((text.Flags & TextFlags.Wraps) == 0 || pass != 0)
                        {
                            place.Width = text.Width;
                        }
                        else
                        {
                            // The first pass gives a wrapping field its widest word.
                            rewrap = true;
                            if (text.WidestWord > 10)
                                place.Width = text.WidestWord;
                        }
                    }

                    rowHeight = Math.Max(rowHeight, place.Height);
                    rowAscent = Math.Max(rowAscent, place.Ascent);
                    if (pass == 0)
                        rowWidest = Math.Max(rowWidest, place.LabelWidth + place.Width);
                    firstField = false;
                }

                if (pass == 0)
                {
                    // Each of a row's fields is as wide as its widest.
                    row.Gaps = gaps;
                    textWidth = Math.Max(textWidth, row.Count * rowWidest + gaps);
                }
                if (rowHeight != 0)
                {
                    total += row.Room + rowHeight;
                    if (r >= template.FrameFirstRow && r < template.FrameEndRow)
                        framed += row.Room + rowHeight;
                }
                row.Height = rowHeight;
                row.Ascent = rowAscent;
                if (r == firstRow)
                    entry.FirstRowMiddle = (row.Height + 1) / 2;
            }

            if ((entry.Kind & EntryKind.Encloses) == 0)
            {
                room = listed ? default : BoxRoom(entry);
            }
            else
            {
                room = BoxRoom(entry);
                room.Bottom = 0;
            }

            if (pass == 0)
            {
                // A box that shows something and shares a size has no least size of its own.
                ignoresStored = shown && (entry.Flags & (EntryFlags.SharesWidth | EntryFlags.SharesHeight)) != 0;
                int least = ignoresStored ? 18 : Math.Max(entry.StoredWidth - left - right, 18);
                textWidth = Math.Max(textWidth, least);
                entry.OwnWidth = left + right + textWidth;
                int leastHeight = ignoresStored ? 9 : Math.Max(entry.StoredHeight - top - bottom, 9);
                entry.OwnHeight = top + bottom + Math.Max(framed, leastHeight);
                ShapeInset(ref entry, shape, entry.OwnHeight < entry.OwnWidth ? entry.OwnHeight : entry.OwnWidth);
                entry.OwnWidth += 2 * entry.ShapeInset;
                left += entry.ShapeInset;
                top += entry.ShapeInset;
                right += entry.ShapeInset;
                bottom += entry.ShapeInset;
                ShareWidth(group, index, ref entry, listed && !stacked, left, right, ref textWidth);

                if ((entry.Kind & EntryKind.Encloses) == 0 || (entry.Flags & EntryFlags.GroupsHidden) != 0)
                    entry.WantedWidth = 0;
                int wanted = entry.WantedWidth - room.Left - room.Right - left - right;
                entry.LevelWidth = entry.SharedWidth;
                if (textWidth < wanted)
                {
                    // A box enclosing a group is as wide as the group wants.
                    entry.OwnWidth = left + right + wanted;
                    textWidth = wanted;
                    ShareWidth(group, index, ref entry, listed && !stacked, left, right, ref textWidth);
                }
            }

            // The height: its rows, at least its least (the corners' growth taken off it a second time).
            int floor = ignoresStored ? 9 : Math.Max(entry.StoredHeight - top - bottom - 2 * entry.ShapeInset, 9);
            if (framed < floor)
            {
                added = floor - framed;
                framed = floor;
                total += added;
            }
            else
            {
                added = 0;
            }
            entry.OwnHeight = top + bottom + framed;

            if (pass == 1)
            {
                // A shaped box's corners grow with its wrapped text's height.
                int was = entry.ShapeInset;
                ShapeInset(ref entry, shape, entry.OwnHeight - top - bottom);
                if (was < entry.ShapeInset)
                {
                    int grown = entry.ShapeInset - was;
                    entry.OwnWidth += 2 * grown;
                    left += grown;
                    right += grown;
                    top += grown;
                    bottom += grown;
                    entry.OwnHeight = top + bottom + framed;
                    ShareWidth(group, index, ref entry, listed && !stacked, left, right, ref textWidth);
                }
            }

            if ((entry.Flags & EntryFlags.SharesHeight) == 0)
            {
                entry.SharedHeight = entry.OwnHeight;
            }
            else
            {
                entry.SharedHeight = Share(group, index, entry.OwnHeight, 1, listed);
                int height = entry.SharedHeight - top - bottom;
                if (framed < height)
                {
                    added += height - framed;
                    total += height - framed;
                    framed = height;
                }
            }

            // Place the fields: each of a row's fields gets an equal share of the text's width.
            int y = 0;
            frameBottom = 0;
            entry.FrameEndField = endRow < rows.Length ? rows[endRow].First : fields.Length;
            for (int r = firstRow; r < endRow; r++)
            {
                ref readonly var row = ref rows[r];
                if (row.Count == 0)
                    continue;
                int share = (textWidth - row.Gaps) / row.Count;
                bool outside = r < template.FrameFirstRow || r >= template.FrameEndRow;
                int x = outside ? room.Left : left + room.Left;
                if (r == template.FrameFirstRow)
                {
                    frameTop = y;
                    y += top + room.Top;
                    entry.FrameFirstField = row.First;
                }
                if (r == template.FrameEndRow)
                {
                    frameBottom = y + bottom + room.Bottom + added;
                    y = frameBottom;
                    entry.FrameEndField = row.First;
                }
                int end = row.First + row.Count;
                for (int k = row.First; k < end; k++)
                {
                    ref var place = ref places[k];
                    place.Room = share - place.LabelWidth;
                    place.RowHeight = row.Height;
                    place.X = place.LabelWidth + x;
                    x += fields[k].Gap + share;
                    place.Y = y;
                    if (outside)
                    {
                        // Outside the frame, a row reaches the box's edges.
                        if (k == row.First)
                        {
                            place.Room += left;
                            x += left;
                        }
                        if (k == end - 1)
                            place.Room += right;
                    }
                    if (place.Empty == 0 && fields[k].Text >= 0)
                    {
                        int at = fields[k].Text;
                        if (place.NameFormat != 0 && TextAt(texts, at) is { Formatted: >= 0 } shownAs)
                            at = shownAs.Formatted;
                        if (TextAt(texts, at) is { } placed)
                            Align(placed, place.Room);
                    }
                }
                y += row.Height + row.Room;
            }

            if (!rewrap)
                break;
        }

        int boxHeight = top + room.Top + bottom + room.Bottom + total;
        int boxWidth = room.Right + left + room.Left + right + textWidth;
        if (entry.Rect.Width != boxWidth || entry.Rect.Height != boxHeight)
        {
            entry.Rect = new Bounds(0, 0, boxWidth, boxHeight);
            entry.LineX = entry.Middle = entry.Box < 0 ? boxWidth / 2 : (entry.Shadow.Left + boxWidth - entry.Shadow.Right) / 2;
            group.Flags |= GroupFlags.Stale;
        }
        // When the frame's first row is empty or not measured (a stacked or listed box whose frame comes after its
        // end), the program stores a top it never set, whatever its stack held; the box keeps the top it had
        // (docs/rendering/drawing.md#lines-inside-boxes).
        entry.Frame = new Bounds(0, frameTop ?? entry.Frame.Top, boxWidth, boxHeight);
        if (frameBottom != 0)
            entry.Frame.Bottom = frameBottom;
        entry.Kind = Set(entry.Kind, EntryKind.Shown, shown);
        entry.Kind &= ~(EntryKind)0x80;
        entry.Kind = Set(entry.Kind, EntryKind.AllWrap, allWrap);
        entry.Kind = Set(entry.Kind, EntryKind.Sized, sized);
        entry.Places = places;

        if (firstField && Blank is { } none)
        {
            // A box with no fields: its text as the blank one's.
            entry.NameFormat = 0;
            entry.Alignment = none.Alignment;
            entry.Kind &= ~EntryKind.AllWrap;
            entry.Labelled = 0;
            (entry.TextFace, entry.TextSize, entry.TextStyle, entry.TextColour) = Format(none);
        }
        return refused && (previous?.Length ?? 0) == fields.Length ? LayoutResult.Refused : LayoutResult.Done;

        static int ToIndex(int text, int formatted) => formatted >= 0 ? formatted : text;
    }

    private static void CopyKept(ref FieldPlace place, in FieldPlace from)
    {
        place.NameFormat = from.NameFormat;
        place.Labelled = from.Labelled;
        place.LabelWidth = from.LabelWidth;
    }

    private static EntryKind Set(EntryKind kind, EntryKind flag, bool on) => on ? kind | flag : kind & ~flag;

    private static TextObject? TextAt(TextCollection? texts, int index) => texts?[index];

    /// <summary>Gives a box's width to its level when it shares it, and takes the level's text width back.</summary>
    private void ShareWidth(Group group, int index, ref BoxEntry entry, bool keepsOwn, int left, int right, ref int textWidth)
    {
        if ((entry.Flags & EntryFlags.SharesWidth) == 0)
        {
            entry.SharedWidth = entry.OwnWidth;
            return;
        }
        entry.SharedWidth = Share(group, index, entry.OwnWidth, 0, keepsOwn);
        textWidth = entry.SharedWidth - left - right;
    }

    /// <summary>
    /// What a shaped box's corners add to each inset (<c>0x440CD6</c>): ⌊<paramref name="side"/> × k ÷ (1 − 2k)⌋, k
    /// the shape's ratio times 0.3 for a rounded box and 0.5 for an octagon; nothing for another shape, and as it was
    /// for a ratio of 0 (docs/rendering/box-size.md#rounded-and-octagonal-boxes).
    /// </summary>
    private static void ShapeInset(ref BoxEntry entry, int shape, int side)
    {
        double k;
        if (shape == 1)
            k = entry.ShapeRatio * 0.3;
        else if (shape == 2)
            k = entry.ShapeRatio * 0.5;
        else
        {
            entry.ShapeInset = 0;
            return;
        }
        if (entry.ShapeRatio != 0)
            entry.ShapeInset = (int)(side * k / (1 - k * 2));
    }

    /// <summary>
    /// The format a text's runs have in common (<c>0x440B25</c>): the first run's face, size and colour where the rest
    /// match it (else -1, -1 and <c>-0x1000000</c>), and the style flags they all have, or <c>0x4000</c> when some
    /// runs are plain and some not. It stops at the first run that matches in none of face, size and colour.
    /// </summary>
    private static (int Face, int Size, int Style, int Colour) Format(TextObject text)
    {
        var (face, size, style, colour) = text.Run(0);
        bool plain = style == 0;
        for (int r = 1; r < text.RunCount; r++)
        {
            var run = text.Run(r);
            bool matched = style != 0;
            if (run.Face == face)
                matched = true;
            else
                face = -1;
            if (run.Size == size)
                matched = true;
            else
                size = -1;
            if (run.Colour == colour)
                matched = true;
            else
                colour = -0x1000000;
            if (run.Style != 0)
                plain = false;
            if (style != 0 && run.Style != style)
                style &= run.Style;
            if (!matched)
                break;
        }
        if ((style == 0) != plain)
            style = 0x4000;
        return (face, size, style, colour);
    }

    /// <summary>Places a text's lines across <paramref name="width"/> as its alignment says (<c>0x4F2CED</c>).</summary>
    private static void Align(TextObject text, int width)
    {
        int alignment = text.Alignment;
        for (int line = 0; line < text.LineCount; line++)
        {
            int x = alignment switch
            {
                2 => width - text.LineWidth(line),
                6 => (width - text.LineWidth(line)) / 2,
                _ => 0,
            };
            text.SetLineX(line, text.Left + Math.Max(x, 0));
        }
    }
}
