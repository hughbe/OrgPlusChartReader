using System.Globalization;
using System.Text;

namespace OrgPlusChartReader;

/// <summary>
/// What the 1995 build writes the same way after any import, <c>.ORG</c> (docs/format/org.md#importing) or text
/// (docs/format/text.md#the-chart): the file's header, the canvas's fixed records, the templates, text styles and box
/// styles.
/// </summary>
internal static class ImportWriter
{
    /// <summary>A text's style as the conversion leaves it: what is written is how it differs from the chart's default.</summary>
    internal readonly record struct TextLook(int Align, int Size, int Fill, int Font);

    /// <summary>The names the conversion gives the four fields it keeps, in the order it picks them.</summary>
    internal static readonly string[] KeptNames = ["Name", "Title", "Comment 1", "Comment 2"];

    /// <summary>The copyright, password and version records.</summary>
    public static void WriteHeader(OpxWriter w)
    {
        w.Record(OrganizationChartRecordId.Copyright, s_banner);
        w.Start();
        w.U16(0x90);
        w.U16(0);
        w.Bytes(s_banner.AsSpan(4, 140));
        w.Close(OrganizationChartRecordId.Password);
        w.Record(OrganizationChartRecordId.VersionA, [8, 0, 0xE9, 3, 26, 12, 92, 0]);
        w.Record(OrganizationChartRecordId.VersionB, [10, 0, 4, 0, 0xF2, 3, 26, 12, 92, 0]);
    }

    /// <summary>
    /// The global info section: the four fields' names, in the order of their places, then the global info, whose
    /// current box is the first of the root group.
    /// </summary>
    public static void WriteGlobalInfo(OpxWriter w, ReadOnlySpan<int> pickOfPart, int rootGroup)
    {
        w.Begin(OrganizationChartRecordId.GlobalInfoSection);
        w.Record16(OrganizationChartRecordId.BoxTextPartCount, 4);
        w.Begin(OrganizationChartRecordId.BoxTextPartsSection);
        for (int i = 0; i < 4; i++)
        {
            w.Record16(OrganizationChartRecordId.BoxTextPartIndex, i);
            w.Record16(OrganizationChartRecordId.BoxTextPartType, 2);
            w.Text(OrganizationChartRecordId.Text, KeptNames[pickOfPart[i]]);
        }

        w.End(OrganizationChartRecordId.BoxTextPartsSection);
        w.Start();
        w.Bytes(s_globalInfo.AsSpan(0, 20));
        w.U16(rootGroup);
        w.Bytes(s_globalInfo.AsSpan(22));
        w.Close(OrganizationChartRecordId.GlobalInfo);
        w.End(OrganizationChartRecordId.GlobalInfoSection);
    }

    /// <summary>The canvas's records from the view units to the fit-to-pages setting.</summary>
    public static void WriteCanvasStart(OpxWriter w, int boxCount, bool printerEdgeAllowance)
    {
        w.Record(OrganizationChartRecordId.ViewUnits, [8, 0, 0, 0, 0x90, 0, 100, 0]);
        w.Start();
        w.Bytes(s_bodyInfo.AsSpan(0, 2));
        w.U16(boxCount);
        w.Bytes(s_bodyInfo.AsSpan(4));
        w.Close(OrganizationChartRecordId.BodyInfo);
        w.Record(OrganizationChartRecordId.Recalculation, [4, 0, 1, 0]);
        w.Start();
        w.Bytes(s_pageSetup.AsSpan(0, 28));
        w.U8(printerEdgeAllowance ? 36 : s_pageSetup[28]);
        w.Bytes(s_pageSetup.AsSpan(29));
        w.Close(OrganizationChartRecordId.PageSetup);
        w.Record(OrganizationChartRecordId.DevMode, s_devMode);
        w.Record(OrganizationChartRecordId.FitToPages, [10, 0, 0, 0, 0, 0, 1, 0, 1, 0]);
    }

