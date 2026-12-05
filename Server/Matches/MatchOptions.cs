namespace Perimeter.Server.Matches;

internal sealed record MatchOptions(int StartingCash, int LapBonus, int RoundLimit)
{
    public static MatchOptions Default { get; } = new(1500, 200, 30);

    public bool IsValid() => StartingCash is >= 100 and <= 10000
        && LapBonus is >= 0 and <= 3000
        && RoundLimit is >= 1 and <= 100;
}
