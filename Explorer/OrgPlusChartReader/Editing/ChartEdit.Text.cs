using System.Drawing;
using System.Text;
using OrgPlusChartReader.Rendering;
using OrgPlusChartReader.Rendering.Layout;
using static OrgPlusChartReader.TextStyleRecord;

namespace OrgPlusChartReader;

// The Text menu's commands on one box (docs/editing.md#text). Each sets an attribute of every field of the box through
// _PGTextAtt (0x402D49): the alignment of each field, or the font, size, style or colour of each run of it. The save
// writes a field's own properties, then for each run the properties that differ from the run before it, the first
// run's from the canvas defaults.
internal sealed partial class ChartEdit
{
    // Text > Left, Right and Center (0x4F644B): every field's alignment.
    public static Action<ChartEdit, Group, int> Alignment(TextAlignment alignment) => (edit, group, index) =>
        edit.ChangeText(group, index, (uint)alignment, null);

    // Text > Color (0x4F4D45): every run's colour.
    public static Action<ChartEdit, Group, int> TextColour(Color colour)
    {
        uint value = (uint)(colour.R | colour.G << 8 | colour.B << 16);
        return (edit, group, index) => edit.ChangeText(group, index, null, (ref TextStyles.Run run) => run.Colour = value);
    }

    // Text > Font (0x4F4910): the face, the size in points, and bold and italic. The dialog's face is looked up among
    // the installed fonts by name and character set, then by name (0x4DF081), and the document's face map gives it an
    // index (0x4DE0D1). A part left null is one the user didn't pick, which each run keeps: the program opens the
    // dialog with no selection in a box whose part differs between runs, and changes only what the user picked there.
    public static Action<ChartEdit, Group, int> Font(string? face, int? points, TextStyleRecord.FontStyleFlags? style)
    {
        if (points is { } size)
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(size, 4, nameof(points));
            ArgumentOutOfRangeException.ThrowIfGreaterThan(size, 144, nameof(points));
        }

        int installed = -1;
        if (face is not null)
        {
            var name = CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetBytes(face);
            installed = GroupReader.InstalledFont(name, 0);
            if (installed < 0)
                installed = GroupReader.InstalledFont(name, -1);
            if (installed < 0)
                throw new ArgumentException($"No installed font is called {face}.", nameof(face));
        }

        // The dialog's style is bold and italic; underline isn't in it.
        uint? bits = style is { } chosen ? (uint)chosen & 3u : null;
        return (edit, group, index) =>
        {
            uint? font = face is null ? null : (uint)edit.DocumentFont(installed);
            edit.ChangeText(group, index, null, (ref TextStyles.Run run) =>
            {
                if (font is { } f)
                    run.Face = f;
                if (points is { } p)
                    run.Size = (uint)p;
                if (bits is { } b)
                    run.Style = run.Style & ~3u | b;
            });
        };
    }

    // The document's index for an installed font (0x4DE0D1): the index the face map gives it, else the first index
    // that matched no installed font, else a new index after the last. The font table gets the face's name and its
    // character set there.
    private int DocumentFont(int installed)
    {
        if (Find(Chart.Records, OrganizationChartRecordId.FontSection) is not { } table)
            throw new InvalidDataException("The chart has no font table.");
        var faces = GroupReader.FaceMap(table.Records);
        int at = Array.IndexOf(faces, installed);
        if (at >= 0)
            return at;
        at = Array.IndexOf(faces, -1);
        if (at < 0)
            at = faces.Length;
        table.Records.RemoveAll(r => r is FontIndexRecord i && i.Index == at || r is FontNameRecord n && n.Index == at);
        var family = FontCatalog.InstalledFamilyNames[installed];
        var set = new byte[4];
        set[0] = (byte)at;
        set[1] = (byte)(at >> 8);
        set[2] = (byte)FontCatalog.CharacterSet(installed);
        var record = new byte[2 + family.Length + 1];
        record[0] = (byte)at;
        record[1] = (byte)(at >> 8);
        family.CopyTo(record.AsSpan(2));
        int after = table.Records.FindLastIndex(r => r is FontNameRecord n && n.Index < at) + 1;
        table.Records.Insert(after, OrganizationChartRecord.Create(OrganizationChartRecordId.FontIndex, set));
        table.Records.Insert(after + 1, OrganizationChartRecord.Create(OrganizationChartRecordId.FontName, record));
        return at;
    }

    private static OrganizationChartSubstream? Find(List<OrganizationChartRecord> records, OrganizationChartRecordId id)
    {
        foreach (var record in records)
        {
            if (record is OrganizationChartSubstream section)
            {
                if (section.Id == id)
                    return section;
                if (Find(section.Records, id) is { } found)
                    return found;
            }
        }

        return null;
    }

    private delegate void RunChange(ref TextStyles.Run run);

    // _PGTextAtt on one box: each field's alignment, or each run of it, changed. The section is written against the
    // canvas defaults as the file has them; the save writes every text again against its own.
    private void ChangeText(Group group, int index, uint? alignment, RunChange? change)
    {
        // The Text menu doesn't reach a box that stands beside silent positions that may stand anywhere, a group the
        // program itself never makes with boxes in it (docs/editing.md#group-styles).
        if ((group.Flags & GroupFlags.SilentAnywhere) != 0)
            return;
        if (BoxOf(group.Entries[index]) is not { } box || box.Texts() is not { } texts)
            return;
        var canvas = Find(Chart.Records, OrganizationChartRecordId.CanvasSection);
        var faces = Find(Chart.Records, OrganizationChartRecordId.FontSection) is { } table ? GroupReader.FaceMap(table.Records) : [];
        int viewUnits = canvas?.Records.OfType<ViewUnitsRecord>().FirstOrDefault() is { } units ? units.BaseUnits * units.Scale / 100 : 144;
        var defaults = TextStyles.CanvasDefaults(canvas, faces, viewUnits);
        foreach (var record in texts.Records)
        {
            if (record is not OrganizationChartSubstream { Id: OrganizationChartRecordId.TextStyleSection } section)
                continue;
            var styles = TextStyles.Read(section.Records, defaults, faces, viewUnits);
            if (alignment is { } a)
                styles.Alignment = a;
            if (change is not null)
            {
                for (int r = 0; r < styles.Runs.Count; r++)
                {
                    var (at, run) = styles.Runs[r];
                    change(ref run);
                    styles.Runs[r] = (at, run);
                }
            }

            styles.Write(section.Records, defaults);
        }
    }
}