    /// <summary>
    /// Template <paramref name="id"/>: it shows the kept fields whose pick positions are its bits, in the order they
    /// were picked, each at its place after the conversion (<paramref name="finalIndex"/>); template 0 shows all four.
    /// </summary>
    public static void WriteTemplate(OpxWriter w, int id, ReadOnlySpan<int> finalIndex)
    {
        int fields = id == 0 ? 0xF : id;
        w.Start();
        w.U16(id);
        for (int i = 0; i < 4; i++)
        {
            w.U16(8);
        }

        w.U8(4);
        for (int p = 0; p < 4; p++)
        {
            if ((fields & (1 << p)) != 0)
            {
                w.U8(1);
                w.U8(finalIndex[p]);
                w.U8(6);
            }
        }

        w.U8(0);
        w.Close(OrganizationChartRecordId.BoxTemplate);
    }

    /// <summary>The font section: Arial alone.</summary>
    public static void WriteFonts(OpxWriter w)
    {
        w.Begin(OrganizationChartRecordId.FontSection);
        w.Record(OrganizationChartRecordId.FontIndex, [0, 0, 0, 0]);
        w.Start();
        w.U16(0);
        w.Bytes("Arial\0"u8);
        w.Close(OrganizationChartRecordId.FontName);
        w.End(OrganizationChartRecordId.FontSection);
    }

    /// <summary>The chart's default text style.</summary>
    public static void WriteDefaultTextStyle(OpxWriter w, TextLook look)
    {
        w.Begin(OrganizationChartRecordId.TextStyleSection);
        Style(w, 6, 1);
        Style(w, 8, 0);
        Style(w, 7, 6);
        Style(w, 5, 0);
        Style(w, 2, 0);
        Style(w, 9, look.Size);
        WriteFill(w, look.Fill);
        Style(w, 1, look.Font);
        Style(w, 3, 0);
        w.End(OrganizationChartRecordId.TextStyleSection);
    }

    /// <summary>The chart's box spacing, line, and frame records, which follow its default box style.</summary>
    public static void WriteChartLines(OpxWriter w)
    {
        w.Record(OrganizationChartRecordId.BoxLayout, s_boxLayout);
        w.Record(OrganizationChartRecordId.Line, [14, 0, 1, 0, 2, 0, 0, 0, 0, 0, 0, 0, 0, 0]);
        w.Record(OrganizationChartRecordId.LineShadow, s_noShadow);
        w.Record(OrganizationChartRecordId.ChartFrameBorder, [16, 0, 0, 0, 0, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0, 0]);
        w.Record(OrganizationChartRecordId.ChartFrameShadow, s_noShadow);
    }

    /// <summary>A text list's boxes carry the group's spacing, with no gap between boxes.</summary>
    public static void WriteTextListBoxLayout(OpxWriter w)
    {
        w.Start();
        w.Bytes(s_boxLayout.AsSpan(0, 16));
        w.U16(0);
        w.Bytes(s_boxLayout.AsSpan(18));
        w.Close(OrganizationChartRecordId.BoxLayout);
    }

    /// <summary>
    /// The style records of a text: whether it wraps (a box's texts only), its alignment always, then the size, fill
    /// and font style where they differ from the chart's default.
    /// </summary>
    public static void WriteLook(OpxWriter w, TextLook look, TextLook chartDefault, bool box)
    {
        if (box)
        {
            Style(w, 6, 0);
        }

        Style(w, 7, look.Align);
        if (look.Size != chartDefault.Size)
        {
            Style(w, 9, look.Size);
        }

        if (look.Fill != chartDefault.Fill)
        {
            WriteFill(w, look.Fill);
        }

        if (look.Font != chartDefault.Font)
        {
            Style(w, 1, look.Font);
        }
    }

