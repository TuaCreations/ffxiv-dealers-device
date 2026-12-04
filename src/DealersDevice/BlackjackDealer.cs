using DealersDevice.Core;
using DealersDevice.Core.Blackjack;
using DealersDevice.Core.Chat;
using DealersDevice.Core.Roulette;

namespace DealersDevice;

/// <summary>Dealer side of blackjack: the table, the dealer's /dice, posts, macros and players' move requests.</summary>
internal sealed class BlackjackDealer
{
    private readonly Plugin plugin;
    private readonly Dealer dealer;

    public BlackjackDealer(Plugin plugin, Dealer dealer)
    {
        this.plugin = plugin;
        this.dealer = dealer;
        RealTable = TableStore.LoadBlackjack(plugin.Config.BlackjackRules, dealer.RealTable.Ledger);
    }

    public BlackjackTable RealTable { get; }

    public BlackjackTable? TestTable { get; private set; }

    public BlackjackTable Table => TestTable ?? RealTable;

    /// <summary>When the dealer last pressed a roll button, so a late /dice can be told from a stray one.</summary>
    public DateTime? RollRequested { get; private set; }

    /// <summary>A /dice that came when no card was wanted, waiting for the dealer to use it or ignore it.</summary>
    public int? StrayCard { get; set; }

    /// <summary>Natural blackjacks and busts for the effects: (seat or null for dealer, hand, natural?).</summary>
    public event Action<int?, int, bool>? Flash;

    private Configuration Config => plugin.Config;

    public void StartTest(Ledger testLedger)
    {
        TestTable = new BlackjackTable { Rules = Config.BlackjackRules };
        TestTable.UseLedger(testLedger);
        for (var i = 1; i <= BlackjackTable.SeatCount; i++)
            TestTable.SeatPlayer(i, $"{Dealer.TestPlayerPrefix}{i}");
        StrayCard = null;
    }

    public void EndTest()
    {
        TestTable = null;
        StrayCard = null;
    }

    /// <summary>Saves both tables, since blackjack changes the tabs kept in roulette's file.</summary>
    public void Save() => dealer.Save();

    public void SaveOwn()
    {
        if (TestTable == null)
            TableStore.Save(RealTable);
    }

    /// <summary>Runs a table change, notes errors, posts what happened and saves.</summary>
    public bool Do(Func<OpResult> op, string? success = null)
    {
        var r = op();
        if (!r.Ok)
            dealer.Note(r.Error ?? "That didn't work.", true);
        else
        {
            if (success != null)
                dealer.Note(success);
            AfterChange();
        }
        Save();
        return r.Ok;
    }

    private void AfterChange()
    {
        foreach (var e in Table.Events)
        {
            switch (e)
            {
                case BjEvent.Natural n:
                    Flash?.Invoke(n.Seat, 0, true);
                    dealer.Note(n.Seat == null ? "Dealer has blackjack!" : $"Seat {n.Seat} has blackjack! Owed {Gil.Format(n.Returned)}.");
                    break;
                case BjEvent.Bust b:
                    Flash?.Invoke(b.Seat, b.Hand, false);
                    break;
                case BjEvent.CardDealt c:
                    dealer.Note($"{(c.Seat == null ? "Dealer" : $"Seat {c.Seat}")} drew {c.Card} ({(c.Soft ? "soft " : "")}{c.Total}).");
                    break;
            }
        }
        if (Config.BlackjackAutoPost)
            dealer.Post(BjPosts.For(Table, Table.Events));
    }

    // ---------- Buttons ----------

    public void OpenBets() => dealer.Post(BjPosts.BetsOpen(Table.Round));

    public void PostBets()
    {
        foreach (var s in Table.Seats.Where(s => s.HasBet))
            dealer.Post(BjPosts.SeatBet(s));
    }

    public void CloseBets()
    {
        // Each seat's bet goes out just before the close, so the player plugins know every stake.
        if (Config.BlackjackAutoPost && Table.Phase == BjPhase.Betting)
            PostBets();
        Do(Table.CloseBets, $"Hand {Table.Round}: bets closed. Roll for the dealer's card.");
    }

    /// <summary>Rolls the dealer's /dice for the next card. In test mode it picks a number locally instead.</summary>
    public void Roll()
    {
        if (TestTable != null)
        {
            ApplyRank(Random.Shared.Next(1, Table.Rules.DieSize + 1), "test roll");
            return;
        }
        RollRequested = DateTime.UtcNow;
        plugin.Sender.Commands(Config.BlackjackRollCommands);
    }

    /// <summary>A hit: the dealer's roll for the active hand.</summary>
    public void Hit()
    {
        if (!Table.Can(BjAction.Hit))
        {
            dealer.Note("No hand can hit right now.", true);
            return;
        }
        Table.ActiveSeat()!.Asked = null;
        Roll();
    }

    public void Stand() => Do(() => Table.Stand());

    public void DoubleDown(BetSource? source)
    {
        if (Do(() => Table.DoubleDown(source)))
            Roll();
    }

    public void Split(BetSource? source)
    {
        if (Do(() => Table.Split(source)))
            Roll();
    }

    public void DealerStand() => Do(Table.DealerStand);

    /// <summary>Carries out the move a player asked for.</summary>
    public void DoAsked(BjSeat seat)
    {
        switch (seat.Asked)
        {
            case BjAction.Hit: Hit(); break;
            case BjAction.Stand: Stand(); break;
            case BjAction.DoubleDown: DoubleDown(null); break;
            case BjAction.Split: Split(null); break;
        }
    }

