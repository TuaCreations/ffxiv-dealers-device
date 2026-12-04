using System.Numerics;
using Dalamud.Bindings.ImGui;
using DealersDevice.Core;
using DealersDevice.Core.Blackjack;
using DealersDevice.Core.Chat;

namespace DealersDevice.Ui;

internal sealed record FeltHand(IReadOnlyList<Card> Cards, long Bet, bool Doubled, string Status);

internal sealed record FeltSeat(int Number, string Player, bool FreePlay, IReadOnlyList<FeltHand> Hands, int? ActiveHand, string? Note);

/// <summary>What the felt shows: the dealer's cards and every seat with a bet.</summary>
internal sealed record FeltModel(IReadOnlyList<Card> DealerCards, bool ShowHoleCard, string DealerStatus, IReadOnlyList<FeltSeat> Seats, int? MySeat);

/// <summary>The blackjack table: dealer on top, seats below, with card art and effects.</summary>
internal static class BlackjackFelt
{
    private static readonly Vector4 Felt = new(0.03f, 0.22f, 0.12f, 1f);

    /// <param name="onSeatClick">Called with a seat number when its box is clicked (dealer window selects it).</param>
    public static void Draw(string id, FeltModel model, CardEffects effects, float cardHeight, Action<int>? onSeatClick = null, int? selected = null)
    {
        ImGui.PushStyleColor(ImGuiCol.ChildBg, Felt);
        var seatsPerRow = Math.Max(1, (int)((ImGui.GetContentRegionAvail().X - 16) / (cardHeight * CardArt.Aspect * 2.6f + 24)));
        var rows = (int)Math.Ceiling(Math.Max(1, model.Seats.Count) / (float)seatsPerRow);
        var height = cardHeight * 1.35f + 40 + rows * (cardHeight * 0.85f + 70);
        if (ImGui.BeginChild(id, new Vector2(0, height), true))
        {
            DrawDealer(model, effects, cardHeight * 1.2f);
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();
            if (model.Seats.Count == 0)
                ImGui.TextColored(Palette.Muted, "No bets on the table yet.");
            var small = cardHeight * 0.85f;
            for (var i = 0; i < model.Seats.Count; i++)
            {
                if (i % seatsPerRow != 0)
                    ImGui.SameLine();
                DrawSeat(model.Seats[i], effects, small, model.MySeat == model.Seats[i].Number, selected == model.Seats[i].Number, onSeatClick);
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleColor();
    }

    private static void DrawDealer(FeltModel model, CardEffects effects, float h)
    {
        ImGui.TextColored(Palette.Gold, "Dealer");
        ImGui.SameLine();
        ImGui.TextColored(Palette.Text, model.DealerStatus);
        var key = CardEffects.Key(null);
        var min = ImGui.GetCursorScreenPos();
        var size = CardArt.DrawHand(model.DealerCards, h, model.ShowHoleCard, effects.Shake(key));
        effects.Draw(key, min, min + size);
    }

    private static void DrawSeat(FeltSeat s, CardEffects effects, float h, bool mine, bool selected, Action<int>? onClick)
    {
        var width = h * CardArt.Aspect * 2.6f + 16;
        var color = Palette.Seat(s.Number);
        ImGui.PushStyleColor(ImGuiCol.ChildBg, mine || selected ? Palette.Dim(color, 0.18f) : new Vector4(0, 0, 0, 0.25f));
        ImGui.PushStyleColor(ImGuiCol.Border, s.ActiveHand != null ? Palette.Gold : Palette.Dim(color, 0.6f));
        ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, s.ActiveHand != null ? 2.5f : 1f);
        var handHeight = h + 22;
        if (ImGui.BeginChild($"seat{s.Number}", new Vector2(width, handHeight * Math.Max(1, s.Hands.Count) + 32), true, ImGuiWindowFlags.NoScrollbar))
        {
            ImGui.TextColored(color, $"{s.Number}. {TablePosts.ShortName(s.Player)}{(mine ? " (you)" : "")}");
            if (s.Note != null)
            {
                ImGui.SameLine();
                ImGui.TextColored(Palette.Gold, s.Note);
            }
            for (var i = 0; i < s.Hands.Count; i++)
            {
                var hand = s.Hands[i];
                var active = s.ActiveHand == i;
                var label = $"{(s.Hands.Count > 1 ? $"Hand {i + 1}: " : "")}{(hand.Cards.Count > 0 ? HandMath.Evaluate(hand.Cards).Total : 0)}"
                    + $" · {(s.FreePlay ? "free" : Gil.Format(hand.Bet))}{(hand.Doubled ? " doubled" : "")}{(hand.Status.Length > 0 ? " · " + hand.Status : "")}";
                ImGui.TextColored(active ? Palette.Gold : Palette.Text, (active ? "> " : "") + label);
                var key = CardEffects.Key(s.Number, i);
                var min = ImGui.GetCursorScreenPos();
                var size = CardArt.DrawHand(hand.Cards, h, false, effects.Shake(key));
                effects.Draw(key, min, min + size);
            }
        }
        ImGui.EndChild();
        ImGui.PopStyleVar();
        ImGui.PopStyleColor(2);
        if (onClick != null && ImGui.IsItemClicked())
            onClick(s.Number);
    }

    public static string ResultWord(HandResult r) => r switch
    {
        HandResult.Natural => "Blackjack!",
        HandResult.Bust => "Bust",
        HandResult.Win => "Win",
        HandResult.Push => "Push",
        HandResult.Lose => "Lose",
        _ => "",
    };

    /// <summary>The dealer's own table, as the felt shows it.</summary>
    public static FeltModel From(BlackjackTable t)
    {
        var (total, soft) = t.DealerTotal();
        var dealerStatus = t.DealerCards.Count == 0 ? "" : t.DealerNatural ? "Blackjack!" : total > 21 ? $"Bust ({total})"
            : $"{(soft ? "soft " : "")}{total}{(t.State.AwaitingSoft17 ? " · hit or stand?" : "")}";
        var seats = t.Seats.Where(s => s.HasBet).Select(s => new FeltSeat(
            s.Number, s.Player ?? "?", s.FreePlay,
            s.Hands.Select(h => new FeltHand(h.Cards, h.Bet, h.Doubled, h.Result != HandResult.Pending ? ResultWord(h.Result) : h.Stood ? "Stands" : "")).ToList(),
            t.State.ActiveSeat == s.Number ? t.State.ActiveHand : null,
            s.Asked is { } a ? $"asks: {BjPosts.AskWord(a)}" : null)).ToList();
        var hole = t.DealerCards.Count == 1 && t.Phase is BjPhase.Dealing or BjPhase.PlayerTurns;
        return new FeltModel(t.DealerCards, hole, dealerStatus, seats, null);
    }

    /// <summary>The table as a player's plugin rebuilt it from the dealer's posts.</summary>
    public static FeltModel From(BjView v, string me)
    {
        var (total, soft) = HandMath.Evaluate(v.DealerCards);
        var dealerStatus = v.DealerCards.Count == 0 ? "" : v.DealerNatural ? "Blackjack!" : v.DealerBust ? $"Bust ({total})" : $"{(soft ? "soft " : "")}{total}";
        var seats = v.Seats.Values.Select(s => new FeltSeat(
            s.Number, s.Player, s.FreePlay,
            s.Hands.Select(h => new FeltHand(h.Cards, h.Bet, h.Doubled,
                h.Natural ? "Blackjack!" : h.Bust ? "Bust" : h.Done ? "Stands" : "")).ToList(),
            v.ActiveSeat == s.Number ? v.ActiveHand : null,
            s.Result is { } r ? (r.Returned > r.Bet ? $"wins {Gil.Format(r.Returned)}" : r.Returned == r.Bet ? "push" : r.Returned > 0 ? $"gets {Gil.Format(r.Returned)}" : "loses") : null)).ToList();
        var hole = v.DealerCards.Count == 1 && v.Phase is BjPhase.Dealing or BjPhase.PlayerTurns;
        return new FeltModel(v.DealerCards, hole, dealerStatus, seats, v.SeatOf(me)?.Number);
    }
}
