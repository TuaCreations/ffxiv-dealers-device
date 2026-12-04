using DealersDevice.Core;
using DealersDevice.Core.Chat;
using DealersDevice.Core.Roulette;
using DealersDevice.Game;

namespace DealersDevice;

/// <summary>Dealer mode: ties the table to trades, rolls, slips and chat posts.</summary>
internal sealed class Dealer
{
    private readonly Plugin plugin;

    public Dealer(Plugin plugin)
    {
        this.plugin = plugin;
        RealTable = TableStore.Load(plugin.Config.Rules);
        Blackjack = new BlackjackDealer(plugin, this);
    }

    /// <summary>The blackjack table. It shares this table's ledger, so tabs carry between games.</summary>
    public BlackjackDealer Blackjack { get; }

    /// <summary>The live table, saved to disk.</summary>
    public RouletteTable RealTable { get; }

    /// <summary>A throwaway table for test mode. Never saved, never touches real tabs or history.</summary>
    public RouletteTable? TestTable { get; private set; }

    /// <summary>
    /// Test mode: no gil, no other players. Trades and rolls can be simulated, and posts are only
    /// shown in your own chat log. The real table is left exactly as it was.
    /// </summary>
    public bool TestMode => TestTable != null;

    public RouletteTable Table => TestTable ?? RealTable;

    public const string TestPlayerPrefix = "Test Player ";

    public void StartTest()
    {
        TestTable = new RouletteTable { Rules = Config.Rules };
        for (var i = 1; i <= RouletteTable.SeatCount; i++)
            TestTable.SeatPlayer(i, $"{TestPlayerPrefix}{i}");
        Blackjack.StartTest(TestTable.Ledger);
        StrayRoll = null;
        Note("Test mode on. Nothing is saved, no gil moves, and posts only show in your chat log.");
    }

    public void EndTest()
    {
        TestTable = null;
        Blackjack.EndTest();
        StrayRoll = null;
        plugin.Sender.Clear();
        Note("Test mode off. Back to the real table.");
    }

    /// <summary>Test mode: pretend a seat's player traded gil (positive: to you; negative: you paid them).</summary>
    public void SimulateTrade(int seat, long gilChange)
    {
        var s = Table.Seat(seat);
        if (!TestMode || s.IsEmpty)
            return;
        var outcome = Table.RecordTrade(s.Player!, gilChange);
        Note("[Test] " + outcome.Note, outcome.Kind == TradeKind.Unmatched);
    }

    /// <summary>Test mode: feeds a roll as if your /random 38 had shown it.</summary>
    public void SimulateRoll(int value) =>
        OnRoll(null, new Roll(null, value, Table.Rules.DieSize));

    /// <summary>Recent things that happened, newest last, for the dealer window.</summary>
    public List<(DateTime Time, string Text, bool Problem)> Log { get; } = [];

    /// <summary>A /random that came in while betting was open, waiting for the dealer to accept or ignore it.</summary>
    public int? StrayRoll { get; set; }

    private Configuration Config => plugin.Config;
    private ChatSender Sender => plugin.Sender;

    public void Note(string text, bool problem = false)
    {
        Log.Add((DateTime.Now, text, problem));
        if (Log.Count > 200)
            Log.RemoveAt(0);
    }

    /// <summary>Runs a table change, notes any error and saves.</summary>
    public bool Do(Func<OpResult> op, string? success = null)
    {
        var r = op();
        if (!r.Ok)
            Note(r.Error ?? "That didn't work.", true);
        else if (success != null)
            Note(success);
        Save();
        return r.Ok;
    }

    public void Save()
    {
        if (!TestMode)
            TableStore.Save(RealTable);
        Blackjack.SaveOwn();
    }

    public void Post(IEnumerable<string> lines)
    {
        if (TestMode)
        {
            // Shown only to you, so you can check the posts without anyone seeing them.
            foreach (var line in lines)
                Services.Chat.Print(line, "Test post");
            return;
        }
        if (Config.PostToChat)
            Sender.Post(lines);
    }

    public void Post(string line) => Post([line]);

    // ---------- Round buttons ----------

    public void OpenBets() => Post(TablePosts.BetsOpen(Table.Round));

