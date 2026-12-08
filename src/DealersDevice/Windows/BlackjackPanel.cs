using System.Numerics;
using Dalamud.Bindings.ImGui;
using DealersDevice.Core;
using DealersDevice.Core.Blackjack;
using DealersDevice.Core.Chat;
using DealersDevice.Core.Roulette;
using DealersDevice.Ui;

namespace DealersDevice.Windows;

/// <summary>The dealer's blackjack table, macros and limits, drawn inside the dealer window.</summary>
internal sealed class BlackjackPanel
{
    private readonly Plugin plugin;
    private readonly AmountPicker bet = new();
    private readonly AmountPicker handGil = new();
    private readonly AmountPicker testGil = new();
    private readonly CardEffects effects = new();
    private int selected = 1;
    private int sourceChoice; // 0 auto, 1 traded gil, 2 tab
    private bool overLimit;
    private string seatName = "";
    private int seatNameFor = -1;
    private string manualCard = "";
    private bool confirmForceClear;
    private bool confirmVoid;
    private string macroName = Macros.Names[0];
    private string macroText = "";
    private string? macroLoaded;
    private string vipName = "";
    private readonly AmountPicker vipMax = new();

    public BlackjackPanel(Plugin plugin)
    {
        this.plugin = plugin;
        Dealer.Flash += (seat, hand, natural) => effects.Trigger(CardEffects.Key(seat, hand), natural);
    }

    private BlackjackDealer Dealer => plugin.Dealer.Blackjack;
    private BlackjackTable Table => Dealer.Table;
    private Configuration Config => plugin.Config;
    private Ledger Ledger => Table.SharedLedger();

    private BetSource? Source => sourceChoice switch { 1 => BetSource.Trade, 2 => BetSource.Tab, _ => null };

    public void ResetSelection() => seatNameFor = -1;

    // ---------- Table tab ----------

    public void DrawTable(Action drawLog)
    {
        effects.Enabled = Config.CardEffects;
        DrawPhaseBar();
        ImGui.Separator();
        DrawMacroButtons();
        if (ImGui.Button(plugin.HandsWindow.IsOpen ? "Close the cards window" : "Open the cards window"))
            plugin.HandsWindow.Toggle();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("A separate, resizable window with big cards. Also /blackjack cards.");
        BlackjackFelt.Draw("bjfelt", BlackjackFelt.From(Table), effects, 96, n => selected = n, selected);
        DrawSeats();
        ImGui.Separator();
        DrawSelectedSeat();
        DrawTestTools();
        DrawUnassigned();
        drawLog();
    }

