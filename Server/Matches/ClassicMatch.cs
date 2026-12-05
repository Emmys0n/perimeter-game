namespace Perimeter.Server.Matches;

internal sealed class ClassicMatch(IReadOnlyList<TileRule> board, MatchOptions options, MatchState state)
{
    public MatchState State { get; private set; } = state;
    private MatchPlayerState Current => State.Players[State.TurnIndex];

    public static MatchState Create(IEnumerable<MatchSeat> seats, MatchOptions options) =>
        new(1, 0, MatchPhase.Roll, null, null, [],
            seats.OrderBy(seat => seat.Seat)
                .Select(seat => new MatchPlayerState(seat.Seat, seat.Team, 0, options.StartingCash, false)).ToArray(), []);

    public string? Act(int seat, MatchAction action, Func<DiceRoll> roll)
    {
        if (State.Phase == MatchPhase.Finished) return "match_finished";
        var playerIndex = Array.FindIndex(State.Players, player => player.Seat == seat && !player.Eliminated);
        if (playerIndex < 0) return "match_eliminated";

        if (action == MatchAction.Forfeit)
        {
            Eliminate(playerIndex, "forfeit");
            if (!FinishIfOneTeamRemains() && playerIndex == State.TurnIndex)
                Advance();
            return null;
        }

        if (playerIndex != State.TurnIndex) return "not_your_turn";
        switch (action)
        {
            case MatchAction.Roll when State.Phase == MatchPhase.Roll:
                Move(roll());
                return null;
            case MatchAction.Buy when State.Phase == MatchPhase.Offer:
                Buy();
                return null;
            case MatchAction.End when State.Phase is MatchPhase.Offer or MatchPhase.End:
                Advance();
                return null;
            default:
                return "invalid_match_action";
        }
    }

    private void Move(DiceRoll roll)
    {
        var player = Current;
        var distance = player.Position + roll.First + roll.Second;
        var position = distance % board.Count;
        var bonus = distance / board.Count * options.LapBonus;
        State.Players[State.TurnIndex] = player with { Position = position, Balance = player.Balance + bonus };
        State = State with
        {
            LastRoll = roll, Phase = MatchPhase.End,
            LastEvent = new MatchEvent("roll", player.Seat, position, bonus)
        };

        var tile = board[position];
        if (!tile.IsProperty) return;
        var ownership = Array.Find(State.Properties, entry => entry.Position == position);
        if (ownership == null)
        {
            if (Current.Balance >= tile.Price) State = State with { Phase = MatchPhase.Offer };
            return;
        }

        var ownerIndex = Array.FindIndex(State.Players, candidate => candidate.Seat == ownership.Seat);
        var owner = State.Players[ownerIndex];
        if (owner.Team == Current.Team || tile.Rent == 0) return;

        var payment = Math.Min(tile.Rent, Current.Balance);
        State.Players[ownerIndex] = owner with { Balance = owner.Balance + payment };
        State.Players[State.TurnIndex] = Current with { Balance = Current.Balance - payment };
        State = State with { LastEvent = new MatchEvent("rent", player.Seat, position, payment) };
        if (payment == tile.Rent) return;

        Eliminate(State.TurnIndex, "bankrupt", payment);
        if (!FinishIfOneTeamRemains()) Advance();
    }

    private void Buy()
    {
        var player = Current;
        var price = board[player.Position].Price;
        State.Players[State.TurnIndex] = player with { Balance = player.Balance - price };
        State = State with
        {
            Phase = MatchPhase.End,
            Properties = [.. State.Properties, new PropertyOwner(player.Position, player.Seat)],
            LastEvent = new MatchEvent("buy", player.Seat, player.Position, price)
        };
    }

    private void Eliminate(int index, string reason, int paid = 0)
    {
        var player = State.Players[index];
        State.Players[index] = player with { Balance = 0, Eliminated = true };
        State = State with
        {
            Properties = State.Properties.Where(property => property.Seat != player.Seat).ToArray(),
            LastEvent = new MatchEvent(reason, player.Seat, player.Position, paid)
        };
    }

    private void Advance()
    {
        var next = State.TurnIndex;
        do { next = (next + 1) % State.Players.Length; }
        while (State.Players[next].Eliminated);

        var round = State.Round + (next <= State.TurnIndex ? 1 : 0);
        if (round > options.RoundLimit)
        {
            var totals = State.Players.Where(player => !player.Eliminated).GroupBy(player => player.Team)
                .ToDictionary(team => team.Key, team => team.Sum(player => player.Balance
                    + State.Properties.Where(property => property.Seat == player.Seat).Sum(property => board[property.Position].Price)));
            var best = totals.Values.Max();
            Finish(totals.Where(total => total.Value == best).Select(total => total.Key));
            return;
        }

        State = State with { TurnIndex = next, Round = round, Phase = MatchPhase.Roll, LastRoll = null };
    }

    private bool FinishIfOneTeamRemains()
    {
        var remaining = State.Players.Where(player => !player.Eliminated).Select(player => player.Team).Distinct().Take(2).ToArray();
        if (remaining.Length != 1) return false;
        Finish(remaining);
        return true;
    }

    private void Finish(IEnumerable<int> winningTeams)
    {
        var teams = winningTeams.ToHashSet();
        State = State with
        {
            Phase = MatchPhase.Finished,
            Winners = State.Players.Where(player => teams.Contains(player.Team)).Select(player => player.Seat).ToArray()
        };
    }
}

internal enum MatchPhase { Roll, Offer, End, Finished }
internal enum MatchAction { Roll, Buy, End, Forfeit }
internal sealed record MatchSeat(int Seat, int Team);
internal sealed record DiceRoll(int First, int Second);
internal sealed record MatchPlayerState(int Seat, int Team, int Position, int Balance, bool Eliminated);
internal sealed record PropertyOwner(int Position, int Seat);
internal sealed record MatchEvent(string Kind, int Seat, int Position, int Amount);
internal sealed record MatchState(int Round, int TurnIndex, MatchPhase Phase, DiceRoll? LastRoll, MatchEvent? LastEvent,
    PropertyOwner[] Properties, MatchPlayerState[] Players, int[] Winners);
