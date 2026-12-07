using System.Text.Json.Serialization;

namespace Perimeter.Server.Matches;

internal sealed partial class ClassicMatch
{
    private void RequirePayment(MatchDebtPurpose purpose, MatchPaymentCharge[] charges, string? title = null)
    {
        var payment = new MatchPayment(purpose, charges, title);
        State = State with { Phase = MatchPhase.Payment, PendingPayment = payment };
        Log(purpose == MatchDebtPurpose.Rent ? "rent_due" : "payment_due", payment.Amount, title: title);
    }

    private string? ConfirmPayment(MatchPayment payment)
    {
        if (Current.Balance < payment.Amount) return "insufficient_funds";
        foreach (var charge in payment.Charges)
            TransferPayment(State.TurnIndex, charge.Amount, Current.Position, charge.CreditorSeat, payment.Purpose);
        switch (payment.Purpose)
        {
            case MatchDebtPurpose.ChanceFee:
                Log("chance_fee_paid", payment.Amount, title: payment.Title);
                break;
            case MatchDebtPurpose.Roulette:
                Log("roulette_loss", payment.Amount);
                break;
        }
        State = State with { PendingPayment = null, PendingRent = null };
        AfterLanding();
        return null;
    }

    private void TransferPayment(int playerIndex, int amount, int position, int? creditorSeat, MatchDebtPurpose purpose)
    {
        var player = State.Players[playerIndex];
        State.Players[playerIndex] = player with { Balance = player.Balance - amount };
        if (creditorSeat is { } seat)
        {
            var index = FindActivePlayer(seat);
            if (index < 0) return;
            var creditor = State.Players[index];
            State.Players[index] = creditor with { Balance = creditor.Balance + amount };
            AddEvent(new MatchEvent(purpose == MatchDebtPurpose.ChancePayment ? "chance_payment" : "rent", player.Seat, position, amount));
        }
        else if (purpose == MatchDebtPurpose.BoardFee)
        {
            if (corner == "jackpot") State = State with { Jackpot = State.Jackpot + amount };
            AddEvent(new MatchEvent("board_fee", player.Seat, position, amount));
        }
    }

    private void RemovePaymentRecipient(int seat)
    {
        if (State.PaymentDue is not { } payment || !payment.Charges.Any(charge => charge.CreditorSeat == seat)) return;
        var charges = payment.Charges.Where(charge => charge.CreditorSeat != seat).ToArray();
        State = State with { PendingRent = null, PendingPayment = charges.Length > 0 ? payment with { Charges = charges } : null };
        if (charges.Length == 0) AfterLanding();
    }
}

internal sealed record MatchPaymentCharge(int Amount, int? CreditorSeat = null);

internal sealed record MatchPayment(MatchDebtPurpose Purpose, MatchPaymentCharge[] Charges, string? Title = null)
{
    [JsonIgnore]
    public int Amount => Charges.Sum(charge => charge.Amount);
}
