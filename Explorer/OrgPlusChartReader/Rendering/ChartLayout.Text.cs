namespace OrgPlusChartReader.Rendering;

public sealed partial class ChartLayout
{
    // ----- text ----------------------------------------------------------------------------------------------------

    private TextPlacement[] PlaceTexts()
    {
        var texts = _work.Texts;
        PlaceTitle(texts);
        for (int b = 0; b < _chart.Boxes.Length; b++)
        {
            var box = _chart.Boxes[b];
            if (IsHidden(b) || !_chart.Templates.ContainsKey(box.Record.TemplateId) || InsetTemplate(b) is not { } template)
            {
                continue; // a hidden box's text isn't drawn (docs/rendering/drawing.md#hidden-boxes)
            }

            var p = Boxes[b];
            // A text list's text starts one below its top, within insets one less on each side; a stacked box's at its
            // top.
            bool textList = IsTextList(b);
            int top = (textList ? 1 : IsStacked(b) ? 0 : Inset(template, 0)) + _shapeInset[b];
            int left = Inset(template, 1) - (textList ? 1 : 0) + _shapeInset[b];
            int right = Inset(template, 3) - (textList ? 1 : 0) + _shapeInset[b];
            int y = p.Top + top;
            _wrapWidth = HasWrapping(b) ? _textWrap[b] : -1; // drawn as the measure last wrapped it
            TemplateLines(b);
            _wrapWidth = -1;
            // With markers, the lines are placed by the walk that placed the frame; those outside it lie across the
            // box's rectangle, aligned as one wider (docs/rendering/text.md#lines-outside-the-markers).
            var walk = WalkFrame(b, top, Inset(template, 2));
            bool walked = _firstMark > 0 || _secondMark >= 0, swapped = _secondMark >= 0 && _firstMark > _secondMark;
            int boxTop = p.Top - _aboveFrame[b];
            int firstRule = _work.Rules.Count;
            int rulesTop = int.MaxValue, rulesBottom = int.MinValue; // where the box's lines of text reach
            for (int k = 0; k < _lineCount; k++)
            {
                var line = _lines[k];
                int section = _lineSections[k];
                if (walked)
                {
                    // Lines after the frame follow its bottom, which a shared height may have moved down, as the
                    // program draws it (docs/rendering/drawing.md#lines-inside-boxes).
                    walk.Before(k);
                    y = section == 2 && !swapped ? p.Bottom + _drawnBottom[b] + walk.Y - walk.Bottom : boxTop + walk.Y;
                }

                int lineLeft = section == 1 ? left : 0, lineRight = section == 1 ? right : 0;

                // The line's height and baseline come from its tallest font; it is aligned as its first field says.
                int width = 0, ascent = 0, height = 0, down = 0, wider = 0;
                foreach (var field in line)
                {
                    if (IsPlaceholder(field) || field.IsLabel)
                    {
                        continue; // an empty field takes its share, but no height; a label is placed apart
                    }

                    var size = FontFor(field.Style);
                    var (extraWidth, extraHeight, extraDown) = ShadowRoom(field.Style);
                    width += TextWidth(size, field.Text);
                    ascent = Math.Max(ascent, size.Ascent);
                    height = Math.Max(height, TextLines(field.Text) * (size.Height + 2) + extraHeight);
                    down = Math.Max(down, extraDown);
                    wider = Math.Max(wider, extraWidth);
                }

                int space = p.Right - p.Left - lineLeft - lineRight;
                // A line of several fields splits the text width, less the gaps after its fields, into equal shares,
                // one after another with those gaps between (docs/rendering/text.md#several-fields-on-a-line).
                bool shared = FieldShares(k, out int share, out int fields, out int gaps) > 1;
                if (shared)
                {
                    share = (p.Right - p.Left - left - right - gaps) / fields;
                }

                // A labelled field's label starts the line; its text is aligned in the room after it.
                int indent = shared ? 0 : _lineIndents[k];
                int start = p.Left + lineLeft + (shared ? 0 : indent + Align(line[0].Style.Alignment, space - indent, width + gaps));
                int x = start, field_ = -1, next = start, baseline = ascent, from = start, shareWidth = share, label = 0;
                for (int i = 0; i < line.Count; i++)
                {
                    var field = line[i];
                    if (shared && (i == 0 || field.Index != line[i - 1].Index))
                    {
                        // Each is aligned, as it says, within its own share; outside the frame the first share also
                        // takes the left inset and the last the right.
                        field_++;
                        // Each field also has its own baseline, its own tallest font's ascent below the line's top.
                        int fieldWidth = 0;
                        baseline = 0;
                        label = field.IsLabel ? LabelWidth(field) : 0;
                        for (int j = i; j < line.Count && line[j].Index == field.Index && !IsPlaceholder(line[j]); j++)
                        {
                            if (line[j].IsLabel)
                            {
                                continue;
                            }

                            var fieldSize = FontFor(line[j].Style);
                            fieldWidth += TextWidth(fieldSize, line[j].Text);
                            baseline = Math.Max(baseline, fieldSize.Ascent);
                        }

                        from = next;
                        shareWidth = share;
                        if (section != 1)
                        {
                            shareWidth += (field_ == 0 ? left : 0) + (field_ == fields - 1 ? right : 0);
                        }

                        x = from + label + Align(field.Style.Alignment, shareWidth - label, fieldWidth);
                        next = from + share + _work.TextFieldGaps[_work.TextLineFirstFields[k] + field_] + (section != 1 && field_ == 0 ? left : 0);
                    }

                    if (field.IsLabel)
                    {
                        // At the start of the line or the field's share, on the line's baseline, or its own when the
                        // line has no height (an empty field's); with the field's text shadow, and right of the room
                        // the shadow takes left of it.
                        int labelX = (shared ? from : p.Left + lineLeft) + field.Style.ShadowType switch
                        {
                            1 or 2 => Math.Max(-field.Style.ShadowX, 0),
                            7 or 8 => Math.Abs(field.Style.ShadowX),
                            _ => 0,
                        };
                        int labelY = y + Math.Max(baseline, FontFor(field.Style).Ascent) + Math.Max(down, ShadowRoom(field.Style).Down);
                        TextShadow(texts, b, labelX, labelY, field);
                        texts.Add(Text(b, labelX, labelY, field.Text, field.Style));
                        continue;
                    }

                    if (field.Text.Length == 0)
                    {
                        continue; // an empty wrapping field takes its line but draws nothing
                    }

                    var size = FontFor(field.Style);
                    if (field.Text.IndexOf('\n') >= 0)
                    {
                        // Wrapped within its share: each of its lines aligned in the share, one under another.
                        int lineY = y;
                        foreach (var part in field.Text.Split('\n'))
                        {
                            var piece = new ChartField(field.Index, part, field.Style);
                            int partX = from + label + Align(field.Style.Alignment, shareWidth - label, size.TextWidth(part));
                            TextShadow(texts, b, partX, lineY + baseline + down, piece);
                            texts.Add(Text(b, partX, lineY + baseline + down, part, field.Style));
                            lineY += size.Height + 2;
                        }

                        continue;
                    }

                    TextShadow(texts, b, x, y + baseline + down, field);
                    texts.Add(Text(b, x, y + baseline + down, field.Text, field.Style));
                    x += size.TextWidth(field.Text);
                }

                if (_rules.Count > 0)
                {
                    PlaceRules(b, k, p, template, y, p.Left + left, p.Right - right, shared ? share : 0);
                    if (height > 0)
                    {
                        // Only the lines that show text count, each with its room below, where the box is laid out
                        // rather than drawn (docs/rendering/drawing.md#lines-inside-boxes).
                        int laid = y - (section == 2 && walked && !swapped ? _drawnBottom[b] : 0);
                        rulesTop = Math.Min(rulesTop, laid);
                        rulesBottom = Math.Max(rulesBottom, laid + height + Below(k));
                    }
                }

                y += height + Below(k);
                if (walked)
                {
                    walk.Line(height + Below(k), section);
                }
            }

            if (_rules.Count > 0)
            {
                // A line after a field between the insets spans the frame's inside, less them but not a shape's.
                int below = textList || IsStacked(b) ? 0 : Inset(template, 2);
                var drawn = DrawnBox(b);
                RuleColumns(b, firstRule, drawn.Top + top - _shapeInset[b], drawn.OwnBottom - below, walked ? rulesTop : int.MaxValue,
                    walked ? rulesBottom : int.MinValue);
            }
        }

        PlaceShapes(texts);
        Rules = _work.Rules.Count > 0 ? _work.Rules.ToArray() : Array.Empty<BoxRule>();
        return texts.ToArray();
    }

