namespace DealersDevice.Core.Roulette;

/// <summary>
/// Maps <see cref="BoardLayout"/>'s cell units onto the creator's table art (images/roulette-table.jpg)
/// and back. Positions are fractions of the art's width and height (0 to 1).
/// The art has no street strip, so the bottom edge of the bottom number row takes streets and six lines,
/// as on a real table. It has no Prime Line box either, so one is drawn on the felt under the outside bets.
/// </summary>
public static class ArtBoard
{
    // Measured on the art, in pixels of the 3072 x 1620 crop.
    public const float ArtW = 3072f, ArtH = 1620f;
    private const float ZeroX = 245f, GridX = 465.5f, Cell = 178f, ColumnsX = 2601.5f, RightX = 2827.5f;
    private const float GridY = 429.5f, GridBottom = 963.5f, StreetBand = 40f;
    private const float DozenBottom = 1111.5f, OutsideBottom = 1259.5f, PrimeTop = 1280f, PrimeBottom = 1355f;

    /// <summary>Art width over height.</summary>
    public const float Aspect = ArtW / ArtH;

    /// <summary>One number cell's width, as a fraction of the art's width.</summary>
    public const float CellWidth = Cell / ArtW;

    private static float MapX(float x) => x switch
    {
        < 1 => ZeroX + x * (GridX - ZeroX),
        <= 13 => GridX + (x - 1) * Cell,
        _ => ColumnsX + (x - 13) * (RightX - ColumnsX),
    };

    private static float MapY(float y)
    {
        if (y <= BoardLayout.StripY)
            return GridY + y / BoardLayout.RowH * Cell;
        if (y < BoardLayout.DozenY)
            return GridBottom - StreetBand + (y - BoardLayout.StripY) / BoardLayout.StripH * StreetBand;
        if (y <= BoardLayout.OutsideY)
            return GridBottom + (y - BoardLayout.DozenY) / BoardLayout.DozenH * (DozenBottom - GridBottom);
        if (y <= BoardLayout.PrimeY)
            return DozenBottom + (y - BoardLayout.OutsideY) / BoardLayout.OutsideH * (OutsideBottom - DozenBottom);
        return PrimeTop + (y - BoardLayout.PrimeY) / BoardLayout.PrimeH * (PrimeBottom - PrimeTop);
    }

    /// <summary>A board point (cell units) as a fraction of the art.</summary>
    public static (float X, float Y) ToArt(float x, float y) => (MapX(x) / ArtW, MapY(y) / ArtH);

    /// <summary>A point on the art (fractions) in board cell units, or null off the betting area.</summary>
    public static (float X, float Y)? FromArt(float fx, float fy)
    {
        var px = fx * ArtW;
        var py = fy * ArtH;
        if (px < ZeroX || px >= RightX || py < GridY || py >= PrimeBottom)
            return null;
        var x = px < GridX ? (px - ZeroX) / (GridX - ZeroX)
            : px < ColumnsX ? 1 + (px - GridX) / Cell
            : 13 + (px - ColumnsX) / (RightX - ColumnsX);
        var inNumbers = px >= GridX && px < ColumnsX;
        float y;
        if (py < GridBottom)
        {
            y = inNumbers && py >= GridBottom - StreetBand
                ? BoardLayout.StripY + (py - (GridBottom - StreetBand)) / StreetBand * BoardLayout.StripH
                : (py - GridY) / Cell * BoardLayout.RowH;
        }
        else
        {
            if (!inNumbers)
                return null;
            if (py < DozenBottom)
                y = BoardLayout.DozenY + (py - GridBottom) / (DozenBottom - GridBottom) * BoardLayout.DozenH;
            else if (py < OutsideBottom)
                y = BoardLayout.OutsideY + (py - DozenBottom) / (OutsideBottom - DozenBottom) * BoardLayout.OutsideH;
            else if (py >= PrimeTop)
                y = BoardLayout.PrimeY + (py - PrimeTop) / (PrimeBottom - PrimeTop) * BoardLayout.PrimeH;
            else
                return null;
        }
        return (x, y);
    }

    /// <summary>The bet under a point on the art (fractions), or null.</summary>
    public static BetSpot? HitTest(float fx, float fy) =>
        FromArt(fx, fy) is { } p ? BoardLayout.HitTest(p.X, p.Y) : null;
}
