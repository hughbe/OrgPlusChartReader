namespace OrgPlusChartReader;

/// <summary>
/// The diagnostic on the types ported from the program's own routines: the layout's groups, texts and pages
/// (<see cref="Rendering.Layout"/>). They are public so that the tests can compare them with what the program does, and
/// they change whenever a finding changes them. A project that uses them all the same turns
/// the diagnostic off (docs/library.md#the-layout-engine).
/// </summary>
internal static class LayoutEngine
{
    public const string DiagnosticId = "OPX1000";

    public const string Url = "https://github.com/hughbe/OrgPlusChartReader/blob/master/docs/library.md#the-layout-engine";
}