    /// <summary>
    /// Places the lines inside a box that belong to its line <paramref name="k"/>, which starts at
    /// <paramref name="lineTop"/>, its text spanning <paramref name="left"/> to <paramref name="right"/>
    /// (docs/rendering/drawing.md#lines-inside-boxes). A line under it is at the bottom of the field before it, as tall
    /// as that field's own font, between the insets, or 2 lower and to the box's innermost border line, cut by a shaped
    /// box's corners; a line after a field is 2 right of the field's share, or 1 left of where the line below leaves
    /// the box just beyond it, its ends placed once the frame's lines are
    /// (<see cref="RuleColumns"/>).
    /// </summary>
    private void PlaceRules(int b, int k, in BoxPlacement p, BoxTemplateRecord template, int lineTop, int left,
        int right, int share)
    {
        var frame = RuleFrame(b, p);
        foreach (var (line, field, full, _) in _rules)
        {
            if (line != k)
            {
                continue;
            }

            if (field < 0)
            {
                // The bottom of the field it follows, as tall as its own tallest font (0x432DB4).
                int bottom = field == int.MinValue ? lineTop : lineTop + FieldHeight(_lines[k], -1 - field);
                int x1, x2;
                if (!frame.Flat)
                {
                    // Between the insets, a shape's not counted; or to the border's innermost line.
                    var (outer, gap, inner) = BorderWidths(_chart.Boxes[b].Border.Style);
                    int inset = inner > 0 ? outer / 2 + gap + inner / 2 : 0;
                    (x1, x2) = full
                        ? ShapeSpan(ShapeOf(b), p.OutlineLeft + inset, p.OutlineTop + inset + _drawnTop[b], p.OutlineRight - inset,
                        p.OutlineBottom - inset + _drawnBottom[b], bottom + 2)
                        : (left - _shapeInset[b], right + _shapeInset[b]);
                }
                else
                {
                    // In a stacked or text list box, inside the border and shadow it would have, though neither is drawn
                    // (0x43833A).
                    (x1, x2) = full
                        ? (frame.Left + frame.Border - frame.Pen + frame.Pen / 2, frame.Right - frame.Border + frame.Pen - (frame.Pen + 1) / 2)
                        : (frame.Left + Inset(template, 1) + frame.Border, frame.Right - Inset(template, 3) - frame.Border);
                }

                _work.Rules.Add(new BoxRule(b, x1, full ? bottom + 2 : bottom, x2, full ? bottom + 2 : bottom,
                    frame.ClipLeft, frame.ClipTop, frame.ClipRight, frame.ClipBottom));
                continue;
            }

            int x = left;
            for (int f = 0; f < field; f++)
            {
                x += share + _work.TextFieldGaps[_work.TextLineFirstFields[k] + f];
            }

            // 2 right of the field's share, or 1 left of where the line below leaves the box when that is less than 4
            // beyond the share (0x432FC5). Outside the frame the last share takes in the right inset.
            if (share > 0)
            {
                x += share + (_lineSections[k] != 1 && field == FieldsOn(_lines[k]) - 1 ? p.Right - right : 0);
            }
            else
            {
                // A field alone on its line has the whole of it, less its gap, as its share.
                x = (_lineSections[k] == 1 ? right : p.Right) - _work.TextFieldGaps[_work.TextLineFirstFields[k]];
            }

            int leaves = LeavesAt(b, p);
            x = x < leaves && leaves < x + 4 ? leaves - 1 : x + 2;
            _work.Rules.Add(new BoxRule(b, x, full ? 1 : 0, x, int.MinValue, frame.ClipLeft, frame.ClipTop, frame.ClipRight, frame.ClipBottom));
        }
    }

