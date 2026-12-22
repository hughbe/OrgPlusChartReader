namespace OrgPlusChartReader;

/// <summary>
/// The class of an <see cref="OrgPlus5Object"/>, as the property stream numbers it
/// (docs/format/property-stream.md#the-classes). A positive number is one of the program's own settings, kept under the
/// number of the window or dialog it belongs to.
/// </summary>
public enum OrgPlus5Class
{
    /// <summary>A person, with a value for each field that belongs to a person.</summary>
    Person = -8,

    /// <summary>The office a box stands for: who holds it.</summary>
    Office = -9,

    /// <summary>A directory of the people in the chart.</summary>
    Index = -10,

    /// <summary>A report.</summary>
    Report = -11,

    /// <summary>A profile page of one person.</summary>
    Profile = -12,

    /// <summary>The conditional formatting of a chart.</summary>
    Conditions = -13,

    /// <summary>A named set of boxes, chosen by a condition.</summary>
    BoxFilter = -14,

    /// <summary>The formatting a condition gives a box.</summary>
    BoxDesign = -15,

    /// <summary>A named design of part of a chart.</summary>
    Design = -16,

    /// <summary>A version of the chart, with its own people and offices.</summary>
    Scenario = -17,

    /// <summary>A field.</summary>
    FieldDefinition = -18,

    /// <summary>Where the fields go inside a box.</summary>
    BoxLayout = -19,

    /// <summary>The spacing round boxes, in inches.</summary>
    Spacing = -20,

    /// <summary>How a sub-chart is printed.</summary>
    PageSetup = -21,

    /// <summary>A shadow.</summary>
    Shadow = -22,

    /// <summary>The shape and border of a box.</summary>
    BoxFormat = -23,

    /// <summary>A background.</summary>
    Background = -24,

    /// <summary>A line.</summary>
    Line = -25,

    /// <summary>The end of a line.</summary>
    Arrow = -26,

    /// <summary>The size, weight and colour of text.</summary>
    TextFormat = -27,

    /// <summary>A typeface.</summary>
    Font = -28,

    /// <summary>How money is written.</summary>
    MoneyFormat = -29,

    /// <summary>How a number is written.</summary>
    NumberFormat = -30,

    /// <summary>The size and alignment of a picture.</summary>
    PictureFormat = -31,

    /// <summary>A picture: its bytes, or where to find them.</summary>
    PictureFile = -32,

    /// <summary>A list of charts.</summary>
    ChartCache = -34,

    /// <summary>Who made the document.</summary>
    Author = -35,

    /// <summary>A shape drawn on the chart.</summary>
    Drawing = -36,

    /// <summary>How a box shows one field.</summary>
    FieldFormat = -37,

    /// <summary>A line between boxes.</summary>
    Connector = -38,

    /// <summary>A box or a group on a sub-chart, with the ones below it inside it.</summary>
    Position = -39,

    /// <summary>A title, header or footer of a sub-chart.</summary>
    Title = -40,

    /// <summary>A page of a chart.</summary>
    SubChart = -41,

    /// <summary>A chart.</summary>
    Chart = -42,

    /// <summary>A line of its own kind between boxes; no sample has one.</summary>
    AuxiliaryLine = -43,

    /// <summary>How an auxiliary line is drawn; no sample has one.</summary>
    AuxiliaryFormat = -44,

    /// <summary>An office's place in a hierarchy.</summary>
    Record = -45,

    /// <summary>What a person or a box has in a field; its id is the field's.</summary>
    FieldValue = -46,

    /// <summary>The tree of offices, and the charts that show it.</summary>
    Hierarchy = -47,

    /// <summary>The document.</summary>
    Project = -48,

    /// <summary>The designs for the boxes of a chart, a hierarchy or the project.</summary>
    DesignMap = -49,

    /// <summary>The designs for boxes at one level.</summary>
    DesignList = -50,

    /// <summary>One thing a design sets.</summary>
    DesignItem = -51,

    /// <summary>A condition and the formatting it gives.</summary>
    ConditionItem = -52,

    /// <summary>A field on a profile page.</summary>
    ProfileItem = -53,

    /// <summary>A column of a directory.</summary>
    IndexItem = -54,

    /// <summary>A summary line of a report.</summary>
    ReportSummary = -55,

    /// <summary>A field shown in a report.</summary>
    ReportColumn = -56,

    /// <summary>A field a report is sorted by.</summary>
    ReportSort = -57,

    /// <summary>A field a report is grouped by.</summary>
    ReportGroup = -58,

    /// <summary>A field in a box.</summary>
    BoxField = -59,

    /// <summary>A label in a box.</summary>
    BoxLabel = -60,

    /// <summary>A separator in a box.</summary>
    Separator = -61,

