namespace Perimeter.Server.Matches;

internal sealed record MatchOptions(int StartingCash, int LapBonus, int RoundLimit, int JailFee = 500,
    int DebtGraceRounds = 5, int BoardFee = 50, int RouletteStake = 100)
{
    public const int JailAttemptLimit = 3;
    public const int MinimumDebtGraceRounds = 5;
    public const int ExactStartBonus = 1000;
    public static MatchOptions Default { get; } = new(1500, 200, 0);
    public static MatchOptions MarketDefault { get; } = Default with { StartingCash = 16000, LapBonus = 2000, BoardFee = 2000 };

    public bool IsValid() => StartingCash is >= 100 and <= 100000
        && LapBonus is >= 0 and <= 3000
        && RoundLimit is >= 0 and <= 100
        && JailFee is >= 0 and <= 10000
        && DebtGraceRounds is >= MinimumDebtGraceRounds and <= 20
        && BoardFee is >= 0 and <= 10000
        && RouletteStake is >= 1 and <= 10000;
}