    /// <summary>The height of the field at <paramref name="place"/> on a line: its tallest font's cell + 2, or none when empty.</summary>
    private int FieldHeight(List<ChartField> line, int place)
    {
        int height = 0;
        for (int i = 0, at = -1; i < line.Count; i++)
        {
            at += i == 0 || line[i].Index != line[i - 1].Index ? 1 : 0;
            if (at == place && !IsPlaceholder(line[i]) && !line[i].IsLabel)
            {
                height = Math.Max(height, TextLines(line[i].Text) * (FontFor(line[i].Style).Height + 2) + ShadowRoom(line[i].Style).Height);
            }
        }

        return height;
    }

    /// <summary>
    /// Where a line across a box at <paramref name="y"/> meets its border, from <paramref name="l"/> to
    /// <paramref name="r"/> and <paramref name="t"/> to <paramref name="b"/> (the program's <c>0x431B4F</c>): in a
    /// rectangle, its sides; in an octagon, the cut corners; in a rounded box, the corners' arcs
    /// (docs/rendering/drawing.md#lines-inside-boxes).
    /// </summary>
    private static (int Left, int Right) ShapeSpan(BorderRecord.BoxShape shape, int l, int t, int r, int b, int y)
    {
        if (shape == BorderRecord.BoxShape.Octagon)
        {
            int c = ChartDrawing.Corner(r - l, b - t, ChartDrawing.OctagonCorner);
            return y - t < c ? (l + c - (y - t), r - c + (y - t))
                : b - c < y ? (l + c - (b - y) + 1, r - c + (b - y))
                : (l, r);
        }

        if (shape == BorderRecord.BoxShape.Rounded)
        {
            int radius = ChartDrawing.Corner(r - l, b - t, ChartDrawing.RoundedCorner);
            int from = y - t < radius ? radius - (y - t) : b - radius < y ? y - (b - radius) : -1;
            if (from >= 0)
            {
                int w = (int)Math.Sqrt((double)radius * radius - (double)from * from) + (y - t < radius ? 1 : 0);
                return (l + radius - w, r - radius + w);
            }
        }

        return (l, r);
    }

