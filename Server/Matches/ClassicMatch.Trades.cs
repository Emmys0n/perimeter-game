namespace Perimeter.Server.Matches;

internal sealed partial class ClassicMatch
{
    private MatchTrade[] PendingTrades => State.Trades ?? [];

    public string? ProposeTrade(int seat, int target, TradeSide offer, TradeSide request)
    {
        if (State.Phase == MatchPhase.Finished) return "match_finished";
        if (State.Auction != null) return "auction_in_progress";
        if (seat == target) return "invalid_trade";
        if (PendingTrades.Any(trade => trade.FromSeat == seat && trade.ToSeat == target))
            return "trade_already_pending";

        var from = FindActivePlayer(seat);
        var to = FindActivePlayer(target);
        if (from < 0 || to < 0) return "trade_player_unavailable";
        var error = ValidateTrade(from, to, offer, request);
        if (error != null) return error;

        var id = State.NextTradeId;
        State = State with
        {
            Trades = [.. PendingTrades, new MatchTrade(id, seat, target, offer, request)],
            NextTradeId = id + 1
        };
        return null;
    }

    public string? ResolveTrade(int seat, int id, bool accept)
    {
        if (State.Phase == MatchPhase.Finished) return "match_finished";
        if (State.Auction != null) return "auction_in_progress";
        var trade = Array.Find(PendingTrades, proposal => proposal.Id == id && proposal.Involves(seat));
        if (trade == null) return "trade_not_found";
        if (!accept)
        {
            RemoveTrade(trade.Id);
            return null;
        }

        if (trade.ToSeat != seat) return "trade_recipient_only";
        var fromIndex = FindActivePlayer(trade.FromSeat);
        var toIndex = FindActivePlayer(trade.ToSeat);
        if (fromIndex < 0 || toIndex < 0) return "trade_player_unavailable";
        var error = ValidateTrade(fromIndex, toIndex, trade.Offer, trade.Request);
        if (error != null) return error;

        var sender = State.Players[fromIndex];
        var recipient = State.Players[toIndex];
        var cash = trade.Offer.Cash - trade.Request.Cash;
        State.Players[fromIndex] = sender with { Balance = sender.Balance - cash };
        State.Players[toIndex] = recipient with { Balance = recipient.Balance + cash };
        State = State with
        {
            Properties = State.Properties.Select(property =>
            {
                if (trade.Offer.Properties.Contains(property.Position)) return property with { Seat = recipient.Seat };
                if (trade.Request.Properties.Contains(property.Position)) return property with { Seat = sender.Seat };
                return property;
            }).ToArray()
        };
        RemoveTrade(trade.Id);
        AddEvent(new MatchEvent("trade", recipient.Seat, recipient.Position, 0));
        if (trade.Involves(Current.Seat)) CollectFromPlayer(State.TurnIndex);
        return null;
    }

    private string? ValidateTrade(int fromIndex, int toIndex, TradeSide offer, TradeSide request)
    {
        if (!ValidSide(offer) || !ValidSide(request)) return "invalid_trade";
        var sender = State.Players[fromIndex];
        var recipient = State.Players[toIndex];
        if (!Owns(sender.Seat, offer.Properties) || !Owns(recipient.Seat, request.Properties)) return "trade_property_changed";
        if (marketRules && State.Properties.Any(property =>
            (offer.Properties.Contains(property.Position) || request.Properties.Contains(property.Position)) &&
            BranchRules.HasBranchesInGroup(board, State.Properties, property))) return "trade_branches";
        if (sender.Balance < offer.Cash || recipient.Balance < request.Cash) return "insufficient_funds";

        var offered = Value(offer);
        var requested = Value(request);
        if (offered == 0 && requested == 0) return "invalid_trade";
        if (sender.Team != recipient.Team && Math.Max(offered, requested) > 2 * Math.Min(offered, requested))
            return "unbalanced_trade";
        return null;
    }

    private int FindActivePlayer(int seat) => Array.FindIndex(State.Players, player => player.Seat == seat && !player.Eliminated);

    private bool ValidSide(TradeSide side) => side.Cash >= 0 && side.Properties.Length <= board.Count
        && side.Properties.Distinct().Count() == side.Properties.Length
        && side.Properties.All(position => position >= 0 && position < board.Count && board[position].IsProperty);

    private long Value(TradeSide side) => side.Cash + side.Properties.Sum(position => (long)board[position].Price);

    private bool Owns(int seat, int[] positions) =>
        positions.All(position => State.Properties.Any(property => property.Position == position && property.Seat == seat));

    private void RemoveTrade(int id) =>
        State = State with { Trades = PendingTrades.Where(trade => trade.Id != id).ToArray() };
}

internal sealed record TradeSide(int Cash, int[] Properties);
internal sealed record MatchTrade(int Id, int FromSeat, int ToSeat, TradeSide Offer, TradeSide Request)
{
    public bool Involves(int seat) => FromSeat == seat || ToSeat == seat;
}
