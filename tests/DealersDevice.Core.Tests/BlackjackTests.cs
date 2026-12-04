using DealersDevice.Core.Blackjack;
using DealersDevice.Core.Chat;
using DealersDevice.Core.Roulette;
using Xunit;

namespace DealersDevice.Core.Tests;

public class BlackjackTests
{
    private static Card C(int rank, Suit suit = Suit.Spades) => new(rank, suit);

    private static BlackjackTable Table(params (int Seat, long Bet)[] bets)
    {
        var t = new BlackjackTable();
        foreach (var (seat, bet) in bets)
        {
            Assert.True(t.SeatPlayer(seat, $"Player {seat}").Ok);
            t.RecordTrade($"Player {seat}", bet * 3);
            Assert.True(t.PlaceBet(seat, bet).Ok);
        }
        Assert.True(t.CloseBets().Ok);
        return t;
    }

    private static void Deal(BlackjackTable t, params int[] ranks)
    {
        foreach (var r in ranks)
            Assert.True(t.ApplyCard(C(r)).Ok, $"card {r}");
    }

    [Theory]
    [InlineData(new[] { 1, 13 }, 21, true)]
    [InlineData(new[] { 1, 6 }, 17, true)]
    [InlineData(new[] { 1, 6, 10 }, 17, false)]
    [InlineData(new[] { 1, 1, 9 }, 21, true)]
    [InlineData(new[] { 12, 11, 2 }, 22, false)]
    public void HandTotals(int[] ranks, int total, bool soft)
    {
        Assert.Equal((total, soft), HandMath.Evaluate(ranks.Select(r => C(r))));
    }

    [Fact]
    public void CardsParseBack()
    {
        foreach (var suit in Enum.GetValues<Suit>())
            for (var r = 1; r <= 13; r++)
            {
                Assert.True(Card.TryParse(C(r, suit).ToString(), out var c));
                Assert.Equal(C(r, suit), c);
            }
        Assert.True(Card.TryParse("10H", out var lettered));
        Assert.Equal(C(10, Suit.Hearts), lettered);
        Assert.True(BjPostParser.TryParse(Card.WithSuitLetters("[Blackjack] Dealer draws K♦, total 10."), out var post));
        Assert.Equal(C(13, Suit.Diamonds), ((BjPost.Card)post).Drawn);
        Assert.False(Card.TryParse("1♠", out _));
        Assert.False(Card.TryParse("7X", out _));
    }

    [Fact]
    public void BetLimitsUseTenKSteps()
    {
        var rules = new BlackjackRules();
        Assert.Null(rules.CheckBet(10_000, "a"));
        Assert.NotNull(rules.CheckBet(15_000, "a"));
        Assert.NotNull(rules.CheckBet(1_010_000, "a"));
        rules.VipMaxBets["Big Spender"] = 5_000_000;
        Assert.Null(rules.CheckBet(3_000_000, "Big Spender@Gilgamesh"));
    }

    [Fact]
    public void BetComesFromTradeThenTab()
    {
        var t = new BlackjackTable();
        t.SeatPlayer(1, "Aria");
        t.SharedLedger().Adjust("Aria", 500_000, "test");
        Assert.True(t.PlaceBet(1, 100_000).Ok);
        Assert.Equal(400_000, t.SharedLedger().Balance("Aria"));
        t.RecordTrade("Aria", 50_000);
        Assert.True(t.PlaceBet(1, 50_000).Ok);
        Assert.Equal(0, t.Seat(1).Unplaced);
        Assert.Equal(150_000, t.Seat(1).TotalBet);
        Assert.True(t.ClearBet(1).Ok);
        Assert.Equal(500_000, t.SharedLedger().Balance("Aria"));
        Assert.Equal(50_000, t.Seat(1).Unplaced);
    }

    [Fact]
    public void DealOrderIsDealerThenTwoCardsPerSeat()
    {
        var t = Table((1, 100_000), (3, 100_000));
        Deal(t, 7, 10, 6, 9, 8);
        Assert.Equal([C(7)], t.DealerCards);
        Assert.Equal([C(10), C(6)], t.Seat(1).Hands[0].Cards);
        Assert.Equal([C(9), C(8)], t.Seat(3).Hands[0].Cards);
        Assert.Equal(BjPhase.PlayerTurns, t.Phase);
        Assert.Equal(1, t.State.ActiveSeat);
    }