    /// <summary>
    /// Where the line below a box leaves it, as the row routine sets it (<c>+0x60</c>, at <c>0x423BBB</c>): a column's
    /// line when a column or style 9 stack hangs below it (styles 2, 5, 7, 9, 16 and 18), and otherwise its middle
    /// (docs/rendering/drawing.md#lines-inside-boxes).
    /// </summary>
    private int LeavesAt(int b, in BoxPlacement p)
    {
        foreach (int g in _chart.Boxes[b].ChildGroups)
        {
            if (StyleOf(g) is 2 or 5 or 7 or 9 or 16 or 18 && !IsEnclosed(g))
            {
                return _centre[b] + ColumnLine(g, b, BoxesLeftOfLine(g));
            }
        }

        return p.CentreX;
    }

    /// <summary>
    /// Gives the box's lines after fields, placed from <paramref name="first"/> on, their ends: between the frame's
    /// insets, <paramref name="top"/> to <paramref name="bottom"/>, or to the innermost border line and half its width
    /// beyond; and widens every line's clip to the box's lines outside its frame, from <paramref name="textTop"/> to
    /// <paramref name="textBottom"/> (docs/rendering/drawing.md#lines-inside-boxes).
    /// </summary>
    private void RuleColumns(int b, int first, int top, int bottom, int textTop, int textBottom)
    {
        // Placed in the frame as the program draws it, clipped as it lays it out (docs/rendering/drawing.md#lines-inside-boxes).
        var p = DrawnBox(b);
        var frame = RuleFrame(b, p);
        var (outer, gap, inner) = BorderWidths(_chart.Boxes[b].Border.Style);
        int inset = inner > 0 ? outer / 2 + gap + inner / 2 : 0, pen = inner > 0 ? inner : outer;
        for (int r = first; r < _work.Rules.Count; r++)
        {
            var rule = _work.Rules[r];
            if (textTop < rule.ClipTop || textBottom > rule.ClipBottom)
            {
                rule = new BoxRule(b, rule.X1, rule.Y1, rule.X2, rule.Y2, rule.ClipLeft, Math.Min(rule.ClipTop, textTop),
                    rule.ClipRight, Math.Max(rule.ClipBottom, textBottom));
                _work.Rules[r] = rule;
            }

            if (rule.Y2 != int.MinValue)
            {
                continue; // a line under a line of text
            }

            // In a box enclosing a group, a line between the insets stands as far above its own part's bottom as below
            // its top.
            int enclosed = p.Bottom != p.OwnBottom ? frame.ClipBottom - (top - frame.ClipTop) : bottom;
            var (y1, y2) = rule.Y1 == 0 ? frame.Flat ? (frame.Top + frame.Border, frame.Bottom - frame.Border) : (top, enclosed)
                : frame.Flat ? (frame.Top + frame.Border - frame.Pen, frame.Bottom - frame.Border + frame.Pen)
                : (p.OutlineTop + inset - pen / 2, frame.Bottom - inset + (pen + 1) / 2);
            _work.Rules[r] = new BoxRule(b, rule.X1, y1, rule.X1, y2, rule.ClipLeft, rule.ClipTop, rule.ClipRight, rule.ClipBottom);
        }
    }

