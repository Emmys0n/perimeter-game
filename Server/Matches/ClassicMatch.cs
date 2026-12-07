using Perimeter.Server.Cosmetics;
using System.Text.Json.Serialization;

namespace Perimeter.Server.Matches;

internal sealed partial class ClassicMatch(IReadOnlyList<TileRule> board, MatchOptions options, MatchState state,
    string corner = "park", Func<int, int>? choose = null, IReadOnlyList<ChanceCard>? chanceCards = null, bool marketRules = false)
{
    public MatchState State { get; private set; } = state;
    private MatchPlayerState Current => State.Players[State.TurnIndex];
    private MatchDebt[] Debts => State.Debts ?? [];

    public static MatchState Create(IEnumerable<MatchSeat> seats, MatchOptions options, bool marketRules = false) =>
        new(1, 0, marketRules ? MatchPhase.Start : MatchPhase.Roll, null, null, [],
            seats.OrderBy(seat => seat.Seat)
                .Select(seat => new MatchPlayerState(seat.Seat, seat.Team, 0, options.StartingCash, false, Skins: seat.Skins)).ToArray(), []);

    public string? Act(int seat, MatchAction action, Func<DiceRoll> roll, int? position = null)
    {
        if (State.Phase == MatchPhase.Finished) return "match_finished";
        var playerIndex = Array.FindIndex(State.Players, player => player.Seat == seat && !player.Eliminated);
        if (playerIndex < 0) return "match_eliminated";

        if (action == MatchAction.Forfeit)
        {
            Eliminate(playerIndex, "forfeit");
            if (FinishIfOneTeamRemains()) return null;
            if (State.Auction != null) ContinueAuctionAfterForfeit(seat);
            else if (playerIndex == State.TurnIndex) Advance();
            return null;
        }

        if (State.Auction != null) return ActOnAuction(playerIndex, action, position);
        if (seat != State.ActionSeat) return "not_your_turn";
        if (action == MatchAction.PayDebt && marketRules) return PayDebt(playerIndex);
        if (State.Phase == MatchPhase.Start)
        {
            if (action != MatchAction.Start) return "invalid_match_action";
            State = State with { Phase = MatchPhase.Roll };
            Log("turn_started");
            return null;
        }

        switch (action)
        {
            case MatchAction.RoulettePlay when State.Phase == MatchPhase.Roulette:
                PlayRoulette();
                return null;
            case MatchAction.RoulettePass when State.Phase == MatchPhase.Roulette:
                AfterLanding();
                return null;
            case MatchAction.Roll when State.Phase == MatchPhase.Roll:
                return Roll(roll);
            case MatchAction.JailBuyout when State.Phase == MatchPhase.Roll && Current.Jailed:
                return BuyOutOfJail();
            case MatchAction.JailPay when State.Phase == MatchPhase.JailPayment:
                return PayRequiredJailFee();
            case MatchAction.Pay when State.Phase == MatchPhase.Payment && State.PaymentDue is { } payment:
                return ConfirmPayment(playerIndex, payment);
            case MatchAction.ConfirmEvent when State.Phase == MatchPhase.Event && State.PendingEvent is { } pending:
                ConfirmEvent(pending);
                return null;
            case MatchAction.Buy when State.Phase == MatchPhase.Offer:
                if (!CanBuy(board[Current.Position])) return "insufficient_funds";
                Buy();
                return null;
            case MatchAction.End when State.Phase == MatchPhase.Offer:
                if (marketRules) { StartAuction(); return null; }
                AfterLanding();
                if (State.Phase == MatchPhase.End) EndTurn();
                return null;
            case MatchAction.End when State.Phase == MatchPhase.End ||
                (State.Phase == MatchPhase.Roll && WaitingForJailPayment):
                if (marketRules) Log("turn_ended");
                EndTurn();
                return null;
            case MatchAction.Mortgage:
            case MatchAction.Redeem:
                return ChangeMortgage(playerIndex, position, action == MatchAction.Mortgage);
            case MatchAction.Improve when State.Phase is not (MatchPhase.Payment or MatchPhase.JailPayment):
                return ImproveProperty(position);
            case MatchAction.SellBranch:
                return SellBranch(playerIndex, position);
            default:
                return "invalid_match_action";
        }
    }

    private string? Roll(Func<DiceRoll> roll)
    {
        if (WaitingForJailPayment) return "jail_payment_due";
        var dice = Current.ReleaseRoll ?? roll();
        if (Current.ReleaseRoll == null)
        {
            State = State with { LastRoll = dice, LastRollSeat = Current.Seat, RollNumber = State.RollNumber + 1 };
            AddEvent(new MatchEvent("dice", Current.Seat, Current.Position, 0, Dice: dice));
        }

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

                if (marketRules)
                {
                    UpdateCurrent(Current with { ReleaseRoll = dice });
                    State = State with { Phase = MatchPhase.JailPayment };
                    Log("jail_due", options.JailFee);
                    return null;
                }

                if (Current.Balance < options.JailFee)
                {
                    UpdateCurrent(Current with { ReleaseRoll = dice });
                    Charge(options.JailFee, null, MatchDebtPurpose.Jail);
                    State = State with { Phase = MatchPhase.End };
                    Log("jail_debt", options.JailFee);
                    return null;
                }

                Charge(options.JailFee, null, MatchDebtPurpose.Jail);
                Log("jail_fee", options.JailFee);
            }

            ReleaseAndMove(dice);
            return null;
        }

        var extraEligible = !State.AfterJailMove && dice.IsDouble;
        State = State with { AfterJailMove = false };
        if (extraEligible && State.Doubles > 0)
        {
            if (marketRules) RequireEvent(new MatchPendingEvent("jail_double", "Два дубля подряд"));
            else SendToJail("jail_double");
            return null;
        }

        if (extraEligible) State = State with { Doubles = 1, RepeatRoll = true };
        Move(dice);
        if (extraEligible && State.Doubles == 1 && State.Phase != MatchPhase.Finished && State.RecentEvents is { } events)
        {
            var lastRoll = Array.FindLastIndex(events, entry => entry.Kind == "dice");
            if (lastRoll >= 0) events[lastRoll] = events[lastRoll] with { ExtraRoll = true };
        }
        return null;
    }

    private bool WaitingForJailPayment =>
        Current.ReleaseRoll != null && Debts.Any(debt => debt.Seat == Current.Seat && debt.IsJailFee);

    private string? BuyOutOfJail()
    {
        if (WaitingForJailPayment) return "jail_payment_due";
        if (Current.Balance < options.JailFee || Debts.Any(debt => debt.Seat == Current.Seat)) return "insufficient_funds";

        if (marketRules) TransferPayment(State.TurnIndex, options.JailFee, Current.Position, null, MatchDebtPurpose.Jail);
        else Charge(options.JailFee, null, MatchDebtPurpose.Jail);
        Log("jail_fee", options.JailFee);
        if (marketRules) BeginReleaseMove();
        else { Release(); AfterLanding(); }
        return null;
    }

    private string? PayRequiredJailFee()
    {
        if (Current.Balance < options.JailFee) return "insufficient_funds";
        TransferPayment(State.TurnIndex, options.JailFee, Current.Position, null, MatchDebtPurpose.Jail);
        Log("jail_fee", options.JailFee);
        BeginReleaseMove();
        return null;
    }

    private void BeginReleaseMove()
    {
        Release();
        State = State with { Phase = MatchPhase.Roll, AfterJailMove = true, RepeatRoll = false, Doubles = 0 };
    }

    private void ReleaseAndMove(DiceRoll dice)
    {
        if (marketRules) { BeginReleaseMove(); return; }
        Release();
        if (board[Current.Position].EffectId == "detention-release") AfterLanding();
        else Move(dice);
    }

    private void Release()
    {
        Log("jail_release");
        UpdateCurrent(Current with { Jailed = false, JailAttempts = 0, ReleaseRoll = null });
    }

    private void SendToJail(string reason, string? title = null)
    {
        var position = Enumerable.Range(0, board.Count).First(index => board[index].IsDetention);
        UpdateCurrent(Current with { Position = position, Jailed = true, JailAttempts = 0, ReleaseRoll = null });
        Log(reason, title: title);
        if (marketRules)
            State = State with { Phase = MatchPhase.End, RepeatRoll = false, Doubles = 0 };
        else EndTurn();
    }

    private void Move(DiceRoll roll) => MoveBy(roll.First + roll.Second, true, "roll", dice: roll);

    private void MoveBy(int steps, bool allowChance, string kind, string? title = null, DiceRoll? dice = null)
    {
        var distance = Current.Position + steps;
        var position = (distance + board.Count) % board.Count;
        var completedLaps = steps > 0 ? distance / board.Count : 0;
        var bonus = completedLaps * options.LapBonus;
        if (marketRules && completedLaps > 0 && position == 0)
            bonus += MatchOptions.ExactStartBonus;
        UpdateCurrent(Current with { Position = position, Balance = Current.Balance + bonus });
        SettleLegacyDebts();
        AddEvent(new MatchEvent(kind, Current.Seat, position, bonus, title, dice, Steps: steps));
        ResolveLanding(allowChance);
    }

    private void ResolveLanding(bool allowChance)
    {
        var position = Current.Position;
        if (board[position].EffectId == "room-corner" || (position == 0 && board[position].EffectId == "park"))
        {
            if (corner == "roulette")
            {
                State = State with { Phase = MatchPhase.Roulette };
                return;
            }
            if (marketRules)
            {
                if (corner == "teleport") RequireTeleport("Телепорт", allowChance);
                else if (corner == "jackpot") RequireEvent(new MatchPendingEvent("jackpot", "Джекпот", State.Jackpot));
                else RequireEvent(new MatchPendingEvent("continue", "Парк"));
                return;
            }
            if (corner == "jackpot")
            {
                var jackpot = State.Jackpot;
                State = State with { Jackpot = 0 };
                Award(jackpot, "jackpot");
            }
            if (corner == "teleport")
            {
                position = ChooseTeleportDestination(position);
                UpdateCurrent(Current with { Position = position });
                Log("teleport");
            }
        }

        var tile = board[position];
        if (tile.EffectId is "send-to-penalty" or "detention" or "detention-release")
        {
            if (marketRules) RequireEvent(new MatchPendingEvent("jail_tile", tile.IsDetention ? "Тюрьма" : "Патруль"));
            else SendToJail("jail_tile");
            return;
        }

        if (tile.EffectId is "fee" or "diamond")
        {
            var amount = tile.Fee ?? options.BoardFee;
            if (marketRules && amount > 0)
            {
                RequirePayment(MatchDebtPurpose.BoardFee, [new(amount)]);
                return;
            }
            Charge(amount, null, MatchDebtPurpose.BoardFee);
        }
        if (tile.EffectId == "event" && allowChance && chanceCards is { Count: > 0 })
        {
            Log("chance_landing");
            DrawChance(chanceCards[Choose(chanceCards.Count)]);
            return;
        }

        var ownership = Array.Find(State.Properties, entry => entry.Position == position);
        if (tile.IsProperty && ownership == null)
        {
            State = State with { Phase = MatchPhase.Offer };
            return;
        }

        if (ownership is { Mortgaged: true }) Log("land_mortgaged");
        else if (ownership != null)
        {
            var owner = State.Players.Single(candidate => candidate.Seat == ownership.Seat);
            if (owner.Team != Current.Team)
            {
                var amount = RentQuote.For(board, ownership, State.Properties).ChargeFor(State.LastRoll);
                if (marketRules && amount > 0)
                {
                    RequirePayment(MatchDebtPurpose.Rent, [new(amount, owner.Seat)]);
                    return;
                }
                Charge(amount, owner.Seat, MatchDebtPurpose.Rent);
            }
        }

        AfterLanding();
    }

    private int Choose(int exclusiveUpperBound) =>
        (choose ?? throw new InvalidOperationException("The match needs a random outcome source."))(exclusiveUpperBound);

    private void PlayRoulette()
    {
        if (Choose(2) == 0)
        {
            if (marketRules)
            {
                RequireEvent(new MatchPendingEvent("roulette_win", "Выигрыш в рулетке", options.RouletteStake));
                return;
            }
            Award(options.RouletteStake, "roulette_win");
        }
        else if (marketRules)
        {
            RequirePayment(MatchDebtPurpose.Roulette, [new(options.RouletteStake)], "Проигрыш в рулетке");
            return;
        }
        else
        {
            Charge(options.RouletteStake, null, MatchDebtPurpose.Roulette);
            Log("roulette_loss", options.RouletteStake);
        }
        AfterLanding();
    }

    private void Award(int amount, string kind, string? title = null)
    {
        UpdateCurrent(Current with { Balance = Current.Balance + amount });
        Log(kind, amount, title: title);
        SettleLegacyDebts();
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

    private string? ChangeMortgage(int playerIndex, int? position, bool mortgage)
    {
        var player = State.Players[playerIndex];
        var index = Array.FindIndex(State.Properties, property =>
            property.Position == position && property.Seat == player.Seat && property.Mortgaged != mortgage);
        if (index < 0) return "invalid_mortgage";

        var property = State.Properties[index];
        var value = Math.Max(1, board[property.Position].Price / 2);
        if (!mortgage && player.Balance < value) return "insufficient_funds";

        State.Properties[index] = property with { Mortgaged = mortgage };
        State.Players[playerIndex] = player with { Balance = player.Balance + (mortgage ? value : -value) };
        AddEvent(new MatchEvent(mortgage ? "mortgage" : "redeem", player.Seat, property.Position, value));
        CollectFromPlayer(playerIndex);
        return null;
    }

    private string? ImproveProperty(int? position)
    {
        var index = Array.FindIndex(State.Properties, property => property.Position == position && property.Seat == Current.Seat);
        if (index < 0) return "invalid_branch";

        var property = State.Properties[index];
        var tile = board[property.Position];
        var error = BranchRules.BuildBlocker(board, State, property, marketRules);
        if (error != null) return error;

        State.Properties[index] = property with { Level = property.Level + 1 };
        if (marketRules) State = State with { BuiltGroups = [.. State.BuiltGroups ?? [], tile.Group!] };
        UpdateCurrent(Current with { Balance = Current.Balance - tile.BranchCost });
        Log("improve", tile.BranchCost, property.Position);
        return null;
    }

    private string? SellBranch(int playerIndex, int? position)
    {
        var player = State.Players[playerIndex];
        var index = Array.FindIndex(State.Properties, property => property.Position == position && property.Seat == player.Seat);
        if (index < 0) return "invalid_branch_sale";
        var property = State.Properties[index];
        var amount = BranchRules.SalePrice(board[property.Position], property);
        if (amount == 0) return "invalid_branch_sale";
        State.Properties[index] = property with { Level = property.Level - 1 };
        State.Players[playerIndex] = player with { Balance = player.Balance + amount };
        AddEvent(new MatchEvent("sell_branch", player.Seat, property.Position, amount));
        CollectFromPlayer(playerIndex);
        return null;
    }

    private void CollectFromPlayer(int playerIndex)
    {
        if (marketRules) return;
        SettleDebts(playerIndex);
        if (playerIndex == State.TurnIndex && State.Phase == MatchPhase.End && Current.ReleaseRoll is { } saved && !WaitingForJailPayment)
            ReleaseAndMove(saved);
    }

    private void Charge(int amount, int? creditorSeat, MatchDebtPurpose purpose)
    {
        if (amount <= 0) return;
        State = State with
        {
            Debts = [.. Debts, new MatchDebt(Current.Seat, creditorSeat, Current.Position, amount,
                State.Round + options.DebtGraceRounds, purpose)]
        };
        SettleDebts(State.TurnIndex);
        var remaining = Debts.LastOrDefault(debt => debt.Seat == Current.Seat && debt.CreditorSeat == creditorSeat
            && debt.Purpose == purpose);
        if (remaining != null)
        {
            if (purpose == MatchDebtPurpose.Rent) Log("rent_debt", remaining.Amount);
            if (purpose == MatchDebtPurpose.BoardFee) Log("fee_debt", remaining.Amount);
        }
    }

    private void SettleLegacyDebts()
    {
        if (!marketRules) SettleDebts(State.TurnIndex);
    }

    private string? PayDebt(int playerIndex)
    {
        var player = State.Players[playerIndex];
        var amount = Debts.Where(debt => debt.Seat == player.Seat).Sum(debt => debt.Amount);
        if (amount == 0) return "invalid_match_action";
        if (player.Balance < amount) return "insufficient_funds";
        SettleDebts(playerIndex);
        AddEvent(new MatchEvent("debt_paid", player.Seat, player.Position, amount));
        if (playerIndex == State.TurnIndex && player.ReleaseRoll != null && !WaitingForJailPayment &&
            State.Phase is MatchPhase.Roll or MatchPhase.End)
            BeginReleaseMove();
        return null;
    }

    private void SettleDebts(int playerIndex)
    {
        if (Debts.Length == 0 || State.Players[playerIndex].Balance == 0) return;

        var outstanding = new List<MatchDebt>(Debts.Length);
        foreach (var debt in Debts)
        {
            var player = State.Players[playerIndex];
            if (debt.Seat != player.Seat || player.Balance == 0)
            {
                outstanding.Add(debt);
                continue;
            }

            var payment = Math.Min(player.Balance, debt.Amount);
            TransferPayment(playerIndex, payment, debt.Position, debt.CreditorSeat, debt.Purpose);
            if (payment < debt.Amount) outstanding.Add(debt with { Amount = debt.Amount - payment });
        }
        State = State with { Debts = outstanding.ToArray() };
    }

    private void EndTurn()
    {
        SettleLegacyDebts();
        if (!BankruptcyEndsMatch()) Advance();
    }

    private bool BankruptcyEndsMatch()
    {
        if (!Debts.Any(debt => debt.Seat == Current.Seat && debt.DueRound <= State.Round)) return false;
        Eliminate(State.TurnIndex, "bankrupt");
        return FinishIfOneTeamRemains();
    }

    private void Eliminate(int index, string reason)
    {
        var player = State.Players[index];
        State.Players[index] = player with { Balance = 0, Eliminated = true, Jailed = false, ReleaseRoll = null };
        State = State with
        {
            Properties = State.Properties.Where(property => property.Seat != player.Seat).ToArray(),
            Debts = Debts.Where(debt => debt.Seat != player.Seat && debt.CreditorSeat != player.Seat).ToArray(),
            Trades = PendingTrades.Where(trade => !trade.Involves(player.Seat)).ToArray()
        };
        AddEvent(new MatchEvent(reason, player.Seat, player.Position, 0));
        RemovePaymentParticipant(player.Seat);
    }

    private void Advance()
    {
        while (true)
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

            State = State with { TurnIndex = next, Round = round, Phase = marketRules ? MatchPhase.Start : MatchPhase.Roll,
                Doubles = 0, RepeatRoll = false,
                AfterJailMove = false, PendingRent = null, PendingPayment = null, PendingEvent = null, BuiltGroups = null };
            SettleLegacyDebts();
            if (Current.TurnsToSkip == 0) return;
            UpdateCurrent(Current with { TurnsToSkip = Current.TurnsToSkip - 1 });
            Log("turn_skipped");
            if (BankruptcyEndsMatch()) return;
        }
    }

    private int PropertyEquity(PropertyOwner property)
    {
        var tile = board[property.Position];
        var value = tile.ValueAtLevel(property.Level);
        return property.Mortgaged ? value - Math.Max(1, tile.Price / 2) : value;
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
            Winners = State.Players.Where(player => teams.Contains(player.Team)).Select(player => player.Seat).ToArray(),
            Trades = [], Auction = null, PendingRent = null, PendingPayment = null, PendingEvent = null, BuiltGroups = null
        };
    }

    private void UpdateCurrent(MatchPlayerState player) => State.Players[State.TurnIndex] = player;

    private void Log(string kind, int amount = 0, int? position = null, string? title = null) =>
        AddEvent(new MatchEvent(kind, Current.Seat, position ?? Current.Position, amount, title));

    private void AddEvent(MatchEvent entry) => State = State.Append(entry);
}

