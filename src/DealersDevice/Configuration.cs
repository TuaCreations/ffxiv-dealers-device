using Dalamud.Configuration;
using DealersDevice.Core.Roulette;

namespace DealersDevice;

public enum PluginMode { Dealer, Player }

public enum ChatChannel { Party, Say, Yell }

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

    // ---- Player ----

    /// <summary>The dealer the player follows, as "First Last@World".</summary>
    public string DealerName { get; set; } = "";

    public void Save() => Services.PluginInterface.SavePluginConfig(this);
}