    public void ApplyRank(int rank, string how)
    {
        var card = new Card(rank, SuitPicker.Pick());
        var target = Table.NextCardFor();
        if (Do(() => Table.ApplyCard(card), $"Card {card} ({how}) for {target}."))
            StrayCard = null;
    }

    public void Undo()
    {
        Table.Undo();
        dealer.Note("Took back the last card or move. Players' plugins still show it until the next post.");
        Save();
    }

    public void ClearRound(bool force)
    {
        var round = Table.Round;
        if (Do(() => Table.ClearRound(force), $"Hand {round} saved and cleared."))
            dealer.Post(BjPosts.RoundOver(round));
    }

    public void VoidRound()
    {
        var round = Table.Round;
        if (Do(Table.VoidRound, $"Hand {round} voided. Every bet went back to traded gil or tab."))
            dealer.Post(BjPosts.BetsOpen(Table.Round));
    }

    public void PostResults() => dealer.Post(BjPosts.Results(Table.Results()));

    public void PostTab(int seat)
    {
        var s = Table.Seat(seat);
        if (!s.IsEmpty)
            dealer.Post(BjPosts.Tab(seat, s.Player!, Table.SharedLedger().Balance(s.Player!)));
    }

    // ---------- Macros ----------

    /// <summary>The values macros can fill in, from the hand whose turn it is (or the selected seat).</summary>
    public Dictionary<string, string> MacroValues(int selectedSeat)
    {
        var seat = Table.ActiveSeat() ?? Table.Seat(selectedSeat);
        var hand = Table.ActiveHand() ?? seat.Hands.FirstOrDefault();
        var me = Services.PlayerState.IsLoaded ? Services.PlayerState.CharacterName : "the dealer";
        var values = new Dictionary<string, string>
        {
            ["player"] = seat.IsEmpty ? "friend" : TablePosts.ShortName(seat.Player!),
            ["seat"] = seat.Number.ToString(),
            ["bet"] = Gil.Format(hand?.Bet ?? seat.TotalBet),
            ["payout"] = Gil.Format(Table.Owed(seat.Number)),
            ["dealer"] = me,
        };
        if (hand?.Cards.Count > 0)
        {
            values["card"] = hand.Cards[^1].ToString();
            values["total"] = hand.Total().ToString();
        }
        if (Table.Phase is BjPhase.DealerTurn or BjPhase.Settled && Table.DealerCards.Count > 0)
        {
            values["card"] = Table.DealerCards[^1].ToString();
            values["total"] = Table.DealerTotal().Total.ToString();
        }
        return values;
    }

    public void RunMacro(string name, int selectedSeat)
    {
        var steps = Macros.Parse(Config.MacroText(name), MacroValues(selectedSeat));
        if (TestTable != null)
        {
            foreach (var s in steps.Where(s => s.Command != null))
                Services.Chat.Print(s.Command!, "Test macro");
            return;
        }
        plugin.Sender.Run(steps);
    }

    // ---------- Game events ----------

    public void OnRoll(Roll roll)
    {
        if (!roll.IsSelf)
            return;
        if (roll.OutOf is { } outOf && outOf != Table.Rules.DieSize)
        {
            dealer.Note($"Ignored a /dice out of {outOf}. Blackjack rolls /dice {Table.Rules.DieSize}.", true);
            return;
        }
        if (!Card.IsValidRank(roll.Value) || roll.Value > Table.Rules.DieSize)
        {
            dealer.Note($"Ignored a /dice of {roll.Value}. Use /dice {Table.Rules.DieSize} for cards.", true);
            return;
        }
        RollRequested = null;
        if (Table.WantsCard || Table.Can(BjAction.Hit))
            ApplyRank(roll.Value, "your /dice");
        else
        {
            StrayCard = roll.Value;
            dealer.Note($"You rolled {roll.Value} but no card is needed right now. Use it or ignore it.", true);
        }
    }

    public void OnTrade(string partner, long gilChange)
    {
        var outcome = Table.RecordTrade(partner, gilChange);
        dealer.Note(outcome.Note, outcome.Kind == TradeKind.Unmatched);
        Save();
    }

    public void SimulateTrade(int seat, long gilChange)
    {
        var s = Table.Seat(seat);
        if (TestTable == null || s.IsEmpty)
            return;
        var outcome = Table.RecordTrade(s.Player!, gilChange);
        dealer.Note("[Test] " + outcome.Note, outcome.Kind == TradeKind.Unmatched);
    }

    /// <summary>A player pressed a move button in their plugin.</summary>
    public void OnPost(string sender, BjPost post)
    {
        if (Config.Mode != PluginMode.Dealer || post is not BjPost.Ask ask)
            return;
        if (TestTable != null)
        {
            dealer.Note($"{sender} asked for a move during test mode. It was not recorded.", true);
            return;
        }
        var seat = Table.SeatOf(sender);
        if (seat == null || seat.Number != ask.Seat)
        {
            dealer.Note($"{sender} asked to {BlackjackTable.Describe(ask.Action)} for seat {ask.Seat}, but isn't seated there.", true);
            return;
        }
        var r = Table.RecordAsk(sender, ask.Action);
        dealer.Note(r.Ok ? $"Seat {seat.Number} asks to {BlackjackTable.Describe(ask.Action)}." : r.Error!, !r.Ok);
    }
}