    /// <summary>
    /// The rectangle a box's lines inside it are placed in and clipped to, as the program keeps it
    /// (docs/rendering/drawing.md#lines-inside-boxes). A box in a stack or text list is drawn flat, without its border:
    /// the rectangle is a stacked box's outline, or a text list box's 1 wider each side and 1 lower, and its lines lie
    /// inside the border it would have, whose whole width is <c>Border</c> and innermost line <c>Pen</c> wide. Any other
    /// box's lines are clipped to its outline, less the smaller half of the border's outer width on the left and top and
    /// plus the larger half on the right and bottom, and widened by its shadow.
    /// </summary>
    private (bool Flat, int Left, int Top, int Right, int Bottom, int Border, int Pen, int ClipLeft, int ClipTop, int ClipRight, int ClipBottom)
        RuleFrame(int b, in BoxPlacement p)
    {
        var (outer, gap, inner) = BorderWidths(_chart.Boxes[b].Border.Style);
        // A box enclosing a group: its own part's, the clip ending at that part's bottom.
        int outlineBottom = p.Bottom == p.OwnBottom ? p.OutlineBottom : p.OwnBottom - (outer + 1) / 2;
        if (IsTextList(b) || IsStacked(b))
        {
            int lower = IsTextList(b) ? 1 : 0;
            int l = p.OutlineLeft - lower, t = p.OutlineTop + lower, r = p.OutlineRight + lower, bt = outlineBottom + lower;
            // The lines keep inside the room the shadow it would have takes too, though it isn't drawn (0x43833A).
            var room = ShadowOf(b);
            return (true, l + room.Left, t + room.Top, r - room.Right, bt - room.Bottom, outer + gap + inner, inner > 0 ? inner : outer,
                l, t, r, bt);
        }

        var shadow = ShadowOf(b);
        return (false, p.OutlineLeft, p.OutlineTop, p.OutlineRight, outlineBottom, 0, 0,
            p.OutlineLeft - outer / 2 - shadow.Left, p.OutlineTop - outer / 2 - shadow.Top,
            p.OutlineRight + (outer + 1) / 2 + shadow.Right, outlineBottom + (outer + 1) / 2 + shadow.Bottom);
    }

    /// <summary>
    /// Places the drawing shapes (docs/rendering/shapes.md) and the text boxes' lines. A shape is moved to stay 6 inside the
    /// page. A text box that doesn't wrap is sized to its text: as wide as its widest line + 4 each side. One that
    /// wraps keeps its stored width; either grows down to fit its lines + 4 above and below, and its lines are broken between words to fit inside the insets, or within a word
    /// that doesn't fit on its own. Its lines start 4 in and 4 down, each its font's cell + 2 high, aligned in the
    /// width between the insets.
    /// </summary>
    private void PlaceShapes(List<TextPlacement> texts)
    {
        if (_chart.Shapes.Length == 0)
        {
            return;
        }

        Shapes = new BoxPlacement[_chart.Shapes.Length];
        HiddenShapes = new bool[_chart.Shapes.Length];
        for (int s = 0; s < _chart.Shapes.Length; s++)
        {
            var shape = _chart.Shapes[s];
            var r = shape.Record;
            int left = (int)r.Left, top = (int)r.Top, right = (int)r.Right, bottom = (int)r.Bottom;
            if (shape.Type == ShapeRecord.ShapeType.FreeLine)
            {
                // The loader (0x44803B) gives a diagonal line at least 10 each way, from its top left.
                right = Math.Max(right, left + MinimumShapeSize);
                bottom = Math.Max(bottom, top + MinimumShapeSize);
            }

            int storedLeft = left, storedTop = top;
            var room = PageRoom(shape);
            if (shape.Anchor == null)
            {
                KeepOnPage(room, ref left, ref top, ref right, ref bottom, stored: true, stretches: shape.Type != ShapeRecord.ShapeType.Text);
            }

            var lines = new List<string>();
            var size = FontFor(shape.TextStyle);
            if (shape.Type == ShapeRecord.ShapeType.Text)
            {
                int widest = 0;
                foreach (string raw in shape.Text.Split('\r'))
                {
                    string line = raw.TrimEnd('\n');
                    if (shape.TextStyle.Wrap)
                    {
                        Wrap(line, right - left - 2 * ShapeInset, size, lines);
                    }
                    else
                    {
                        lines.Add(line);
                        widest = Math.Max(widest, size.TextWidth(line));
                    }
                }

                if (!shape.TextStyle.Wrap)
                {
                    right = left + widest + 2 * ShapeInset;
                }

                // It grows down to fit its lines.
                bottom = Math.Max(bottom, top + 2 * ShapeInset + lines.Count * (size.Height + 2));

                // A text box sized wholly above or left of the page, as stored, isn't drawn at all (docs/rendering/shapes.md).
                if (storedLeft + right - left <= 0 || storedTop + bottom - top <= 0)
                {
                    HiddenShapes[s] = true;
                    lines.Clear();
                }
            }

            if (shape.Anchor is { } anchor)
            {
                Anchor(shape.AnchorBox, anchor, shape.Type is ShapeRecord.ShapeType.Rectangle or ShapeRecord.ShapeType.Text
                    ? shape.Shadow : null, ref left, ref top, ref right, ref bottom);
                KeepOnPage(room, ref left, ref top, ref right, ref bottom);
            }

            var border = shape.Border ?? _chart.DefaultBorder;
            int outer = ShapeOuter(shape, border);
            int larger = outer - outer / 2;
            // A rectangle's border is drawn inside its edges; a text box's outside, as a box's is.
            Shapes[s] = shape.Type == ShapeRecord.ShapeType.Rectangle
                ? new BoxPlacement(left, top, right, bottom, left + outer / 2, top + outer / 2, right - larger, bottom - larger)
                : new BoxPlacement(left, top, right, bottom, left - larger, top - larger, right + outer / 2, bottom + outer / 2);

            int y = top + ShapeInset;
            int space = right - left - 2 * ShapeInset;
            foreach (string text in lines)
            {
                if (text.Length > 0)
                {
                    int x = left + ShapeInset + Align(shape.TextStyle.Alignment, space, size.TextWidth(text));
                    texts.Add(Text(-1, x, y + size.Ascent, text, shape.TextStyle, shape: s));
                }

                y += size.Height + 2;
            }
        }
    }

