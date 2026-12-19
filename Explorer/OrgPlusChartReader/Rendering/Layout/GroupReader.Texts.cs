using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace OrgPlusChartReader.Rendering.Layout;

public static partial class GroupReader
{
    /// <summary>What a new text starts from (docs/rendering/groups.md#reading-the-texts): the program's own defaults
    /// when the open starts (<c>0x46EE16</c>), then the canvas's text style (<c>0x48DBF4</c>). The program keeps
    /// them at <c>0x53163C</c> to <c>0x531660</c> and the shadow at <c>0x52DDC0</c>.</summary>
    private struct TextDefaults
    {
        public bool Wraps, Labelled;
        public int NameFormat, Alignment, Face, Size, Style, Colour;
        public int ShadowKind, ShadowColour, ShadowHighlight, ShadowAcross, ShadowDown;

        public static TextDefaults Program => new()
        {
            Wraps = true, Alignment = 6, Size = 12, Colour = WindowText, ShadowColour = WindowText,
            ShadowHighlight = Window,
        };
    }

    /// <summary>The program's window and window-text colours (<c>0x5334A4</c>, <c>0x5333DC</c>).</summary>
    private const int Window = 0xFFFFFF, WindowText = 0;

    /// <summary>The field kinds the open starts from (<c>0x48BAB5</c>), before the field definitions set them.</summary>
    private const int UnsetField = 5;

    private sealed partial class Reader : IDisposable
    {
        // The program's buffer for building a text object (0x53187C): a header of 0x50 bytes, 0x30 bytes a line,
        // 0x50 a run, then the characters and a picture's data. It is cleared when the open starts and kept from one
        // text to the next, so what one text leaves past its end can be stored with the next.
        private const int ScratchSize = 0x7200, TextLimit = 29000, Fields = 30;
        /// <summary>The program's text buffer, rented for the read and zeroed as a new one is.</summary>
        private readonly byte[] _scratch = Rent();

        private static byte[] Rent()
        {
            var scratch = ArrayPool<byte>.Shared.Rent(ScratchSize);
            Array.Clear(scratch, 0, ScratchSize);
            return scratch;
        }

        /// <summary>The collection a box's texts are read into, in a rented block with room for the 30,000 bytes a
        /// collection may take; the box keeps a copy of it.</summary>
        private readonly TextCollection _building = new(ArrayPool<byte>.Shared.Rent(BuildingSize));

        private const int BuildingSize = 30000;

        public void Dispose()
        {
            ArrayPool<byte>.Shared.Return(_scratch);
            ArrayPool<byte>.Shared.Return(_building.Raw);
        }

        // 0x52DC24: each field's kind, by index.
        private readonly int[] _fieldKinds = CreateFieldKinds();
        private TextDefaults _defaults = TextDefaults.Program;

        // 0x531884: whether the texts are in the OEM code page (0x0020 offset 14).
        private bool _oem;

        /// <summary>The document's face map (its <c>+0xB6</c>): each font index's place in the program's list of
        /// installed fonts, or -1 for an index the file doesn't give.</summary>
        public int[] Faces = [];

        // The next id the store gives in each class of picture object (0x475DF5).
        private readonly Dictionary<int, int> _nextIds = [];

        public DateTime Today = DateTime.Now;

        /// <summary>Whether a field definition is an amount (<c>0x531870</c>), which the 1995 build reads as text.</summary>
        public bool HasAmounts;

        /// <summary>Whether a field's text is a print time code (<c>0x5318A0</c>).</summary>
        public bool TimeCoded;

        /// <summary>The document's fields and the title's parts: new, or the layout before's, emptied.</summary>
        public readonly TextCollection FieldTexts, TitleTexts;

        /// <summary>The pictures in boxes' fields, by class and first store id.</summary>
        public Dictionary<(int Class, int Id), ChartPicture>? Pictures;
        public readonly List<TextCollection> BoxTexts = [];

        private const int MaxTexts = 31;

        private static int[] CreateFieldKinds()
        {
            var kinds = new int[Fields];
            Array.Fill(kinds, UnsetField);
            return kinds;
        }

        private int I(int at) => BinaryPrimitives.ReadInt32LittleEndian(_scratch.AsSpan(at));

