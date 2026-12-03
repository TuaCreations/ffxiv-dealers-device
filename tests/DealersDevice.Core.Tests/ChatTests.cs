using DealersDevice.Core.Chat;
using DealersDevice.Core.Roulette;

namespace DealersDevice.Core.Tests;

public class ChatTests
{
    [Theory]
    [InlineData("Random! You roll a 17 (out of 38).", null, 17, 38)]
    [InlineData("Random! Aria Tide rolls a 38 (out of 38).", "Aria Tide", 38, 38)]
    [InlineData("Random! (out of 38) Aria Tide rolls a 8.", "Aria Tide", 8, 38)]
    [InlineData("Random! You roll an 11.", null, 11, null)]
    public void Reads_random_rolls(string text, string? who, int value, int? outOf)
    {
        Assert.True(RollParser.TryParse(text, out var roll));
        Assert.Equal(who, roll.Roller);
        Assert.Equal(value, roll.Value);
        Assert.Equal(outOf, roll.OutOf);
    }

    [Fact]
    public void Ignores_other_chat() => Assert.False(RollParser.TryParse("I roll for initiative, a 17!", out _));

    [Fact]
    public void Seat_posts_round_trip()
    {
        var t = new RouletteTable();
        t.SeatPlayer(2, "Aria Tide@Gilgamesh");
        t.RecordTrade("Aria Tide", 1_300_000);
        t.PlaceBet(2, "17", 100_000, BetSource.Trade);
        t.PlaceBet(2, "Split 17/20", 200_000, BetSource.Trade);
        t.PlaceBet(2, "Red", 1_000_000, BetSource.Trade);

        var lines = TablePosts.SeatBets(t.Seat(2));
        Assert.Equal(["[Roulette] Seat 2 (Aria Tide): 100k on 17, 200k on Split 17/20, 1m on Red"], lines);
        Assert.True(PostParser.TryParse("(Dealer) " + lines[0], out var post));
        var seat = Assert.IsType<TablePost.SeatBets>(post);
        Assert.Equal("Aria Tide", seat.Player);
        Assert.Equal([("17", 100_000L), ("Split 17/20", 200_000L), ("Red", 1_000_000L)], seat.Bets);
    }

    [Fact]
    public void Long_bet_lists_split_and_merge_back()
    {
        var t = new RouletteTable();
        t.SeatPlayer(1, "Aria Tide");
        t.Seat(1).FreePlay = true;
        foreach (var n in Enumerable.Range(1, 36))
            t.PlaceBet(1, n.ToString(), 1_000 + n, BetSource.Free);
        var lines = TablePosts.SeatBets(t.Seat(1));
        Assert.True(lines.Count > 1);
        Assert.All(lines, l => Assert.True(System.Text.Encoding.UTF8.GetByteCount(l) <= TablePosts.MaxLineBytes));

        var view = new PlayerView();
        foreach (var l in lines)
        {
            Assert.True(PostParser.TryParse(l, out var p));
            view.Apply(p);
        }
        Assert.Equal(36, view.SeatBets[1].Bets.Count);
        Assert.True(view.SeatBets[1].FreePlay);
    }

    [Fact]
    public void Round_posts_drive_the_player_view()
    {
        var view = new PlayerView();
        var closed = false;
        int? landed = null;
        view.BettingClosed += () => closed = true;
        view.ResultKnown += p => landed = p;

        foreach (var line in new[]
        {
            TablePosts.BetsOpen(4),
            TablePosts.BetsClosed(4),
            TablePosts.Result(Pockets.DoubleZero),
            "[Roulette] Seat 3 (Kai Storm) wins 3.6m back on 100k bet (+3.5m).",
            "[Roulette] Seat 1 (Aria Tide) loses 1m.",
            TablePosts.Tab(3, "Kai Storm", 4_100_000),
        })
        {
            Assert.True(PostParser.TryParse(line, out var p), line);
            view.Apply(p);
        }

        Assert.True(closed);
        Assert.Equal(Pockets.DoubleZero, landed);
        Assert.Equal(3_600_000, view.Payouts[3].Returned);
        Assert.Equal(0, view.Payouts[1].Returned);
        Assert.Equal(4_100_000, view.Tabs["Kai Storm"]);

        Assert.True(PostParser.TryParse(TablePosts.Cleared(4), out var cleared));
        view.Apply(cleared);
        Assert.Equal(5, view.Round);
        Assert.Null(view.Result);
    }

    [Fact]
    public void Payout_posts_read_naturally()
    {
        var lines = TablePosts.Payouts([new SeatResult(2, "Aria Tide@Gilgamesh", 1_000_000, 3_600_000, ["17"], false)]);
        Assert.Equal(["[Roulette] Seat 2 (Aria Tide) wins 3.6m back on 1m bet (+2.6m)."], lines);
    }

    [Fact]
    public void Bet_slip_round_trips()
    {
        var lines = BetSlip.Format([("17", 100_000), ("Corner 1/2/4/5", 400_000)]);
        Assert.Single(lines);
        Assert.True(BetSlip.TryParse(lines[0], out var bets));
        Assert.Equal([("17", 100_000L), ("Corner 1/2/4/5", 400_000L)], bets);
    }

    [Fact]
    public void Result_post_describes_the_pocket() =>
        Assert.Equal("[Roulette] Result: 17 Black, Odd, 1-18, 2nd 12", TablePosts.Result(17));
}
