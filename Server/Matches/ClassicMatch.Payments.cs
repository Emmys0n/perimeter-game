using System.Text.Json.Serialization;

namespace Perimeter.Server.Matches;

internal sealed partial class ClassicMatch
{
    private void RequirePayment(MatchDebtPurpose purpose, MatchPaymentCharge[] charges, string? title = null) =>
        ShowPayment(new MatchPayment(purpose, charges, title));

    private void ShowPayment(MatchPayment payment)
    {
        State = State with { Phase = MatchPhase.Payment, PendingPayment = payment, PendingRent = null };
        var kind = payment.Purpose switch
        {
            MatchDebtPurpose.Rent => "rent_due",
            MatchDebtPurpose.Birthday => "birthday_due",
            _ => "payment_due"
        };
        AddEvent(new MatchEvent(kind, State.ActionSeat, Current.Position, payment.Amount, payment.Title,
            RecipientSeat: payment.Purpose == MatchDebtPurpose.Birthday ? payment.ActiveCharges[0].CreditorSeat : null));
    }

    private string? ConfirmPayment(int playerIndex, MatchPayment payment)
    {
        if (State.Players[playerIndex].Balance < payment.Amount) return "insufficient_funds";
        foreach (var charge in payment.ActiveCharges)
            TransferPayment(playerIndex, charge.Amount, Current.Position, charge.CreditorSeat, payment.Purpose);
        switch (payment.Purpose)
        {
            case MatchDebtPurpose.ChanceFee:
                Log("chance_fee_paid", payment.Amount, title: payment.Title);
                break;
            case MatchDebtPurpose.Roulette:
                Log("roulette_loss", payment.Amount);
                break;
        }
        ContinuePayment(payment, payment.Charges.Where(charge => charge.PayerSeat != payment.PayerSeat).ToArray());
        return null;
    }

    private void TransferPayment(int playerIndex, int amount, int position, int? creditorSeat, MatchDebtPurpose purpose)
    {
        var creditorIndex = creditorSeat is int seat ? FindActivePlayer(seat) : -1;
        if (creditorSeat.HasValue && creditorIndex < 0) return;

        var player = State.Players[playerIndex];
        State.Players[playerIndex] = player with { Balance = player.Balance - amount };
        if (creditorIndex >= 0)
        {
            var creditor = State.Players[creditorIndex];
            State.Players[creditorIndex] = creditor with { Balance = creditor.Balance + amount };
            var kind = purpose switch
            {
                MatchDebtPurpose.Birthday => "birthday_paid",
                MatchDebtPurpose.ChancePayment => "chance_payment",
                _ => "rent"
            };
            AddEvent(new MatchEvent(kind, player.Seat, position, amount,
                RecipientSeat: purpose == MatchDebtPurpose.Birthday ? creditorSeat : null));
        }
        else if (purpose == MatchDebtPurpose.BoardFee)
        {
            if (corner == "jackpot") State = State with { Jackpot = State.Jackpot + amount };
            AddEvent(new MatchEvent("board_fee", player.Seat, position, amount));
        }
    }

    private void RemovePaymentParticipant(int seat)
    {
        if (State.PaymentDue is not { } payment) return;
        var charges = payment.Charges.Where(charge => charge.CreditorSeat != seat && charge.PayerSeat != seat).ToArray();
        if (charges.Length == payment.Charges.Length) return;
        if (charges.Length > 0 && charges[0].PayerSeat == payment.PayerSeat)
            State = State with { PendingRent = null, PendingPayment = payment with { Charges = charges } };
        else
            ContinuePayment(payment, charges);
    }

    private void ContinuePayment(MatchPayment payment, MatchPaymentCharge[] remaining)
    {
        if (remaining.Length > 0)
        {
            ShowPayment(payment with { Charges = remaining });
            return;
        }
        State = State with { PendingPayment = null, PendingRent = null };
        AfterLanding();
    }
}

internal sealed record MatchPaymentCharge(int Amount, int? CreditorSeat = null, int? PayerSeat = null);

internal sealed record MatchPayment(MatchDebtPurpose Purpose, MatchPaymentCharge[] Charges, string? Title = null)
{
    [JsonIgnore]
    public int? PayerSeat => Charges[0].PayerSeat;
    [JsonIgnore]
    public MatchPaymentCharge[] ActiveCharges => Charges.Where(charge => charge.PayerSeat == PayerSeat).ToArray();
    [JsonIgnore]
    public int Amount => ActiveCharges.Sum(charge => charge.Amount);
}
