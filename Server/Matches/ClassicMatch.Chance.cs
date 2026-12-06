namespace Perimeter.Server.Matches;

internal sealed partial class ClassicMatch
{
    private void DrawChance(ChanceCard card)
    {
        if (!marketRules)
        {
            PlayLegacyChance(card);
            return;
        }

        var amount = card.AmountOptions is { } amounts ? amounts[Choose(amounts.Length)] : card.Amount;
        switch (card.Effect)
        {
            case "credit" or "collect" or "jail" or "skip":
                RequireEvent(new MatchPendingEvent(card.Effect, card.Title, amount));
                break;
            case "fee":
                RequirePayment(MatchDebtPurpose.ChanceFee, [new(amount)], card.Title);
                break;
            case "repair":
                var bill = State.Properties.Where(property => property.Seat == Current.Seat)
                    .Sum(property => property.Level == TileRule.MaximumBranchLevel ? card.MaxLevelAmount : property.Level * amount);
                if (bill > 0) RequirePayment(MatchDebtPurpose.ChanceFee, [new(bill)], card.Title);
                else RequireEvent(new MatchPendingEvent("repair_free", card.Title));
                break;
            case "teleport":
                RequireTeleport(card.Title, allowChance: false);
                break;
            case "reverse":
                var steps = -(State.LastRoll is { } dice ? dice.First + dice.Second : 0);
                RequireEvent(new MatchPendingEvent("reverse", card.Title, Steps: steps));
                break;
            case "pay":
                var recipients = OpponentIndexes().Select(index => new MatchPaymentCharge(amount, State.Players[index].Seat)).ToArray();
                if (recipients.Length > 0) RequirePayment(MatchDebtPurpose.ChancePayment, recipients, card.Title);
                else RequireEvent(new MatchPendingEvent("continue", card.Title));
                break;
            case "move" or "start":
                RequireEvent(new MatchPendingEvent("move", card.Title,
                    Steps: card.Effect == "start" ? board.Count - Current.Position : amount));
                break;
            default:
                throw new InvalidOperationException($"Unknown chance effect '{card.Effect}'.");
        }
    }

    private void PlayLegacyChance(ChanceCard card)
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
                CollectFromOpponents(card.Amount, card.Title);
                break;
            case "pay":
                PayOpponents(card);
                break;
            default:
                throw new InvalidOperationException($"Unknown chance effect '{card.Effect}'.");
        }

        AfterLanding();
    }

    private void CollectFromOpponents(int gift, string title)
    {
        var total = 0;
        foreach (var index in OpponentIndexes())
        {
            var opponent = State.Players[index];
            var amount = Math.Min(opponent.Balance, gift);
            State.Players[index] = opponent with { Balance = opponent.Balance - amount };
            total += amount;
        }
        Award(total, "chance_collect", title);
    }

    private void PayOpponents(ChanceCard card)
    {
        var recipients = OpponentIndexes().Select(index => State.Players[index].Seat).ToArray();
        foreach (var seat in recipients)
            Charge(card.Amount, seat, MatchDebtPurpose.ChancePayment);
        Log("chance_pay", card.Amount * recipients.Length, title: card.Title);
    }

    private IEnumerable<int> OpponentIndexes() => Enumerable.Range(0, State.Players.Length)
        .Where(index => !State.Players[index].Eliminated && State.Players[index].Team != Current.Team);
}

internal sealed record ChanceCard(string Id, string Title, string Effect, int Amount = 0,
    int[]? AmountOptions = null, int MaxLevelAmount = 0)
{
    public bool IsValid(int cellCount) => !string.IsNullOrWhiteSpace(Id) && !string.IsNullOrWhiteSpace(Title)
        && (AmountOptions == null || (Effect is "credit" or "fee" && Amount == 0 &&
            AmountOptions.Length >= 2 && AmountOptions.All(amount => amount is > 0 and <= 10000)))
        && (Effect == "repair" ? MaxLevelAmount is > 0 and <= 10000 : MaxLevelAmount == 0)
        && Effect switch
        {
            "credit" or "fee" => AmountOptions != null || Amount is > 0 and <= 10000,
            "collect" or "pay" or "repair" => Amount is > 0 and <= 10000,
            "move" => Amount != 0 && Amount > -cellCount && Amount < cellCount,
            "start" or "jail" or "teleport" or "reverse" or "skip" => Amount == 0,
            _ => false
        };
}
