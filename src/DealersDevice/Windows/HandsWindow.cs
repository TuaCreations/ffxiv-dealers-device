using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using DealersDevice.Core.Blackjack;
using DealersDevice.Ui;

namespace DealersDevice.Windows;

/// <summary>
/// A window just for the blackjack cards, sized by the player or dealer, so the card art can be seen properly.
/// The dealer sees their own table; a player sees the table rebuilt from the dealer's posts, with their move buttons.
/// </summary>
internal sealed class HandsWindow : Window
{
    private readonly Plugin plugin;
    private readonly CardEffects effects = new();
    private string? message;

    public HandsWindow(Plugin plugin) : base("Blackjack Hands###DealersDeviceHands")
    {
        this.plugin = plugin;
        Size = new Vector2(980, 720);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(360, 300), MaximumSize = new Vector2(4000, 4000) };
        plugin.Dealer.Blackjack.Flash += (seat, hand, natural) => effects.Trigger(CardEffects.Key(seat, hand), natural);
        plugin.Player.Blackjack.NaturalShown += seat => effects.Trigger(CardEffects.Key(seat), true);
        plugin.Player.Blackjack.BustShown += (seat, hand) => effects.Trigger(CardEffects.Key(seat, hand), false);
    }

    private Configuration Config => plugin.Config;

    private string Me => Services.PlayerState.IsLoaded ? Services.PlayerState.CharacterName : "";

    public override void Draw()
    {
        effects.Enabled = Config.CardEffects;
        var size = Config.HandsCardHeight;
        ImGui.SetNextItemWidth(160);
        if (ImGui.SliderFloat("Card size", ref size, 90f, 360f, "%.0f"))
        {
            Config.HandsCardHeight = size;
            Config.Save();
        }

        FeltModel model;
        if (Config.Mode == PluginMode.Dealer)
        {
            var t = plugin.Dealer.Blackjack.Table;
            ImGui.SameLine();
            ImGui.TextColored(Palette.Muted, $"Hand {t.Round} · {t.NextCardFor()}");
            model = BlackjackFelt.From(t);
        }
        else
        {
            var v = plugin.Player.Blackjack;
            DrawMoves(v);
            model = BlackjackFelt.From(v, Me);
        }
        BlackjackFelt.Draw("handsfelt", model, effects, Config.HandsCardHeight);
    }

    private void DrawMoves(BjView v)
    {
        if (v.SeatOf(Me) is not { } mine || v.ActiveSeat != mine.Number || v.Phase != BjPhase.PlayerTurns)
        {
            if (message != null)
            {
                ImGui.SameLine();
                ImGui.TextColored(Palette.Muted, message);
            }
            return;
        }
        ImGui.SameLine();
        ImGui.TextColored(Palette.Gold, "Your turn!");
        foreach (var action in Enum.GetValues<BjAction>())
        {
            ImGui.SameLine();
            var can = v.Can(mine.Number, action);
            if (!can)
                ImGui.BeginDisabled();
            if (ImGui.Button(BjPosts.AskWord(action) + "##handsmove"))
                message = plugin.Player.Ask(action) ?? $"Asked the dealer to {BlackjackTable.Describe(action)}.";
            if (!can)
                ImGui.EndDisabled();
        }
    }
}