internal enum MatchPhase { Roll, Offer, End, Finished, Roulette, JailPayment, Auction, Payment, Event, Start }
internal enum MatchAction { Roll, Buy, End, Forfeit, Mortgage, Redeem, RoulettePlay, RoulettePass, Improve, JailBuyout,
    JailPay, AuctionBid, AuctionPass, Pay, ConfirmEvent, SellBranch, Start, PayDebt }
internal sealed record MatchSeat(int Seat, int Team, CosmeticSelection? Skins = null);
internal sealed record DiceRoll(int First, int Second)
{
    public bool IsDouble => First == Second;
}
internal sealed record MatchPlayerState(int Seat, int Team, int Position, int Balance, bool Eliminated,
    bool Jailed = false, int JailAttempts = 0, DiceRoll? ReleaseRoll = null, CosmeticSelection? Skins = null, int TurnsToSkip = 0);
internal sealed record PropertyOwner(int Position, int Seat, bool Mortgaged = false, int Level = 0);
internal sealed record MatchRentPayment(int CreditorSeat, int Amount);
internal sealed record MatchEvent(string Kind, int Seat, int Position, int Amount, string? Title = null, DiceRoll? Dice = null,
    bool ExtraRoll = false, int Steps = 0, int? RecipientSeat = null);