    public void CloseBetting()
    {
        if (!Do(Table.CloseBetting, $"Round {Table.Round}: betting closed. Waiting for your /random {Table.Rules.DieSize}."))
            return;
        Post(TablePosts.BetsClosed(Table.Round));
        plugin.WheelWindow.Spin(Config.ShowWheelOnSpin);
    }

    public void PostSeat(int seat) => Post(TablePosts.SeatBets(Table.Seat(seat)));

    public void PostAllSeats()
    {
        foreach (var s in Table.Seats.Where(s => !s.IsEmpty && s.Bets.Count > 0))
            PostSeat(s.Number);
    }

    public void ApplyRoll(int pocket, bool manual)
    {
        if (!Do(() => Table.ApplyRoll(pocket, manual), $"Rolled {Pockets.Describe(pocket)}{(manual ? " (entered by hand)" : "")}."))
            return;
        StrayRoll = null;
        plugin.WheelWindow.Land(pocket);
        Post(TablePosts.Result(pocket));
    }

    public void DiscardRoll()
    {
        if (Do(Table.DiscardRoll, "Roll discarded. Roll again."))
            plugin.WheelWindow.Spin(false);
    }

    public void PostPayouts() => Post(TablePosts.Payouts(Table.Results()));

    public void PostTab(int seat)
    {
        var s = Table.Seat(seat);
        if (!s.IsEmpty)
            Post(TablePosts.Tab(seat, s.Player!, Table.Ledger.Balance(s.Player!)));
    }

    public void ClearRound(bool force)
    {
        var round = Table.Round;
        if (Do(() => Table.ClearRound(force), $"Round {round} saved and cleared."))
            Post(TablePosts.Cleared(round));
    }

    // ---------- Game events ----------

    public void OnTrade(string partner, long gilChange)
    {
        if (Config.Mode != PluginMode.Dealer || !Config.TrackTrades)
            return;
        if (TestMode)
        {
            Note($"A real trade with {partner} ({Core.Chat.TablePosts.SignedGil(gilChange)}) happened during test mode and was not recorded.", true);
            return;
        }
        if (Config.DealerGame == GameKind.Blackjack)
        {
            Blackjack.OnTrade(partner, gilChange);
            // The tab is shared, and roulette's file is where it's saved.
            Save();
            return;
        }
        var outcome = Table.RecordTrade(partner, gilChange);
        Note(outcome.Note, outcome.Kind == TradeKind.Unmatched);
        Save();
    }

    public void OnRoll(string? roller, Roll roll)
    {
        if (Config.Mode != PluginMode.Dealer || !roll.IsSelf)
            return;
        if (roll.IsDice)
        {
            Blackjack.OnRoll(roll);
            Save();
            return;
        }
        if (roll.OutOf is { } outOf && outOf != Table.Rules.DieSize)
        {
            Note($"Ignored a /random out of {outOf}. The table rolls out of {Table.Rules.DieSize}.", true);
            return;
        }
        if (roll.OutOf == null)
        {
            Note($"Ignored a /random with no limit ({roll.Value}). Use /random {Table.Rules.DieSize}.", true);
            return;
        }
        switch (Table.Phase)
        {
            case RoundPhase.Closed:
                ApplyRoll(roll.Value, false);
                break;
            case RoundPhase.Betting:
                StrayRoll = roll.Value;
                Note($"You rolled {Pockets.Label(roll.Value)} with betting still open. Close betting and use it, or ignore it.", true);
                break;
            default:
                Note($"Ignored a second roll ({Pockets.Label(roll.Value)}). Discard the first roll if you meant to roll again.", true);
                break;
        }
    }

    public void OnSlip(string sender, List<(string SpotId, long Amount)> bets)
    {
        if (Config.Mode != PluginMode.Dealer)
            return;
        if (TestMode)
        {
            Note($"{sender} sent a bet slip during test mode. It was not recorded.", true);
            return;
        }
        var seat = Table.SeatOf(sender);
        if (seat == null)
        {
            Note($"{sender} sent a bet slip but isn't seated.", true);
            return;
        }
        seat.RequestedSlip = [.. seat.RequestedSlip ?? [], .. bets];
        Note($"Seat {seat.Number} sent a slip: {string.Join(", ", bets.Select(b => $"{Gil.Format(b.Amount)} on {b.SpotId}"))}.");
        Save();
    }
}