    private void DrawPhaseBar()
    {
        ImGui.TextUnformatted($"Hand {Table.Round}");
        ImGui.SameLine();
        ImGui.TextColored(Table.Phase == BjPhase.Settled ? Palette.Gold : Palette.Muted, PhaseText());

        switch (Table.Phase)
        {
            case BjPhase.Betting:
                if (ImGui.Button("Post: bets are open"))
                    Dealer.OpenBets();
                ImGui.SameLine();
                if (ImGui.Button("Close bets and deal"))
                    Dealer.CloseBets();
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip("Posts each seat's bet, closes betting, then roll for the dealer's card and two cards per seat.");
                break;

            case BjPhase.Dealing:
                RollButton($"Roll: {Table.NextCardFor()}");
                if (Table.DealerCards.Count == 0)
                {
                    ImGui.SameLine();
                    if (ImGui.Button("Reopen bets"))
                        Dealer.Do(Table.ReopenBets, "Bets reopened.");
                }
                break;

            case BjPhase.PlayerTurns:
                DrawTurnButtons();
                break;

            case BjPhase.DealerTurn:
                if (Table.State.AwaitingSoft17)
                {
                    ImGui.TextColored(Palette.Gold, "Soft 17: you may hit or stand.");
                    ImGui.SameLine();
                    RollButton("Hit soft 17");
                    ImGui.SameLine();
                    if (ImGui.Button("Stand on soft 17"))
                        Dealer.DealerStand();
                }
                else
                {
                    RollButton("Roll: dealer draws");
                    ImGui.SameLine();
                    ImGui.TextColored(Palette.Muted, "The dealer draws until 17 or more.");
                }
                break;

            case BjPhase.Settled:
                if (ImGui.Button("Post results"))
                    Dealer.PostResults();
                ImGui.SameLine();
                DrawClearButton();
                break;
        }

        if (Table.Phase is BjPhase.Dealing or BjPhase.PlayerTurns or BjPhase.DealerTurn)
        {
            ImGui.TextColored(Palette.Muted, "Missed a roll? Card the game showed (1-13):");
            ImGui.SameLine();
            ImGui.SetNextItemWidth(40);
            ImGui.InputText("##manualcard", ref manualCard, 2);
            ImGui.SameLine();
            if (ImGui.Button("Use card") && int.TryParse(manualCard, out var r))
            {
                if (Card.IsValidRank(r))
                    Dealer.ApplyRank(r, "entered by hand");
                else
                    plugin.Dealer.Note("Cards are 1 to 13.", true);
                manualCard = "";
            }
        }
        if (Dealer.StrayCard is { } stray)
        {
            ImGui.TextColored(Palette.Bad, $"You rolled {stray} when no card was needed.");
            ImGui.SameLine();
            if (Table.WantsCard && ImGui.Button($"Use {stray}"))
                Dealer.ApplyRank(stray, "your earlier /dice");
            ImGui.SameLine();
            if (ImGui.Button("Ignore##stray"))
                Dealer.StrayCard = null;
        }

        if (Table.CanUndo)
        {
            if (ImGui.SmallButton("Undo last card or move"))
                Dealer.Undo();
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("For a roll in the wrong chat or a misclick. Trades and payouts can't be undone.");
            ImGui.SameLine();
        }
        if (Table.Phase != BjPhase.Betting)
        {
            if (!confirmVoid)
            {
                if (ImGui.SmallButton("Void this hand..."))
                    confirmVoid = true;
            }
            else
            {
                ImGui.TextColored(Palette.Bad, "Give every bet back and redeal?");
                ImGui.SameLine();
                if (ImGui.SmallButton("Void it"))
                {
                    Dealer.VoidRound();
                    confirmVoid = false;
                }
                ImGui.SameLine();
                if (ImGui.SmallButton("Cancel##void"))
                    confirmVoid = false;
            }
        }
        else
        {
            ImGui.NewLine();
        }
    }

    private string PhaseText() => Table.Phase switch
    {
        BjPhase.Betting => "Taking bets",
        BjPhase.Dealing => "Dealing",
        BjPhase.PlayerTurns => $"Seat {Table.State.ActiveSeat}'s turn",
        BjPhase.DealerTurn => "Dealer's turn",
        _ => "Hand over. Pay the winners",
    };

    private void RollButton(string label)
    {
        if (ImGui.Button(label))
            Dealer.Roll();
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip(Dealer.TestTable != null
                ? "Test mode: picks a card here instead of rolling."
                : $"Sends: {Config.BlackjackRollCommands.Replace("\n", "  then  ")}\nThe card is read from your roll in party chat.");
        if (Dealer.RollRequested is { } at && (DateTime.UtcNow - at).TotalSeconds < 8)
        {
            ImGui.SameLine();
            ImGui.TextColored(Palette.Muted, "Waiting for your /dice...");
        }
    }

