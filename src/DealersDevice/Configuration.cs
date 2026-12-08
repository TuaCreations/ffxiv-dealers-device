using Dalamud.Configuration;
using DealersDevice.Core.Blackjack;
using DealersDevice.Core.Roulette;

namespace DealersDevice;

public enum PluginMode { Dealer, Player }

public enum ChatChannel { Party, Say, Yell }

public enum GameKind { Roulette, Blackjack }

[Serializable]
public sealed class Configuration : IPluginConfiguration
{
    public int Version { get; set; } = 1;

    public PluginMode Mode { get; set; } = PluginMode.Player;

    // ---- Dealer ----

    /// <summary>Post the table to chat when the dealer presses the round buttons.</summary>
    public bool PostToChat { get; set; } = true;
    public ChatChannel PostChannel { get; set; } = ChatChannel.Party;

    /// <summary>Gap between queued chat lines, so the game doesn't drop them.</summary>
    public float PostGapSeconds { get; set; } = 1.2f;

    /// <summary>Record finished trades automatically.</summary>
    public bool TrackTrades { get; set; } = true;

    /// <summary>Show the wheel window when betting closes.</summary>
    public bool ShowWheelOnSpin { get; set; } = true;

    public HouseRules Rules { get; set; } = new();

    /// <summary>The game on the dealer's screen. Trades go to this game's table.</summary>
    public GameKind DealerGame { get; set; } = GameKind.Roulette;

    // ---- Blackjack ----

    public BlackjackRules BlackjackRules { get; set; } = new();

    /// <summary>The dealer's macro texts, by name. Missing ones use <see cref="Macros.Defaults"/>.</summary>
    public Dictionary<string, string> BlackjackMacros { get; set; } = [];

    /// <summary>
    /// What the roll buttons send, one command per line. /dice shows in the current chat channel,
    /// so the first line switches to party chat.
    /// </summary>
    public string BlackjackRollCommands { get; set; } = "/p\n/dice 13";

    /// <summary>Post the "[Blackjack]" table lines (cards, totals, results) as play goes.</summary>
    public bool BlackjackAutoPost { get; set; } = true;

    /// <summary>Show the natural blackjack and bust effects.</summary>
    public bool CardEffects { get; set; } = true;

    /// <summary>Card height in the separate Blackjack Hands window.</summary>
    public float HandsCardHeight { get; set; } = 180f;

    public string MacroText(string name) =>
        BlackjackMacros.TryGetValue(name, out var t) ? t : Macros.Defaults.TryGetValue(name, out var d) ? d : "";

    // ---- Player ----

    /// <summary>The game on the player's screen.</summary>
    public GameKind PlayerGame { get; set; } = GameKind.Roulette;

    /// <summary>The dealer the player follows, as "First Last@World".</summary>
    public string DealerName { get; set; } = "";

    public void Save() => Services.PluginInterface.SavePluginConfig(this);
}
