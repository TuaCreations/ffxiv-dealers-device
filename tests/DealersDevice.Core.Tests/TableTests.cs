using DealersDevice.Core.Roulette;

namespace DealersDevice.Core.Tests;

public class TableTests
{
    private static RouletteTable Seated()
    {
        var t = new RouletteTable();
        Assert.True(t.SeatPlayer(1, "Aria Tide@Gilgamesh").Ok);
        Assert.True(t.SeatPlayer(2, "Kai Storm").Ok);
        return t;
    }

    [Fact]
    public void Traded_gil_lands_on_the_seat_by_name()
    {
        var t = Seated();
        var outcome = t.RecordTrade("Aria Tide", 500_000);
        Assert.Equal(TradeKind.BetGilIn, outcome.Kind);
        Assert.Equal(500_000, t.Seat(1).Unplaced);
    }

    [Fact]
    public void Trade_from_someone_unseated_waits_for_a_seat()
    {
        var t = Seated();
        Assert.Equal(TradeKind.Unmatched, t.RecordTrade("New Person", 100_000).Kind);
        Assert.True(t.AssignUnassignedTrade(0, 3).Ok);
        Assert.Equal("New Person", t.Seat(3).Player);
        Assert.Equal(100_000, t.Seat(3).Unplaced);
    }

    [Fact]
    public void Bets_cannot_exceed_traded_gil_or_max_bet()
    {
        var t = Seated();
        t.RecordTrade("Aria Tide", 150_000);
        Assert.False(t.PlaceBet(1, "17", 200_000, BetSource.Trade).Ok);
        Assert.True(t.PlaceBet(1, "17", 100_000, BetSource.Trade).Ok);
        Assert.False(t.PlaceBet(1, "17", 50_000, BetSource.Trade).Ok); // 150k on a single is over the 100k max
        Assert.True(t.PlaceBet(1, "17", 50_000, BetSource.Trade, overrideLimit: true).Ok);
        Assert.Equal(0, t.Seat(1).Unplaced);
    }

    [Fact]
    public void Undo_and_remove_give_the_gil_back()
    {
        var t = Seated();
        t.RecordTrade("Kai Storm", 1_000_000);
        t.PlaceBet(2, "Red", 600_000, BetSource.Trade);
        t.PlaceBet(2, "17", 100_000, BetSource.Trade);
        t.Undo();
        Assert.Equal(400_000, t.Seat(2).Unplaced);
        Assert.True(t.RemoveLastBetOn(2, "Red").Ok);
        Assert.Equal(1_000_000, t.Seat(2).Unplaced);
        Assert.Empty(t.Seat(2).Bets);
    }

    [Fact]
    public void Full_round_pays_by_the_multipliers()
    {
        var t = Seated();
        t.RecordTrade("Aria Tide", 1_000_000);
        t.PlaceBet(1, "17", 100_000, BetSource.Trade);
        t.PlaceBet(1, "Split 17/20", 200_000, BetSource.Trade);
        t.PlaceBet(1, "Red", 500_000, BetSource.Trade);
        t.RecordTrade("Kai Storm", 300_000);
        t.PlaceBet(2, "1st 12", 300_000, BetSource.Trade);

        Assert.False(t.ApplyRoll(17).Ok); // betting still open
        Assert.True(t.CloseBetting().Ok);
        Assert.False(t.PlaceBet(2, "Black", 1, BetSource.Trade).Ok);
        Assert.True(t.ApplyRoll(17).Ok);

        // 17 is black on the house board: single 36x and split 18x win, Red loses.
        Assert.Equal(100_000 * 36 + 200_000 * 18, t.Returned(1));
        Assert.Equal(0, t.Returned(2));
        Assert.False(t.CanClear);

        var pay = t.RecordTrade("Aria Tide", -3_000_000);
        Assert.Equal(TradeKind.Payout, pay.Kind);
        Assert.Equal(7_200_000 - 3_000_000, t.Owed(1));
        Assert.True(t.SettleToTab(1).Ok);
        Assert.Equal(4_200_000, t.Ledger.Balance("Aria Tide@Gilgamesh"));
        Assert.True(t.CanClear);

        Assert.True(t.ClearRound().Ok);
        Assert.Equal(2, t.Round);
        Assert.Equal(RoundPhase.Betting, t.Phase);
        Assert.Empty(t.Seat(1).Bets);
        Assert.Equal(200_000, t.Seat(1).Unplaced); // unplaced gil stays with the seat
        var summary = t.Summary();
        Assert.Equal(1_100_000, summary.Bet);
        Assert.Equal(-(7_200_000 - 1_100_000), summary.HouseNet);
    }

    [Fact]
    public void Tab_pays_for_bets_and_cash_outs_come_off_it()
    {
        var t = Seated();
        t.Ledger.Adjust("Kai Storm", 1_000_000, "Opening tab");
        Assert.False(t.PlaceBet(2, "Odd", 1_500_000, BetSource.Tab).Ok);
        Assert.True(t.PlaceBet(2, "Odd", 400_000, BetSource.Tab).Ok);
        Assert.Equal(600_000, t.Ledger.Balance("Kai Storm"));
        t.Undo();
        Assert.Equal(1_000_000, t.Ledger.Balance("Kai Storm"));

        var outcome = t.RecordTrade("Kai Storm", -250_000);
        Assert.Equal(TradeKind.CashOut, outcome.Kind);
        Assert.Equal(750_000, t.Ledger.Balance("Kai Storm"));
        Assert.False(t.Ledger.Adjust("Kai Storm", -1_000_000, "too much"));
    }

    [Fact]
    public void Free_play_needs_no_trade_and_owes_nothing()
    {
        var t = Seated();
        t.Seat(2).FreePlay = true;
        Assert.True(t.PlaceBet(2, "00", 100_000, BetSource.Trade).Ok);
        t.CloseBetting();
        t.ApplyRoll(Pockets.DoubleZero);
        Assert.Equal(3_600_000, t.Returned(2));
        Assert.Equal(0, t.Owed(2));
        Assert.True(t.CanClear);
        t.ClearRound();
        Assert.Equal(0, t.Summary().HouseNet);
    }

    [Fact]
    public void A_roll_can_be_discarded_until_someone_is_paid()
    {
        var t = Seated();
        t.RecordTrade("Aria Tide", 100_000);
        t.PlaceBet(1, "5", 100_000, BetSource.Trade);
        t.CloseBetting();
        t.ApplyRoll(5);
        Assert.True(t.DiscardRoll().Ok);
        Assert.Equal(RoundPhase.Closed, t.Phase);
        t.ApplyRoll(5);
        t.MarkPaid(1);
        Assert.False(t.DiscardRoll().Ok);
    }

    [Fact]
    public void Slip_is_placed_as_far_as_the_gil_goes()
    {
        var t = Seated();
        t.RecordTrade("Aria Tide", 300_000);
        var (placed, skipped) = t.PlaceSlip(1, [("17", 100_000), ("Red", 200_000), ("Black", 50_000)]);
        Assert.Equal(2, placed);
        Assert.Single(skipped);
    }
}
