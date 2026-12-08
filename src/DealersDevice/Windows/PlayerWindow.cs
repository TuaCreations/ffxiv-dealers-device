using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using DealersDevice.Core;
using DealersDevice.Core.Blackjack;
using DealersDevice.Core.Roulette;
using DealersDevice.Ui;

namespace DealersDevice.Windows;

/// <summary>The player's view: the dealer's table, their own bets and tab, and a bet slip.</summary>
internal sealed class PlayerWindow : Window
{
    private readonly Plugin plugin;
    private readonly BoardWidget board = new();
    private readonly AmountPicker amount = new();
    private string dealer;
    private string? message;
    private bool messageBad;
    private readonly CardEffects effects = new();
    private GameKind? focus;

    public PlayerWindow(Plugin plugin) : base("Dealer's Device###DealersDevicePlayer")
    {
        this.plugin = plugin;
        focus = plugin.Config.PlayerGame;
        plugin.Player.Blackjack.NaturalShown += seat => effects.Trigger(CardEffects.Key(seat), true);
        plugin.Player.Blackjack.BustShown += (seat, hand) => effects.Trigger(CardEffects.Key(seat, hand), false);
        dealer = plugin.Config.DealerName;
        Size = new Vector2(760, 760);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(520, 420), MaximumSize = new Vector2(4000, 4000) };
    }

    private Player Player => plugin.Player;

    private string Me => Services.PlayerState.IsLoaded ? Services.PlayerState.CharacterName : "";

    public override void Draw()
    {
        ImGui.TextUnformatted("Player mode");
        ImGui.SameLine();
        if (ImGui.SmallButton("Switch to dealer mode"))
            plugin.SwitchMode(PluginMode.Dealer);
        ImGui.SameLine();
        if (ImGui.SmallButton("Wheel"))
            plugin.WheelWindow.Toggle();

        DrawDealer();
        if (ImGui.BeginTabBar("player-games"))
        {
            if (GameTab("Roulette", GameKind.Roulette))
            {
                DrawStatus();
                ImGui.Separator();
                DrawBoardAndSlip();
                ImGui.EndTabItem();
            }
            if (GameTab("Blackjack", GameKind.Blackjack))
            {
                DrawBlackjack();
                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
        }
        focus = null;
        Credit.Footer(plugin);
    }

    /// <summary>Shows a game's tab the next time the window draws.</summary>
    public void Focus(GameKind game) => focus = game;

    private bool GameTab(string label, GameKind game)
    {
        if (!ImGui.BeginTabItem(label, focus == game ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None))
            return false;
        if (plugin.Config.PlayerGame != game)
        {
            plugin.Config.PlayerGame = game;
            plugin.Config.Save();
        }
        return true;
    }

    private void DrawBlackjack()
    {
        effects.Enabled = plugin.Config.CardEffects;
        var v = Player.Blackjack;
        var phase = v.Phase switch
        {
            BjPhase.Betting => "Taking bets. Trade your bet to the dealer",
            BjPhase.Dealing => "Dealing",
            BjPhase.PlayerTurns => v.ActiveSeat is { } a && v.Seats.TryGetValue(a, out var turn) ? $"{Core.Chat.TablePosts.ShortName(turn.Player)}'s turn" : "Players' turns",
            BjPhase.DealerTurn => "Dealer's turn",
            _ => "Hand over",
        };
        ImGui.TextUnformatted(v.Round > 0 ? $"Hand {v.Round}" : "Hand");
        ImGui.SameLine();
        ImGui.TextColored(v.Phase == BjPhase.Settled ? Palette.Gold : Palette.Muted, phase);
        if (Player.LastHeardFromBlackjack == null)
            ImGui.TextColored(Palette.Muted, "No blackjack posts yet. The dealer's plugin posts the cards to party chat.");

        var mine = v.SeatOf(Me);
        if (mine != null)
        {
            DrawMoves(mine.Number);
            if (mine.Result is { } r)
                ImGui.TextColored(r.Returned >= r.Bet ? Palette.Good : Palette.Bad,
                    r.Returned > r.Bet ? $"You win {Gil.Format(r.Returned)} back on {Gil.Format(r.Bet)}!"
                    : r.Returned == r.Bet ? $"Push. Your {Gil.Format(r.Bet)} comes back (or stays for the next hand)."
                    : r.Returned > 0 ? $"You get {Gil.Format(r.Returned)} back on {Gil.Format(r.Bet)}."
                    : $"You lose {Gil.Format(r.Bet)}.");
        }
        if (v.Tabs.TryGetValue(Me, out var tab) || v.Tabs.TryGetValue(mine?.Player ?? "", out tab))
            ImGui.TextUnformatted($"Your tab: {Gil.Format(tab)}");
        if (message != null)
            ImGui.TextColored(messageBad ? Palette.Bad : Palette.Good, message);

        if (ImGui.Button(plugin.HandsWindow.IsOpen ? "Close the cards window" : "Open the cards window"))
            plugin.HandsWindow.Toggle();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("A separate, resizable window with big cards and your move buttons. Also /blackjack cards.");
        BlackjackFelt.Draw("pfelt", BlackjackFelt.From(v, Me), effects, 100);

        ImGui.TextColored(Palette.Muted, "Cards are the dealer's /dice 13 (1 is an Ace, 11 to 13 are J, Q, K). Suits are only for looks.");
        ImGui.TextColored(Palette.Muted, "Naturals pay 2.5x at once. Wins pay 2x. The dealer stands on a hard 17.");
    }

    private void DrawMoves(int seat)
    {
        var v = Player.Blackjack;
        if (v.ActiveSeat != seat || v.Phase != BjPhase.PlayerTurns)
            return;
        ImGui.TextColored(Palette.Gold, "Your turn!");
        foreach (var action in Enum.GetValues<BjAction>())
        {
            ImGui.SameLine();
            var can = v.Can(seat, action);
            if (!can)
                ImGui.BeginDisabled();
            if (ImGui.Button(Core.Blackjack.BjPosts.AskWord(action) + "##move"))
            {
                var err = Player.Ask(action);
                Show(err ?? $"Asked the dealer to {BlackjackTable.Describe(action)}."
                    + (action is BjAction.DoubleDown or BjAction.Split ? " Trade the extra bet over." : ""), err == null);
            }
            if (!can)
                ImGui.EndDisabled();
        }
    }

    private void DrawDealer()
    {
        ImGui.TextUnformatted("Dealer:");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(220);
        if (ImGui.InputTextWithHint("##dealer", "First Last@World", ref dealer, 64))
            SaveDealer();
        ImGui.SameLine();
        if (ImGui.Button("Use my target"))
        {
            if (Targeting.TargetName() is { } t)
            {
                dealer = t;
                SaveDealer();
            }
        }
        ImGui.SameLine();
        ImGui.TextColored(Palette.Muted, Player.LastHeardFromDealer is { } heard
            ? $"Last post {(int)(DateTime.Now - heard).TotalSeconds}s ago"
            : "No posts yet. Ask your dealer to turn on Post to chat.");
    }

    private void SaveDealer()
    {
        plugin.Config.DealerName = dealer.Trim();
        plugin.Config.Save();
    }

    private void DrawStatus()
    {
        var v = Player.View;
        var phase = v.Phase switch
        {
            RoundPhase.Betting => "Betting open",
            RoundPhase.Closed => "No more bets. Waiting for the roll",
            _ => v.Result is { } p ? $"Result: {Pockets.Describe(p)}" : "Rolled",
        };
        ImGui.TextUnformatted(v.Round > 0 ? $"Round {v.Round}" : "Round");
        ImGui.SameLine();
        ImGui.TextColored(v.Phase == RoundPhase.Rolled ? Palette.Gold : Palette.Muted, phase);

        var mine = Player.View.SeatOf(Me);
        if (mine != null)
        {
            ImGui.TextColored(Palette.Seat(mine.Seat), $"You're in seat {mine.Seat}");
            ImGui.SameLine();
            ImGui.TextUnformatted($"· {Gil.Format(mine.Bets.Sum(b => b.Amount))} on the board{(mine.FreePlay ? " (free play)" : "")}");
            if (Player.View.Payouts.TryGetValue(mine.Seat, out var pay))
            {
                ImGui.SameLine();
                ImGui.TextColored(pay.Returned > 0 ? Palette.Good : Palette.Bad,
                    pay.Returned > 0 ? $"· You win {Gil.Format(pay.Returned)} back!" : "· No win this time");
            }
        }
        if (Player.View.Tabs.TryGetValue(Me, out var tab) || Player.View.Tabs.TryGetValue(mine?.Player ?? "", out tab))
            ImGui.TextUnformatted($"Your tab: {Gil.Format(tab)}");

        if (Player.View.Payouts.Count > 0 && ImGui.TreeNode("Everyone's results"))
        {
            foreach (var p in Player.View.Payouts.Values.OrderBy(p => p.Seat))
                ImGui.TextColored(Palette.Seat(p.Seat), $"Seat {p.Seat} {p.Player}: bet {Gil.Format(p.Bet)}, back {Gil.Format(p.Returned)}");
            ImGui.TreePop();
        }
    }

    private void DrawBoardAndSlip()
    {
        ImGui.TextUnformatted("Plan your bets: click the board to add to your slip, right-click to take one off.");
        amount.Draw("Bet##pamount");

        var mySeat = Player.View.SeatOf(Me)?.Seat;
        var clicked = board.Draw("##pboard", ImGui.GetContentRegionAvail().X, ChipsOn, mySeat ?? 0, Player.View.Result, out var right);
        if (clicked != null)
        {
            if (amount.Value is { } a)
                Show(Player.AddToSlip(clicked, a));
            else
                Show("Enter a bet amount first.");
        }
        if (right != null)
            Player.RemoveFromSlip(right);

        if (Player.Slip.Count > 0)
        {
            ImGui.TextColored(Palette.Gold, $"Your slip ({Gil.Format(Player.Slip.Sum(b => b.Amount))}): "
                + string.Join(", ", Player.Slip.Select(b => $"{Gil.Format(b.Amount)} on {b.SpotId}")));
            if (ImGui.Button("Send slip to dealer"))
            {
                var err = Player.SendSlip();
                Show(err ?? "Sent! Trade your dealer the gil when they're ready.", err == null);
            }
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Sends your slip to the dealer by /tell. The dealer still places your bets after the trade.");
            ImGui.SameLine();
            if (ImGui.Button("Clear slip"))
                Player.Slip.Clear();
        }
        if (message != null)
            ImGui.TextColored(messageBad ? Palette.Bad : Palette.Good, message);
    }

    private void Show(string? text, bool good = false)
    {
        message = text;
        messageBad = !good;
    }

    private IEnumerable<Chip> ChipsOn(string spotId)
    {
        foreach (var seat in Player.View.SeatBets.Values)
            yield return new Chip(seat.Seat, seat.Bets.Where(b => b.SpotId == spotId).Sum(b => b.Amount));
        yield return new Chip(0, Player.Slip.Where(b => b.SpotId == spotId).Sum(b => b.Amount));
    }
}
