namespace Perimeter.Server.Matches;

internal sealed partial class ClassicMatch
{
    private void PlayChance(ChanceCard card)
    {
        switch (card.Effect)
        {
            case "credit":
                Award(card.Amount, "chance_credit", card.Title);
                break;
            case "fee":
                Charge(card.Amount, null, MatchDebtPurpose.ChanceFee);
                Log("chance_fee", card.Amount, title: card.Title);
                break;
            case "move":
                MoveBy(card.Amount, false, "chance_move", card.Title);
                return;
            case "start":
                MoveBy(board.Count - Current.Position, false, "chance_move", card.Title);
                return;
            case "jail":
                SendToJail("chance_jail", card.Title);
                return;
            case "collect":
                CollectFromOpponents(card);
                break;
            case "pay":
                PayOpponents(card);
                break;
            default:
                throw new InvalidOperationException($"Unknown chance effect '{card.Effect}'.");
        }

        AfterLanding();
    }

    private void CollectFromOpponents(ChanceCard card)
    {
        var total = 0;
        foreach (var index in OpponentIndexes())
        {
            var opponent = State.Players[index];
            var amount = Math.Min(opponent.Balance, card.Amount);
            State.Players[index] = opponent with { Balance = opponent.Balance - amount };
            total += amount;
        }
        Award(total, "chance_collect", card.Title);
    }

    private void PayOpponents(ChanceCard card)
    {
        var opponents = OpponentIndexes().ToArray();
        foreach (var index in opponents)
            Charge(card.Amount, State.Players[index].Seat, MatchDebtPurpose.ChancePayment);
        Log("chance_pay", card.Amount * opponents.Length, title: card.Title);
    }

    private IEnumerable<int> OpponentIndexes() => Enumerable.Range(0, State.Players.Length)
        .Where(index => !State.Players[index].Eliminated && State.Players[index].Team != Current.Team);
}

internal sealed record ChanceCard(string Id, string Title, string Effect, int Amount)
{
    public bool IsValid(int cellCount) => !string.IsNullOrWhiteSpace(Id) && !string.IsNullOrWhiteSpace(Title)
        && Effect switch
        {
            "credit" or "fee" or "collect" or "pay" => Amount is > 0 and <= 10000,
            "move" => Amount != 0 && Amount > -cellCount && Amount < cellCount,
            "start" or "jail" => Amount == 0,
            _ => false
        };
}