    /// <summary>The fields and labels of one cell of a box.</summary>
    BoxRow = -62,

    /// <summary>A cell of a box: its id is the column in the high word and the row in the low one.</summary>
    BoxCell = -63,

    /// <summary>A line between two cells of a box.</summary>
    GridLine = -64,
}

/// <summary>The names of the properties of each class.</summary>
internal static class OrgPlus5Names
{
    public static string? Of(OrgPlus5Class type, int key) => key == 0 ? "Name" : type switch
    {
        OrgPlus5Class.Office => key switch
        {
            1 => "Person",
            _ => null,
        },
        OrgPlus5Class.Index => key switch
        {
            1 => "Background1",
            2 => "Background2",
            _ => null,
        },
        OrgPlus5Class.Report => key switch
        {
            1 => "Filter",
            2 => "Font1",
            3 => "TextFormat1",
            4 => "Font2",
            5 => "TextFormat2",
            6 => "Font3",
            7 => "TextFormat3",
            8 => "Font4",
            9 => "TextFormat4",
            11 => "Background",
            12 => "BoxFormat",
            18 => "Font5",
            19 => "TextFormat5",
            20 => "Font6",
            21 => "TextFormat6",
            _ => null,
        },
        OrgPlus5Class.Profile => key switch
        {
            1 => "Background",
            2 => "Url",
            _ => null,
        },
        OrgPlus5Class.BoxFilter => key switch
        {
            1 => "Expression",
            _ => null,
        },
        OrgPlus5Class.Design => key switch
        {
            1 => "Item",
            2 => "Parts",
            3 => "Style1",
            4 => "Style2",
            5 => "Line",
            18 => "BoxLayout",
            _ => null,
        },
        OrgPlus5Class.FieldDefinition => key switch
        {
            1 => "FieldType",
            2 => "Source",
            3 => "Options",
            4 => "Formula",
            6 => "Format",
            7 => "Font",
            8 => "TextFormat",
            9 => "Shadow",
            _ => null,
        },
        OrgPlus5Class.BoxLayout => key switch
        {
            1 => "TopMargin",
            2 => "LeftMargin",
            3 => "RightMargin",
            4 => "BottomMargin",
            5 => "Rows",
            6 => "Columns",
            _ => null,
        },
        OrgPlus5Class.Spacing => key switch
        {
            1 => "Top",
            2 => "Bottom",
            3 => "Horizontal",
            4 => "Vertical",
            _ => null,
        },
        OrgPlus5Class.PageSetup => key switch
        {
            1 => "Options",
            2 => "Margins",
            3 => "PageSize",
            5 => "Orientation",
            6 => "PaperSize",
            7 => "CustomPaperSize",
            8 => "PrinterMargins",
            9 => "PageOverlap",
            10 => "PagesAcross",
            11 => "PagesDown",
            12 => "Scale",
            _ => null,
        },
        OrgPlus5Class.Shadow => key switch
        {
            1 => "Style",
            2 => "Direction",
            3 => "ShadowColor",
            4 => "HighlightColor",
            5 => "OffsetX",
            6 => "OffsetY",
            _ => null,
        },
        OrgPlus5Class.BoxFormat => key switch
        {
            1 => "BorderStyle",
            2 => "BorderColor",
            3 => "LineStyle",
            4 => "Shape",
            _ => null,
        },
        OrgPlus5Class.Background => key switch
        {
            1 => "Style",
            2 => "Color",
            3 => "GradientOrPictureFile",
            4 => "SecondColorOrPicture",
            _ => null,
        },
        OrgPlus5Class.Line => key switch
        {
            1 => "Style",
            2 => "Color",
            3 => "Width",
            4 => "Direction",
            _ => null,
        },
        OrgPlus5Class.Arrow => key switch
        {
            1 => "HeightLengthOffset",
            2 => "Style",
            _ => null,
        },
        OrgPlus5Class.TextFormat => key switch
        {
            1 => "Size",
            2 => "Weight",
            3 => "Color",
            4 => "Options",
            _ => null,
        },
        OrgPlus5Class.Font => key switch
        {
            1 => "FaceName",
            2 => "CharacterSet",
            _ => null,
        },
        OrgPlus5Class.MoneyFormat => key switch
        {
            1 => "Grouping",
            2 => "ThousandsSeparator",
            3 => "DecimalDigits",
            4 => "DecimalSeparator",
            5 => "NegativeOrder",
            6 => "PositiveOrder",
            7 => "Symbol",
            8 => "LeadingZero",
            _ => null,
        },
        OrgPlus5Class.NumberFormat => key switch
        {
            1 => "Grouping",
            2 => "ThousandsSeparator",
            3 => "DecimalDigits",
            4 => "DecimalSeparator",
            5 => "NegativeOrder",
            6 => "LeadingZero",
            _ => null,
        },
        OrgPlus5Class.PictureFormat => key switch
        {
            1 => "Options",
            2 => "Size",
            _ => null,
        },
        OrgPlus5Class.PictureFile => key switch
        {
            1 => "Format",
            2 => "Data",
            3 => "SourceName",
            4 => "Location",
            5 => "Url",
            _ => null,
        },
        OrgPlus5Class.ChartCache => key switch
        {
            1 => "Chart",
            _ => null,
        },
        OrgPlus5Class.Author => key switch
        {
            1 => "Name",
            4 => "Date",
            _ => null,
        },
        OrgPlus5Class.Drawing => key switch
        {
            1 => "Kind",
            2 => "Options",
            3 => "Bounds",
            4 => "RichText",
            6 => "PictureFile",
            10 => "Shadow",
            11 => "Background",
            12 => "BoxFormat",
            13 => "TextShadow",
            14 => "Font",
            15 => "TextOrPictureFormat",
            _ => null,
        },
        OrgPlus5Class.FieldFormat => key switch
        {
            1 => "Font",
            2 => "TextFormat",
            3 => "Shadow",
            4 => "PictureFormat",
            _ => null,
        },
        OrgPlus5Class.Connector => key switch
        {
            1 => "Shadow",
            2 => "Line",
            3 => "StartArrow",
            4 => "EndArrow",
            _ => null,
        },
        OrgPlus5Class.Position => key switch
        {
            1 => "Options",
            2 => "Size",
            3 => "Offset",
            4 => "BranchOffset",
            5 => "AssistantStyle",
            6 => "BranchStyle",
            7 => "Shadow",
            8 => "Background",
            9 => "BoxFormat",
            10 => "BoxLayout",
            11 => "Spacing",
            12 => "LineShadow",
            13 => "Line",
            14 => "StartArrow",
            15 => "EndArrow",
            _ => null,
        },
        OrgPlus5Class.Title => key switch
        {
            1 => "Width",
            2 => "Shadow",
            3 => "Font",
            4 => "TextFormat",
            5 => "RichText",
            _ => null,
        },
        OrgPlus5Class.SubChart => key switch
        {
            1 => "Shadow",
            2 => "Background",
            3 => "BoxFormat",
            5 => "Position",
            _ => null,
        },
        OrgPlus5Class.FieldValue => key switch
        {
            1 => "PictureFile",
            2 => "Text",
            3 => "Money",
            4 => "Number",
            6 => "Link",
            _ => null,
        },
        OrgPlus5Class.Project => key switch
        {
            1 => "LastUniqueId",
            2 => "Kind",
            3 => "Created",
            5 => "Saved",
            _ => null,
        },
        OrgPlus5Class.DesignItem => key switch
        {
            1 => "Item",
            2 => "Parts",
            3 => "Style1",
            4 => "Style2",
            5 => "Line",
            18 => "BoxLayout",
            _ => null,
        },
        OrgPlus5Class.ProfileItem => key switch
        {
            3 => "Font1",
            4 => "TextFormat1",
            5 => "Font2",
            6 => "TextFormat2",
            7 => "PictureFormat",
            8 => "Background1",
            9 => "Background2",
            _ => null,
        },
        OrgPlus5Class.IndexItem => key switch
        {
            2 => "Font1",
            3 => "TextFormat1",
            4 => "Font2",
            5 => "TextFormat2",
            6 => "PictureFormat",
            7 => "Background1",
            8 => "Background2",
            _ => null,
        },
        OrgPlus5Class.ReportSummary => key switch
        {
            1 => "Font",
            2 => "TextFormat",
            3 => "Fields",
            _ => null,
        },
        OrgPlus5Class.ReportColumn => key switch
        {
            1 => "Font",
            2 => "TextFormat",
            _ => null,
        },
        OrgPlus5Class.ReportGroup => key switch
        {
            4 => "Font",
            5 => "TextFormat",
            _ => null,
        },
        OrgPlus5Class.BoxField => key switch
        {
            2 => "TopLine",
            3 => "BottomLine",
            4 => "FieldDefinition",
            _ => null,
        },
        OrgPlus5Class.BoxLabel => key switch
        {
            2 => "TopLine",
            3 => "BottomLine",
            4 => "Shadow",
            5 => "Font",
            6 => "TextFormat",
            7 => "Text",
            _ => null,
        },
        OrgPlus5Class.Separator => key switch
        {
            1 => "Line",
            _ => null,
        },
        OrgPlus5Class.GridLine => key switch
        {
            1 => "Line",
            _ => null,
        },
        _ => null,
    };
}
