using System.Drawing;

namespace OrgPlusChartReader;

/// <summary>
/// The chart's colour palette (0x0090): the colours offered by the Color dialog.
/// </summary>
public partial class ColorPaletteRecord : OrganizationChartRecord
{
    [U16(0)]
    public partial ushort Size { get; set; }

    /// <summary>How many colours the palette holds. <see cref="SetColor"/> changes the colours; the count is fixed.</summary>
    [U16(2)]
    public partial int Count { get; }

    /// <summary>The colours, read from the payload on each call.</summary>
    public IReadOnlyList<Color> Colors
    {
        get
        {
            var colors = new Color[Count];
            for (int i = 0; i < colors.Length; i++)
            {
                colors[i] = GetColor(i);
            }

            return colors;
        }
    }

    /// <summary>
    /// For each colour, whether it is still one of the program's 16 standard colours.
    /// </summary>
    public IReadOnlyList<bool> IsStandard
    {
        get
        {
            var standard = new bool[Count];
            for (int i = 0; i < standard.Length; i++)
            {
                standard[i] = IsStandardColor(i);
            }

            return standard;
        }
    }

    public Color GetColor(int index) => ReadColor(4 + Check(index) * 4);

    public bool IsStandardColor(int index) => ReadByte(7 + Check(index) * 4) != 0;

    /// <summary>Sets colour <paramref name="index"/>, and whether it is one of the standard colours.</summary>
    public void SetColor(int index, Color color, bool standard)
    {
        WriteColor(4 + Check(index) * 4, color);
        WriteByte(7 + index * 4, standard ? (byte)1 : (byte)0);
    }

    private int Check(int index) => (uint)index < (uint)Count ? index : throw new ArgumentOutOfRangeException(nameof(index));

    internal ColorPaletteRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
        Require(4 + 4 * ReadUInt16(2));
    }
}
