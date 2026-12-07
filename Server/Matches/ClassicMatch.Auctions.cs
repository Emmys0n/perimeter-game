namespace Perimeter.Server.Matches;

internal sealed partial class ClassicMatch
{
    private void StartAuction()
    {
        var position = Current.Position;
        var auction = new MatchAuction(position, Current.Seat, -1, 0, OpeningBid(position), [Current.Seat]);
        Log("auction_start", auction.NextBid);
        AdvanceAuction(auction, State.TurnIndex);
    }

    private string? ActOnAuction(int playerIndex, MatchAction action, int? position)
    {
        var auction = State.Auction!;
        var player = State.Players[playerIndex];
        if (player.Seat != auction.BidderSeat)
            return action is MatchAction.AuctionBid or MatchAction.AuctionPass ? "not_auction_bidder" : "auction_in_progress";
        if (action is MatchAction.Mortgage or MatchAction.Redeem)
            return ChangeMortgage(playerIndex, position, action == MatchAction.Mortgage);
        if (action == MatchAction.SellBranch) return SellBranch(playerIndex, position);
        if (action == MatchAction.Pay)
        {
            var debt = Debts.Where(item => item.Seat == player.Seat).Sum(item => item.Amount);
            if (debt == 0) return "invalid_match_action";
            if (player.Balance < debt) return "insufficient_funds";
            SettleDebts(playerIndex);
            AddEvent(new MatchEvent("auction_debt_paid", player.Seat, auction.Position, debt));
            return null;
        }
        if (action is not (MatchAction.AuctionBid or MatchAction.AuctionPass)) return "auction_in_progress";
        if (action == MatchAction.AuctionBid)
        {
            if (player.Balance < auction.NextBid || Debts.Any(debt => debt.Seat == player.Seat)) return "insufficient_funds";
            auction = auction with { HighestSeat = player.Seat, HighestBid = auction.NextBid,
                NextBid = auction.NextBid + MatchAuction.Increment };
            AddEvent(new MatchEvent("auction_bid", player.Seat, auction.Position, auction.HighestBid));
        }
        else
        {
            auction = auction with { PassedSeats = [.. auction.PassedSeats, player.Seat] };
            AddEvent(new MatchEvent("auction_pass", player.Seat, auction.Position, 0));
        }

        AdvanceAuction(auction, playerIndex);
        return null;
    }

    private void ContinueAuctionAfterForfeit(int seat)
    {
        var auction = State.Auction!;
        if (auction.HighestSeat == seat)
            auction = auction with { HighestSeat = -1, HighestBid = 0, NextBid = OpeningBid(auction.Position) };
        if (auction.BidderSeat == seat)
            AdvanceAuction(auction, Array.FindIndex(State.Players, player => player.Seat == seat));
        else
            State = State with { Auction = auction };
    }

    private int OpeningBid(int position) => board[position].Price + MatchAuction.Increment;

    private void AdvanceAuction(MatchAuction auction, int after)
    {
        for (var offset = 1; offset <= State.Players.Length; offset++)
        {
            var player = State.Players[(after + offset) % State.Players.Length];
            if (player.Eliminated || player.Seat == auction.HighestSeat || auction.PassedSeats.Contains(player.Seat)) continue;
            State = State with { Phase = MatchPhase.Auction, Auction = auction with { BidderSeat = player.Seat } };
            AddEvent(new MatchEvent("auction_offer", player.Seat, auction.Position, auction.NextBid));
            return;
        }

        if (auction.HighestSeat >= 0)
        {
            var winnerIndex = Array.FindIndex(State.Players, player => player.Seat == auction.HighestSeat);
            var winner = State.Players[winnerIndex];
            State.Players[winnerIndex] = winner with { Balance = winner.Balance - auction.HighestBid };
            State = State with { Properties = [.. State.Properties, new PropertyOwner(auction.Position, winner.Seat)] };
            AddEvent(new MatchEvent("auction_win", winner.Seat, auction.Position, auction.HighestBid));
        }
        else Log("auction_unsold", position: auction.Position);

        State = State with { Auction = null };
        if (Current.Eliminated) Advance();
        else
        {
            AfterLanding();
            if (State.Phase == MatchPhase.End) EndTurn();
        }
    }
}

internal sealed record MatchAuction(int Position, int BidderSeat, int HighestSeat, int HighestBid, int NextBid, int[] PassedSeats)
{
    public const int Increment = 100;
}