    /// <summary>
    /// A drawing shape's border's outer width: a rectangle's or text box's own. With no border style (0), a rectangle
    /// still gets a hairline, and a text box none, unless it has a shadow (a shadow record, or the border record's
    /// summary of one), when it gets the default 2 (docs/rendering/shapes.md).
    /// </summary>
    internal static int ShapeOuter(ChartShape shape, BorderRecord border) => shape.Type switch
    {
        ShapeRecord.ShapeType.Rectangle => Math.Max(1, BorderWidths(border.Style).Outer),
        ShapeRecord.ShapeType.Text => BorderWidths(border.Style).Outer is 0 && (shape.Shadow != null || border.ShadowEdges != 0)
            ? 2 : BorderWidths(border.Style).Outer,
        _ => 0,
    };

    /// <summary>
    /// What a shape reaches beyond its stored rectangle when it is kept on the page: a rectangle's or text box's
    /// shadow its room (as a box's, docs/rendering/reach.md), and a line with an arrowhead ⌊2.5 × its pen⌋ + 1 across it,
    /// the length it stops short of a head.
    /// </summary>
    private (int Left, int Top, int Right, int Bottom) PageRoom(ChartShape shape)
    {
        switch (shape.Type)
        {
            case ShapeRecord.ShapeType.Rectangle:
                return ShadowRoom(shape.Shadow);
            case ShapeRecord.ShapeType.Text:
            {
                // A text box's border is drawn outside it, and is kept on the page whole: its outer width each side.
                var (l, t, r, b) = ShadowRoom(shape.Shadow);
                int o = ShapeOuter(shape, shape.Border ?? _chart.DefaultBorder);
                return (l + o, t + o, r + o, b + o);
            }

            case ShapeRecord.ShapeType.HorizontalLine:
            case ShapeRecord.ShapeType.VerticalLine:
            case ShapeRecord.ShapeType.FreeLine:
            {
                if (shape.Arrows.Count == 0)
                {
                    return (0, 0, 0, 0);
                }

                // Across the line only: the heads' tips are on its ends.
                int m = (int)(2.5 * ChartDrawing.PenWidth(shape.Line ?? _chart.DefaultLine)) + 1;
                return shape.Type switch
                {
                    ShapeRecord.ShapeType.HorizontalLine => (0, m, 0, m),
                    ShapeRecord.ShapeType.VerticalLine => (m, 0, m, 0),
                    _ => (m, m, m, m),
                };
            }
            default:
                return (0, 0, 0, 0);
        }
    }

    /// <summary>
    /// A shape is moved, not resized, to stay 6 inside the page with what it reaches beyond its rectangle. As stored
    /// (not anchored), one wholly above or left of the page (its bottom or right below 0) goes to the far side instead,
    /// its far edge 6 short of it; and a line or rectangle partly above or left of it (an edge below 0) is stretched
    /// from 6 in to 6 short of the far side, where a text box is moved (docs/rendering/shapes.md).
    /// </summary>
    private void KeepOnPage((int Left, int Top, int Right, int Bottom) room, ref int left, ref int top, ref int right,
        ref int bottom, bool stored = false, bool stretches = false)
    {
        int pageRight = _pagesAcross * _pageWidth - ShapeEdge, pageBottom = _pageHeight - ShapeEdge;
        if (stored && stretches && left < 0 && right >= 0)
        {
            (left, right) = (ShapeEdge + room.Left, pageRight - room.Right);
        }

        if (stored && stretches && top < 0 && bottom >= 0)
        {
            (top, bottom) = (ShapeEdge + room.Top, pageBottom - room.Bottom);
        }

        if (stored && right < 0)
        {
            (left, right) = (pageRight - room.Right - (right - left), pageRight - room.Right);
        }

        if (stored && bottom < 0)
        {
            (top, bottom) = (pageBottom - room.Bottom - (bottom - top), pageBottom - room.Bottom);
        }

        int dx = Math.Max(0, ShapeEdge + room.Left - left);
        int dy = Math.Max(0, ShapeEdge + room.Top - top);
        if (right + room.Right + dx > _pagesAcross * _pageWidth - ShapeEdge)
        {
            dx = _pagesAcross * _pageWidth - ShapeEdge - room.Right - right;
        }

        if (bottom + room.Bottom + dy > _pageHeight - ShapeEdge)
        {
            dy = _pageHeight - ShapeEdge - room.Bottom - bottom;
        }

        left += dx;
        right += dx;
        top += dy;
        bottom += dy;
    }

