namespace DealersDevice.Core.Roulette;

public enum RoundPhase
{
    /// <summary>Players are choosing, trading in and having their bets placed.</summary>
    Betting,
    /// <summary>No more bets. Waiting for the dealer's /random.</summary>
    Closed,
    /// <summary>The roll is in. Paying winners.</summary>
    Rolled,
}

/// <summary>Where the gil for a bet came from, so removing the bet can put it back.</summary>
public enum BetSource { Trade, Tab, Free }

public sealed class PlacedBet
{
    public string SpotId { get; set; } = "";
    public long Amount { get; set; }
    public BetSource Source { get; set; }
    public bool OverLimit { get; set; }

    public BetSpot GetSpot() => BetCatalog.Get(SpotId);
}

public sealed class Seat
{
    public int Number { get; set; }
    public string? Player { get; set; }
    public bool Ready { get; set; }
    public bool FreePlay { get; set; }

    /// <summary>Gil traded to the dealer that is not on the board yet.</summary>
    public long Unplaced { get; set; }

    public List<PlacedBet> Bets { get; set; } = [];

    /// <summary>Bets the player sent by tell, waiting for the dealer to place them.</summary>
    public List<(string SpotId, long Amount)>? RequestedSlip { get; set; }

    /// <summary>Gil already handed back for this round's winnings (by trade or to the tab).</summary>
    public long PaidOut { get; set; }

    public bool IsEmpty => string.IsNullOrEmpty(Player);
    public long TotalBet => Bets.Sum(b => b.Amount);
    public long BetOn(string spotId) => Bets.Where(b => b.SpotId.Equals(spotId, StringComparison.OrdinalIgnoreCase)).Sum(b => b.Amount);
}

public sealed record OpResult(bool Ok, string? Error = null)
{
    public static readonly OpResult Success = new(true);
    public static OpResult Fail(string error) => new(false, error);
}

public enum TradeKind { BetGilIn, Payout, Refund, CashOut, Unmatched }

public sealed record TradeOutcome(TradeKind Kind, int? Seat, long Amount, string Note);

public sealed record SeatResult(int Seat, string Player, long TotalBet, long Returned, IReadOnlyList<string> WinningSpots, bool FreePlay)
{
    public long Net => Returned - TotalBet;
}

public sealed record RoundRecord(int Round, DateTime TimeUtc, int Pocket, IReadOnlyList<SeatResult> Seats, bool ManualRoll)
{
    public long HouseNet => Seats.Where(s => !s.FreePlay).Sum(s => -s.Net);
}

/// <summary>
/// The dealer's table: seats, bets, the roll and payouts. It never makes random numbers:
/// the result always comes from <see cref="ApplyRoll"/>, which the plugin feeds from the game's /random.
/// </summary>
public sealed class RouletteTable
{
    public const int SeatCount = 6;

    public HouseRules Rules { get; set; } = new();
    public Ledger Ledger { get; set; } = new();
    public Seat[] Seats { get; set; } = Enumerable.Range(1, SeatCount).Select(n => new Seat { Number = n }).ToArray();
    public RoundPhase Phase { get; set; } = RoundPhase.Betting;
    public int Round { get; set; } = 1;
    public int? Result { get; set; }
    public bool ResultWasManual { get; set; }
    public List<RoundRecord> History { get; set; } = [];

    /// <summary>Trades from players who aren't seated, waiting for the dealer to pick a seat.</summary>
    public List<(string Player, long Amount)> UnassignedTrades { get; set; } = [];

    private readonly Stack<Action> undo = new();

    public Seat Seat(int number) => Seats[number - 1];

    public Seat? SeatOf(string player) =>
        Seats.FirstOrDefault(s => !s.IsEmpty && NamesMatch(s.Player!, player));

    /// <summary>Matches "First Last" against "First Last@World" or "First Last" with a world tag.</summary>
    public static bool NamesMatch(string a, string b)
    {
        static string Core(string s) => (s.Contains('@') ? s[..s.IndexOf('@')] : s).Trim();
        return string.Equals(Core(a), Core(b), StringComparison.OrdinalIgnoreCase);
    }

    // ---------- Seating ----------