    [Fact]
    public void NaturalPaysTwoAndAHalfAtOnce()
    {
        var t = Table((1, 100_000), (2, 100_000));
        Deal(t, 7, 1, 12, 9, 8);
        Assert.Contains(t.Events, e => e is BjEvent.Natural { Seat: 1, Returned: 250_000 });
        Assert.Equal(250_000, t.Owed(1));
        // Seat 1 is done, so seat 2 plays first.
        Assert.Equal(2, t.State.ActiveSeat);
    }

    [Fact]
    public void HitBustAndDealerPlay()
    {
        var t = Table((1, 100_000), (2, 100_000));
        Deal(t, 6, 10, 6, 10, 8);
        Deal(t, 9); // seat 1 hits 16 + 9 = 25
        Assert.Contains(t.Events, e => e is BjEvent.Bust { Seat: 1, Total: 25 });
        Assert.Equal(2, t.State.ActiveSeat);
        Assert.True(t.Stand().Ok); // seat 2 on 18
        Assert.Equal(BjPhase.DealerTurn, t.Phase);
        Deal(t, 10, 5); // dealer 6 + 10 + 5 = 21
        Assert.Equal(BjPhase.Settled, t.Phase);
        Assert.Equal(HandResult.Lose, t.Seat(2).Hands[0].Result);
        Assert.Equal(0, t.Owed(1));
        Assert.Equal(0, t.Owed(2));
    }

    [Fact]
    public void TwentyOneStandsByItself()
    {
        var t = Table((1, 100_000));
        Deal(t, 6, 5, 6, 10);
        Assert.Equal(BjPhase.DealerTurn, t.Phase);
        Deal(t, 10, 1); // dealer 6 + 10 + A = 17 hard
        Assert.Equal(BjPhase.Settled, t.Phase);
        Assert.Equal(200_000, t.Owed(1));
    }

    [Fact]
    public void SoftSeventeenWaitsForTheDealer()
    {
        var t = Table((1, 100_000));
        Deal(t, 1, 10, 8);
        t.Stand();
        Deal(t, 6);
        Assert.True(t.State.AwaitingSoft17);
        Assert.True(t.DealerStand().Ok);
        Assert.Equal(HandResult.Win, t.Seat(1).Hands[0].Result);

        var t2 = Table((1, 100_000));
        Deal(t2, 1, 10, 8);
        t2.Stand();
        Deal(t2, 6);
        Deal(t2, 3); // dealer hits soft 17 and gets 20
        Assert.Equal(HandResult.Lose, t2.Seat(1).Hands[0].Result);
    }

    [Fact]
    public void PushReturnsTheBetOrLeavesItOnTheTable()
    {
        var t = Table((1, 100_000));
        Deal(t, 10, 10, 8);
        t.Stand();
        Deal(t, 8);
        Assert.Equal(HandResult.Push, t.Seat(1).Hands[0].Result);
        var before = t.Seat(1).Unplaced;
        Assert.True(t.LeaveOnTable(1).Ok);
        Assert.Equal(before + 100_000, t.Seat(1).Unplaced);
        Assert.True(t.CanClear);
    }

    [Fact]
    public void DoubleDownTakesOneCardAndStands()
    {
        var t = Table((1, 100_000));
        Deal(t, 9, 5, 6);
        Assert.True(t.Can(BjAction.DoubleDown));
        Assert.True(t.DoubleDown().Ok);
        Assert.Equal(200_000, t.Seat(1).Hands[0].Bet);
        Deal(t, 2); // 13, forced to stand
        Assert.Equal(BjPhase.DealerTurn, t.Phase);
        Deal(t, 10); // dealer 19
        Assert.Equal(0, t.Owed(1));
    }

    [Fact]
    public void DoubleNotAllowedAfterThreeCards()
    {
        var t = Table((1, 100_000));
        Deal(t, 9, 2, 3, 4);
        Assert.False(t.Can(BjAction.DoubleDown));
    }

