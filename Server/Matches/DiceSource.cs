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
