using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using DealersDevice.Core;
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

    public PlayerWindow(Plugin plugin) : base("Roulette###DealersDevicePlayer")
    {
        this.plugin = plugin;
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
        ImGui.Separator();
        DrawStatus();
        ImGui.Separator();
        DrawBoardAndSlip();
        Credit.Footer(plugin);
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
