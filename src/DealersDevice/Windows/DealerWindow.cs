using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using DealersDevice.Core;
using DealersDevice.Core.Roulette;
using DealersDevice.Ui;

namespace DealersDevice.Windows;

/// <summary>The dealer's table: round buttons, seats, the board, payouts, tabs and house rules.</summary>
internal sealed class DealerWindow : Window
{
    private readonly Plugin plugin;
    private readonly BoardWidget board = new();
    private readonly AmountPicker amount = new();
    private readonly AmountPicker handGil = new();
    private int selected = 1;
    private BetSource source = BetSource.Trade;
    private bool overLimit;
    private string seatName = "";
    private int seatNameFor = -1;
    private string manualRoll = "";
    private string tabPlayer = "";
    private readonly AmountPicker tabAmount = new();
    private bool confirmForceClear;
    private readonly AmountPicker testGil = new();
    private string testRoll = "";
    private readonly BlackjackPanel blackjack;
    private GameKind? focus;

    public DealerWindow(Plugin plugin) : base("Dealer's Device###DealersDeviceDealer")
    {
        this.plugin = plugin;
        blackjack = new BlackjackPanel(plugin);
        focus = plugin.Config.DealerGame;
        Size = new Vector2(820, 900);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(620, 500), MaximumSize = new Vector2(4000, 4000) };
    }

    private Dealer Dealer => plugin.Dealer;
    private RouletteTable Table => plugin.Dealer.Table;
    private Configuration Config => plugin.Config;

    /// <summary>Shows a game's tab the next time the window draws.</summary>
    public void Focus(GameKind game) => focus = game;

    private bool Tab(string label, GameKind? game)
    {
        var flags = game != null && focus == game && label is "Roulette" or "Blackjack" ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
        if (!ImGui.BeginTabItem(label, flags))
            return false;
        if (game is { } g && Config.DealerGame != g)
        {
            Config.DealerGame = g;
            Config.Save();
        }
        return true;
    }

    public override void Draw()
    {
        DrawHeader();
        if (ImGui.BeginTabBar("dealer-tabs"))
        {
            if (Tab("Roulette", GameKind.Roulette))
            {
                DrawTable();
                ImGui.EndTabItem();
            }
            if (Tab("Blackjack", GameKind.Blackjack))
            {
                blackjack.DrawTable(DrawLog);
                ImGui.EndTabItem();
            }
            if (Tab("Blackjack macros", GameKind.Blackjack))
            {
                blackjack.DrawMacros();
                ImGui.EndTabItem();
            }
            if (Tab("Blackjack settings", GameKind.Blackjack))
            {
                blackjack.DrawSettings();
                ImGui.EndTabItem();
            }
            if (ImGui.BeginTabItem("Tabs and history"))
            {
                DrawTabs();
                ImGui.EndTabItem();
            }
            if (ImGui.BeginTabItem("Roulette rules"))
            {
                DrawRules();
                ImGui.EndTabItem();
            }
            ImGui.EndTabBar();
        }
        focus = null;
        Credit.Footer(plugin);
    }

    private void DrawHeader()
    {
        ImGui.TextUnformatted("Dealer mode");
        ImGui.SameLine();
        if (ImGui.SmallButton("Switch to player mode"))
            plugin.SwitchMode(PluginMode.Player);
        ImGui.SameLine();
        if (ImGui.SmallButton("Wheel"))
            plugin.WheelWindow.Toggle();

        var post = Config.PostToChat;
        if (ImGui.Checkbox("Post to chat", ref post))
        {
            Config.PostToChat = post;
            Config.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Party chat mode: the round buttons post the table so players without the plugin can follow.\nNothing is posted without you pressing a button.");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(90);
        var ch = (int)Config.PostChannel;
        if (ImGui.Combo("##channel", ref ch, ["Party", "Say", "Yell"], 3))
        {
            Config.PostChannel = (ChatChannel)ch;
            Config.Save();
        }
        ImGui.SameLine();
        var track = Config.TrackTrades;
        if (ImGui.Checkbox("Track trades", ref track))
        {
            Config.TrackTrades = track;
            Config.Save();
        }
        if (plugin.Sender.Pending > 0)
        {
            ImGui.SameLine();
            ImGui.TextColored(Palette.Muted, $"Sending {plugin.Sender.Pending} line(s)...");
            ImGui.SameLine();
            if (ImGui.SmallButton("Stop"))
                plugin.Sender.Clear();
        }
        if (plugin.Trades.CurrentPartner is { Length: > 0 } partner)
            ImGui.TextColored(Palette.Gold, $"Trading with {partner}...");

        var test = Dealer.TestMode;
        if (ImGui.Checkbox("Test mode", ref test))
        {
            if (test)
                Dealer.StartTest();
            else
                Dealer.EndTest();
            seatNameFor = -1;
            blackjack.ResetSelection();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Try both tables on your own: test players, pretend trades and rolls,\nand posts shown only in your chat log. Your real tables, tabs and history aren't touched.");
        if (Dealer.TestMode)
        {
            ImGui.SameLine();
            ImGui.TextColored(Palette.Gold, "TEST MODE: no gil moves, nothing is saved, posts only show in your chat log.");
            ImGui.SameLine();
            if (ImGui.SmallButton("Start over"))
            {
                Dealer.StartTest();
                seatNameFor = -1;
                blackjack.ResetSelection();
            }
        }
    }

    private void DrawTestTools()
    {
        if (!Dealer.TestMode)
            return;
        ImGui.Separator();
        ImGui.TextColored(Palette.Gold, $"Test tools for seat {selected}");
        testGil.Draw("##testgil");
        if (ImGui.Button("Pretend they traded me this"))
        {
            if (testGil.Value is { } g)
                Dealer.SimulateTrade(selected, g);
        }
        ImGui.SameLine();
        if (ImGui.Button("Pretend I paid them this"))
        {
            if (testGil.Value is { } g)
                Dealer.SimulateTrade(selected, -g);
        }
        ImGui.SameLine();
        if (ImGui.Button("Pay what's owed") && Table.Owed(selected) > 0)
            Dealer.SimulateTrade(selected, -Table.Owed(selected));

        ImGui.TextUnformatted("Roll:");
        ImGui.SameLine();
        ImGui.SetNextItemWidth(50);
        ImGui.InputText("##testroll", ref testRoll, 3);
        ImGui.SameLine();
        if (ImGui.Button("Pretend I rolled this") && int.TryParse(testRoll, out var r))
            Dealer.SimulateRoll(r);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("1 to 36, 37 for 0, 38 for 00. Works like your /random 38 would,\nincluding being held if betting is still open.\nA real /random 38 works in test mode too.");
        ImGui.SameLine();
        ImGui.TextColored(Palette.Muted, "or type /random 38 yourself.");
    }

    // ---------- Table tab ----------

    private void DrawTable()
    {
        DrawRoundBar();
        ImGui.Separator();
        DrawSeats();
        ImGui.Separator();
        DrawSelectedSeat();
        DrawTestTools();
        ImGui.Separator();
        DrawBoard();
        DrawUnassigned();
        DrawLog();
    }

    private void DrawRoundBar()
    {
        var phase = Table.Phase switch
        {
            RoundPhase.Betting => "Betting open",
            RoundPhase.Closed => $"Betting closed. Waiting for your /random {Table.Rules.DieSize}",
            _ => $"Result: {Pockets.Describe(Table.Result!.Value)}{(Table.ResultWasManual ? " (entered by hand)" : "")}",
        };
        ImGui.TextUnformatted($"Round {Table.Round}");
        ImGui.SameLine();
        ImGui.TextColored(Table.Phase == RoundPhase.Rolled ? Palette.Gold : Palette.Muted, phase);

        switch (Table.Phase)
        {
            case RoundPhase.Betting:
                if (ImGui.Button("Post: bets are open"))
                    Dealer.OpenBets();
                ImGui.SameLine();
                if (ImGui.Button("Post every seat's bets"))
                    Dealer.PostAllSeats();
                ImGui.SameLine();
                if (ImGui.Button("Close betting"))
                    Dealer.CloseBetting();
                if (Dealer.StrayRoll is { } stray)
                {
                    ImGui.TextColored(Palette.Bad, $"You rolled {Pockets.Label(stray)} while betting was open.");
                    ImGui.SameLine();
                    if (ImGui.Button($"Close betting and use {Pockets.Label(stray)}"))
                    {
                        Dealer.CloseBetting();
                        Dealer.ApplyRoll(stray, false);
                    }
                    ImGui.SameLine();
                    if (ImGui.Button("Ignore it"))
                        Dealer.StrayRoll = null;
                }
                break;

            case RoundPhase.Closed:
                if (ImGui.Button("Reopen betting"))
                    Dealer.Do(Table.ReopenBetting, "Betting reopened.");
                ImGui.SameLine();
                ImGui.TextColored(Palette.Muted, "Missed roll? Enter what the game showed:");
                ImGui.SameLine();
                ImGui.SetNextItemWidth(50);
                ImGui.InputText("##manualroll", ref manualRoll, 3);
                ImGui.SameLine();
                if (ImGui.Button("Use roll") && int.TryParse(manualRoll, out var r))
                {
                    Dealer.ApplyRoll(r, true);
                    manualRoll = "";
                }
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip("1 to 36, 37 for 0, 38 for 00. Marked as entered by hand in the history.");
                break;

            case RoundPhase.Rolled:
                if (ImGui.Button("Post result again"))
                    Dealer.Post(Core.Chat.TablePosts.Result(Table.Result!.Value));
                ImGui.SameLine();
                if (ImGui.Button("Post payouts"))
                    Dealer.PostPayouts();
                ImGui.SameLine();
                if (ImGui.Button("Discard roll"))
                    Dealer.DiscardRoll();
                ImGui.SameLine();
                if (Table.CanClear)
                {
                    if (ImGui.Button("Clear table"))
                        Dealer.ClearRound(false);
                }
                else if (!confirmForceClear)
                {
                    if (ImGui.Button("Clear table..."))
                        confirmForceClear = true;
                    if (ImGui.IsItemHovered())
                        ImGui.SetTooltip("Some winners haven't been paid yet.");
                }
                else
                {
                    ImGui.TextColored(Palette.Bad, "Winners still unpaid.");
                    ImGui.SameLine();
                    if (ImGui.Button("Clear anyway"))
                    {
                        Dealer.ClearRound(true);
                        confirmForceClear = false;
                    }
                    ImGui.SameLine();
                    if (ImGui.Button("Cancel"))
                        confirmForceClear = false;
                }
                break;
        }
    }

    private void DrawSeats()
    {
        if (!ImGui.BeginTable("seats", 8, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp))
            return;
        foreach (var h in new[] { "Seat", "Player", "Status", "Traded in", "On board", "Tab", "Returns", "Owed" })
            ImGui.TableSetupColumn(h);
        ImGui.TableHeadersRow();
        foreach (var s in Table.Seats)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.PushStyleColor(ImGuiCol.Text, Palette.Seat(s.Number));
            if (ImGui.Selectable($"Seat {s.Number}##seat{s.Number}", selected == s.Number, ImGuiSelectableFlags.SpanAllColumns))
                selected = s.Number;
            ImGui.PopStyleColor();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(s.IsEmpty ? "-" : s.Player!);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(Status(s));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(s.FreePlay ? "free play" : Gil.Format(s.Unplaced));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(Gil.Format(s.TotalBet));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(s.IsEmpty ? "" : Gil.Format(Table.Ledger.Balance(s.Player!)));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(Table.Phase == RoundPhase.Rolled ? Gil.Format(Table.Returned(s.Number)) : "");
            ImGui.TableNextColumn();
            var owed = Table.Owed(s.Number);
            if (owed > 0)
                ImGui.TextColored(Palette.Gold, Gil.Format(owed));
        }
        ImGui.EndTable();
    }

    private string Status(Seat s)
    {
        if (s.IsEmpty)
            return "Empty";
        if (Table.Phase == RoundPhase.Rolled)
            return s.Bets.Count == 0 ? "Sat out" : Table.Owed(s.Number) > 0 ? "Owed" : Table.Returned(s.Number) > 0 ? "Paid" : "Lost";
        if (s.RequestedSlip is { Count: > 0 })
            return "Slip waiting";
        if (s.Bets.Count > 0)
            return "Placed";
        if (s.Unplaced > 0)
            return "Traded";
        return s.Ready ? "Ready" : "Choosing";
    }

    private void DrawSelectedSeat()
    {
        var s = Table.Seat(selected);
        ImGui.TextColored(Palette.Seat(selected), $"Seat {selected}");
        ImGui.SameLine();

        if (seatNameFor != selected)
        {
            seatName = s.Player ?? "";
            seatNameFor = selected;
        }
        ImGui.SetNextItemWidth(200);
        ImGui.InputTextWithHint("##seatname", "First Last@World", ref seatName, 64);
        ImGui.SameLine();
        if (ImGui.Button("Seat player"))
            Dealer.Do(() => Table.SeatPlayer(selected, seatName), $"Seated {seatName} in seat {selected}.");
        ImGui.SameLine();
        if (ImGui.Button("Seat my target"))
        {
            if (Targeting.TargetName() is { } t)
            {
                seatName = t;
                Dealer.Do(() => Table.SeatPlayer(selected, t), $"Seated {t} in seat {selected}.");
            }
            else
            {
                Dealer.Note("Target a player first.", true);
            }
        }
        if (s.IsEmpty)
            return;
        ImGui.SameLine();
        if (ImGui.Button("Unseat"))
        {
            if (Dealer.Do(() => Table.Unseat(selected), $"Seat {selected} is empty."))
                seatNameFor = -1;
        }

        var free = s.FreePlay;
        if (ImGui.Checkbox("Free play", ref free) && s.Bets.Count == 0)
        {
            s.FreePlay = free;
            Dealer.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Bets are placed and paid as normal, but no gil or tab is involved.\nChange it before placing bets.");
        ImGui.SameLine();
        var ready = s.Ready;
        if (ImGui.Checkbox("Ready", ref ready))
        {
            s.Ready = ready;
            Dealer.Save();
        }
        ImGui.SameLine();
        if (ImGui.Button("Post this seat"))
            Dealer.PostSeat(selected);
        ImGui.SameLine();
        if (ImGui.Button("Post tab"))
            Dealer.PostTab(selected);

        if (!s.FreePlay && ImGui.TreeNode("Gil by hand"))
        {
            ImGui.TextColored(Palette.Muted, "For a trade the plugin missed. Adds to or takes from this seat's traded-in gil.");
            handGil.Draw("##handgil");
            if (ImGui.Button("Add") && handGil.Value is { } add)
            {
                Table.AddGilByHand(selected, add);
                Dealer.Note($"Added {Gil.Format(add)} to seat {selected} by hand.");
                Dealer.Save();
            }
            ImGui.SameLine();
            if (ImGui.Button("Take away") && handGil.Value is { } take)
            {
                Table.AddGilByHand(selected, -take);
                Dealer.Note($"Took {Gil.Format(take)} off seat {selected} by hand.");
                Dealer.Save();
            }
            ImGui.TreePop();
        }

        if (s.RequestedSlip is { Count: > 0 } slip)
        {
            ImGui.TextColored(Palette.Gold, "Bet slip: " + string.Join(", ", slip.Select(b => $"{Gil.Format(b.Amount)} on {b.SpotId}")));
            ImGui.SameLine();
            if (ImGui.Button("Place slip"))
            {
                var (placed, skipped) = Table.PlaceSlip(selected, slip);
                Dealer.Note($"Placed {placed} bet(s) from seat {selected}'s slip.");
                foreach (var sk in skipped)
                    Dealer.Note("Skipped " + sk, true);
                Dealer.Save();
            }
            ImGui.SameLine();
            if (ImGui.Button("Dismiss"))
            {
                s.RequestedSlip = null;
                Dealer.Save();
            }
        }

        if (Table.Phase == RoundPhase.Rolled && Table.Owed(selected) > 0)
        {
            ImGui.TextColored(Palette.Gold, $"Owed {Gil.Format(Table.Owed(selected))}. {(Dealer.TestMode ? "Pretend to pay it above" : "Trade it over (it's recorded automatically)")}, or:");
            ImGui.SameLine();
            if (ImGui.Button("Put on tab"))
                Dealer.Do(() => Table.SettleToTab(selected), $"Seat {selected}'s winnings went on their tab.");
            ImGui.SameLine();
            if (ImGui.Button("Mark paid"))
                Dealer.Do(() => Table.MarkPaid(selected), $"Seat {selected} marked as paid.");
        }
    }

    private void DrawBoard()
    {
        var s = Table.Seat(selected);
        if (Table.Phase == RoundPhase.Betting && !s.IsEmpty)
        {
            amount.Draw("Bet##amount");
            if (!s.FreePlay)
            {
                var src = (int)source;
                ImGui.TextUnformatted("Pay from:");
                ImGui.SameLine();
                if (ImGui.RadioButton($"Traded gil ({Gil.Format(s.Unplaced)})", ref src, (int)BetSource.Trade))
                    source = BetSource.Trade;
                ImGui.SameLine();
                if (ImGui.RadioButton($"Tab ({Gil.Format(Table.Ledger.Balance(s.Player!))})", ref src, (int)BetSource.Tab))
                    source = BetSource.Tab;
                ImGui.SameLine();
                if (ImGui.SmallButton("All traded gil") && s.Unplaced > 0)
                    amount.Set(s.Unplaced);
            }
            ImGui.SameLine();
            ImGui.Checkbox("Allow over max", ref overLimit);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Lets the next bet go over the max bet. It's noted in the ledger.");
            ImGui.TextColored(Palette.Muted, $"Click to place for seat {selected}. Right-click removes their newest chip there.");
        }
        else if (Table.Phase == RoundPhase.Betting)
        {
            ImGui.TextColored(Palette.Muted, "Seat a player to place bets.");
        }

        var clicked = board.Draw("##board", ImGui.GetContentRegionAvail().X, ChipsOn, selected, Table.Result, out var right);
        if (clicked != null && Table.Phase == RoundPhase.Betting && !s.IsEmpty)
        {
            if (amount.Value is { } a)
            {
                var src = s.FreePlay ? BetSource.Free : source;
                var over = overLimit;
                if (Dealer.Do(() => Table.PlaceBet(selected, clicked, a, src, over), $"Seat {selected}: {Gil.Format(a)} on {clicked}."))
                    overLimit = false;
            }
            else
            {
                Dealer.Note("Enter a bet amount first.", true);
            }
        }
        if (right != null && Table.Phase == RoundPhase.Betting)
            Dealer.Do(() => Table.RemoveLastBetOn(selected, right), $"Seat {selected}: removed a chip from {right}.");

        if (s.Bets.Count > 0)
        {
            ImGui.TextUnformatted($"Seat {selected} bets ({Gil.Format(s.TotalBet)}):");
            ImGui.SameLine();
            if (Table.CanUndo && ImGui.SmallButton("Undo"))
            {
                Table.Undo();
                Dealer.Save();
            }
            foreach (var bet in s.Bets.ToList())
            {
                var wins = Table.Result is { } p && bet.GetSpot().Wins(p);
                var line = $"{Gil.Format(bet.Amount)} on {bet.SpotId}{(bet.Source == BetSource.Tab ? " (from tab)" : "")}{(bet.OverLimit ? " (over max)" : "")}";
                if (wins)
                    ImGui.TextColored(Palette.Good, line + $"  wins {Gil.Format(bet.Amount * Table.Rules.MultiplierFor(bet.GetSpot().Kind))}");
                else
                    ImGui.TextUnformatted(line);
                if (Table.Phase == RoundPhase.Betting)
                {
                    ImGui.SameLine();
                    if (ImGui.SmallButton($"Remove##{bet.GetHashCode()}"))
                        Dealer.Do(() => Table.RemoveBet(selected, bet));
                }
            }
        }
    }

    private IEnumerable<Chip> ChipsOn(string spotId) =>
        Table.Seats.Where(s => !s.IsEmpty).Select(s => new Chip(s.Number, s.BetOn(spotId)));

    private void DrawUnassigned()
    {
        if (Table.UnassignedTrades.Count == 0)
            return;
        ImGui.Separator();
        ImGui.TextColored(Palette.Gold, "Trades from players who aren't seated:");
        for (var i = 0; i < Table.UnassignedTrades.Count; i++)
        {
            var (player, gil) = Table.UnassignedTrades[i];
            ImGui.TextUnformatted($"{player}: {Gil.Format(gil)}");
            ImGui.SameLine();
            if (ImGui.SmallButton($"Seat in seat {selected}##ua{i}"))
            {
                var index = i;
                Dealer.Do(() => Table.AssignUnassignedTrade(index, selected), $"Seated {player} in seat {selected} with {Gil.Format(gil)}.");
                break;
            }
            ImGui.SameLine();
            if (ImGui.SmallButton($"Forget##uaf{i}"))
            {
                Table.UnassignedTrades.RemoveAt(i);
                Dealer.Save();
                break;
            }
        }
    }

    private void DrawLog()
    {
        ImGui.Separator();
        ImGui.TextUnformatted("Activity");
        if (ImGui.BeginChild("log", new Vector2(0, 110), true))
        {
            foreach (var (time, text, problem) in Dealer.Log.AsEnumerable().Reverse().Take(50))
                ImGui.TextColored(problem ? Palette.Bad : Palette.Muted, $"{time:HH:mm:ss}  {text}");
        }
        ImGui.EndChild();
    }

    // ---------- Tabs and history ----------

    private void DrawTabs()
    {
        ImGui.TextUnformatted("Open tabs (shared by roulette and blackjack)");
        if (Table.Ledger.Tabs.Count == 0)
            ImGui.TextColored(Palette.Muted, "No one has a tab yet.");
        foreach (var (player, balance) in Table.Ledger.Tabs.OrderBy(t => t.Key).ToList())
        {
            ImGui.TextUnformatted($"{player}: {Gil.Format(balance)}");
            ImGui.SameLine();
            if (ImGui.SmallButton($"Select##tab{player}"))
                tabPlayer = player;
        }

        ImGui.Spacing();
        ImGui.TextUnformatted("Adjust a tab by hand (noted in the ledger)");
        ImGui.SetNextItemWidth(200);
        ImGui.InputTextWithHint("##tabplayer", "First Last@World", ref tabPlayer, 64);
        tabAmount.Draw("##tabamount");
        if (ImGui.Button("Add to tab") && tabAmount.Value is { } add && tabPlayer.Length > 0)
        {
            Table.Ledger.Adjust(tabPlayer.Trim(), add, "Added by hand");
            Dealer.Save();
        }
        ImGui.SameLine();
        if (ImGui.Button("Take from tab") && tabAmount.Value is { } take && tabPlayer.Length > 0)
        {
            if (!Table.Ledger.Adjust(tabPlayer.Trim(), -take, "Taken by hand"))
                Dealer.Note("A tab can't go below 0.", true);
            Dealer.Save();
        }
        ImGui.SameLine();
        if (ImGui.Button("Export ledger (CSV)"))
            Dealer.Note($"Ledger saved to {TableStore.ExportLedger(Table)}");

        ImGui.Separator();
        var (rounds, bet, returned, house) = Table.Summary();
        ImGui.TextUnformatted($"Roulette: {rounds} round(s), {Gil.Format(bet)} bet, {Gil.Format(returned)} paid back, house {Core.Chat.TablePosts.SignedGil(house)}");
        if (ImGui.BeginChild("history", new Vector2(0, 0), true))
        {
            foreach (var r in Table.History.AsEnumerable().Reverse())
            {
                ImGui.TextUnformatted($"Round {r.Round} · {r.TimeUtc.ToLocalTime():MMM d HH:mm} · {Pockets.Describe(r.Pocket)}{(r.ManualRoll ? " (by hand)" : "")} · house {Core.Chat.TablePosts.SignedGil(r.HouseNet)}");
                foreach (var s in r.Seats)
                    ImGui.TextColored(s.Net >= 0 ? Palette.Good : Palette.Muted,
                        $"    Seat {s.Seat} {s.Player}: bet {Gil.Format(s.TotalBet)}, back {Gil.Format(s.Returned)}{(s.FreePlay ? " (free play)" : "")}");
            }
        }
        ImGui.EndChild();
    }

    // ---------- House rules ----------

    private void DrawRules()
    {
        ImGui.TextColored(Palette.Muted, "Multiplier is the total handed back per gil bet, stake included (36 means 100k returns 3.6m).");
        if (!ImGui.BeginTable("rules", 4, ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingStretchProp))
            return;
        foreach (var h in new[] { "Bet", "Multiplier", "Max bet", "Max return" })
            ImGui.TableSetupColumn(h);
        ImGui.TableHeadersRow();
        var rules = Config.Rules;
        foreach (var kind in Enum.GetValues<BetKind>())
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(HouseRules.KindName(kind));
            ImGui.TableNextColumn();
            var mult = rules.MultiplierFor(kind);
            ImGui.SetNextItemWidth(80);
            if (ImGui.InputInt($"##mult{kind}", ref mult) && mult >= 1)
            {
                rules.Multipliers[kind] = mult;
                Config.Save();
            }
            ImGui.TableNextColumn();
            var max = Gil.Format(rules.MaxBetFor(kind));
            ImGui.SetNextItemWidth(90);
            if (ImGui.InputText($"##max{kind}", ref max, 16, ImGuiInputTextFlags.EnterReturnsTrue) && Gil.TryParse(max, out var m) && m > 0)
            {
                rules.MaxBets[kind] = m;
                Config.Save();
            }
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(Gil.Format(rules.MaxBetFor(kind) * rules.MultiplierFor(kind)));
        }
        ImGui.EndTable();
        ImGui.TextColored(Palette.Muted, "Press Enter after typing a max bet.");
        if (ImGui.Button("Reset to the house sheet"))
        {
            rules.Multipliers = HouseRules.DefaultMultipliers();
            rules.MaxBets = HouseRules.DefaultMaxBets();
            Config.Save();
        }

        ImGui.Separator();
        var gap = Config.PostGapSeconds;
        ImGui.SetNextItemWidth(120);
        if (ImGui.SliderFloat("Seconds between chat lines", ref gap, 0.5f, 3f))
        {
            Config.PostGapSeconds = gap;
            Config.Save();
        }
        var wheel = Config.ShowWheelOnSpin;
        if (ImGui.Checkbox("Open the wheel when betting closes", ref wheel))
        {
            Config.ShowWheelOnSpin = wheel;
            Config.Save();
        }
    }
}