    private void DrawTurnButtons()
    {
        var s = Table.ActiveSeat()!;
        var hand = Table.ActiveHand()!;
        ImGui.TextColored(Palette.Seat(s.Number), $"Seat {s.Number} ({TablePosts.ShortName(s.Player!)}){(s.Hands.Count > 1 ? $", hand {Table.State.ActiveHand + 1}" : "")}: {hand.Total()}");
        if (s.Asked is { } asked)
        {
            ImGui.SameLine();
            ImGui.TextColored(Palette.Gold, $"asks to {BlackjackTable.Describe(asked)}");
            ImGui.SameLine();
            if (ImGui.Button($"Do it: {BjPosts.AskWord(asked)}"))
                Dealer.DoAsked(s);
            ImGui.SameLine();
            if (ImGui.SmallButton("Dismiss"))
                s.Asked = null;
        }

        if (Table.WantsCard)
        {
            RollButton(hand.Doubled ? "Roll: double down card" : $"Roll: second card for hand {Table.State.ActiveHand + 1}");
            return;
        }
        Disabled(!Table.Can(BjAction.Hit), () =>
        {
            if (ImGui.Button("Hit (roll)"))
                Dealer.Hit();
        });
        ImGui.SameLine();
        Disabled(!Table.Can(BjAction.Stand), () =>
        {
            if (ImGui.Button("Stand"))
                Dealer.Stand();
        });
        ImGui.SameLine();
        Disabled(!Table.Can(BjAction.DoubleDown), () =>
        {
            if (ImGui.Button($"Double down (+{Gil.Format(hand.Bet)}, roll)"))
                Dealer.DoubleDown(Source);
        });
        ImGui.SameLine();
        Disabled(!Table.Can(BjAction.Split), () =>
        {
            if (ImGui.Button($"Split (+{Gil.Format(hand.Bet)}, roll)"))
                Dealer.Split(Source);
        });
        if (!s.FreePlay && (Table.Can(BjAction.DoubleDown) || Table.Can(BjAction.Split)))
        {
            ImGui.SameLine();
            ImGui.TextColored(Palette.Muted, $"Traded {Gil.Format(s.Unplaced)}, tab {Gil.Format(Ledger.Balance(s.Player!))}");
        }
    }

    private static void Disabled(bool disabled, Action draw)
    {
        if (disabled)
            ImGui.BeginDisabled();
        draw();
        if (disabled)
            ImGui.EndDisabled();
    }