    [Fact]
    public void SplitOnlySameRank()
    {
        var t = Table((1, 100_000));
        Deal(t, 9, 10, 11);
        Assert.False(t.Can(BjAction.Split));

        var t2 = Table((1, 100_000));
        Deal(t2, 9, 8, 8);
        Assert.True(t2.Split().Ok);
        Assert.Equal(2, t2.Seat(1).Hands.Count);
        Assert.Equal(200_000, t2.Seat(1).TotalBet);
        Assert.True(t2.WantsCard);
        Deal(t2, 3); // hand 1: 8 + 3 = 11
        Assert.False(t2.Can(BjAction.Split));
        Assert.False(t2.Can(BjAction.DoubleDown));
        Deal(t2, 10); // 21 stands
        Assert.Equal(1, t2.State.ActiveHand);
        Deal(t2, 1); // hand 2: 8 + A = soft 19
        Assert.False(t2.Seat(1).Hands[1].IsNatural());
        Assert.True(t2.Stand().Ok);
        Assert.Equal(BjPhase.DealerTurn, t2.Phase);
        Deal(t2, 9); // dealer 18
        Assert.Equal(400_000, t2.Owed(1));
    }

    [Fact]
    public void SplitTenValueAceIsNotANatural()
    {
        var t = Table((1, 100_000));
        Deal(t, 9, 1, 1);
        t.Split();
        Deal(t, 13);
        Assert.Equal(HandResult.Pending, t.Seat(1).Hands[0].Result);
        Assert.True(t.Seat(1).Hands[0].Stood);
    }

    [Fact]
    public void DealerNaturalBeatsEverythingButANatural()
    {
        var t = Table((1, 100_000), (2, 100_000), (3, 100_000));
        Deal(t, 1, 1, 13, 10, 10, 9, 2);
        Assert.Equal(250_000, t.Owed(1));
        t.Stand(); // seat 2 on 20
        Assert.True(t.DoubleDown().Ok); // seat 3 doubles 11
        Deal(t, 10); // 21
        Deal(t, 12); // dealer A + Q
        Assert.Equal(BjPhase.Settled, t.Phase);
        Assert.Equal(HandResult.Natural, t.Seat(1).Hands[0].Result);
        Assert.Equal(HandResult.Lose, t.Seat(2).Hands[0].Result);
        Assert.Equal(HandResult.Lose, t.Seat(3).Hands[0].Result);
        Assert.Equal(250_000, t.Owed(1));
        Assert.Equal(0, t.Owed(3));
    }

    [Fact]
    public void AllBustSkipsTheDealer()
    {
        var t = Table((1, 100_000));
        Deal(t, 5, 10, 6, 10);
        Assert.Equal(BjPhase.Settled, t.Phase);
    }

    [Fact]
    public void UndoTakesBackACard()
    {
        var t = Table((1, 100_000));
        Deal(t, 5, 10, 6);
        t.Undo();
        Assert.Single(t.Seat(1).Hands[0].Cards);
        Deal(t, 7);
        Assert.Equal(17, t.Seat(1).Hands[0].Total());
    }

    [Fact]
    public void TabsAreSharedWithRoulette()
    {
        var roulette = new RouletteTable();
        var bj = new BlackjackTable();
        bj.UseLedger(roulette.Ledger);
        roulette.Ledger.Adjust("Aria", 300_000, "won at roulette");
        bj.SeatPlayer(1, "Aria");
        Assert.True(bj.PlaceBet(1, 100_000).Ok);
        Assert.Equal(200_000, roulette.Ledger.Balance("Aria"));
    }

