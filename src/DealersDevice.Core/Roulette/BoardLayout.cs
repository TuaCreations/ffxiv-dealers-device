namespace DealersDevice.Core.Roulette;

/// <summary>
/// Where things sit on the house board, in cell units (one number cell is 1 wide).
/// Column 0 holds 0 and 00, columns 1 to 12 the numbers (3, 6 ... 36 along the top row),
/// column 13 the "2 to 1" boxes. Under the numbers: the street strip, dozens, outside bets and the Prime Line.
/// </summary>
public static class BoardLayout
{
    public const float Cols = 14f;
    public const float RowH = 1.1f;
    public const float StripH = 0.45f;
    public const float DozenH = 0.8f;
    public const float OutsideH = 0.8f;
    public const float PrimeH = 0.7f;

    /// <summary>How close to a line (in cells) counts as betting on the line.</summary>
    public const float Edge = 0.22f;

    public static readonly string[] OutsideIds = ["1-18", "Even", "Red", "Black", "Odd", "19-36"];

    public const float StripY = 3 * RowH;
    public const float DozenY = StripY + StripH;
    public const float OutsideY = DozenY + DozenH;
    public const float PrimeY = OutsideY + OutsideH;
    public const float Height = PrimeY + PrimeH;

    /// <summary>Number at a grid row (0 is the top row) and column (0 to 11).</summary>
    public static int NumberAt(int row, int col) => 3 * col + (3 - row);

    /// <summary>The bet spot under a point, or null for the felt around the board.</summary>
    public static BetSpot? HitTest(float x, float y)
    {
        if (x < 0 || x >= Cols || y < 0)
            return null;

        if (y < 3 * RowH)
        {
            if (x < 1)
            {
                if (MathF.Abs(y - 1.5f * RowH) < Edge * RowH)
                    return BetCatalog.Get("Split 0/00");
                return BetCatalog.Single(y < 1.5f * RowH ? Roulette.Pockets.DoubleZero : Roulette.Pockets.Zero);
            }
            if (x >= 13)
                return BetCatalog.Get(y < RowH ? "3rd Column" : y < 2 * RowH ? "2nd Column" : "1st Column");

            var gx = x - 1;
            var gy = y / RowH;
            var col = Math.Clamp((int)gx, 0, 11);
            var row = Math.Clamp((int)gy, 0, 2);
            var fx = gx - col;
            var fy = gy - row;
            var colN = fx < Edge && col > 0 ? col - 1 : fx > 1 - Edge && col < 11 ? col + 1 : (int?)null;
            var rowN = fy < Edge && row > 0 ? row - 1 : fy > 1 - Edge && row < 2 ? row + 1 : (int?)null;
            var n = NumberAt(row, col);
            if (colN is { } c2 && rowN is { } r2)
                return BetCatalog.CornerOf(new[] { n, NumberAt(row, c2), NumberAt(r2, col), NumberAt(r2, c2) }.Min());
            if (colN is { } c)
                return BetCatalog.SplitOf(n, NumberAt(row, c));
            if (rowN is { } r)
                return BetCatalog.SplitOf(n, NumberAt(r, col));
            return BetCatalog.Single(n);
        }

        if (x < 1 || x >= 13)
            return null;
        var cx = x - 1;
        if (y < DozenY)
        {
            var col = Math.Clamp((int)cx, 0, 11);
            var fx = cx - col;
            if (fx < Edge && col > 0)
                return BetCatalog.LineOf(3 * (col - 1) + 1);
            if (fx > 1 - Edge && col < 11)
                return BetCatalog.LineOf(3 * col + 1);
            return BetCatalog.StreetOf(3 * col + 1);
        }
        if (y < OutsideY)
            return BetCatalog.Get(cx < 4 ? "1st 12" : cx < 8 ? "2nd 12" : "3rd 12");
        if (y < PrimeY)
            return BetCatalog.Get(OutsideIds[Math.Clamp((int)(cx / 2), 0, 5)]);
        if (y < PrimeY + PrimeH)
            return BetCatalog.Get("Prime Line");
        return null;
    }
}
