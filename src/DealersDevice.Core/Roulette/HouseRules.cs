namespace DealersDevice.Core.Roulette;

/// <summary>Payout multipliers and max bets per bet kind. Defaults match the house sheet.</summary>
public sealed class HouseRules
{
    /// <summary>Total gil returned per 1 gil bet on a win, stake included (36 means 100k returns 3.6m).</summary>
    public Dictionary<BetKind, int> Multipliers { get; set; } = DefaultMultipliers();

    /// <summary>Most gil one seat may have on a single spot of this kind in one round.</summary>
    public Dictionary<BetKind, long> MaxBets { get; set; } = DefaultMaxBets();

    /// <summary>Faces on the dealer's die. The house plays /random 38.</summary>
    public int DieSize { get; set; } = Pockets.Count;

    public int MultiplierFor(BetKind kind) =>
        Multipliers.TryGetValue(kind, out var m) ? m : DefaultMultipliers()[kind];

    public long MaxBetFor(BetKind kind) =>
        MaxBets.TryGetValue(kind, out var m) ? m : DefaultMaxBets()[kind];

    public static Dictionary<BetKind, int> DefaultMultipliers() => new()
    {
        [BetKind.Single] = 36,
        [BetKind.Split] = 18,
        [BetKind.Street] = 12,
        [BetKind.Corner] = 9,
        [BetKind.SixLine] = 6,
        [BetKind.Dozen] = 3,
        [BetKind.Column] = 3,
        [BetKind.PrimeLine] = 3,
        [BetKind.EvenMoney] = 2,
    };

    public static Dictionary<BetKind, long> DefaultMaxBets() => new()
    {
        [BetKind.Single] = 100_000,
        [BetKind.Split] = 200_000,
        [BetKind.Street] = 300_000,
        [BetKind.Corner] = 400_000,
        [BetKind.SixLine] = 600_000,
        [BetKind.Dozen] = 1_000_000,
        [BetKind.Column] = 1_000_000,
        [BetKind.PrimeLine] = 1_000_000,
        [BetKind.EvenMoney] = 1_000_000,
    };

    public static string KindName(BetKind kind) => kind switch
    {
        BetKind.Single => "Single number",
        BetKind.Split => "Split",
        BetKind.Street => "Street",
        BetKind.Corner => "Corner",
        BetKind.SixLine => "Six line",
        BetKind.Dozen => "Dozen",
        BetKind.Column => "Column",
        BetKind.PrimeLine => "Prime Line",
        BetKind.EvenMoney => "Red/Black, Odd/Even, 1-18/19-36",
        _ => kind.ToString(),
    };
}