internal enum MatchDebtPurpose { Unspecified, Rent, Jail, BoardFee, Roulette, ChanceFee, ChancePayment, Birthday }
internal sealed record MatchDebt(int Seat, int? CreditorSeat, int Position, int Amount, int DueRound,
    MatchDebtPurpose Purpose = MatchDebtPurpose.Unspecified)
{
    public bool IsJailFee => CreditorSeat == null && Purpose is MatchDebtPurpose.Jail or MatchDebtPurpose.Unspecified;
}
internal sealed record MatchState(int Round, int TurnIndex, MatchPhase Phase, DiceRoll? LastRoll, MatchEvent? LastEvent,
    PropertyOwner[] Properties, MatchPlayerState[] Players, int[] Winners, int Doubles = 0, bool RepeatRoll = false,
    MatchDebt[]? Debts = null, MatchEvent[]? RecentEvents = null, int Jackpot = 0, MatchTrade[]? Trades = null,
    int NextTradeId = 1, int LastRollSeat = -1, long StartedAt = 0, long FinishedAt = 0, int RollNumber = 0,
    bool AfterJailMove = false, MatchAuction? Auction = null, MatchRentPayment? PendingRent = null,
    MatchPayment? PendingPayment = null, MatchPendingEvent? PendingEvent = null, string[]? BuiltGroups = null)
{
    [JsonIgnore]
    public int ActionSeat => Phase == MatchPhase.Finished ? -1
        : Auction?.BidderSeat ?? PaymentDue?.PayerSeat ?? Players[TurnIndex].Seat;

    [JsonIgnore]
    public MatchPayment? PaymentDue => PendingPayment ?? (PendingRent is { } rent
        ? new MatchPayment(MatchDebtPurpose.Rent, [new(rent.Amount, rent.CreditorSeat)]) : null);

    public MatchState Append(MatchEvent entry)
    {
        var events = RecentEvents ?? (LastEvent == null ? [] : [LastEvent]);
        return this with { LastEvent = entry.Kind == "chat" ? LastEvent : entry, RecentEvents = [.. events.TakeLast(39), entry] };
    }
}