    public OpResult SeatPlayer(int seat, string player)
    {
        player = player.Trim();
        if (player.Length == 0)
            return OpResult.Fail("Enter a player name.");
        var existing = SeatOf(player);
        if (existing != null && existing.Number != seat)
            return OpResult.Fail($"{player} is already in seat {existing.Number}.");
        var s = Seat(seat);
        if (!s.IsEmpty && !NamesMatch(s.Player!, player) && (s.TotalBet > 0 || s.Unplaced > 0))
            return OpResult.Fail($"Seat {seat} still has {s.Player}'s gil on it.");
        s.Player = player;
        return OpResult.Success;
    }

    public OpResult Unseat(int seat)
    {
        var s = Seat(seat);
        if (s.TotalBet > 0 || s.Unplaced > 0)
            return OpResult.Fail("Return or clear this seat's gil first.");
        Seats[seat - 1] = new Seat { Number = seat };
        return OpResult.Success;
    }

    // ---------- Trades ----------

    /// <summary>
    /// Records a finished trade. A positive amount is gil the player gave the dealer, a negative amount is gil the dealer gave the player.
    /// </summary>
    public TradeOutcome RecordTrade(string player, long amount)
    {
        var seat = SeatOf(player);
        if (amount > 0)
        {
            if (seat == null)
            {
                UnassignedTrades.Add((player, amount));
                return new TradeOutcome(TradeKind.Unmatched, null, amount, $"{player} isn't seated. Pick a seat for {Gil.Format(amount)}.");
            }
            seat.Unplaced += amount;
            return new TradeOutcome(TradeKind.BetGilIn, seat.Number, amount, $"Seat {seat.Number} traded in {Gil.Format(amount)}.");
        }

        // Gil the dealer handed over goes to winnings owed first, then back from unplaced gil, then out of the tab.
        var left = -amount;
        var notes = new List<string>();
        TradeKind? kind = null;
        if (seat != null)
        {
            var pay = Math.Min(Owed(seat.Number), left);
            if (pay > 0)
            {
                seat.PaidOut += pay;
                left -= pay;
                kind = TradeKind.Payout;
                notes.Add($"paid {Gil.Format(pay)} in winnings");
            }
            var refund = Math.Min(seat.Unplaced, left);
            if (refund > 0)
            {
                seat.Unplaced -= refund;
                left -= refund;
                kind ??= TradeKind.Refund;
                notes.Add($"returned {Gil.Format(refund)} unplaced gil");
            }
        }
        var cash = Math.Min(Ledger.Balance(player), left);
        if (cash > 0)
        {
            Ledger.Adjust(player, -cash, "Cash out by trade");
            left -= cash;
            kind ??= TradeKind.CashOut;
            notes.Add($"cashed out {Gil.Format(cash)} from the tab");
        }
        if (left > 0)
            notes.Add($"{Gil.Format(left)} wasn't owed for anything");
        var who = seat != null ? $"Seat {seat.Number} ({player})" : player;
        return new TradeOutcome(kind ?? TradeKind.Unmatched, seat?.Number, -amount, $"{who}: {string.Join(", ", notes)}.");
    }

    public OpResult AssignUnassignedTrade(int index, int seat)
    {
        if (index < 0 || index >= UnassignedTrades.Count)
            return OpResult.Fail("That trade is gone.");
        var (player, amount) = UnassignedTrades[index];
        var r = SeatPlayer(seat, player);
        if (!r.Ok)
            return r;
        Seat(seat).Unplaced += amount;
        UnassignedTrades.RemoveAt(index);
        return OpResult.Success;
    }

    /// <summary>Typed-in gil for a trade the plugin didn't catch.</summary>
    public void AddGilByHand(int seat, long amount) => Seat(seat).Unplaced = Math.Max(0, Seat(seat).Unplaced + amount);

    // ---------- Bets ----------

    /// <summary>Gil a seat could still put on the board from this source.</summary>
    public long Available(int seat, BetSource source)
    {
        var s = Seat(seat);
        return source switch
        {
            BetSource.Trade => s.Unplaced,
            BetSource.Tab => s.IsEmpty ? 0 : Ledger.Balance(s.Player!),
            _ => long.MaxValue,
        };
    }