    /// <summary>
    /// An anchored shape (docs/rendering/shapes.md): centred, with the room its shadow reserves (as a box's, docs/rendering/reach.md), on its box's
    /// rectangle's centre plus the anchor's offsets. Along
    /// each axis on which the shape, so placed, lies clear of the box as big as it was when anchored (the anchor's
    /// stored size, centred the same way), the offset grows by half what the box has grown since, truncated, so the
    /// shape keeps its distance from the box's edge. The box's size here is its outline's plus its border's outer
    /// width. Then it is kept on the page.
    /// </summary>
    private void Anchor(int box, AnchorRecord anchor, ShadowRecord? shadow, ref int left, ref int top, ref int right,
        ref int bottom)
    {
        var p = Boxes[box];
        var (rl, rt, rr, rb) = ShadowRoom(shadow);
        int x = rl + Along((p.Left + p.Right) / 2, anchor.OffsetX, right - left + rl + rr, anchor.BoxWidth,
            p.OutlineRight - p.OutlineLeft + Outer(box));
        // Down, the box counts its lines outside its frame (docs/rendering/text.md#lines-outside-the-markers).
        int above = _aboveFrame[box], below = _belowFrame[box];
        int y = rt + Along((p.Top - above + p.Bottom + below) / 2, anchor.OffsetY, bottom - top + rt + rb, anchor.BoxHeight,
            p.OutlineBottom - p.OutlineTop + Outer(box) + above + below);
        (right, bottom) = (x + right - left, y + bottom - top);
        (left, top) = (x, y);

        static int Along(int centre, int offset, int size, int then, int now)
        {
            int start = centre + offset - size / 2, boxStart = centre - then / 2;
            if (start + size < boxStart)
            {
                start -= (now - then) / 2; // wholly before the box
            }
            else if (start > boxStart + then)
            {
                start += (now - then) / 2; // wholly after it
            }

            return start;
        }
    }

    /// <summary>Breaks a line into pieces that fit a width: between words, or within a word too long on its own.</summary>
    private static void Wrap(string line, int width, FontSize size, List<string> into)
    {
        int start = 0;
        while (start < line.Length)
        {
            int end = start, lastBreak = -1, fits = 0;
            while (end < line.Length && (fits += size.CharWidth(line[end])) <= width)
            {
                if (line[end] == ' ')
                {
                    lastBreak = end;
                }

                end++;
            }

            if (end == line.Length)
            {
                into.Add(line.Substring(start));
                return;
            }

            int cut = lastBreak > start ? lastBreak : Math.Max(end, start + 1);
            into.Add(line.Substring(start, cut - start).TrimEnd(' '));
            start = cut;
            while (start < line.Length && line[start] == ' ')
            {
                start++;
            }
        }

        if (line.Length == 0)
        {
            into.Add("");
        }
    }

    private const int ShapeEdge = 6;
    private const int ShapeInset = 4;
    private const int MinimumShapeSize = 10;

