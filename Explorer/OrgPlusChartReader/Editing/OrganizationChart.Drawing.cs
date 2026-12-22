using System.Buffers.Binary;
using System.Drawing;

namespace OrgPlusChartReader;

public partial class OrganizationChart
{
    // The shapes drawn since the chart was read, with the high byte of their line or border colour as the program
    // holds it: 9 for its default black, 0 for a palette colour. The open doesn't read that byte, so a shape read from
    // the file has 0 there (ProgramSave.ClearUnreadBytes).
    internal Dictionary<ShapeRecord, byte>? Drawn { get; set; }

    /// <summary>
    /// Draws a line with the straight line tool, dragged from <paramref name="start"/> to <paramref name="end"/>, in view
    /// units from the top left of the first page. The line runs across from the start when the drag is at least as wide
    /// as it is tall, and down from it otherwise (docs/editing.md#drawing-tools).
    /// </summary>
    /// <returns>Whether the program makes a line: not when it would be shorter than 10.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A point is above or left of the page.</exception>
    public bool DrawLine(Point start, Point end)
    {
        Check(start, end);
        // The first move of the drag picks the line's direction (0x4A42B7), and the line keeps the start's row or
        // column. It is the tool's thickness, 2, centred on that row or column (0x44803B).
        if (Math.Abs(end.X - start.X) < Math.Abs(end.Y - start.Y))
        {
            int top = Math.Min(start.Y, end.Y), bottom = Math.Max(start.Y, end.Y);
            return bottom - top >= 10 && AddShape(ShapeRecord.ShapeType.VerticalLine, start.X - 1, top, start.X + 1, bottom, 0) is not null;
        }

        int left = Math.Min(start.X, end.X), right = Math.Max(start.X, end.X);
        return right - left >= 10 && AddShape(ShapeRecord.ShapeType.HorizontalLine, left, start.Y - 1, right, start.Y + 1, 0) is not null;
    }

    /// <summary>
    /// Draws a line with the diagonal line tool, dragged from <paramref name="start"/> to <paramref name="end"/>, in view
    /// units from the top left of the first page. A line under 10 one way is made 10 that way, by moving its right or
    /// bottom end (docs/format/records/0x0083-shape.md#minimum-size).
    /// </summary>
    /// <returns>Whether the program makes a line: not when it would be under 10 both ways.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A point is above or left of the page.</exception>
    public bool DrawDiagonalLine(Point start, Point end)
    {
        Check(start, end);
        var (left, top, right, bottom) = Span(start, end);
        // The line runs from the bottom left to the top right when the drag started at the rectangle's top right or
        // bottom left corner, the bottom left first when the drag was flat (0x456293).
        bool rising = (start.X == left && start.Y == bottom) || (start.X != left && start.Y == top);
        if (right - left < 10)
        {
            if (bottom - top < 10)
                return false;
            right = left + 10;
        }
        else if (bottom - top < 10)
        {
            bottom = top + 10;
        }

        AddShape(ShapeRecord.ShapeType.FreeLine, left, top, right, bottom, rising ? (ushort)1 : (ushort)0);
        return true;
    }

    /// <summary>
    /// Draws a rectangle with the rectangle tool, dragged from one corner, <paramref name="start"/>, to the other,
    /// <paramref name="end"/>, in view units from the top left of the first page.
    /// </summary>
    /// <returns>Whether the program makes a rectangle: not when it would be under 10 either way.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A point is above or left of the page.</exception>
    public bool DrawRectangle(Point start, Point end)
    {
        Check(start, end);
        var (left, top, right, bottom) = Span(start, end);
        return right - left >= 10 && bottom - top >= 10 && AddShape(ShapeRecord.ShapeType.Rectangle, left, top, right, bottom, 0) is not null;
    }

