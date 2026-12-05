using System.Security.Cryptography;

namespace Perimeter.Server.Matches;

internal interface IDiceSource
{
    DiceRoll Roll();
}

internal sealed class RandomDiceSource : IDiceSource
{
    public DiceRoll Roll() => new(RandomNumberGenerator.GetInt32(1, 7), RandomNumberGenerator.GetInt32(1, 7));
}

internal interface IChanceSource
{
    int Next(int exclusiveUpperBound);
}

internal sealed class RandomChanceSource : IChanceSource
{
    public int Next(int exclusiveUpperBound) => RandomNumberGenerator.GetInt32(exclusiveUpperBound);
}