    /// <summary>The fill: properties 0x0E and 0x0A–0x0D go together.</summary>
    public static void WriteFill(OpxWriter w, int fill)
    {
        Style(w, 0x0E, 0);
        Style(w, 0x0A, 0);
        Style(w, 0x0B, fill);
        Style(w, 0x0C, 0);
        Style(w, 0x0D, 0);
    }

    /// <summary>One text style record.</summary>
    public static void Style(OpxWriter w, int property, int value)
    {
        w.Start();
        w.U16(property);
        w.U32(value);
        w.U16(0);
        w.Close(OrganizationChartRecordId.TextStyle);
    }

    /// <summary>A box's border and shadow records (docs/format/org.md#box-styles).</summary>
    public static void WriteBoxStyle(OpxWriter w, OrgPlusBoxStyle style, bool dashed)
    {
        byte borderStyle = 1, edges = 0, line = dashed ? (byte)4 : (byte)1, shadowType = 0, offset = 0;
        switch (style)
        {
            case OrgPlusBoxStyle.Dashed:
                break;
            case OrgPlusBoxStyle.Double:
            case OrgPlusBoxStyle.Double4:
                borderStyle = 0x1F;
                break;
            case OrgPlusBoxStyle.BlockShadow:
                edges = 0x65;
                shadowType = 2;
                offset = 4;
                break;
            case OrgPlusBoxStyle.DropShadow:
                edges = 0x66;
                shadowType = 1;
                offset = 4;
                break;
            case OrgPlusBoxStyle.NoBorder:
                borderStyle = 0;
                break;
        }

        w.Start();
        w.U16(16);
        w.U16(borderStyle);
        w.U16(0);
        w.U16(edges);
        w.U16(line);
        w.Bytes([0, 0, 0, 0, 0, 0]);
        w.Close(OrganizationChartRecordId.Border);
        w.Start();
        w.U16(16);
        w.U16(shadowType);
        w.U16(offset);
        w.U16(offset);
        w.Bytes([0, 0, 0, 0, 0xFF, 0xFF, 0xFF, 0]);
        w.Close(OrganizationChartRecordId.Shadow);
    }

    private static readonly byte[] s_banner = Banner();

    private static byte[] Banner()
    {
        const string text = "(c) Copyright 1992 Banner Blue Software Incorporated.\r\nAll rights reserved.\r\n" +
            "The OPX file format is the confidential and proprietary property of\r\n" +
            "Banner Blue.  Banner Blue requires prior written consent and advanced\r\n" +
            "royalty payment to use this format.  A violation of these rights is\r\n" +
            "against the law and Banner Blue will aggressively pursue prosecution.\r\n\x1A";
        var bytes = new byte[text.Length + 3];
        bytes[0] = 8;
        bytes[1] = 8;
        Encoding.ASCII.GetBytes(text, 0, text.Length, bytes, 2);
        return bytes;
    }

    private static byte[] Hex(string hex)
    {
        var bytes = new byte[hex.Length / 2];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = byte.Parse(hex.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        return bytes;
    }

    // What the 1995 build writes after an import; offsets 20-21 are the root group, and 26-29 hold leftover bytes.
    private static readonly byte[] s_globalInfo = Hex("04000000000000000100010000000000000019000100000001007220426c00000000");

    private static readonly byte[] s_bodyInfo = Hex("22000600240000002e2c010002000100ffffff01160000000000000000000000ff00");

    private static readonly byte[] s_pageSetup = Hex("2c0000000100000000000100000000000000000000000000000000000000000001000100640200005702000000");

    private static readonly byte[] s_devMode = Hex(
        "000000000000000000000000000000000000000000000000000000000000000000040000940000001307000002000100" +
        "ea0a6f08640001000800fcff010001000000000000000000000000000000000000000000000000000000000000000000" +
        "000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000000" +
        "00000000");

    private static readonly byte[] s_boxLayout = Hex("140000000000b40024001600160016000e001600");

    private static readonly byte[] s_noShadow = Hex("100000000000000000000000ffffff00");
}
