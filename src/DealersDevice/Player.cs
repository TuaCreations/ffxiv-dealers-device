using DealersDevice.Core;
using DealersDevice.Core.Chat;
using DealersDevice.Core.Roulette;

namespace DealersDevice;

/// <summary>Player mode: follows one dealer's posts and rolls, and builds a bet slip.</summary>
internal sealed class Player
{
    private readonly Plugin plugin;

    public Player(Plugin plugin)
    {
        this.plugin = plugin;
        View.BettingClosed += () => plugin.WheelWindow.Spin(plugin.Config.ShowWheelOnSpin);
        View.ResultKnown += pocket => plugin.WheelWindow.Land(pocket);
    }

    public PlayerView View { get; } = new();

    /// <summary>The bets the player is planning, before sending them to the dealer.</summary>
    public List<(string SpotId, long Amount)> Slip { get; } = [];

    public DateTime? LastHeardFromDealer { get; private set; }

    private string Dealer => plugin.Config.DealerName;

    private bool FromDealer(string? name) =>
        !string.IsNullOrWhiteSpace(Dealer) && name != null && RouletteTable.NamesMatch(name, Dealer);

    public void OnPost(string sender, TablePost post)
    {
        if (plugin.Config.Mode != PluginMode.Player || !FromDealer(sender))
            return;
        LastHeardFromDealer = DateTime.Now;
        View.Apply(post);
    }

    public void OnRoll(string? roller, Roll roll)
    {
        if (plugin.Config.Mode != PluginMode.Player || roll.IsSelf || !FromDealer(roller))
            return;
        if (roll.OutOf is { } outOf && outOf == plugin.Config.Rules.DieSize && View.Phase == RoundPhase.Closed)
            View.ApplyRoll(roll.Value);
    }

    public string? AddToSlip(string spotId, long amount)
    {
        if (amount <= 0)
            return "Enter an amount above 0.";
        var spot = BetCatalog.Get(spotId);
        var max = plugin.Config.Rules.MaxBetFor(spot.Kind);
        var already = Slip.Where(b => b.SpotId == spot.Id).Sum(b => b.Amount);
        if (already + amount > max)
            return $"Max bet on {spot.Id} is {Gil.Format(max)}.";
        Slip.Add((spot.Id, amount));
        return null;
    }

    public void RemoveFromSlip(string spotId)
    {
        var i = Slip.FindLastIndex(b => b.SpotId == spotId);
        if (i >= 0)
            Slip.RemoveAt(i);
    }

    public string? SendSlip()
    {
        if (string.IsNullOrWhiteSpace(Dealer) || !Dealer.Contains('@'))
            return "Set your dealer as First Last@World first.";
        if (Slip.Count == 0)
            return "Your slip is empty.";
        var merged = Slip.GroupBy(b => b.SpotId).Select(g => (g.Key, g.Sum(b => b.Amount))).ToList();
        plugin.Sender.Tell(Dealer, BetSlip.Format(merged));
        return null;
    }
}