    public OpResult PlaceBet(int seat, string spotId, long amount, BetSource source, bool overrideLimit = false)
    {
        if (Phase != RoundPhase.Betting)
            return OpResult.Fail("Betting is closed.");
        var s = Seat(seat);
        if (s.IsEmpty)
            return OpResult.Fail($"Seat {seat} is empty.");
        if (!BetCatalog.TryGet(spotId, out var spot))
            return OpResult.Fail($"Unknown bet '{spotId}'.");
        if (amount <= 0)
            return OpResult.Fail("Enter an amount above 0.");
        if (s.FreePlay)
            source = BetSource.Free;
        else if (source == BetSource.Free)
            return OpResult.Fail("This seat isn't on free play.");
        if (amount > Available(seat, source))
            return OpResult.Fail(source == BetSource.Tab
                ? $"Tab only has {Gil.Format(Available(seat, source))}."
                : $"Only {Gil.Format(s.Unplaced)} traded in and not placed.");
        var max = Rules.MaxBetFor(spot.Kind);
        var over = s.BetOn(spot.Id) + amount > max;
        if (over && !overrideLimit)
            return OpResult.Fail($"Max bet on {spot.Id} is {Gil.Format(max)}. Seat {seat} already has {Gil.Format(s.BetOn(spot.Id))} there.");

        var bet = new PlacedBet { SpotId = spot.Id, Amount = amount, Source = source, OverLimit = over };
        Take(s, bet);
        s.Bets.Add(bet);
        if (over)
            Ledger.History.Add(new LedgerEntry(DateTime.UtcNow, s.Player!, 0, Ledger.Balance(s.Player!), $"Max bet override: {Gil.Format(amount)} on {spot.Id}"));
        undo.Push(() =>
        {
            s.Bets.Remove(bet);
            Give(s, bet);
        });
        return OpResult.Success;
    }

    public OpResult RemoveBet(int seat, PlacedBet bet)
    {
        if (Phase != RoundPhase.Betting)
            return OpResult.Fail("Betting is closed.");
        var s = Seat(seat);
        var index = s.Bets.IndexOf(bet);
        if (index < 0)
            return OpResult.Fail("That bet is gone.");
        s.Bets.RemoveAt(index);
        Give(s, bet);
        undo.Push(() =>
        {
            Take(s, bet);
            s.Bets.Insert(Math.Min(index, s.Bets.Count), bet);
        });
        return OpResult.Success;
    }

    /// <summary>Removes the newest bet on a spot for a seat (right-click on the board).</summary>
    public OpResult RemoveLastBetOn(int seat, string spotId)
    {
        var bet = Seat(seat).Bets.LastOrDefault(b => b.SpotId.Equals(spotId, StringComparison.OrdinalIgnoreCase));
        return bet == null ? OpResult.Fail("No bet there.") : RemoveBet(seat, bet);
    }

    public bool CanUndo => Phase == RoundPhase.Betting && undo.Count > 0;

    public void Undo()
    {
        if (CanUndo)
            undo.Pop()();
    }

    /// <summary>Places a slip the player sent by tell, as far as their traded gil (then tab) covers it.</summary>
    public (int Placed, List<string> Skipped) PlaceSlip(int seat, IEnumerable<(string SpotId, long Amount)> slip)
    {
        var placed = 0;
        var skipped = new List<string>();
        foreach (var (spotId, amount) in slip)
        {
            var source = Seat(seat).Unplaced >= amount ? BetSource.Trade : BetSource.Tab;
            var r = PlaceBet(seat, spotId, amount, source);
            if (r.Ok)
                placed++;
            else
                skipped.Add($"{Gil.Format(amount)} on {spotId}: {r.Error}");
        }
        Seat(seat).RequestedSlip = null;
        return (placed, skipped);
    }

    private void Take(Seat s, PlacedBet bet)
    {
        if (bet.Source == BetSource.Trade)
            s.Unplaced -= bet.Amount;
        else if (bet.Source == BetSource.Tab)
            Ledger.Adjust(s.Player!, -bet.Amount, $"Bet {Gil.Format(bet.Amount)} on {bet.SpotId}, round {Round}");
    }

    private void Give(Seat s, PlacedBet bet)
    {
        if (bet.Source == BetSource.Trade)
            s.Unplaced += bet.Amount;
        else if (bet.Source == BetSource.Tab)
            Ledger.Adjust(s.Player!, bet.Amount, $"Bet removed from {bet.SpotId}, round {Round}");
    }

    // ---------- Round ----------

    public OpResult CloseBetting()
    {
        if (Phase != RoundPhase.Betting)
            return OpResult.Fail("Betting is already closed.");
        Phase = RoundPhase.Closed;
        undo.Clear();
        return OpResult.Success;
    }

    public OpResult ReopenBetting()
    {
        if (Phase != RoundPhase.Closed)
            return OpResult.Fail("Betting can only reopen before the roll.");
        Phase = RoundPhase.Betting;
        return OpResult.Success;
    }