    /// <summary>
    /// Makes a text box with the text tool, clicked at <paramref name="at"/>, in view units from the top left of the
    /// first page, with <paramref name="text"/> typed into it. A line break (<c>\r</c>, <c>\n</c> or <c>\r\n</c>)
    /// starts a new line. The save sizes the box to its text, from 4 left of the point and half a line above it, as
    /// the program does when the typing ends (docs/editing.md#drawing-tools).
    /// </summary>
    /// <returns>Whether the program makes a text box: not for empty text. The click deselects every box either way.</returns>
    /// <remarks>
    /// The program makes a text box only where the point is at least 72 inside the page's right and bottom margins
    /// and not left of or above the others; the save leaves out a box drawn elsewhere. A click on a box or a text box
    /// edits that instead, which <see cref="Box.SetText"/> does for a box.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The point is above or left of the page.</exception>
    public bool DrawText(Point at, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        Check(at, at);
        // The tool deselects the boxes when it's clicked (0x4A74B9), before the text control opens, so it does even
        // when nothing is typed.
        ChartEdit.DeselectBoxes(this);
        var previous = LastDrawn;
        if (text.Length == 0)
        {
            // Where the control opens, it deselects the drawing objects too; the save knows where that is.
            (DrawnText ??= []).Add(new DrawnTextBox(null, at, previous));
            return false;
        }

        text = text.Replace("\r\n", "\r").Replace('\n', '\r');
        var record = AddShape(ShapeRecord.ShapeType.Text, at.X, at.Y, at.X, at.Y, 0, text);
        (DrawnText ??= []).Add(new DrawnTextBox(record, at, previous));
        return true;
    }

    // A click of the text tool since the chart was read: the text box it made, if any text was typed, the point it was
    // clicked at and the object drawn before it. The save sizes the box, since that needs the chart's fonts, or takes
    // it out again (ProgramSave.SizeDrawnText).
    internal sealed record DrawnTextBox(ShapeRecord? Shape, Point At, OrganizationChartRecord? PreviousDrawn);

    internal List<DrawnTextBox>? DrawnText { get; set; }

    // The shape or connector drawn last since the chart was read, which the program holds selected
    // (ProgramSave.SelectLastDrawing).
    internal OrganizationChartRecord? LastDrawn { get; set; }

    // Whether a click on a box has deselected the drawing objects since the chart was read, and none was drawn after.
    internal bool DrawingsDeselected { get; set; }

    internal void DeselectDrawings() => (LastDrawn, DrawingsDeselected) = (null, true);

    /// <summary>
    /// Draws a connector with the connector tool, from a side of <paramref name="from"/> to a side of
    /// <paramref name="to"/>. Any sides may be joined, either way round (docs/format/records/0x0055-connector.md#drawing-one).
    /// </summary>
    /// <returns>Whether the program makes the connector: not from a box to itself, nor to or from a box that already
    /// has four.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A side isn't left, top, right or bottom.</exception>
    public bool DrawConnector(Box from, ConnectorRecord.Anchor fromSide, Box to, ConnectorRecord.Anchor toSide)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        if (fromSide is < ConnectorRecord.Anchor.Left or > ConnectorRecord.Anchor.Bottom)
            throw new ArgumentOutOfRangeException(nameof(fromSide), fromSide, "A connector runs from a box's left, top, right or bottom side.");
        if (toSide is < ConnectorRecord.Anchor.Left or > ConnectorRecord.Anchor.Bottom)
            throw new ArgumentOutOfRangeException(nameof(toSide), toSide, "A connector runs to a box's left, top, right or bottom side.");
        if (from.Chart != this || to.Chart != this)
            throw new ArgumentException("The box isn't in this chart.");

        // Pressing the button on the box deselects the drawing objects, whether or not the connector is made.
        DeselectDrawings();
        var (fromGroup, fromNumber) = ChartEdit.Address(from);
        var (toGroup, toNumber) = ChartEdit.Address(to);
        // A box keeps four connector slots, and the end can't be the box the connector starts from (0x447452).
        if (fromGroup == toGroup && fromNumber == toNumber)
            return false;
        int fromCount = 0, toCount = 0;
        foreach (var r in EnumerateRecords())
        {
            if (r is not ConnectorRecord c)
                continue;
            if (c.FromGroupId == fromGroup && c.FromBoxIndex == fromNumber || c.ToGroupId == fromGroup && c.ToBoxIndex == fromNumber)
                fromCount++;
            if (c.FromGroupId == toGroup && c.FromBoxIndex == toNumber || c.ToGroupId == toGroup && c.ToBoxIndex == toNumber)
                toCount++;
        }

