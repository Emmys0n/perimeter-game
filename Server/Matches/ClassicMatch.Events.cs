namespace Perimeter.Server.Matches;

internal sealed partial class ClassicMatch
{
    private void RequireEvent(MatchPendingEvent pending)
    {
        State = State with { Phase = MatchPhase.Event, PendingEvent = pending };
        Log("event_due", title: pending.Title);
    }

    private int ChooseTeleportDestination(int from)
    {
        var destination = Choose(board.Count - 1);
        return destination < from ? destination : destination + 1;
    }

    private void RequireTeleport(string title, bool allowChance) =>
        RequireEvent(new MatchPendingEvent("teleport", title, Destination: ChooseTeleportDestination(Current.Position),
            AllowChance: allowChance));

    private void ConfirmEvent(MatchPendingEvent pending)
    {
        State = State with { PendingEvent = null };
        switch (pending.Kind)
        {
            case "credit":
                Award(pending.Amount, "chance_credit", pending.Title);
                break;
            case "collect":
                var charges = OpponentIndexes().OrderBy(TurnDistance).Select(index =>
                    new MatchPaymentCharge(pending.Amount, Current.Seat, State.Players[index].Seat)).ToArray();
                if (charges.Length == 0) break;
                RequirePayment(MatchDebtPurpose.Birthday, charges, pending.Title);
                return;
            case "jackpot":
                State = State with { Jackpot = 0 };
                Award(pending.Amount, "jackpot");
                break;
            case "roulette_win":
                Award(pending.Amount, "roulette_win");
                break;
            case "teleport":
                UpdateCurrent(Current with { Position = pending.Destination });
                Log("teleport", title: pending.Title);
                ResolveLanding(pending.AllowChance);
                return;
            case "move" or "reverse":
                MoveBy(pending.Steps, false, "chance_move", pending.Title);
                return;
            case "jail":
                SendToJail("chance_jail", pending.Title);
                return;
            case "jail_tile" or "jail_double":
                SendToJail(pending.Kind, pending.Title);
                return;
            case "skip":
                UpdateCurrent(Current with { TurnsToSkip = Current.TurnsToSkip + 1 });
                Log("chance_skip", title: pending.Title);
                break;
            case "repair_free":
                Log("chance_repair_free", title: pending.Title);
                break;
            case "continue":
                Log("event_confirmed", title: pending.Title);
                break;
            default:
                throw new InvalidOperationException($"Unknown pending event '{pending.Kind}'.");
        }
        AfterLanding();
    }

    private int TurnDistance(int index) => (index - State.TurnIndex + State.Players.Length) % State.Players.Length;
}

internal sealed record MatchPendingEvent(string Kind, string Title, int Amount = 0, int Destination = -1, int Steps = 0,
    bool AllowChance = false);