    /// <summary>Takes the dealer's /random result (1 to 38; 37 is 0 and 38 is 00).</summary>
    public OpResult ApplyRoll(int pocket, bool manual = false)
    {
        if (Phase != RoundPhase.Closed)
            return OpResult.Fail(Phase == RoundPhase.Betting ? "Close betting before rolling." : "This round already has a result.");
        if (!Pockets.IsValid(pocket))
            return OpResult.Fail($"{pocket} isn't a result on a 38-sided die.");
        Result = pocket;
        ResultWasManual = manual;
        Phase = RoundPhase.Rolled;
        return OpResult.Success;
    }

    /// <summary>Throws the roll away so the dealer can roll again, as long as nobody has been paid yet.</summary>
    public OpResult DiscardRoll()
    {
        if (Phase != RoundPhase.Rolled)
            return OpResult.Fail("There's no roll to discard.");
        if (Seats.Any(s => s.PaidOut > 0))
            return OpResult.Fail("Someone has already been paid for this roll.");
        Result = null;
        ResultWasManual = false;
        Phase = RoundPhase.Closed;
        return OpResult.Success;
    }

    /// <summary>Total gil a seat gets back this round (stakes included), or 0 before the roll.</summary>
    public long Returned(int seat)
    {
        if (Result is not { } pocket)
            return 0;
        return Seat(seat).Bets.Where(b => b.GetSpot().Wins(pocket)).Sum(b => b.Amount * Rules.MultiplierFor(b.GetSpot().Kind));
    }

    /// <summary>Gil still to hand back to a seat for this round.</summary>
    public long Owed(int seat) => Seat(seat).FreePlay ? 0 : Math.Max(0, Returned(seat) - Seat(seat).PaidOut);

    public bool IsSettled(int seat) => Phase != RoundPhase.Rolled || Owed(seat) == 0;

    /// <summary>Puts the rest of a seat's winnings on their tab.</summary>
    public OpResult SettleToTab(int seat)
    {
        var s = Seat(seat);
        var owed = Owed(seat);
        if (owed == 0)
            return OpResult.Fail("Nothing is owed.");
        Ledger.Adjust(s.Player!, owed, $"Winnings, round {Round} ({Pockets.Label(Result!.Value)})");
        s.PaidOut += owed;
        return OpResult.Success;
    }

    /// <summary>Marks winnings as paid when the dealer traded them without the plugin seeing the trade.</summary>
    public OpResult MarkPaid(int seat)
    {
        var owed = Owed(seat);
        if (owed == 0)
            return OpResult.Fail("Nothing is owed.");
        Seat(seat).PaidOut += owed;
        return OpResult.Success;
    }

    public IReadOnlyList<SeatResult> Results()
    {
        if (Result is not { } pocket)
            return [];
        return Seats.Where(s => !s.IsEmpty && s.Bets.Count > 0)
            .Select(s => new SeatResult(s.Number, s.Player!, s.TotalBet, Returned(s.Number),
                s.Bets.Where(b => b.GetSpot().Wins(pocket)).Select(b => b.SpotId).Distinct().ToList(), s.FreePlay))
            .ToList();
    }

    public bool CanClear => Phase == RoundPhase.Rolled && Seats.All(s => IsSettled(s.Number));

    /// <summary>Saves the round to history and clears the board for the next round. Unplaced gil stays with its seat.</summary>
    public OpResult ClearRound(bool force = false)
    {
        if (Phase != RoundPhase.Rolled)
            return OpResult.Fail("Roll before clearing the table.");
        if (!CanClear && !force)
            return OpResult.Fail("Some winners haven't been paid yet.");
        History.Add(new RoundRecord(Round, DateTime.UtcNow, Result!.Value, Results(), ResultWasManual));
        foreach (var s in Seats)
        {
            s.Bets.Clear();
            s.PaidOut = 0;
            s.Ready = false;
            s.RequestedSlip = null;
        }
        Result = null;
        ResultWasManual = false;
        Phase = RoundPhase.Betting;
        Round++;
        undo.Clear();
        return OpResult.Success;
    }

    /// <summary>Totals for this session's rounds.</summary>
    public (int Rounds, long Bet, long Returned, long HouseNet) Summary()
    {
        var paid = History.SelectMany(r => r.Seats).Where(s => !s.FreePlay).ToList();
        return (History.Count, paid.Sum(s => s.TotalBet), paid.Sum(s => s.Returned), History.Sum(r => r.HouseNet));
    }
}