    [Fact]
    public void PostsRoundTripIntoThePlayerView()
    {
        var t = new BlackjackTable();
        t.SeatPlayer(1, "Aria Tide@Gilgamesh");
        t.SeatPlayer(2, "Bo Stone@Jenova");
        t.RecordTrade("Aria Tide", 500_000);
        t.RecordTrade("Bo Stone", 500_000);
        var lines = new List<string> { BjPosts.BetsOpen(t.Round) };
        t.PlaceBet(1, 100_000);
        t.PlaceBet(2, 200_000);
        lines.Add(BjPosts.SeatBet(t.Seat(1)));
        lines.Add(BjPosts.SeatBet(t.Seat(2)));
        void Run(Func<OpResult> op)
        {
            Assert.True(op().Ok);
            lines.AddRange(BjPosts.For(t, t.Events));
        }
        Run(t.CloseBets);
        foreach (var c in new[] { C(9, Suit.Hearts), C(8, Suit.Clubs), C(8, Suit.Diamonds), C(1, Suit.Spades), C(13, Suit.Hearts) })
            Run(() => t.ApplyCard(c));
        // Seat 1 splits the 8s, seat 2 has blackjack.
        Run(() => t.Split());
        Run(() => t.ApplyCard(C(3)));
        Run(t.Stand);
        Run(() => t.ApplyCard(C(10, Suit.Clubs)));
        Run(t.Stand);
        Run(() => t.ApplyCard(C(8))); // dealer 17: hand 1 (11) loses, hand 2 (18) wins
        lines.Add(BjPosts.RoundOver(t.Round));

        var view = new BjView();
        int? natural = -1;
        view.NaturalShown += s => natural = s;
        foreach (var line in lines)
        {
            Assert.True(BjPostParser.TryParse(line, out var post), line);
            view.Apply(post);
        }
        Assert.Equal(2, natural);
        Assert.Equal([C(9, Suit.Hearts), C(8)], view.DealerCards);
        var aria = view.SeatOf("Aria Tide")!;
        Assert.Equal(2, aria.Hands.Count);
        Assert.Equal([C(8, Suit.Clubs), C(3)], aria.Hands[0].Cards);
        Assert.Equal([C(8, Suit.Diamonds), C(10, Suit.Clubs)], aria.Hands[1].Cards);
        Assert.Equal(200_000, aria.Result!.Bet);
        Assert.Equal(200_000, aria.Result.Returned);
        Assert.Equal(BjPhase.Settled, view.Phase);
        Assert.Equal(500_000, view.SeatOf("Bo Stone")!.Result!.Returned);
    }

    [Fact]
    public void PlayerViewKnowsWhichButtonsWork()
    {
        var view = new BjView();
        foreach (var line in new[]
        {
            "[Blackjack] Hand 1: bets are open! Trade your bet to the dealer.",
            "[Blackjack] Seat 1 (Aria Tide) bets 100k.",
            "[Blackjack] Hand 1: bets are closed. Dealing!",
            "[Blackjack] Dealer draws 9♥, total 9.",
            "[Blackjack] Seat 1 (Aria Tide) draws 8♣, total 8.",
            "[Blackjack] Seat 1 (Aria Tide) draws 8♦, total 16.",
            "[Blackjack] Seat 1 (Aria Tide), your turn on 16.",
        })
        {
            Assert.True(BjPostParser.TryParse(line, out var p), line);
            view.Apply(p);
        }
        Assert.True(view.Can(1, BjAction.Hit));
        Assert.True(view.Can(1, BjAction.Split));
        Assert.True(view.Can(1, BjAction.DoubleDown));
        Assert.False(view.Can(2, BjAction.Hit));
    }

    [Fact]
    public void AskPostsParse()
    {
        Assert.True(BjPostParser.TryParse(BjPosts.Ask(3, BjAction.DoubleDown), out var p));
        Assert.Equal(new BjPost.Ask(3, BjAction.DoubleDown), p);
    }

    [Theory]
    [InlineData("Random! 7", 7, null)]
    [InlineData("Random!  12", 12, null)]
    [InlineData("Random! 7 (out of 13)", 7, 13)]
    [InlineData("Random! (out of 13) 7", 7, 13)]
    [InlineData("Random! (1-13) 9", 9, 13)]
    [InlineData("Random! (1-13) \uE03E 8", 8, 13)]
    [InlineData("Random! (1-13) \uE03E 8 \uE04B", 8, 13)]
    public void DiceLinesParse(string text, int value, int? outOf)
    {
        Assert.True(RollParser.TryParse(text, out var roll));
        Assert.True(roll.IsDice);
        Assert.Equal(value, roll.Value);
        Assert.Equal(outOf, roll.OutOf);
    }

    [Fact]
    public void RandomLinesStillParse()
    {
        Assert.True(RollParser.TryParse("Random! You roll a 17 (out of 38).", out var roll));
        Assert.False(roll.IsDice);
        Assert.True(roll.IsSelf);
    }

    [Fact]
    public void MacrosSendLinesAndWait()
    {
        var steps = Macros.Parse("/scheme\n/p hi {player}\n/wait 2\nplain line <wait.3>\n/micon \"Blackjack\"",
            new Dictionary<string, string> { ["player"] = "Aria" });
        Assert.Equal(
        [
            MacroStep.Send("/scheme"),
            MacroStep.Send("/p hi Aria"),
            MacroStep.Wait(2),
            MacroStep.Send("/p plain line"),
            MacroStep.Wait(3),
        ], steps);
        Assert.Equal(Macros.Names.Count, Macros.Defaults.Count);
    }
}
