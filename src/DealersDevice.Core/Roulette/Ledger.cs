namespace DealersDevice.Core.Roulette;

public sealed record LedgerEntry(DateTime TimeUtc, string Player, long Change, long Balance, string Reason);

/// <summary>Player tabs: gil a player has left with the house instead of cashing out.</summary>
public sealed class Ledger
{
    public Dictionary<string, long> Tabs { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<LedgerEntry> History { get; set; } = [];

    public long Balance(string player) => Tabs.TryGetValue(player, out var b) ? b : 0;

    /// <summary>Adds (or with a negative change, takes) gil from a tab. A tab never goes below 0.</summary>
    public bool Adjust(string player, long change, string reason)
    {
        var balance = Balance(player) + change;
        if (balance < 0)
            return false;
        if (balance == 0)
            Tabs.Remove(player);
        else
            Tabs[player] = balance;
        History.Add(new LedgerEntry(DateTime.UtcNow, player, change, balance, reason));
        return true;
    }

    /// <summary>The ledger as CSV, for the dealer's records.</summary>
    public string ToCsv()
    {
        var lines = new List<string> { "time_utc,player,change,balance,reason" };
        lines.AddRange(History.Select(e =>
            $"{e.TimeUtc:yyyy-MM-dd HH:mm:ss},{Csv(e.Player)},{e.Change},{e.Balance},{Csv(e.Reason)}"));
        return string.Join("\n", lines) + "\n";
    }

    private static string Csv(string s) => s.Contains(',') || s.Contains('"') ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
}