    /// <summary>
    /// A text shadow's copies of the text, drawn before it (docs/rendering/text.md): a drop shadow one copy at the offsets; a
    /// block n copies stepped towards them, n the larger offset, each step's offsets truncated; the 3D kinds n
    /// copies stepped towards the offsets in the shadow colour and n stepped away in the second colour (kind 8 the
    /// other way round).
    /// </summary>
    private void TextShadow(List<TextPlacement> texts, int box, int x, int y, ChartField field)
    {
        var style = field.Style;
        int h = style.ShadowX, v = style.ShadowY, n = Math.Max(Math.Abs(h), Math.Abs(v));
        switch (style.ShadowType)
        {
            case 1:
                texts.Add(Copy(x + h, y + v, style.ShadowColour));
                break;
            case 2:
                for (int k = 1; k <= n; k++)
                {
                    texts.Add(Copy(x + k * h / n, y + k * v / n, style.ShadowColour));
                }

                break;
            case 7:
            case 8:
                int near = style.ShadowType == 7 ? style.ShadowColour : style.ShadowColour2;
                int far = style.ShadowType == 7 ? style.ShadowColour2 : style.ShadowColour;
                for (int k = 1; k <= n; k++)
                {
                    texts.Add(Copy(x + k * h / n, y + k * v / n, near));
                }

                for (int k = 1; k <= n; k++)
                {
                    texts.Add(Copy(x - k * h / n, y - k * v / n, far));
                }

                break;
        }

        TextPlacement Copy(int cx, int cy, int colour) => Text(box, cx, cy, field.Text, style, colour);
    }

    /// <summary>
    /// Part 1 of the title, centred between the margins, across as many pages as the chart is, with its baseline
    /// 4 + its ascent below the top margin; each line takes the cell height + 2. The placeholder "Chart Title" isn't
    /// printed, though its line still takes its room (docs/rendering/drawing.md#the-title).
    /// </summary>
    private void PlaceTitle(List<TextPlacement> texts)
    {
        int at = TitlePartOne();
        if (at < 0 || _chart.TitleParts[at].Text.Length == 0
            || string.Equals(_chart.TitleParts[at].Text, TitlePlaceholder, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var part = _chart.TitleParts[at];
        var page = _chart.PageSetup;
        var size = FontFor(part.Style);
        var (_, extraHeight, down) = ShadowRoom(part.Style);
        int y = (int)page.TopMargin + 4;
        foreach (string line in TitleLines())
        {
            if (line.Length > 0)
            {
                int x = (int)page.LeftMargin + Align(part.Style.Alignment, TitleSpace(), size.TextWidth(line));
                TextShadow(texts, -1, x, y + size.Ascent + down, new ChartField(part.Index, line, part.Style));
                texts.Add(Text(-1, x, y + size.Ascent + down, line, part.Style));
            }

            y += size.Height + 2 + extraHeight;
        }
    }

    /// <summary>The width title part 1 is centred in: the pages the chart is printed on, less the margins.</summary>
    private int TitleSpace() =>
        PagesSpan(_pagesAcross) - (int)_chart.PageSetup.LeftMargin - (int)_chart.PageSetup.RightMargin;

    /// <summary>
    /// Title part 1's lines: split at carriage returns, then word-wrapped to its space less an inset of 4 each side,
    /// breaking a word too long on its own (docs/rendering/drawing.md).
    /// </summary>
    private List<string> TitleLines()
    {
        if (_titleLines != null)
        {
            return _titleLines;
        }

        var lines = _titleLines = new List<string>(1);
        int at = TitlePartOne();
        if (at < 0)
        {
            return lines;
        }

        var part = _chart.TitleParts[at];
        var size = FontFor(part.Style);
        int width = TitleSpace() - 2 * TitleInset;
        if (part.Text.IndexOf('\r') < 0)
        {
            Wrap(part.Text, width, size, lines);
            return lines;
        }

        foreach (string line in part.Text.Split('\r'))
        {
            Wrap(line, width, size, lines);
        }

        return lines;
    }

    private List<string>? _titleLines; // title part 1's lines, once the chart's pages are known

    private const int TitleInset = 4;

    /// <summary>The title the program prompts with (string 720), which it doesn't print, in any case.</summary>
    private const string TitlePlaceholder = "Chart Title";

    /// <summary>
    /// Where a line of the given width starts in its space, by alignment property 7: centred (1, halves to the left)
    /// or right-aligned (2), else left; but never before the space's start, so a line wider than its space starts at
    /// the inset (as a shaped box's text can be, docs/rendering/text.md).
    /// </summary>
    private static int Align(int alignment, int space, int width) => Math.Max(0, alignment switch
    {
        1 => FloorHalf(space - width),
        2 => space - width,
        _ => 0,
    });

    /// <summary>A string drawn in a text style: in its own colour, or a shadow's.</summary>
    private TextPlacement Text(int box, int x, int y, string text, TextStyle style, int? colour = null, int shape = -1) =>
        new(box, x, y, text, FaceName(style), -2 * style.PointSize, style.Bold, style.Italic, style.Underline,
            colour ?? style.Colour, shape);

    /// <summary>Where title part 1, the title drawn, is in the chart's title parts, or −1.</summary>
    private int TitlePartOne() => Array.FindIndex(_chart.TitleParts, p => p.Index == 1);
}