        if (fromCount >= 4 || toCount >= 4)
            return false;

        var canvas = Canvas();
        var section = canvas.Records.OfType<OrganizationChartSubstream>().FirstOrDefault(static s => s.Id == OrganizationChartRecordId.ConnectorsSection);
        Edits ??= new EditLog(this);
        var connector = (ConnectorRecord)OrganizationChartRecord.Create(OrganizationChartRecordId.Connector, new byte[26]);
        ChartEdit.LogConnector(this, from, fromSide, to, toSide, connector);
        if (section is null)
        {
            section = new OrganizationChartSubstream(OrganizationChartRecordId.ConnectorsSection);
            int shapes = canvas.Records.FindIndex(static r => r.Id == OrganizationChartRecordId.ShapesSection);
            canvas.Records.Insert(shapes >= 0 ? shapes : canvas.Records.Count, section);
        }

        // Each segment 18 from its edge; a dotted line 2 thick, black or the palette's third entry (0x44803B, 0x44E20C).
        var payload = new byte[26];
        BinaryPrimitives.WriteUInt16LittleEndian(payload, 26);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(2), (ushort)fromNumber);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(4), (ushort)fromGroup);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(6), (ushort)fromSide);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(8), (ushort)toNumber);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(10), (ushort)toGroup);
        BinaryPrimitives.WriteUInt16LittleEndian(payload.AsSpan(12), (ushort)toSide);
        for (int k = 0; k < 3; k++)
            BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(14 + 4 * k), 18);
        payload.CopyTo(connector.Payload.Span);
        var record = connector;
        Color? colour = canvas.Records.OfType<ColorPaletteRecord>().FirstOrDefault() is { } palette ? PaletteColour(palette, 2) : null;
        var line = (LineRecord)OrganizationChartRecord.Create(OrganizationChartRecordId.Line,
            [14, 0, (byte)LineStyle.Dotted, 0, 2, 0, 0, 0, .. Rbg(colour ?? Color.Black), 0, 0, 0]);

        int at = section.Records.Count;
        while (at > 0 && section.Records[at - 1].Id is OrganizationChartRecordId.Arrow or OrganizationChartRecordId.Selected)
            at--;
        section.Records.Insert(at, record);
        section.Records.Insert(at + 1, line);
        (DrawnLines ??= [])[line] = colour is null ? (byte)9 : (byte)0;
        (LastDrawn, DrawingsDeselected) = (record, false);
        return true;
    }

    // The lines of connectors drawn since the chart was read, with the high byte of their colour (as Drawn).
    internal Dictionary<LineRecord, byte>? DrawnLines { get; set; }

    private OrganizationChartSubstream Canvas() =>
        EnumerateRecords().OfType<OrganizationChartSubstream>().FirstOrDefault(static s => s.Id == OrganizationChartRecordId.CanvasSection)
            ?? throw new InvalidDataException("The chart has no canvas section.");

    private static Color? PaletteColour(ColorPaletteRecord palette, int index) =>
        index < palette.Count && !palette.IsStandardColor(index) ? palette.GetColor(index) : null;

    private static byte[] Rbg(Color colour) => [colour.R, colour.B, colour.G];

    private static void Check(Point start, Point end)
    {
        if (start.X < 0 || start.Y < 0)
            throw new ArgumentOutOfRangeException(nameof(start), start, "The point is outside the page.");
        if (end.X < 0 || end.Y < 0)
            throw new ArgumentOutOfRangeException(nameof(end), end, "The point is outside the page.");
    }

    private static (int Left, int Top, int Right, int Bottom) Span(Point a, Point b) =>
        (Math.Min(a.X, b.X), Math.Min(a.Y, b.Y), Math.Max(a.X, b.X), Math.Max(a.Y, b.Y));

    // Adds a shape after the others, selected, as 0x44803B makes it: a line 2 thick, solid and black; a rectangle with
    // a single black border, no shadow and the default fill; a text box like the rectangle but with no border, its
    // text not wrapped and aligned left. When the chart has a palette whose entry 2 isn't a default colour, a line is
    // that colour, a rectangle is filled with it, a rectangle's or text box's border is entry 6 and a text box's text
    // entry 0 (docs/format/records/0x0090-color-palette.md#drawing-shapes).
    private ShapeRecord AddShape(ShapeRecord.ShapeType type, int left, int top, int right, int bottom, ushort flag, string? text = null)
    {
        var canvas = Canvas();
        var section = canvas.Records.OfType<OrganizationChartSubstream>().FirstOrDefault(static s => s.Id == OrganizationChartRecordId.ShapesSection);
        Edits ??= new EditLog(this);
        if (section is null)
        {
            section = new OrganizationChartSubstream(OrganizationChartRecordId.ShapesSection);
            canvas.Records.Add(section);
        }

        Color? fill = null, border = null, ink = null;
        bool boxed = type is ShapeRecord.ShapeType.Rectangle or ShapeRecord.ShapeType.Text;
        if (canvas.Records.OfType<ColorPaletteRecord>().FirstOrDefault() is { } palette && PaletteColour(palette, 2) is { } first)
        {
            fill = type == ShapeRecord.ShapeType.Text ? null : first;
            border = boxed ? PaletteColour(palette, 6) : first;
            ink = PaletteColour(palette, 0);
        }

        var shape = new byte[22];
        BinaryPrimitives.WriteUInt16LittleEndian(shape, 22);
        BinaryPrimitives.WriteUInt16LittleEndian(shape.AsSpan(2), (ushort)type);
        BinaryPrimitives.WriteInt32LittleEndian(shape.AsSpan(4), top);
        BinaryPrimitives.WriteInt32LittleEndian(shape.AsSpan(8), left);
        BinaryPrimitives.WriteInt32LittleEndian(shape.AsSpan(12), right);
        BinaryPrimitives.WriteInt32LittleEndian(shape.AsSpan(16), bottom);
        BinaryPrimitives.WriteUInt16LittleEndian(shape.AsSpan(20), flag);
        var record = (ShapeRecord)OrganizationChartRecord.Create(OrganizationChartRecordId.Shape, shape);

        section.Records.RemoveAll(static r => r.Id == OrganizationChartRecordId.Selected);
        section.Records.Add(record);
        if (boxed)
        {
            byte style = type == ShapeRecord.ShapeType.Rectangle ? (byte)1 : (byte)0;
            section.Records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Border,
                [16, 0, style, 0, 0, 0, 0, 0, 1, 0, .. Rbg(border ?? Color.Black), 0, 0, 0]));
            section.Records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Shadow,
                [16, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0]));
            section.Records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.ShapeColor, fill is { } colour
                ? [10, 0, 0, 0, .. Rbg(colour), 0, 0, 0]
                : [10, 0, 0, 0, 0xFF, 0xFF, 0xFF, 1, 0xFF, 0]));
            if (text is not null)
            {
                var value = (TextRecord)OrganizationChartRecord.Create(OrganizationChartRecordId.Text, [0]);
                value.Value = text;
                section.Records.Add(value);
                var styles = new OrganizationChartSubstream(OrganizationChartRecordId.TextStyleSection);
                styles.Records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.TextStyle, [6, 0, 0, 0, 0, 0, 0, 0]));
                styles.Records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.TextStyle, [7, 0, 0, 0, 0, 0, 0, 0]));
                if (ink is { } colour2)
                    styles.Records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.TextStyle, [3, 0, colour2.R, colour2.G, colour2.B, 0, 0, 0]));
                section.Records.Add(styles);
            }
        }
        else
        {
            section.Records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Line,
                [14, 0, 1, 0, 2, 0, 0, 0, .. Rbg(border ?? Color.Black), 0, 0, 0]));
        }

        // The new shape is selected, and the others not (0x447B7D); the open selects the last, which it is.
        int count = 0;
        foreach (var r in EnumerateRecords())
        {
            if (r.Id is OrganizationChartRecordId.Shape or OrganizationChartRecordId.Connector)
                count++;
        }

        section.Records.Add(OrganizationChartRecord.Create(OrganizationChartRecordId.Selected, [(byte)(count - 1), (byte)((count - 1) >> 8)]));
        (Drawn ??= [])[record] = border is null ? (byte)9 : (byte)0;
        (LastDrawn, DrawingsDeselected) = (record, false);
        return record;
    }
}
