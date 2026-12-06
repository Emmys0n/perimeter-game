namespace Perimeter.Server.Rooms;

internal sealed record MatchConfiguration(string Layout, int CellCount, string RulesetVersion)
{
    public const string ClassicVersion = "classic-v1";
    public const string PerimeterLegacyVersion = "perimeter-v2";
    public const string PerimeterEventsVersion = "perimeter-v3";
    public const string PerimeterSplitVersion = "perimeter-v4";
    public const string PerimeterReleaseVersion = "perimeter-v5";
    public const string PerimeterVersion = "perimeter-v6";
    public static MatchConfiguration Perimeter { get; } = new("perimeter", 40, PerimeterVersion);
    public bool MarketRules => RulesetVersion == PerimeterVersion;
}
