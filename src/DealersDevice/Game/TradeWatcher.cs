using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace DealersDevice.Game;

/// <summary>
/// Notices finished trades. It remembers your gil when a trade window opens, and when the
/// trade ends it reports how much your gil changed and who the trade was with.
/// A cancelled trade changes nothing and reports nothing. It only reads; it never trades.
/// </summary>
internal sealed class TradeWatcher : IDisposable
{
    /// <summary>Partner name, and gil change for you (positive: they gave you gil).</summary>
    public event Action<string, long>? TradeFinished;

    private bool inTrade;
    private string partner = "";
    private long gilAtStart;
    private DateTime? checkAt;

    public TradeWatcher() => Services.Framework.Update += OnUpdate;

    /// <summary>Name of the player in the open trade window, if any.</summary>
    public string? CurrentPartner => inTrade ? partner : null;

    private unsafe void OnUpdate(IFramework framework)
    {
        var inv = InventoryManager.Instance();
        if (inv == null || !Services.ClientState.IsLoggedIn)
            return;
        var trading = inv->TradeLocalState != TradeState.NotTrading;

        if (trading && !inTrade)
        {
            // Settle the previous trade first if a new one opened before its gil had updated.
            if (checkAt != null)
                Finish(inv->GetGil());
            inTrade = true;
            partner = inv->TradePartnerNameString ?? "";
            gilAtStart = inv->GetGil();
        }
        else if (trading && string.IsNullOrEmpty(partner))
        {
            partner = inv->TradePartnerNameString ?? "";
        }
        else if (!trading && inTrade)
        {
            inTrade = false;
            // Gil can take a moment to update after the window closes.
            checkAt = DateTime.UtcNow.AddSeconds(1.5);
        }

        if (checkAt != null && DateTime.UtcNow >= checkAt)
            Finish(inv->GetGil());
    }

    private void Finish(long gilNow)
    {
        checkAt = null;
        var delta = gilNow - gilAtStart;
        if (delta != 0 && !string.IsNullOrEmpty(partner))
            TradeFinished?.Invoke(partner, delta);
    }

    public void Dispose() => Services.Framework.Update -= OnUpdate;
}