        private void W(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(_scratch.AsSpan(at), value);

        // 0x4E43FC: sets or clears a flag of the low 16 bits.
        private void Flag(int at, int flag, bool on)
        {
            int value = I(at);
            if (!on)
            {
                if ((value & flag) != 0)
                    W(at, value ^ (flag & 0xFFFF));
            }
            else
            {
                W(at, value | (flag & 0xFFFF));
            }
        }

        private int Lines => I(0x14);
        private int Runs => I(0x10);
        private int Length => I(0x18);
        private int TextAt => 0x50 + Lines * 0x30 + Runs * 0x50;
        private int LastRun => 0x50 + Lines * 0x30 + (Runs - 1) * 0x50;
        private int DataAt => I(8) + 0x50;

        /// <summary>Starts a text from the defaults (<c>0x48EC20</c>): one line and one run, no characters.</summary>
        private void Reset()
        {
            W(0, 0);
            W(4, 0);
            W(0xC, 0xD0);
            W(8, 0x80);
            W(0x18, 0);
            W(0x10, 1);
            W(0x14, 1);
            W(0x4C, _defaults.NameFormat);
            W(0x1C, _defaults.Alignment);
            W(0x20, 0);
            W(0x3C, -1);
            _scratch.AsSpan(0x2C, 16).Clear();
            W(0x44, 0);
            W(0x48, 0);
            Flag(0x20, (int)TextFlags.Wraps, _defaults.Wraps);
            Flag(0x20, (int)TextFlags.Named, _defaults.NameFormat != 0);
            Flag(0x20, (int)TextFlags.Labelled, _defaults.Labelled);
            int run = 0x50 + Lines * 0x30;
            W(run + 0x2C, 0);
            W(run + 0x30, 0);
            W(run + 0x34, 0);
            W(run, _defaults.Face);
            W(run + 4, _defaults.Size);
            W(run + 0x3C, _defaults.ShadowKind);
            W(run + 0x40, _defaults.ShadowColour);
            W(run + 0x44, _defaults.ShadowHighlight);
            W(run + 0x48, _defaults.ShadowAcross);
            W(run + 0x4C, _defaults.ShadowDown);
            W(run + 8, _defaults.Style);
            W(run + 0xC, _defaults.Colour);
            W(run + 0x28, 0);
        }

        /// <summary>Ends the last run at the text's end.</summary>
        private void EndRun() => W(LastRun + 0x30, Length - I(LastRun + 0x2C));

        /// <summary>Stores the text built into a collection of texts (<c>0x4D9D6A</c>), its size first made at least
        /// its parts' (<c>0x4D966B</c>), rounded up to even.</summary>
        private void Store(TextCollection texts, int index)
        {
            int parts = Lines * 0x30 + Runs * 0x50 + I(4) + Length + 0x50;
            if ((parts & 1) != 0)
                parts++;
            if (I(0xC) < parts)
                W(0xC, parts);
            int size = I(0xC);
            if (texts.SizeWith(index, size) > 30000)
                throw new InvalidDataException("A box's texts take more than 30,000 bytes.");
            texts.Store(index, _scratch.AsSpan(0, size));
        }

        /// <summary>Copies a text record's characters into the text (<c>0x0060</c>): all but the last byte, at most
        /// 29,000 with the text's lines and runs, turned from the OEM code page when the chart is in it.</summary>
        private void ReadText(ReadOnlySpan<byte> payload)
        {
            int length = payload.Length < 0x7149 ? payload.Length - 1 : TextLimit;
            int parts = Lines * 0x30 + Runs * 0x50 + 0x50;
            if (TextLimit < length + parts)
                length = TextLimit - parts;
            if (length < 0)
                length = 0;
            W(0x18, length);
            var text = payload[..Math.Min(length, payload.Length)];
            if (_oem && length != 0)
                text = Oem(payload, length);
            text.CopyTo(_scratch.AsSpan(TextAt));
        }

        /// <summary>The program's <c>OemToCharA</c> over a record's text cut at <paramref name="length"/>: the
        /// characters up to the first zero turned from code page 437 to Windows-1252, the rest left as they were.</summary>
        private static Span<byte> Oem(ReadOnlySpan<byte> payload, int length)
        {
            var copy = new byte[Math.Max(length + 1, payload.Length)];
            payload.CopyTo(copy);
            copy[length] = 0;
            int end = Array.IndexOf(copy, (byte)0);
            var converted = Ansi.GetBytes(Oem437.GetString(copy, 0, end));
            converted.AsSpan(0, Math.Min(end, converted.Length)).CopyTo(copy);
            return copy.AsSpan(0, length);
        }

        private static readonly Encoding Oem437 = CodePagesEncodingProvider.Instance.GetEncoding(437)!;
        private static readonly Encoding Ansi = CodePagesEncodingProvider.Instance.GetEncoding(1252)!;

        /// <summary>Reads a text style section (<c>0x4010</c>, <c>0x48FE71</c>) into the text: a run's property at a
        /// character after the last run's start starts a new run there; the text's own properties apply to it all.</summary>
        private void ReadStyles(IReadOnlyList<OrganizationChartRecord> records)
        {
            foreach (var record in Flatten(records, OrganizationChartRecordId.TextStyleSection, _flatStyles))
            {
                if (record.Id != OrganizationChartRecordId.TextStyle)
                    continue;
                var p = record.Payload.Span;
                int kind = U16(p, 0), value = I32(p, 2), at = U16(p, 6);
                switch (kind)
                {
                    case 1: SetRun(at, 8, value); break;
                    case 2: SetRun(at, 0, Font(value)); break;
                    case 3: SetRun(at, 0xC, value & 0xFFFFFF); break;
                    case 4 when (value & 0xFF) == '%': AppendDate((value >> 8) & 0xFF); break;
                    case 5: Flag(0x20, (int)TextFlags.Labelled, value != 0); break;
                    case 6: Flag(0x20, (int)TextFlags.Wraps, value != 0); break;
                    case 7: W(0x1C, value == 1 ? 6 : value == 2 ? 2 : 0); break;
                    case 8:
                        Flag(0x20, (int)TextFlags.Named, value != 0);
                        W(0x4C, value);
                        break;
                    case 9: SetRun(at, 4, value); break;
                    case 10: SetRun(at, 0x40, value & 0xFFFFFF); break;
                    case 11: SetRun(at, 0x44, value & 0xFFFFFF); break;
                    case 12: SetRun(at, 0x4C, (short)value * 0x90 / Canvas.ViewUnits); break;
                    case 13: SetRun(at, 0x48, (short)value * 0x90 / Canvas.ViewUnits); break;
                    case 14: SetRun(at, 0x3C, ShadowKind(value)); break;
                    case 0x14 or 0x15 or 0x16:
                        W(0, kind + 0x751C);
                        W(0x4C, value);
                        break;
                }
            }

            EndRun();
        }

        /// <summary>Sets a run property at a character: on the last run when it starts there, or on a new run
        /// copied from it, the last run ending there. A character before the last run's start is ignored.</summary>
        private void SetRun(int at, int offset, int value)
        {
            if (at >= 0x7149)
                return;
            int last = LastRun, start = I(last + 0x2C);
            if (start == at)
            {
                W(last + offset, value);
            }
            else if (start < at)
            {
                W(last + 0x30, at - start);
                Span<byte> run = stackalloc byte[0x50];
                _scratch.AsSpan(last, 0x50).CopyTo(run);
                BinaryPrimitives.WriteInt32LittleEndian(run[0x2C..], at);
                BinaryPrimitives.WriteInt32LittleEndian(run[0x30..], 0);
                BinaryPrimitives.WriteInt32LittleEndian(run[offset..], value);
                AppendRun(run);
            }
        }

        /// <summary>Adds a run after the last (<c>0x48FCFE</c>), moving the characters along, unless the text would
        /// pass 29,000 bytes.</summary>
        private void AppendRun(ReadOnlySpan<byte> run)
        {
            if ((uint)((Runs * 5 + 5) * 0x10 + Lines * 0x30 + Length + 0x79) >= 0x7149)
                return;
            int at = TextAt;
            if (Length != 0)
                _scratch.AsSpan(at, Length).CopyTo(_scratch.AsSpan(at + 0x50));
            run.CopyTo(_scratch.AsSpan(at));
            W(0x10, Runs + 1);
        }

        /// <summary>A date code's date, today's, added to the end of the text in the format its second byte picks
        /// (<c>0x48FE71</c>'s case 4, the C runtime's <c>strftime</c>).</summary>
        private void AppendDate(int format)
        {
            var c = CultureInfo.InvariantCulture;
            string date = format switch
            {
                '1' => Today.ToString("MMMM dd, yyyy", c),
                '2' => Today.ToString("dd MMMM yyyy", c),
                '4' => Today.ToString("dd/MM/yy", c),
                '5' => Today.ToString("MM-dd-yy", c),
                _ => Today.ToString("dd-MM-yy", c),
            };
            int n = Encoding.ASCII.GetBytes(date, _scratch.AsSpan(TextAt + Length));
            W(0x18, Length + n);
            W(0x78, I(0x78) + n);
            W(0x7C, I(0x7C) + n);
            W(LastRun + 0x30, I(LastRun + 0x30) + n);
        }

        /// <summary>A text style's font (<c>0x48FDB8</c>): the index when the document has a font there, else the
        /// first font it has, else the index (0 when out of range).</summary>
        private int Font(int index)
        {
            bool found;
            if (index < 0 || index >= Faces.Length)
            {
                found = false;
                index = 0;
            }
            else
            {
                found = Faces[index] >= 0;
            }

            if (!found)
            {
                for (int i = 0; i < Faces.Length; i++)
                {
                    if (Faces[i] >= 0)
                    {
                        index = i;
                        break;
                    }
                }
            }

            return index;
        }

        /// <summary>A text shadow's kind (<c>0x4978E0</c>): 0, 1 and 2 as they are, 7 and 8 as 3 and 4, any other 1.</summary>
        private static int ShadowKind(int value) => value switch
        {
            0 => 0,
            2 => 2,
            7 => 3,
            8 => 4,
            _ => 1,
        };

        /// <summary>
        /// Reads the font table (<c>0x400B</c>, <c>0x494F52</c>) into the face map: each face looked up among the
        /// installed fonts by name and the character set of the <c>0x009C</c> before it when that gives the same
        /// index, then by name alone, then through the program's aliases (<see cref="LookUpAlias"/>). An index the
        /// table doesn't give is -1 (docs/rendering/text.md#faces).
        /// </summary>
        private void ReadFonts(IReadOnlyList<OrganizationChartRecord> records) => Faces = FaceMap(records);

        internal static int[] FaceMap(IReadOnlyList<OrganizationChartRecord> records)
        {
            int count = 0;
            foreach (var record in records.AsSpan())
            {
                if (record is FontNameRecord name)
                    count = Math.Max(count, name.Index + 1);
            }

            var faces = new int[count];
            Array.Fill(faces, -1);
            FontIndexRecord? info = null;
            foreach (var record in records.AsSpan())
            {
                if (record is FontIndexRecord index)
                {
                    info = index;
                    continue;
                }

                if (record is not FontNameRecord font)
                    continue;
                var face = FaceName(record.Payload.Span);
                int at = info is { } i && i.Index == font.Index ? LookUp(face, (byte)i.CharacterSet) : -1;
                if (at < 0)
                    at = LookUp(face, -1);
                if (at < 0)
                    at = LookUpAlias(face, out _);
                faces[font.Index] = at;
            }

            return faces;
        }

        /// <summary>A font record's face name: its bytes from offset 2 up to the first NUL, as the program reads
        /// it as a C string.</summary>
        private static ReadOnlySpan<byte> FaceName(ReadOnlySpan<byte> payload)
        {
            var name = payload.Length > 2 ? payload[2..] : default;
            int nul = name.IndexOf((byte)0);
            return nul < 0 ? name : name[..nul];
        }

        /// <summary>The first installed font with a face name, and a character set unless it is -1 (<c>0x4DDF8C</c>,
        /// <c>0x4DE01E</c>), compared as <c>lstrcmpiA</c> does; or -1.</summary>
        internal static int LookUp(ReadOnlySpan<byte> face, int characterSet)
        {
            var families = FontCatalog.InstalledFamilyNames;
            for (int i = 0; i < families.Length; i++)
            {
                if (WindowsCollation.Compare(face, families[i], ignoreCase: true) == 0
                    && (characterSet < 0 || FontCatalog.CharacterSet(i) == characterSet))
                    return i;
            }

            return -1;
        }

        // The program's aliases for faces of other systems (0x494AA0): a name, the font it stands for, and the
        // family and character set wanted when neither is installed.
        private static readonly (byte[] Name, byte[]? Font, byte Family, byte CharacterSet)[] s_aliases =
        [
            ("geneva"u8.ToArray(), null, 0x20, 0), ("san francisco"u8.ToArray(), null, 0x20, 0),
            ("toronto"u8.ToArray(), null, 0x20, 0), ("los angeles"u8.ToArray(), null, 0x20, 0),
            ("mobile"u8.ToArray(), null, 0x50, 2), ("cairo"u8.ToArray(), null, 0x50, 2),
            ("monaco"u8.ToArray(), null, 0x30, 0), ("Avant Garde"u8.ToArray(), "Century Gothic"u8.ToArray(), 0x20, 0),
            ("Times"u8.ToArray(), "Times New Roman"u8.ToArray(), 0x10, 0),
            ("Helvetica"u8.ToArray(), "Arial"u8.ToArray(), 0x20, 0), ("Courier"u8.ToArray(), null, 0x30, 0),
            ("Symbol"u8.ToArray(), null, 0x50, 2), ("Palatino"u8.ToArray(), "Book Antigua"u8.ToArray(), 0x10, 0),
            ("Bookman"u8.ToArray(), "Bookman Old Style"u8.ToArray(), 0x10, 0),
            ("New Century Schlbk"u8.ToArray(), "Century Schoolbook"u8.ToArray(), 0x10, 0),
            ("N Helvetica Narrow"u8.ToArray(), "Arial Narrow"u8.ToArray(), 0x20, 0),
            ("Zapf Dingbats"u8.ToArray(), "Monotype Sorts"u8.ToArray(), 0x50, 2),
            ("Zapf Chancery"u8.ToArray(), "Monotype Corsiva"u8.ToArray(), 0x10, 0),
            ("Fences"u8.ToArray(), null, 0x50, 2), ("MT Extra"u8.ToArray(), null, 0x50, 2),
        ];

        /// <summary>
        /// Looks up a face that isn't installed (<c>0x494AA0</c>): through the program's aliases, a name of another
        /// system becomes the font it stands for, which is looked up by name; failing that, the last installed font
        /// of the alias's character set (2 for a symbol font, else 0). The program wants that font's family too,
        /// but tests it against bits no family sets, so the last font of the character set is always taken. The
        /// program copies a new name over the record, which <paramref name="renamed"/> gives, or null.
        /// </summary>
        private static int LookUpAlias(ReadOnlySpan<byte> face, out byte[]? renamed)
        {
            renamed = null;
            byte characterSet = 0;
            foreach (var (name, font, _, set) in s_aliases)
            {
                if (WindowsCollation.Compare(face, name, ignoreCase: true) != 0)
                    continue;
                characterSet = set;
                renamed = font;
                break;
            }

            int at = LookUp(renamed ?? face, -1);
            for (int i = 0; at < 0 && i < FontCatalog.InstalledFamilyNames.Length; i++)
            {
                if (FontCatalog.CharacterSet(i) == characterSet)
                {
                    at = i;
                    for (int j = i + 1; j < FontCatalog.InstalledFamilyNames.Length; j++)
                    {
                        if (FontCatalog.CharacterSet(j) == characterSet)
                            at = j;
                    }
                }
            }

            // With no font of the character set, the program looks up a default face set at run time (0x52D810);
            // every set the aliases want is installed.
            return at >= 0 ? at : throw new InvalidOperationException("No installed font has the character set.");
        }

        /// <summary>The document's compiled templates (<c>0x49424E</c>), by class and id: each template, and its copy
        /// without picture fields when it places one.</summary>
        public readonly Dictionary<(int Class, int Id), TemplateLayout> Templates = [];

        /// <summary>What the program's record buffer held after each template record: the record, then what longer
        /// records before it left (docs/format/reading.md).</summary>
        public Dictionary<OrganizationChartRecord, byte[]> RecordBuffers = new(ReferenceEqualityComparer.Instance);

        /// <summary>Replays the program's record buffer over the file, keeping what it holds at each template record.
        /// The readers that turn a text from the OEM code page in place aren't followed.</summary>
        public void FollowRecordBuffer(IReadOnlyList<OrganizationChartRecord> records)
        {
            byte[] buffer = [];
            Follow(records);

            void Follow(IReadOnlyList<OrganizationChartRecord> items)
            {
                foreach (var record in items.AsSpan())
                {
                    if (record is OrganizationChartSubstream section)
                    {
                        Follow(section.Records);
                        continue;
                    }

                    var payload = record.Payload.Span;
                    if (payload.Length > buffer.Length)
                        Array.Resize(ref buffer, payload.Length);
                    payload.CopyTo(buffer);
                    // A face looked up through an alias has the alias's font copied over its name, NUL and all.
                    if (record is FontNameRecord && LookUp(FaceName(payload), -1) < 0 && Renamed(payload) is { } font)
                    {
                        if (2 + font.Length + 1 > buffer.Length)
                            Array.Resize(ref buffer, 2 + font.Length + 1);
                        font.CopyTo(buffer, 2);
                        buffer[2 + font.Length] = 0;
                    }
                    if (record is BoxTemplateRecord)
                        RecordBuffers[record] = (byte[])buffer.Clone();
                }
            }
        }

        /// <summary>The font an alias copies over a font record's name, or null. A lookup by name and character set
        /// finds only what one by name finds, so only the name decides it.</summary>
        private static byte[]? Renamed(ReadOnlySpan<byte> payload)
        {
            LookUpAlias(FaceName(payload), out var renamed);
            return renamed;
        }

        /// <summary>Compiles the canvas's templates (<c>0x400A</c>) with the field definitions read before them.</summary>
        private void ReadTemplates(IReadOnlyList<OrganizationChartRecord> records)
        {
            var definitions = FieldTexts.Bytes;
            foreach (var record in records.AsSpan())
            {
                if (record is not BoxTemplateRecord template)
                    continue;
                var buffer = RecordBuffers.GetValueOrDefault(record) ?? record.Payload.Span;
                var compiled = TemplateLayout.Compile(buffer, record.RecordSize, definitions, out var withoutPictures);
                Templates[(TemplateLayout.Class, template.TemplateId)] = compiled;
                if (withoutPictures is not null)
                    Templates[(TemplateLayout.PictureClass, template.TemplateId)] = withoutPictures;
            }
        }

        /// <summary>The canvas's text style (<c>0x48DBF4</c>): read as a text, its first run and its own properties
        /// become the defaults every later text starts from.</summary>
        private void ReadTextDefaults(IReadOnlyList<OrganizationChartRecord> records)
        {
            Reset();
            ReadStyles(records);
            int flags = I(0x20);
            _defaults.Wraps = (flags & (int)TextFlags.Wraps) != 0;
            _defaults.NameFormat = (flags & (int)TextFlags.Named) != 0 ? I(0x4C) : 0;
            _defaults.Alignment = I(0x1C);
            _defaults.Labelled = (flags & (int)TextFlags.Labelled) != 0;
            int run = 0x50 + Lines * 0x30;
            _defaults.Face = I(run);
            _defaults.Size = I(run + 4);
            _defaults.ShadowKind = I(run + 0x3C);
            _defaults.ShadowColour = I(run + 0x40);
            _defaults.ShadowHighlight = I(run + 0x44);
            _defaults.ShadowAcross = I(run + 0x48);
            _defaults.ShadowDown = I(run + 0x4C);
            _defaults.Style = I(run + 8);
            _defaults.Colour = I(run + 0xC);
        }

        /// <summary>The character set (<c>0x0020</c> offset 14): 0 is the OEM code page.</summary>
        private void ReadCharacterSet(BodyInfoRecord body) =>
            _oem = body.CharacterSet == BodyInfoRecord.TextCharacterSet.Oem;

        /// <summary>
        /// Reads the field definitions (<c>0x4008</c> in <c>0x4005</c>, <c>0x493749</c>): each field's label as a
        /// text with room for 255 characters, and its kind. An amount is read as text and marks the chart. The first
        /// unused field then becomes each name field's companion; with no name field, the first text field becomes
        /// one, its name format turned on.
        /// </summary>
        private void ReadFieldDefinitions(IReadOnlyList<OrganizationChartRecord> records)
        {
            // Read in the builder and kept at its size, as a box's texts are.
            _building.CopyFrom(FieldTexts);
            ReadFieldDefinitions(_building, records);
            FieldTexts.CopyFrom(_building);
        }

        private void ReadFieldDefinitions(TextCollection fields, IReadOnlyList<OrganizationChartRecord> records)
        {
            W(0, 0);
            W(4, 0);
            W(8, 0x180);
            W(0xC, 0x1F8);
            W(0x10, 1);
            W(0x14, 1);
            W(0x1C, 0);
            W(0x20, 0);
            Span<int> kinds = stackalloc int[Fields];
            int index = -1, kind = 0;
            bool labelled = true, kinded = true, open = false;

            foreach (var record in Flatten(records, OrganizationChartRecordId.BoxTextPartsSection, _flat))
            {
                var p = record.Payload.Span;
                switch (record.Id)
                {
                    case OrganizationChartRecordId.BoxTextPartIndex:
                        if (open)
                        {
                            if (index < Fields)
                            {
                                Store(fields, index);
                                _fieldKinds[index] = kind;
                                kinds[index] = FieldUse();
                            }

                            open = false;
                        }

                        if (!(labelled && kinded))
                            throw new InvalidDataException("A field definition is missing its kind or label.");
                        index = U16(p, 0);
                        labelled = kinded = false;
                        break;
                    case OrganizationChartRecordId.BoxTextPartType:
                        if (kinded)
                            throw new InvalidDataException("A field kind comes before its field.");
                        kind = U16(p, 0);
                        kinded = true;
                        W(0x20, 0);
                        if (kind == 3)
                        {
                            kind = 2;
                            HasAmounts = true;
                        }

                        if (kind == 4)
                        {
                            W(0, 1);
                            W(4, 0x28);
                            int d = DataAt;
                            W(d + 0xC, 0x32);
                            W(d + 0x10, 0x32);
                            W(d + 0x24, 1);
                            W(d + 0x1C, 0);
                            W(d + 4, -1);
                        }
                        else
                        {
                            W(0, 0);
                            W(4, 0);
                            W(0x20, 0);
                            W(0x44, 0);
                            W(0x40, 0);
                            if (kind == 1)
                                Flag(0x20, (int)TextFlags.Named, true);
                        }

                        break;
                    case OrganizationChartRecordId.Text:
                        if (labelled)
                            throw new InvalidDataException("A field's label comes before its field.");
                        int length = p.IndexOf((byte)0);
                        if (length < 0)
                            length = p.Length;
                        if (length > 0xFE)
                            length = 0xFF;
                        var label = _oem && length != 0 ? Oem(p, length) : p[..Math.Min(length, p.Length)];
                        label.CopyTo(_scratch.AsSpan(0xD0));
                        W(0x18, length);
                        labelled = open = true;
                        break;
                    case OrganizationChartRecordId.PictureSize:
                        if (index < 0)
                            throw new InvalidDataException("A picture size comes before its field.");
                        if (kind != 0)
                        {
                            if (kind != 4)
                                throw new InvalidDataException("A picture size in a field that isn't a picture.");
                            ReadPictureSize(p);
                        }

                        break;
                }
            }

            if (open && index < Fields)
            {
                Store(fields, index);
                _fieldKinds[index] = I(0) == 1 ? 4 : 2;
                kinds[index] = FieldUse();
            }

            int named = 0;
            for (int i = 0; i < Fields; i++)
            {
                if (kinds[i] != 1 || fields[i] is not { } field)
                    continue;
                int companion = kinds.IndexOf(0);
                if (companion < 0)
                {
                    ClearNamed(field);
                }
                else
                {
                    field.Formatted = companion;
                    named++;
                    kinds[companion] = 3;
                }
            }

            if (named != 0)
                return;
            for (int i = 0; i < Fields; i++)
            {
                if (kinds[i] != 2)
                    continue;
                if (fields[i] is { } field)
                {
                    int companion = kinds.IndexOf(0);
                    if (companion < 0)
                    {
                        ClearNamed(field);
                    }
                    else
                    {
                        field.Flags |= TextFlags.Named;
                        field.Formatted = companion;
                        kinds[companion] = 3;
                    }
                }

                break;
            }
        }

        // How a field is used, for finding companions: 3 a picture, 1 a name field, 2 another text field; 0 unused.
        private int FieldUse() => I(0) is 1 or 2 ? 3 : (I(0x20) & (int)TextFlags.Named) != 0 ? 1 : 2;

        private static void ClearNamed(TextObject field)
        {
            if ((field.Flags & TextFlags.Named) != 0)
                field.Flags ^= TextFlags.Named;
        }

        /// <summary>Reads the title section (<c>0x4009</c>, <c>0x48EDB9</c>): each part's text, by its index
        /// (<c>0x0026</c>).</summary>
        private void ReadTitle(IReadOnlyList<OrganizationChartRecord> records)
        {
            // Read in the builder and kept at its size, as a box's texts are.
            _building.CopyFrom(TitleTexts);
            ReadTitle(_building, records);
            TitleTexts.CopyFrom(_building);
        }

        private void ReadTitle(TextCollection title, IReadOnlyList<OrganizationChartRecord> records)
        {
            Reset();
            int index = -1;
            bool open = false;
            foreach (var record in Flatten(records, OrganizationChartRecordId.TitleSection, _flat))
            {
                switch (record)
                {
                    case { Id: OrganizationChartRecordId.TitlePartIndex }:
                        if (open)
                        {
                            EndRun();
                            if (index is >= 0 and < Fields)
                                Store(title, index);
                            Reset();
                        }

                        index = U16(record.Payload.Span, 0);
                        open = true;
                        break;
                    case { Id: OrganizationChartRecordId.Text }:
                        ReadText(record.Payload.Span);
                        break;
                    case OrganizationChartSubstream { Id: OrganizationChartRecordId.TextStyleSection } styles:
                        ReadStyles(styles.Records);
                        break;
                }
            }

            if (open)
            {
                EndRun();
                if (index is >= 0 and < Fields)
                    Store(title, index);
            }
        }

        /// <summary>
        /// Reads a box's texts (<c>0x4008</c>, <c>0x48F171</c>): each field's text, by its index (<c>0x0011</c>), and
        /// a picture field's picture. A field past the 30th, or of kind 0, is read but its text is left out.
        /// </summary>
        private void ReadBoxTexts(int box, IReadOnlyList<OrganizationChartRecord> records)
        {
            var kept = BoxTexts[box];
            _building.CopyFrom(kept);
            ReadBoxTexts(_building, records);
            kept.CopyFrom(_building);
        }

        private void ReadBoxTexts(TextCollection texts, IReadOnlyList<OrganizationChartRecord> records)
        {
            Reset();
            int index = -1, kind = 0;
            bool open = false;
            var list = Flatten(records, OrganizationChartRecordId.BoxTextPartsSection, _flat);
            for (int r = 0; r < list.Count; r++)
            {
                var record = list[r];
                var p = record.Payload.Span;
                switch (record)
                {
                    case { Id: OrganizationChartRecordId.Text }:
                        if (index < 0)
                            throw new InvalidDataException("A box's text comes before its field.");
                        if (kind == 4)
                            throw new InvalidDataException("A picture field has text.");
                        if (kind != 0)
                            ReadText(p);
                        break;
                    case { Id: OrganizationChartRecordId.BoxTextPartIndex }:
                        if (open)
                        {
                            if (kind != 4)
                                EndRun();
                            if (index < Fields)
                                Store(texts, index);
                            Reset();
                        }

                        index = U16(p, 0);
                        kind = index < Fields ? _fieldKinds[index] : 0;
                        open = true;
                        if (kind == 4)
                        {
                            W(0, 1);
                            W(4, 0x28);
                            W(0xC, I(0xC) + 0x28);
                            int d = DataAt;
                            W(d + 0xC, 0x32);
                            W(d + 0x10, 0x32);
                            W(d + 0x14, 0x32);
                            W(d + 0x18, 0x32);
                            W(d + 0x24, 1);
                            W(d + 0x1C, 0);
                            W(d + 0x20, 6);
                            W(d + 4, -1);
                        }
                        else
                        {
                            W(4, 0);
                        }

                        break;
                    case { Id: OrganizationChartRecordId.PictureData or OrganizationChartRecordId.PictureSize
                        or OrganizationChartRecordId.BitmapHeader }:
                        if (index < 0)
                            throw new InvalidDataException("A picture comes before its field.");
                        if (kind == 0)
                            break;
                        if (kind != 4 || Length != 0)
                            throw new InvalidDataException("A picture in a field that isn't a picture.");
                        if (record.Id == OrganizationChartRecordId.PictureSize)
                            ReadPictureSize(p);
                        else if (record.Id == OrganizationChartRecordId.PictureData)
                            r = ReadPicture(list, r);
                        else
                            r = ReadPalette(list, r);
                        break;
                    case { Id: OrganizationChartRecordId.PrintTimeCode }:
                        if (kind is 1 or 2 && p.Length > 0 && p[0] == '#')
                        {
                            TimeCoded = true;
                            Flag(0x20, p.Length > 1 && (p[1] | 0x20) == 's' ? 0x400 : 0x800, true);
                        }

                        break;
                    case OrganizationChartSubstream { Id: OrganizationChartRecordId.TextStyleSection } styles:
                        ReadStyles(styles.Records);
                        break;
                }
            }

            if (open)
            {
                if (kind != 4)
                    EndRun();
                if (index < Fields)
                    Store(texts, index);
            }
        }

        /// <summary>A picture's size and placing (<c>0x0080</c>, <c>0x49145F</c>) into the field's picture data.</summary>
        private void ReadPictureSize(ReadOnlySpan<byte> p)
        {
            int d = DataAt;
            W(d + 0xC, Units((uint)I32(p, 2)));
            W(d + 0x10, Units((uint)I32(p, 6)));
            W(d + 0x24, (short)U16(p, 0x22) == 0 ? 1 : 0);
            W(d + 0x1C, U16(p, 0x24));
            W(d + 0x20, (short)U16(p, 0x26) switch { 1 => 6, 2 => 2, _ => 0 });
        }

        /// <summary>A picture's data (<c>0x0085</c>, <c>0x4911BF</c>): its chunks, each a record of its own, kept as
        /// store objects of class <c>0x6E</c> (a bitmap) or <c>0x6D</c> (a metafile). Returns the last record read.</summary>
        private int ReadPicture(IReadOnlyList<OrganizationChartRecord> list, int at)
        {
            var p = list[at].Payload.Span;
            CheckPicture(list, at);
            int count = (short)U16(p, 4), kind = (short)U16(p, 6), cls, width, height;
            if (kind == 0)
            {
                cls = 0x6E;
                width = I32(p, 0x14);
                height = I32(p, 0x18);
            }
            else if (kind == 1)
            {
                cls = 0x6D;
                width = (short)U16(p, 0xC) - (short)U16(p, 8);
                height = (short)U16(p, 0xE) - (short)U16(p, 0xA);
            }
            else
            {
                throw new InvalidDataException("A picture is neither a bitmap nor a metafile.");
            }

            int first = Allocate(cls, count);
            for (int i = 0; i < count - 1; i++)
            {
                if (++at >= list.Count || list[at].Id != OrganizationChartRecordId.PictureData)
                    throw new InvalidDataException("A picture's data is cut short.");
            }

            int d = DataAt;
            W(d + 4, first);
            W(d + 8, count);
            W(d, cls);
            W(d + 0x14, width);
            W(d + 0x18, height);
            var chunks = new PictureDataRecord[count];
            for (int i = 0; i < count; i++)
                chunks[i] = (PictureDataRecord)list[at - count + 1 + i];
            (Pictures ??= [])[(cls, first)] = ChartPicture.FromChunks(chunks);
            return at;
        }

        /// <summary>
        /// Refuses a picture (<c>0x0085</c> chunks, <c>0x4911BF</c>) the program can't read: one of a kind other than 0
        /// or 1, one whose chunks don't follow each other, or a chunk of 32,768 bytes or more. The program takes a
        /// chunk's length as signed, so the store object it makes for it, 0x28 bytes more, is too big to allocate, or
        /// small with a negative length to copy (docs/format/records/0x0085-picture-data.md).
        /// </summary>
        private static void CheckPicture(IReadOnlyList<OrganizationChartRecord> list, int at)
        {
            var p = list[at].Payload.Span;
            if (p.Length < 8 || (short)U16(p, 6) is not (0 or 1))
                throw new InvalidDataException("A picture is neither a bitmap nor a metafile.");
            int count = (short)U16(p, 4);
            for (int i = 0; i < count; i++, at++)
            {
                if (at >= list.Count || list[at].Id != OrganizationChartRecordId.PictureData)
                    throw new InvalidDataException("A picture's data is cut short.");
                if ((short)U16(list[at].Payload.Span, 2) < 0)
                    throw new InvalidDataException("A picture's chunk is 32,768 bytes or more, which the program reads as negative.");
            }
        }

        /// <summary>A picture's palette (<c>0x0081</c>, <c>0x490EC6</c>) and its chunks (<c>0x0082</c>), kept as store
        /// objects of class <c>0x6C</c>. Returns the last record read.</summary>
        private int ReadPalette(IReadOnlyList<OrganizationChartRecord> list, int at)
        {
            int count = (short)U16(list[at].Payload.Span, 4);
            int first = Allocate(0x6C, count + 1);
            var header = (BitmapHeaderRecord)list[at];
            var bands = new List<BitmapDataRecord>(Math.Max(count, 0));
            for (int i = 0; i < count; i++)
            {
                if (at + 1 >= list.Count)
                    break;
                if (list[++at].Id != OrganizationChartRecordId.BitmapData)
                    throw new InvalidDataException("A palette's data is cut short.");
                bands.Add((BitmapDataRecord)list[at]);
            }

            (Pictures ??= [])[(0x6C, first)] = ChartPicture.FromBitmap(header, bands);
            int d = DataAt;
            W(d + 4, first);
            W(d + 8, count);
            W(d, 0x6C);
            return at;
        }

        /// <summary>The first of <paramref name="count"/> new ids in a class of store objects (<c>0x475DF5</c>): one
        /// past the highest the class has, or 0.</summary>
        private int Allocate(int cls, int count)
        {
            int first = _nextIds.GetValueOrDefault(cls);
            if (first + count >= 0x8000)
                throw new InvalidDataException("The chart has too many picture objects.");
            if (count > 0)
                _nextIds[cls] = first + count;
            return first;
        }

        /// <summary>A section's records as the program's stream gives them: the records of sections inside it in
        /// line, but a text style section whole, and nothing after a section that ends as this one does. Filled into
        /// <paramref name="into"/>, which the reader keeps between boxes.</summary>
        private static List<OrganizationChartRecord> Flatten(IReadOnlyList<OrganizationChartRecord> records,
            OrganizationChartRecordId ends, List<OrganizationChartRecord> into)
        {
            into.Clear();
            Add(records.AsSpan(), ends, into);
            return into;

            static bool Add(ReadOnlySpan<OrganizationChartRecord> items, OrganizationChartRecordId ends,
                List<OrganizationChartRecord> into)
            {
                foreach (var record in items)
                {
                    if (record is OrganizationChartSubstream section && section.Id != OrganizationChartRecordId.TextStyleSection)
                    {
                        if (!Add(section.Records.AsSpan(), ends, into) || section.Id == ends)
                            return false;
                    }
                    else
                    {
                        into.Add(record);
                    }
                }

                return true;
            }
        }

        /// <summary>The flattened records of the section being read, and of the text style section inside it.</summary>
        private readonly List<OrganizationChartRecord> _flat = [], _flatStyles = [];

        private static int U16(ReadOnlySpan<byte> p, int at) => at + 2 <= p.Length ? BinaryPrimitives.ReadUInt16LittleEndian(p[at..]) : 0;

        private static int I32(ReadOnlySpan<byte> p, int at) => at + 4 <= p.Length ? BinaryPrimitives.ReadInt32LittleEndian(p[at..]) : 0;
    }
}
