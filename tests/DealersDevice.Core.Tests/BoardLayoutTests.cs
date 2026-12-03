using DealersDevice.Core.Roulette;

namespace DealersDevice.Core.Tests;

public class BoardLayoutTests
{
    private const float R = BoardLayout.RowH;

    // Centre of the number cell at a row (0 = top: 3, 6 ... 36) and column (0 = 1-3 street).
    private static (float X, float Y) Cell(int row, int col) => (1.5f + col, (row + 0.5f) * R);

    private static string? Hit(float x, float y) => BoardLayout.HitTest(x, y)?.Id;

    [Theory]
    [InlineData(2, 0, "1")]
    [InlineData(1, 0, "2")]
    [InlineData(0, 0, "3")]
    [InlineData(0, 11, "36")]
    [InlineData(2, 5, "16")]
    public void Cell_centres_are_singles(int row, int col, string id)
    {
        var (x, y) = Cell(row, col);
        Assert.Equal(id, Hit(x, y));
    }

    [Fact]
    public void Lines_between_cells_are_splits()
    {
        Assert.Equal("Split 1/4", Hit(2.0f, 2.5f * R));   // between columns, bottom row
        Assert.Equal("Split 1/2", Hit(1.5f, 2.0f * R));   // between bottom and middle rows
        Assert.Equal("Split 10/13", Hit(5.0f, 2.5f * R));
        Assert.Equal("Split 0/00", Hit(0.5f, 1.5f * R));
    }

    [Fact]
    public void Crossings_are_corners() => Assert.Equal("Corner 1/2/4/5", Hit(2.0f, 2.0f * R));

    [Fact]
    public void Strip_holds_streets_and_six_lines()
    {
        var y = BoardLayout.StripY + BoardLayout.StripH / 2;
        Assert.Equal("Street 1-3", Hit(1.5f, y));
        Assert.Equal("Line 1-6", Hit(2.0f, y));
        Assert.Equal("Street 34-36", Hit(12.5f, y));
    }

    [Fact]
    public void Outside_boxes()
    {
        Assert.Equal("00", Hit(0.5f, 0.5f));
        Assert.Equal("0", Hit(0.5f, 3 * R - 0.2f));
        Assert.Equal("3rd Column", Hit(13.5f, 0.5f * R));
        Assert.Equal("1st Column", Hit(13.5f, 2.5f * R));
        Assert.Equal("2nd 12", Hit(7f, BoardLayout.DozenY + 0.4f));
        Assert.Equal("Red", Hit(6f, BoardLayout.OutsideY + 0.4f));
        Assert.Equal("19-36", Hit(12.5f, BoardLayout.OutsideY + 0.4f));
        Assert.Equal("Prime Line", Hit(7f, BoardLayout.PrimeY + 0.3f));
        Assert.Null(Hit(0.5f, BoardLayout.PrimeY + 0.3f));
    }

    [Fact]
    public void Every_spot_can_be_clicked()
    {
        var found = new HashSet<string>();
        for (var x = 0.01f; x < BoardLayout.Cols; x += 0.05f)
            for (var y = 0.01f; y < BoardLayout.Height; y += 0.05f)
                if (BoardLayout.HitTest(x, y) is { } s)
                    found.Add(s.Id);
        Assert.Empty(BetCatalog.All.Select(s => s.Id).Except(found));
    }
}
