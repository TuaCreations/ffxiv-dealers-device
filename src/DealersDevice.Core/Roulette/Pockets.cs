namespace DealersDevice.Core.Roulette;

public enum PocketColor { Green, Red, Black }

/// <summary>
/// Pockets are the 38 results of the dealer's /random 38.
/// 1 to 36 are the numbers themselves, 37 is 0 and 38 is 00.
/// </summary>
public static class Pockets
{
    public const int Zero = 37;
    public const int DoubleZero = 38;
    public const int Count = 38;

    /// <summary>Red numbers, as on a standard American table, so colours alternate around the wheel.</summary>
    public static readonly IReadOnlySet<int> HouseRed = new HashSet<int>
        { 1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34, 36 };

    /// <summary>American wheel order, clockwise, starting at 0.</summary>
    public static readonly IReadOnlyList<int> WheelOrder = new[]
    {
        Zero, 28, 9, 26, 30, 11, 7, 20, 32, 17, 5, 22, 34, 15, 3, 24, 36, 13, 1,
        DoubleZero, 27, 10, 25, 29, 12, 8, 19, 31, 18, 6, 21, 33, 16, 4, 23, 35, 14, 2,
    };

    public static bool IsValid(int pocket) => pocket is >= 1 and <= Count;

    public static bool IsGreen(int pocket) => pocket is Zero or DoubleZero;

    public static string Label(int pocket) => pocket switch
    {
        Zero => "0",
        DoubleZero => "00",
        _ => pocket.ToString(),
    };

    public static bool TryParseLabel(string text, out int pocket)
    {
        text = text.Trim();
        pocket = text switch
        {
            "00" => DoubleZero,
            "0" => Zero,
            _ => int.TryParse(text, out var n) && n is >= 1 and <= 36 ? n : 0,
        };
        return pocket != 0;
    }

    public static PocketColor Color(int pocket, IReadOnlySet<int>? red = null) =>
        IsGreen(pocket) ? PocketColor.Green
        : (red ?? HouseRed).Contains(pocket) ? PocketColor.Red
        : PocketColor.Black;

    /// <summary>Short description used in result posts, e.g. "17 Black, Odd, 1-18, 2nd 12".</summary>
    public static string Describe(int pocket, IReadOnlySet<int>? red = null)
    {
        if (IsGreen(pocket))
            return $"{Label(pocket)} Green";
        var parts = new List<string>
        {
            $"{pocket} {Color(pocket, red)}",
            pocket % 2 == 1 ? "Odd" : "Even",
            pocket <= 18 ? "1-18" : "19-36",
            pocket <= 12 ? "1st 12" : pocket <= 24 ? "2nd 12" : "3rd 12",
        };
        return string.Join(", ", parts);
    }
}
