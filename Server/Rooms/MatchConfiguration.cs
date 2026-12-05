namespace Perimeter.Server.Rooms;

internal sealed record MatchConfiguration(string Layout, int CellCount, string RulesetVersion)
{
    public const string ClassicVersion = "classic-v1";

    public static MatchConfiguration Classic(RoomMode mode, int playerCount, string layoutPreference)
    {
        var large = layoutPreference == "large"
            || (layoutPreference == "auto" && (mode.Teams ? mode.Capacity : playerCount) >= 6);
        return large ? new("large", 48, ClassicVersion) : new("compact", 32, ClassicVersion);
    }
}
