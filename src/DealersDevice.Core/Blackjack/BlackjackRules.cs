namespace DealersDevice.Core.Blackjack;

/// <summary>Table limits and payouts. Defaults follow the house rules.</summary>
public sealed class BlackjackRules
{
    public const long Step = 10_000;

    public long MinBet { get; set; } = 10_000;
    public long MaxBet { get; set; } = 1_000_000;

    /// <summary>Higher max bets for VIP players, by name.</summary>
    public Dictionary<string, long> VipMaxBets { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Total handed back for a natural blackjack, per gil bet (2.5 means 100k returns 250k).</summary>
    public decimal NaturalReturn { get; set; } = 2.5m;

    /// <summary>Total handed back for beating the dealer, per gil bet.</summary>
    public decimal WinReturn { get; set; } = 2m;

    /// <summary>Faces on the dealer's die.</summary>
    public int DieSize { get; set; } = 13;

    public long MaxBetFor(string? player)
    {
        if (player != null)
        {
            var key = VipMaxBets.Keys.FirstOrDefault(k => Roulette.RouletteTable.NamesMatch(k, player));
            if (key != null)
                return Math.Max(MaxBet, VipMaxBets[key]);
        }
        return MaxBet;
    }

    /// <summary>Why a bet isn't allowed, or null if it is.</summary>
    public string? CheckBet(long amount, string? player)
    {
        if (amount % Step != 0)
            return $"Bets go in {Gil.Format(Step)} steps.";
        if (amount < MinBet)
            return $"The minimum bet is {Gil.Format(MinBet)}.";
        var max = MaxBetFor(player);
        if (amount > max)
            return $"The max bet is {Gil.Format(max)}.";
        return null;
    }

    /// <summary>Rounds down to the nearest step, keeping at least one step.</summary>
    public static long RoundToStep(long gil) => Math.Max(Step, gil / Step * Step);
}
