namespace Perimeter.Server.Rooms;

internal sealed record MatchConfiguration(string Layout, int CellCount, string RulesetVersion)
{
    public const string ClassicVersion = "classic-v1";
    public const string PerimeterLegacyVersion = "perimeter-v2";
    public const string PerimeterVersion = "perimeter-v3";
    public static MatchConfiguration Perimeter { get; } = new("perimeter", 40, PerimeterVersion);
}
