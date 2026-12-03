using DealersDevice.Core.Roulette;

namespace DealersDevice.Core.Tests;

public class BoardTests
{
    [Theory]
    [InlineData(BetKind.Single, 38)]
    [InlineData(BetKind.Split, 58)]
    [InlineData(BetKind.Street, 12)]
    [InlineData(BetKind.Corner, 22)]
    [InlineData(BetKind.SixLine, 11)]
    [InlineData(BetKind.Dozen, 3)]
    [InlineData(BetKind.Column, 3)]
    [InlineData(BetKind.PrimeLine, 1)]
    [InlineData(BetKind.EvenMoney, 6)]
    public void Board_has_every_spot(BetKind kind, int count) =>
        Assert.Equal(count, BetCatalog.All.Count(s => s.Kind == kind));

    [Fact]
    public void Spot_ids_are_unique() =>
        Assert.Equal(BetCatalog.All.Count, BetCatalog.All.Select(s => s.Id.ToLowerInvariant()).Distinct().Count());

    [Theory]
    [InlineData(BetKind.Single, 1)]
    [InlineData(BetKind.Split, 2)]
    [InlineData(BetKind.Street, 3)]
    [InlineData(BetKind.Corner, 4)]
    [InlineData(BetKind.SixLine, 6)]
    [InlineData(BetKind.Dozen, 12)]
    [InlineData(BetKind.Column, 12)]
    [InlineData(BetKind.PrimeLine, 11)]
    [InlineData(BetKind.EvenMoney, 18)]
    public void Spots_cover_the_right_count(BetKind kind, int numbers) =>
        Assert.All(BetCatalog.All.Where(s => s.Kind == kind), s => Assert.Equal(numbers, s.Pockets.Count));

    [Fact]
    public void Ten_thirteen_split_exists_and_ten_twelve_does_not()
    {
        Assert.NotNull(BetCatalog.SplitOf(10, 13));
        Assert.Null(BetCatalog.SplitOf(10, 12));
    }

    [Fact]
    public void Every_split_is_neighbours_on_the_board() =>
        Assert.All(BetCatalog.All.Where(s => s.Kind == BetKind.Split && !s.Pockets.Contains(Pockets.Zero)), s =>
        {
            var a = s.Pockets.Min();
            var b = s.Pockets.Max();
            Assert.True(b - a == 3 || (b - a == 1 && a % 3 != 0), s.Id);
        });

    [Fact]
    public void Prime_line_uses_23_not_26()
    {
        var prime = BetCatalog.Get("Prime Line");
        Assert.Contains(23, prime.Pockets);
        Assert.DoesNotContain(26, prime.Pockets);
    }

    [Fact]
    public void Sixteen_eighteen_and_twentysix_win_as_singles()
    {
        foreach (var n in new[] { 16, 18, 26 })
            Assert.True(BetCatalog.Single(n).Wins(n));
    }

    [Fact]
    public void Thirtyone_to_thirtysix_line_pays() => Assert.True(BetCatalog.Get("Line 31-36").Wins(36));

    [Fact]
    public void Zero_and_double_zero_lose_every_outside_bet()
    {
        var outside = BetCatalog.All.Where(s => s.Kind is BetKind.Dozen or BetKind.Column or BetKind.PrimeLine or BetKind.EvenMoney);
        foreach (var p in new[] { Pockets.Zero, Pockets.DoubleZero })
            Assert.DoesNotContain(outside, s => s.Wins(p));
    }

    [Fact]
    public void House_colors_are_the_standard_american_layout()
    {
        Assert.Equal(18, Enumerable.Range(1, 36).Count(n => Pockets.Color(n) == PocketColor.Red));
        Assert.Equal(PocketColor.Red, Pockets.Color(19));
        Assert.Equal(PocketColor.Black, Pockets.Color(28));
        Assert.Equal(PocketColor.Green, Pockets.Color(Pockets.DoubleZero));
    }

    [Fact]
    public void Wheel_colors_alternate()
    {
        var numbers = Pockets.WheelOrder.Where(p => !Pockets.IsGreen(p)).ToList();
        // Next to each other on the wheel, skipping 0 and 00, no two pockets share a colour.
        for (var i = 0; i < Pockets.WheelOrder.Count; i++)
        {
            var a = Pockets.WheelOrder[i];
            var b = Pockets.WheelOrder[(i + 1) % Pockets.WheelOrder.Count];
            if (!Pockets.IsGreen(a) && !Pockets.IsGreen(b))
                Assert.NotEqual(Pockets.Color(a), Pockets.Color(b));
        }
        Assert.Equal(36, numbers.Count);
    }

    [Fact]
    public void Wheel_has_every_pocket_once() =>
        Assert.Equal(Enumerable.Range(1, 38), Pockets.WheelOrder.OrderBy(p => p));

    [Fact]
    public void Max_returns_match_the_sheet()
    {
        var rules = new HouseRules();
        Assert.Equal(3_600_000, rules.MaxBetFor(BetKind.Single) * rules.MultiplierFor(BetKind.Single));
        Assert.Equal(3_600_000, rules.MaxBetFor(BetKind.Street) * rules.MultiplierFor(BetKind.Street));
        Assert.Equal(3_000_000, rules.MaxBetFor(BetKind.PrimeLine) * rules.MultiplierFor(BetKind.PrimeLine));
        Assert.Equal(2_000_000, rules.MaxBetFor(BetKind.EvenMoney) * rules.MultiplierFor(BetKind.EvenMoney));
    }

    [Theory]
    [InlineData(250, "250")]
    [InlineData(100_000, "100k")]
    [InlineData(3_600_000, "3.6m")]
    [InlineData(1_250_000, "1.25m")]
    [InlineData(-300_000, "-300k")]
    public void Gil_formats_short(long gil, string text)
    {
        Assert.Equal(text, Gil.Format(gil));
        Assert.True(Gil.TryParse(text.TrimStart('-'), out var back));
        Assert.Equal(Math.Abs(gil), back);
    }

    [Theory]
    [InlineData("1,500", 1500)]
    [InlineData("2.5M", 2_500_000)]
    [InlineData(" 40k ", 40_000)]
    public void Gil_parses_what_players_type(string text, long gil)
    {
        Assert.True(Gil.TryParse(text, out var v));
        Assert.Equal(gil, v);
    }

    [Theory]
    [InlineData("")]
    [InlineData("lots")]
    [InlineData("1.5")]
    public void Gil_rejects_nonsense(string text) => Assert.False(Gil.TryParse(text, out _));
}
