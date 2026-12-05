namespace Perimeter.Server.Matches;

internal sealed class ClassicMatch(IReadOnlyList<TileRule> board, MatchOptions options, MatchState state)
{
    public MatchState State { get; private set; } = state;
    private MatchPlayerState Current => State.Players[State.TurnIndex];
    private MatchDebt[] Debts => State.Debts ?? [];

    public static MatchState Create(IEnumerable<MatchSeat> seats, MatchOptions options) =>
        new(1, 0, MatchPhase.Roll, null, null, [],
            seats.OrderBy(seat => seat.Seat)
                .Select(seat => new MatchPlayerState(seat.Seat, seat.Team, 0, options.StartingCash, false)).ToArray(), []);

    public string? Act(int seat, MatchAction action, Func<DiceRoll> roll, int? position = null)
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
                return Roll(roll);
            case MatchAction.Buy when State.Phase == MatchPhase.Offer:
                if (!CanBuy(board[Current.Position])) return "insufficient_funds";
                Buy();
                return null;
            case MatchAction.End when State.Phase == MatchPhase.Offer:
                AfterLanding();
                if (State.Phase == MatchPhase.End) EndTurn();
                return null;
            case MatchAction.End when State.Phase == MatchPhase.End ||
                (State.Phase == MatchPhase.Roll && WaitingForJailPayment):
                EndTurn();
                return null;
            case MatchAction.Mortgage:
            case MatchAction.Redeem:
                return ChangeMortgage(position, action == MatchAction.Mortgage);
            default:
                return "invalid_match_action";
        }
    }

    private string? Roll(Func<DiceRoll> roll)
    {
        if (WaitingForJailPayment) return "jail_payment_due";
        var dice = Current.ReleaseRoll ?? roll();
        State = State with { LastRoll = dice };

        if (Current.Jailed)
        {
            if (Current.ReleaseRoll == null && !dice.IsDouble)
            {
                var attempts = Current.JailAttempts + 1;
                UpdateCurrent(Current with { JailAttempts = attempts });
                if (attempts < MatchOptions.JailAttemptLimit)
                {
                    State = State with { Phase = MatchPhase.End };
                    Log("jail_attempt", attempts);
                    return null;
                }

                if (Current.Balance < options.JailFee)
                {
                    UpdateCurrent(Current with { ReleaseRoll = dice });
                    Charge(options.JailFee, null);
                    State = State with { Phase = MatchPhase.End };
                    Log("jail_debt", options.JailFee);
                    return null;
                }

                Charge(options.JailFee, null);
                Log("jail_fee", options.JailFee);
            }

            ReleaseAndMove(dice);
            return null;
        }

        if (dice.IsDouble && State.Doubles > 0)
        {
            SendToJail("jail_double");
            return null;
        }

        if (dice.IsDouble) State = State with { Doubles = 1, RepeatRoll = true };
        Move(dice);
        return null;
    }

    private bool WaitingForJailPayment =>
        Current.ReleaseRoll != null && Debts.Any(debt => debt.Seat == Current.Seat && debt.CreditorSeat == null);

    private void ReleaseAndMove(DiceRoll dice)
    {
        Log("jail_release");
        UpdateCurrent(Current with { Jailed = false, JailAttempts = 0, ReleaseRoll = null });
        Move(dice);
    }

    private void SendToJail(string reason)
    {
        var position = Enumerable.Range(0, board.Count).First(index => board[index].EffectId == "penalty");
        UpdateCurrent(Current with { Position = position, Jailed = true, JailAttempts = 0, ReleaseRoll = null });
        Log(reason);
        EndTurn();
    }

    private void Move(DiceRoll roll)
    {
        var distance = Current.Position + roll.First + roll.Second;
        var position = distance % board.Count;
        var bonus = distance / board.Count * options.LapBonus;
        UpdateCurrent(Current with { Position = position, Balance = Current.Balance + bonus });
        SettleDebts();
        Log("roll", bonus);

        var tile = board[position];
        if (tile.EffectId == "send-to-penalty")
        {
            SendToJail("jail_tile");
            return;
        }

        var ownership = Array.Find(State.Properties, entry => entry.Position == position);
        if (tile.IsProperty && ownership == null)
        {
            State = State with { Phase = MatchPhase.Offer };
            return;
        }

        if (ownership is { Mortgaged: false } && tile.Rent > 0)
        {
            var owner = State.Players.Single(candidate => candidate.Seat == ownership.Seat);
            if (owner.Team != Current.Team) Charge(tile.Rent, owner.Seat);
        }

        AfterLanding();
    }

    private bool CanBuy(TileRule tile) =>
        Current.Balance >= tile.Price && !Debts.Any(debt => debt.Seat == Current.Seat);

    private void Buy()
    {
        var player = Current;
        var price = board[player.Position].Price;
        UpdateCurrent(player with { Balance = player.Balance - price });
        State = State with { Properties = [.. State.Properties, new PropertyOwner(player.Position, player.Seat)] };
        Log("buy", price);
        AfterLanding();
    }

    private void AfterLanding() => State = State with
    {
        Phase = State.RepeatRoll ? MatchPhase.Roll : MatchPhase.End,
        RepeatRoll = false
    };

    private string? ChangeMortgage(int? position, bool mortgage)
    {
        var index = Array.FindIndex(State.Properties, property =>
            property.Position == position && property.Seat == Current.Seat && property.Mortgaged != mortgage);
        if (index < 0) return "invalid_mortgage";

        var property = State.Properties[index];
        var value = Math.Max(1, board[property.Position].Price / 2);
        if (!mortgage && Current.Balance < value) return "insufficient_funds";

        State.Properties[index] = property with { Mortgaged = mortgage };
        UpdateCurrent(Current with { Balance = Current.Balance + (mortgage ? value : -value) });
        Log(mortgage ? "mortgage" : "redeem", value, property.Position);
        SettleDebts();
        if (State.Phase == MatchPhase.End && Current.ReleaseRoll is { } saved && !WaitingForJailPayment)
            ReleaseAndMove(saved);
        return null;
    }

    private void Charge(int amount, int? creditorSeat)
    {
        State = State with
        {
            Debts = [.. Debts, new MatchDebt(Current.Seat, creditorSeat, Current.Position, amount, State.Round + options.DebtGraceRounds)]
        };
        SettleDebts();
        var remaining = Debts.LastOrDefault(debt => debt.Seat == Current.Seat && debt.CreditorSeat == creditorSeat);
        if (remaining != null && creditorSeat.HasValue)
            Log("rent_debt", remaining.Amount);
    }

    private void SettleDebts()
    {
        if (Debts.Length == 0 || Current.Balance == 0) return;

        var outstanding = new List<MatchDebt>(Debts.Length);
        foreach (var debt in Debts)
        {
            if (debt.Seat != Current.Seat || Current.Balance == 0)
            {
                outstanding.Add(debt);
                continue;
            }

            var payment = Math.Min(Current.Balance, debt.Amount);
            UpdateCurrent(Current with { Balance = Current.Balance - payment });
            if (debt.CreditorSeat is { } seat)
            {
                var index = Array.FindIndex(State.Players, player => player.Seat == seat && !player.Eliminated);
                if (index >= 0)
                {
                    var creditor = State.Players[index];
                    State.Players[index] = creditor with { Balance = creditor.Balance + payment };
                    Log("rent", payment, debt.Position);
                }
            }
            if (payment < debt.Amount) outstanding.Add(debt with { Amount = debt.Amount - payment });
        }
        State = State with { Debts = outstanding.ToArray() };
    }

    private void EndTurn()
    {
        SettleDebts();
        if (Debts.Any(debt => debt.Seat == Current.Seat && debt.DueRound <= State.Round))
        {
            Eliminate(State.TurnIndex, "bankrupt");
            if (FinishIfOneTeamRemains()) return;
        }
        Advance();
    }

    private void Eliminate(int index, string reason)
    {
        var player = State.Players[index];
        State.Players[index] = player with { Balance = 0, Eliminated = true, Jailed = false, ReleaseRoll = null };
        State = State with
        {
            Properties = State.Properties.Where(property => property.Seat != player.Seat).ToArray(),
            Debts = Debts.Where(debt => debt.Seat != player.Seat).ToArray()
        };
        AddEvent(new MatchEvent(reason, player.Seat, player.Position, 0));
    }

    private void Advance()
    {
        var next = State.TurnIndex;
        do { next = (next + 1) % State.Players.Length; }
        while (State.Players[next].Eliminated);

        var nextRound = next <= State.TurnIndex;
        var round = State.Round + (nextRound ? 1 : 0);
        if (nextRound && options.RoundLimit > 0 && round > options.RoundLimit && Debts.Length == 0)
        {
            var totals = State.Players.Where(player => !player.Eliminated).GroupBy(player => player.Team)
                .ToDictionary(team => team.Key, team => team.Sum(player => player.Balance
                    + State.Properties.Where(property => property.Seat == player.Seat).Sum(PropertyEquity)));
            var best = totals.Values.Max();
            Finish(totals.Where(total => total.Value == best).Select(total => total.Key));
            return;
        }

        State = State with { TurnIndex = next, Round = round, Phase = MatchPhase.Roll, Doubles = 0, RepeatRoll = false };
        SettleDebts();
    }

    private int PropertyEquity(PropertyOwner property)
    {
        var price = board[property.Position].Price;
        return property.Mortgaged ? price - Math.Max(1, price / 2) : price;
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

    private void UpdateCurrent(MatchPlayerState player) => State.Players[State.TurnIndex] = player;

    private void Log(string kind, int amount = 0, int? position = null) =>
        AddEvent(new MatchEvent(kind, Current.Seat, position ?? Current.Position, amount));

    private void AddEvent(MatchEvent entry)
    {
        var events = State.RecentEvents ?? (State.LastEvent == null ? [] : [State.LastEvent]);
        State = State with { LastEvent = entry, RecentEvents = [.. events.TakeLast(7), entry] };
    }
}

internal enum MatchPhase { Roll, Offer, End, Finished }
internal enum MatchAction { Roll, Buy, End, Forfeit, Mortgage, Redeem }
internal sealed record MatchSeat(int Seat, int Team);
internal sealed record DiceRoll(int First, int Second)
{
    public bool IsDouble => First == Second;
}
internal sealed record MatchPlayerState(int Seat, int Team, int Position, int Balance, bool Eliminated,
    bool Jailed = false, int JailAttempts = 0, DiceRoll? ReleaseRoll = null);
internal sealed record PropertyOwner(int Position, int Seat, bool Mortgaged = false);
internal sealed record MatchEvent(string Kind, int Seat, int Position, int Amount);
internal sealed record MatchDebt(int Seat, int? CreditorSeat, int Position, int Amount, int DueRound);
internal sealed record MatchState(int Round, int TurnIndex, MatchPhase Phase, DiceRoll? LastRoll, MatchEvent? LastEvent,
    PropertyOwner[] Properties, MatchPlayerState[] Players, int[] Winners, int Doubles = 0, bool RepeatRoll = false,
    MatchDebt[]? Debts = null, MatchEvent[]? RecentEvents = null);