    private void DrawClearButton()
    {
        if (Table.CanClear)
        {
            if (ImGui.Button("Clear table for the next hand"))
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
    }

    private void DrawMacroButtons()
    {
        if (!ImGui.CollapsingHeader("Macros", ImGuiTreeNodeFlags.DefaultOpen))
            return;
        var width = ImGui.GetContentRegionAvail().X;
        var x = 0f;
        foreach (var name in Macros.Names)
        {
            var w = ImGui.CalcTextSize(name).X + ImGui.GetStyle().FramePadding.X * 2;
            if (x > 0 && x + w < width)
                ImGui.SameLine();
            else
                x = 0;
            if (ImGui.SmallButton(name + "##m"))
                Dealer.RunMacro(name, selected);
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip(Preview(name));
            x += w + ImGui.GetStyle().ItemSpacing.X;
        }
    }

    private string Preview(string name)
    {
        var steps = Macros.Parse(Config.MacroText(name), Dealer.MacroValues(selected));
        return steps.Count == 0 ? "(empty: write it in the Macros tab)"
            : string.Join("\n", steps.Select(s => s.Command ?? $"(wait {s.WaitSeconds}s)"));
    }

    private void DrawSeats()
    {
        if (!ImGui.BeginTable("bjseats", 7, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp))
            return;
        foreach (var h in new[] { "Seat", "Player", "Traded in", "Bet", "Tab", "Returns", "Owed" })
            ImGui.TableSetupColumn(h);
        ImGui.TableHeadersRow();
        foreach (var s in Table.Seats)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.PushStyleColor(ImGuiCol.Text, Palette.Seat(s.Number));
            if (ImGui.Selectable($"Seat {s.Number}##bjseat{s.Number}", selected == s.Number, ImGuiSelectableFlags.SpanAllColumns))
                selected = s.Number;
            ImGui.PopStyleColor();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(s.IsEmpty ? "-" : s.Player!);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(s.FreePlay ? "free play" : Gil.Format(s.Unplaced));
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(s.HasBet ? Gil.Format(s.TotalBet) : "");
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(s.IsEmpty ? "" : Gil.Format(Ledger.Balance(s.Player!)));
            ImGui.TableNextColumn();
            var ret = Table.Returned(s.Number);
            ImGui.TextUnformatted(ret > 0 || Table.Phase == BjPhase.Settled && s.HasBet ? Gil.Format(ret) : "");
            ImGui.TableNextColumn();
            var owed = Table.Owed(s.Number);
            if (owed > 0)
                ImGui.TextColored(Palette.Gold, Gil.Format(owed));
        }
        ImGui.EndTable();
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
        ImGui.InputTextWithHint("##bjseatname", "First Last@World", ref seatName, 64);
        ImGui.SameLine();
        if (ImGui.Button("Seat player##bj"))
            Dealer.Do(() => Table.SeatPlayer(selected, seatName), $"Seated {seatName} in seat {selected}.");
        ImGui.SameLine();
        if (ImGui.Button("Seat my target##bj"))
        {
            if (Targeting.TargetName() is { } t)
            {
                seatName = t;
                Dealer.Do(() => Table.SeatPlayer(selected, t), $"Seated {t} in seat {selected}.");
            }
            else
            {
                plugin.Dealer.Note("Target a player first.", true);
            }
        }
        if (s.IsEmpty)
            return;
        ImGui.SameLine();
        if (ImGui.Button("Unseat##bj") && Dealer.Do(() => Table.Unseat(selected), $"Seat {selected} is empty."))
            seatNameFor = -1;
        ImGui.SameLine();
        if (ImGui.Button("Post tab##bj"))
            Dealer.PostTab(selected);

        var free = s.FreePlay;
        if (ImGui.Checkbox("Free play##bj", ref free) && !s.HasBet)
        {
            s.FreePlay = free;
            Dealer.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Plays and pays as normal, but no gil or tab is involved. Change it before betting.");

        if (Table.Phase == BjPhase.Betting)
        {
            var max = Table.Rules.MaxBetFor(s.Player);
            ImGui.TextColored(Palette.Muted, $"Bet for seat {selected} ({Gil.Format(Table.Rules.MinBet)} to {Gil.Format(max)}, in {Gil.Format(BlackjackRules.Step)} steps)");
            bet.Draw("Bet##bjbet");
            if (!s.FreePlay)
            {
                ImGui.TextUnformatted("Pay from:");
                ImGui.SameLine();
                ImGui.RadioButton("Traded gil, then tab", ref sourceChoice, 0);
                ImGui.SameLine();
                ImGui.RadioButton($"Traded gil ({Gil.Format(s.Unplaced)})", ref sourceChoice, 1);
                ImGui.SameLine();
                ImGui.RadioButton($"Tab ({Gil.Format(Ledger.Balance(s.Player!))})", ref sourceChoice, 2);
            }
            if (ImGui.Button("Place bet"))
            {
                if (bet.Value is { } a)
                {
                    var over = overLimit;
                    if (Dealer.Do(() => Table.PlaceBet(selected, a, Source, over), $"Seat {selected} bets {Gil.Format(a)}."))
                        overLimit = false;
                }
                else
                {
                    plugin.Dealer.Note("Enter a bet amount first.", true);
                }
            }
            ImGui.SameLine();
            if (!s.FreePlay && s.Unplaced > 0 && ImGui.Button($"Bet all traded gil ({Gil.Format(BlackjackRules.RoundToStep(s.Unplaced))})"))
            {
                var all = Math.Min(BlackjackRules.RoundToStep(s.Unplaced), s.Unplaced);
                Dealer.Do(() => Table.PlaceBet(selected, all, BetSource.Trade, overLimit), $"Seat {selected} bets {Gil.Format(all)}.");
            }
            ImGui.SameLine();
            if (s.HasBet && ImGui.Button("Take bet back"))
                Dealer.Do(() => Table.ClearBet(selected), $"Seat {selected}'s bet went back.");
            ImGui.SameLine();
            ImGui.Checkbox("Allow over the limit##bj", ref overLimit);
        }

        if (!s.FreePlay && ImGui.TreeNode("Gil by hand##bj"))
        {
            ImGui.TextColored(Palette.Muted, "For a trade the plugin missed. Adds to or takes from this seat's traded-in gil.");
            handGil.Draw("##bjhandgil");
            if (ImGui.Button("Add##bjhand") && handGil.Value is { } add)
            {
                Table.AddGilByHand(selected, add);
                plugin.Dealer.Note($"Added {Gil.Format(add)} to seat {selected} by hand.");
                Dealer.Save();
            }
            ImGui.SameLine();
            if (ImGui.Button("Take away##bjhand") && handGil.Value is { } take)
            {
                Table.AddGilByHand(selected, -take);
                plugin.Dealer.Note($"Took {Gil.Format(take)} off seat {selected} by hand.");
                Dealer.Save();
            }
            ImGui.TreePop();
        }

        var owed = Table.Owed(selected);
        if (owed > 0)
        {
            ImGui.TextColored(Palette.Gold, $"Owed {Gil.Format(owed)}. {(Dealer.TestTable != null ? "Pretend to pay it below" : "Trade it over (it's recorded automatically)")}, or:");
            ImGui.SameLine();
            if (ImGui.Button("Put on tab##bj"))
                Dealer.Do(() => Table.SettleToTab(selected), $"Seat {selected}'s winnings went on their tab.");
            ImGui.SameLine();
            if (ImGui.Button("Leave on table##bj"))
                Dealer.Do(() => Table.LeaveOnTable(selected), $"Seat {selected}'s {Gil.Format(owed)} stays on the table for the next hand.");
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip("Keeps it as traded-in gil for the next hand, such as a push left to ride.");
            ImGui.SameLine();
            if (ImGui.Button("Mark paid##bj"))
                Dealer.Do(() => Table.MarkPaid(selected), $"Seat {selected} marked as paid.");
        }
    }

    private void DrawTestTools()
    {
        if (Dealer.TestTable == null)
            return;
        ImGui.Separator();
        ImGui.TextColored(Palette.Gold, $"Test tools for seat {selected}. Roll buttons pick a card here instead of /dice.");
        testGil.Draw("##bjtestgil");
        if (ImGui.Button("Pretend they traded me this##bj") && testGil.Value is { } g)
            Dealer.SimulateTrade(selected, g);
        ImGui.SameLine();
        if (ImGui.Button("Pretend I paid them this##bj") && testGil.Value is { } p)
            Dealer.SimulateTrade(selected, -p);
        ImGui.SameLine();
        if (ImGui.Button("Pay what's owed##bj") && Table.Owed(selected) > 0)
            Dealer.SimulateTrade(selected, -Table.Owed(selected));
        if (Table.Phase == BjPhase.PlayerTurns && Table.ActiveSeat() is { } active)
        {
            ImGui.TextUnformatted("Pretend the player pressed:");
            foreach (var a in Enum.GetValues<BjAction>())
            {
                ImGui.SameLine();
                if (ImGui.SmallButton(BjPosts.AskWord(a) + "##testask"))
                {
                    active.Asked = a;
                    plugin.Dealer.Note($"[Test] Seat {active.Number} asks to {BlackjackTable.Describe(a)}.");
                }
            }
        }
    }

    private void DrawUnassigned()
    {
        var list = Table.State.UnassignedTrades;
        if (list.Count == 0)
            return;
        ImGui.Separator();
        ImGui.TextColored(Palette.Gold, "Trades from players who aren't seated:");
        for (var i = 0; i < list.Count; i++)
        {
            var t = list[i];
            ImGui.TextUnformatted($"{t.Player}: {Gil.Format(t.Amount)}");
            ImGui.SameLine();
            if (ImGui.SmallButton($"Seat in seat {selected}##bjua{i}"))
            {
                var index = i;
                Dealer.Do(() => Table.AssignUnassignedTrade(index, selected), $"Seated {t.Player} in seat {selected} with {Gil.Format(t.Amount)}.");
                break;
            }
            ImGui.SameLine();
            if (ImGui.SmallButton($"Forget##bjuaf{i}"))
            {
                list.RemoveAt(i);
                Dealer.Save();
                break;
            }
        }
    }

    // ---------- Macros tab ----------

    public void DrawMacros()
    {
        ImGui.TextColored(Palette.Muted, "Write macros like in game: one line each, \"/wait 2\" lines or <wait.2> at the end. A line with no command goes to party chat.");
        ImGui.TextColored(Palette.Muted, "These fill in from the table: {player} {seat} {card} {total} {bet} {payout} {dealer}");
        if (ImGui.BeginChild("macrolist", new Vector2(190, 0), true))
        {
            foreach (var name in Macros.Names)
            {
                var custom = Config.BlackjackMacros.ContainsKey(name);
                if (ImGui.Selectable((custom ? "* " : "") + name, macroName == name))
                    macroName = name;
            }
        }
        ImGui.EndChild();
        ImGui.SameLine();
        if (ImGui.BeginChild("macroedit", Vector2.Zero, false))
        {
            if (macroLoaded != macroName)
            {
                macroText = Config.MacroText(macroName);
                macroLoaded = macroName;
            }
            ImGui.TextUnformatted(macroName);
            if (ImGui.InputTextMultiline("##macrotext", ref macroText, 4000, new Vector2(-1, 260)))
            {
                Config.BlackjackMacros[macroName] = macroText;
                Config.Save();
            }
            if (ImGui.Button("Send to chat"))
                Dealer.RunMacro(macroName, selected);
            ImGui.SameLine();
            if (ImGui.Button("Reset to default"))
            {
                Config.BlackjackMacros.Remove(macroName);
                Config.Save();
                macroLoaded = null;
            }
            ImGui.Spacing();
            ImGui.TextColored(Palette.Muted, $"What it sends now (seat {selected} or the hand in play):");
            ImGui.TextWrapped(Preview(macroName));
        }
        ImGui.EndChild();
    }

    // ---------- Settings, limits and history ----------

    public void DrawSettings()
    {
        var rules = Config.BlackjackRules;
        ImGui.TextUnformatted("Table limits");
        ImGui.TextColored(Palette.Muted, $"Bets go in {Gil.Format(BlackjackRules.Step)} steps. Press Enter after typing.");
        LimitBox("Minimum bet", rules.MinBet, v => rules.MinBet = v);
        LimitBox("Maximum bet", rules.MaxBet, v => rules.MaxBet = Math.Max(v, rules.MinBet));

        ImGui.Spacing();
        ImGui.TextUnformatted("VIP limits");
        foreach (var (name, max) in rules.VipMaxBets.OrderBy(v => v.Key).ToList())
        {
            ImGui.TextUnformatted($"{name}: up to {Gil.Format(max)}");
            ImGui.SameLine();
            if (ImGui.SmallButton($"Remove##vip{name}"))
            {
                rules.VipMaxBets.Remove(name);
                Config.Save();
            }
        }
        ImGui.SetNextItemWidth(200);
        ImGui.InputTextWithHint("##vipname", "First Last@World", ref vipName, 64);
        ImGui.SameLine();
        if (ImGui.SmallButton("Use target##vip") && Targeting.TargetName() is { } t)
            vipName = t;
        vipMax.Draw("VIP max##vipmax");
        if (ImGui.Button("Add VIP") && vipName.Trim().Length > 0 && vipMax.Value is { } vm)
        {
            rules.VipMaxBets[vipName.Trim()] = BlackjackRules.RoundToStep(vm);
            vipName = "";
            Config.Save();
        }

        ImGui.Separator();
        ImGui.TextUnformatted("Payouts (total handed back per gil bet)");
        ImGui.TextColored(Palette.Muted, $"Natural blackjack {rules.NaturalReturn}x, win {rules.WinReturn}x, push 1x. A dealer natural beats every hand but a natural.");

        ImGui.Separator();
        ImGui.TextUnformatted("Roll buttons send");
        var roll = Config.BlackjackRollCommands;
        if (ImGui.InputTextMultiline("##rollcmd", ref roll, 200, new Vector2(240, 50)))
        {
            Config.BlackjackRollCommands = roll;
            Config.Save();
        }
        ImGui.SameLine();
        if (ImGui.SmallButton("Reset##roll"))
        {
            Config.BlackjackRollCommands = "/p\n/dice 13";
            Config.Save();
        }
        ImGui.TextColored(Palette.Muted, "/dice shows in your current chat channel, so \"/p\" switches to party first.");

        var auto = Config.BlackjackAutoPost;
        if (ImGui.Checkbox("Post cards, totals and results to chat as you play", ref auto))
        {
            Config.BlackjackAutoPost = auto;
            Config.Save();
        }
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("Players' plugins read these \"[Blackjack]\" lines to show the cards.\nPost to chat (at the top) must be on too.");
        var fx = Config.CardEffects;
        if (ImGui.Checkbox("Blackjack and bust effects", ref fx))
        {
            Config.CardEffects = fx;
            Config.Save();
        }

        ImGui.Separator();
        var (rounds, betTotal, returned, house) = Table.Summary();
        ImGui.TextUnformatted($"This table: {rounds} hand(s), {Gil.Format(betTotal)} bet, {Gil.Format(returned)} paid back, house {TablePosts.SignedGil(house)}");
        if (ImGui.BeginChild("bjhistory", new Vector2(0, 0), true))
        {
            foreach (var r in Table.History.AsEnumerable().Reverse())
            {
                ImGui.TextUnformatted($"Hand {r.Round} · {r.TimeUtc.ToLocalTime():MMM d HH:mm} · dealer {r.DealerCards} ({r.DealerTotal}) · house {TablePosts.SignedGil(r.HouseNet)}");
                foreach (var s in r.Seats)
                    ImGui.TextColored(s.Net >= 0 ? Palette.Good : Palette.Muted,
                        $"    Seat {s.Seat} {s.Player}: bet {Gil.Format(s.TotalBet)}, back {Gil.Format(s.Returned)} ({string.Join(", ", s.Hands.Select(BlackjackFelt.ResultWord))}){(s.FreePlay ? " (free play)" : "")}");
            }
        }
        ImGui.EndChild();
    }

    private void LimitBox(string label, long value, Action<long> set)
    {
        var text = Gil.Format(value);
        ImGui.SetNextItemWidth(100);
        if (ImGui.InputText(label + "##lim", ref text, 16, ImGuiInputTextFlags.EnterReturnsTrue) && Gil.TryParse(text, out var v) && v > 0)
        {
            set(BlackjackRules.RoundToStep(v));
            Config.Save();
        }
        ImGui.SameLine();
        if (ImGui.SmallButton($"-10k##{label}") && value > BlackjackRules.Step)
        {
            set(value - BlackjackRules.Step);
            Config.Save();
        }
        ImGui.SameLine();
        if (ImGui.SmallButton($"+10k##{label}"))
        {
            set(value + BlackjackRules.Step);
            Config.Save();
        }
    }
}
