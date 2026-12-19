using System.ComponentModel;

namespace OrgPlusChartReader;

/// <summary>
/// A box template (0x0023), called a "label setup" by the program: a small byte-code program that lays
/// out the text fields in a box, line by line. Boxes refer to a template by <see cref="TemplateId"/>.
/// </summary>
public class BoxTemplateRecord : OrganizationChartRecord
{
    /// <summary>
    /// The template id, which is a bitmask of the fields shown (bit n is field n). Template 0 lists every field.
    /// </summary>
    [TypeConverter(typeof(HexTypeConverter))]
    public ushort TemplateId { get => ReadUInt16(0); set => WriteUInt16(0, value); }

    /// <summary>
    /// Four inner margins of the label setup (8 in charts, 4 in style files).
    /// </summary>
    public IReadOnlyList<ushort> Margins => [ReadUInt16(2), ReadUInt16(4), ReadUInt16(6), ReadUInt16(8)];

    /// <summary>Sets inner margin <paramref name="index"/> (0 to 3).</summary>
    public void SetMargin(int index, ushort value) =>
        WriteUInt16(2 + 2 * ((uint)index < 4 ? index : throw new ArgumentOutOfRangeException(nameof(index))), value);

    /// <summary>
    /// The layout program, in order, ending before the <see cref="Opcode.End"/> instruction or at the record's end. A
    /// program with no <see cref="Opcode.End"/> is accepted: the program compiles on past the record into what its
    /// record buffer holds (docs/format/records/0x0023-box-template.md#compiling).
    /// </summary>
    public IReadOnlyList<Instruction> Instructions => Parse(out _);

    /// <summary>
    /// Bytes after an opcode this reader does not know, if any. Parsing stops at an unknown opcode.
    /// </summary>
    public byte[] UnparsedBytes
    {
        get
        {
            Parse(out int unparsed);
            return PayloadSpan[unparsed..].ToArray();
        }
    }

    /// <summary>
    /// Replaces the layout program with <paramref name="instructions"/> and an <see cref="Opcode.End"/>, dropping
    /// whatever followed the old one.
    /// </summary>
    public void SetInstructions(IEnumerable<Instruction> instructions)
    {
        var program = new List<byte>();
        foreach (var instruction in instructions)
        {
            program.Add((byte)instruction.Opcode);
            if (instruction.Opcode is Opcode.Field or Opcode.VerticalLine or Opcode.HorizontalLine)
            {
                program.Add(instruction.Operand);
            }
        }

        program.Add((byte)Opcode.End);
        Splice(10, RecordSize - 10, System.Runtime.InteropServices.CollectionsMarshal.AsSpan(program));
    }

    /// <summary>
    /// The field indexes placed by the program, in order.
    /// </summary>
    public IEnumerable<byte> FieldIndices =>
        Instructions.Where(x => x.Opcode == Opcode.Field).Select(x => x.Operand);

    internal BoxTemplateRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(10);
    }

    // The program's instructions, and where the bytes no instruction takes start: the record's end, or the
    // operand-less last byte or unknown opcode parsing stopped at.
    private List<Instruction> Parse(out int unparsed)
    {
        var instructions = new List<Instruction>();
        var bytes = PayloadSpan;
        int offset = 10;
        while (offset < bytes.Length)
        {
            var opcode = (Opcode)bytes[offset];
            offset++;
            switch (opcode)
            {
                case Opcode.End:
                    unparsed = bytes.Length;
                    return instructions;
                case Opcode.Field:
                case Opcode.VerticalLine:
                case Opcode.HorizontalLine:
                    if (offset == bytes.Length)
                    {
                        unparsed = offset - 1;
                        return instructions;
                    }

                    instructions.Add(new Instruction(opcode, bytes[offset]));
                    offset++;
                    break;
                case Opcode.MarkerA:
                case Opcode.MarkerB:
                case Opcode.EndOfLine:
                case Opcode.Ignored7:
                case Opcode.Ignored8:
                case Opcode.HideField:
                    instructions.Add(new Instruction(opcode, 0));
                    break;
                default:
                    unparsed = offset - 1;
                    return instructions;
            }
        }

        unparsed = bytes.Length;
        return instructions;
    }

    public enum Opcode : byte
    {
        /// <summary>The end of the program.</summary>
        End = 0x00,

        /// <summary>Place a field. The operand is the field index, or 0xFF for none.</summary>
        Field = 0x01,

        /// <summary>
        /// A vertical line inside the box, to the right of the field. Operand 1 keeps it inside the box's
        /// inner margins; operand 0 runs it the full height to the border.
        /// </summary>
        VerticalLine = 0x02,

        /// <summary>
        /// A horizontal line inside the box, under the field's row. Operand 1 keeps it inside the inner
        /// margins; operand 0 runs it the full width to the border.
        /// </summary>
        HorizontalLine = 0x03,

        /// <summary>Marks the line selected by one of the label setup's line indexes.</summary>
        MarkerA = 0x04,

        /// <summary>Marks the line selected by the label setup's other line index.</summary>
        MarkerB = 0x05,

        /// <summary>The end of a line.</summary>
        EndOfLine = 0x06,

        /// <summary>Accepted and ignored by the program.</summary>
        Ignored7 = 0x07,

        /// <summary>Accepted and ignored by the program.</summary>
        Ignored8 = 0x08,

        /// <summary>The field just placed is hidden: it stays in the template but is not displayed.</summary>
        HideField = 0x09,
    }

    public readonly struct Instruction
    {
        public Opcode Opcode { get; }

        public byte Operand { get; }

        public Instruction(Opcode opcode, byte operand)
        {
            Opcode = opcode;
            Operand = operand;
        }

        public override string ToString() => Opcode switch
        {
            Opcode.Field or Opcode.VerticalLine or Opcode.HorizontalLine => $"{Opcode}({Operand})",
            _ => Opcode.ToString(),
        };
    }
}
