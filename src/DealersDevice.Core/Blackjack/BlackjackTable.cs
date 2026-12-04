using System.Runtime.Serialization;
using System.Text.Json;
using DealersDevice.Core.Roulette;

namespace DealersDevice.Core.Blackjack;

public enum BjPhase
{
    /// <summary>Players trade in and the dealer places their bets.</summary>
    Betting,
    /// <summary>The dealer's face-up card, then two cards for each hand.</summary>
    Dealing,
    /// <summary>Going around the table: hit, stand, double down or split.</summary>
    PlayerTurns,
    /// <summary>The dealer draws until standing or busting.</summary>
    DealerTurn,
    /// <summary>Everything is decided. Paying winners.</summary>
    Settled,
}

public enum HandResult { Pending, Natural, Bust, Win, Push, Lose }

public enum BjAction { Hit, Stand, DoubleDown, Split }

public sealed class BjHand
{
    public List<Card> Cards { get; set; } = [];
    public long Bet { get; set; }
    public bool Doubled { get; set; }
    public bool Stood { get; set; }
    public bool FromSplit { get; set; }
    public HandResult Result { get; set; } = HandResult.Pending;

    public int Total() => HandMath.Evaluate(Cards).Total;
    public bool Soft() => HandMath.Evaluate(Cards).Soft;
    public bool IsBust() => Total() > 21;

    /// <summary>A two-card 21 that wasn't made from a split.</summary>
    public bool IsNatural() => !FromSplit && HandMath.IsNatural(Cards);

    /// <summary>No more cards or choices for this hand.</summary>
    public bool IsDone() => Stood || Result != HandResult.Pending;
}

public sealed class BjSeat
{
    public int Number { get; set; }
    public string? Player { get; set; }
    public bool FreePlay { get; set; }

    /// <summary>Gil traded to the dealer that isn't bet yet.</summary>
    public long Unplaced { get; set; }

    /// <summary>The part of this hand's starting bet that came out of the player's tab, so removing the bet can put it back.</summary>
    public long StakeFromTab { get; set; }

    /// <summary>One hand, or two after a split. Empty until a bet is placed.</summary>
    public List<BjHand> Hands { get; set; } = [];

    /// <summary>Gil already handed back this round (by trade, to the tab, or left on the table).</summary>
    public long PaidOut { get; set; }

    /// <summary>The last move the player asked for from their plugin, waiting for the dealer.</summary>
    public BjAction? Asked { get; set; }

    public bool IsEmpty => string.IsNullOrEmpty(Player);
    public bool HasBet => Hands.Count > 0;
    public long TotalBet => Hands.Sum(h => h.Bet);
}

public sealed record PendingTrade(string Player, long Amount);

/// <summary>Everything that changes during play. Kept apart so undo can put it back as one piece.</summary>
public sealed class BjState
{
    public BjSeat[] Seats { get; set; } = Enumerable.Range(1, BlackjackTable.SeatCount).Select(n => new BjSeat { Number = n }).ToArray();
    public List<Card> DealerCards { get; set; } = [];
    public BjPhase Phase { get; set; } = BjPhase.Betting;
    public int Round { get; set; } = 1;
    public int? ActiveSeat { get; set; }
    public int ActiveHand { get; set; }

    /// <summary>The dealer is on a soft 17 and must choose to hit or stand.</summary>
    public bool AwaitingSoft17 { get; set; }

    public List<PendingTrade> UnassignedTrades { get; set; } = [];
}

/// <summary>Something that happened at the table, for chat posts and the card effects.</summary>
public abstract record BjEvent
{
    /// <param name="Seat">Null for the dealer.</param>
    public sealed record CardDealt(int? Seat, int Hand, Card Card, int Total, bool Soft) : BjEvent;
    public sealed record Natural(int? Seat, long Returned) : BjEvent;
    public sealed record Bust(int? Seat, int Hand, int Total) : BjEvent;
    public sealed record Stood(int? Seat, int Hand, int Total) : BjEvent;
    public sealed record Doubled(int Seat, long Bet) : BjEvent;
    public sealed record Split(int Seat, long BetEach) : BjEvent;
    public sealed record Turn(int Seat, int Hand, int Total) : BjEvent;
    public sealed record DealerTurn : BjEvent;
    public sealed record DealerSoft17 : BjEvent;
    public sealed record BetsClosed(int Round) : BjEvent;
    public sealed record Settled(int Round) : BjEvent;
}

public sealed record BjSeatResult(int Seat, string Player, long TotalBet, long Returned, IReadOnlyList<HandResult> Hands, bool FreePlay)
{
    public long Net => Returned - TotalBet;
}

public sealed record BjRoundRecord(int Round, DateTime TimeUtc, string DealerCards, int DealerTotal, IReadOnlyList<BjSeatResult> Seats)
{
    public long HouseNet => Seats.Where(s => !s.FreePlay).Sum(s => -s.Net);
}

/// <summary>
/// The dealer's blackjack table. It never makes up a card's rank: every card comes through
/// <see cref="ApplyCard"/>, which the plugin feeds from the dealer's /dice 13. Only the suit is picked for looks.
/// Tabs live in a <see cref="Ledger"/> shared with roulette.
/// </summary>
public sealed class BlackjackTable
{
    /// <summary>A party holds 8: the dealer and up to 7 players.</summary>
    public const int SeatCount = 7;

    private const int MaxUndo = 40;

    public BlackjackRules Rules { get; set; } = new();
    public BjState State { get; set; } = new();
    public List<BjRoundRecord> History { get; set; } = [];

    private Ledger ledger = new();
    private readonly Stack<(string State, Dictionary<string, long> Tabs, int HistoryCount)> undo = new();

    /// <summary>Events from the last change, oldest first.</summary>
    [IgnoreDataMember]
    public List<BjEvent> Events { get; } = [];

    // Shortcuts.
    [IgnoreDataMember]
    public BjSeat[] Seats => State.Seats;
    [IgnoreDataMember]
    public List<Card> DealerCards => State.DealerCards;
    [IgnoreDataMember]
    public BjPhase Phase => State.Phase;
    [IgnoreDataMember]
    public int Round => State.Round;

    /// <summary>Uses a ledger shared with the other games, so a player's tab is the same at every table.</summary>
    public void UseLedger(Ledger shared) => ledger = shared;

    public Ledger SharedLedger() => ledger;

    public BjSeat Seat(int number) => Seats[number - 1];

    public BjSeat? SeatOf(string player) => Seats.FirstOrDefault(s => !s.IsEmpty && RouletteTable.NamesMatch(s.Player!, player));

    public (int Total, bool Soft) DealerTotal() => HandMath.Evaluate(DealerCards);

    public BjSeat? ActiveSeat() => State.ActiveSeat is { } n ? Seat(n) : null;

    public BjHand? ActiveHand() => ActiveSeat() is { } s && State.ActiveHand < s.Hands.Count ? s.Hands[State.ActiveHand] : null;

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
        if (!s.IsEmpty && !RouletteTable.NamesMatch(s.Player!, player) && (s.HasBet || s.Unplaced > 0))
            return OpResult.Fail($"Seat {seat} still has {s.Player}'s gil on it.");
        s.Player = player;
        return OpResult.Success;
    }

    public OpResult Unseat(int seat)
    {
        var s = Seat(seat);
        if (s.HasBet || s.Unplaced > 0)
            return OpResult.Fail("Return or clear this seat's gil first.");
        Seats[seat - 1] = new BjSeat { Number = seat };
        return OpResult.Success;
    }

    // ---------- Trades ----------

    /// <summary>
    /// Records a finished trade: positive is gil the player gave the dealer, negative is gil the dealer gave the player.
    /// Gil handed over pays winnings first, then returns unplaced gil, then cashes out the tab.
    /// </summary>
    public TradeOutcome RecordTrade(string player, long amount)
    {
        // Undo can't reach back past a trade, or it would forget the gil.
        undo.Clear();
        var seat = SeatOf(player);
        if (amount > 0)
        {
            if (seat == null)
            {
                State.UnassignedTrades.Add(new PendingTrade(player, amount));
                return new TradeOutcome(TradeKind.Unmatched, null, amount, $"{player} isn't seated. Pick a seat for {Gil.Format(amount)}.");
            }
            seat.Unplaced += amount;
            return new TradeOutcome(TradeKind.BetGilIn, seat.Number, amount, $"Seat {seat.Number} traded in {Gil.Format(amount)}.");
        }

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
        var cash = Math.Min(ledger.Balance(player), left);
        if (cash > 0)
        {
            ledger.Adjust(player, -cash, "Cash out by trade");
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
        if (index < 0 || index >= State.UnassignedTrades.Count)
            return OpResult.Fail("That trade is gone.");
        var t = State.UnassignedTrades[index];
        var r = SeatPlayer(seat, t.Player);
        if (!r.Ok)
            return r;
        Seat(seat).Unplaced += t.Amount;
        State.UnassignedTrades.RemoveAt(index);
        return OpResult.Success;
    }

    /// <summary>Typed-in gil for a trade the plugin didn't catch.</summary>
    public void AddGilByHand(int seat, long amount)
    {
        undo.Clear();
        Seat(seat).Unplaced = Math.Max(0, Seat(seat).Unplaced + amount);
    }

    // ---------- Bets ----------

    /// <summary>Where a bet's gil comes from: free play, traded gil, or the tab, in that order.</summary>
    private BetSource? PickSource(BjSeat s, long amount, BetSource? wanted)
    {
        if (s.FreePlay)
            return BetSource.Free;
        if (wanted == BetSource.Free)
            return null;
        if (wanted is { } w)
            return Available(s, w) >= amount ? w : null;
        if (s.Unplaced >= amount)
            return BetSource.Trade;
        if (ledger.Balance(s.Player!) >= amount)
            return BetSource.Tab;
        return null;
    }

    private long Available(BjSeat s, BetSource source) => source switch
    {
        BetSource.Trade => s.Unplaced,
        BetSource.Tab => s.IsEmpty ? 0 : ledger.Balance(s.Player!),
        _ => s.FreePlay ? long.MaxValue : 0,
    };

    private string NotEnough(BjSeat s, long amount) =>
        $"Seat {s.Number} needs {Gil.Format(amount)} traded in or on their tab (has {Gil.Format(s.Unplaced)} traded, {Gil.Format(ledger.Balance(s.Player!))} on tab).";

    private void Take(BjSeat s, long amount, BetSource source, string reason)
    {
        if (source == BetSource.Trade)
            s.Unplaced -= amount;
        else if (source == BetSource.Tab)
            ledger.Adjust(s.Player!, -amount, $"{reason}, blackjack hand {Round}");
    }

    /// <summary>Adds to a seat's bet for this hand. The total must fit the table limits unless the dealer overrides them.</summary>
    public OpResult PlaceBet(int seat, long amount, BetSource? source = null, bool overrideLimit = false)
    {
        Events.Clear();
        if (Phase != BjPhase.Betting)
            return OpResult.Fail("Bets are closed.");
        var s = Seat(seat);
        if (s.IsEmpty)
            return OpResult.Fail($"Seat {seat} is empty.");
        if (amount <= 0)
            return OpResult.Fail("Enter an amount above 0.");
        var total = s.TotalBet + amount;
        if (!overrideLimit && Rules.CheckBet(total, s.Player) is { } why)
            return OpResult.Fail(why);
        if (PickSource(s, amount, source) is not { } src)
            return OpResult.Fail(NotEnough(s, amount));
        Snapshot();
        Take(s, amount, src, $"Bet {Gil.Format(amount)}");
        if (src == BetSource.Tab)
            s.StakeFromTab += amount;
        if (s.Hands.Count == 0)
            s.Hands.Add(new BjHand());
        s.Hands[0].Bet += amount;
        return OpResult.Success;
    }

    /// <summary>Takes a seat's bet off the table, back to traded gil and tab.</summary>
    public OpResult ClearBet(int seat)
    {
        Events.Clear();
        if (Phase != BjPhase.Betting)
            return OpResult.Fail("Bets are closed.");
        var s = Seat(seat);
        if (!s.HasBet)
            return OpResult.Fail("No bet to take back.");
        Snapshot();
        if (!s.FreePlay)
        {
            if (s.StakeFromTab > 0)
                ledger.Adjust(s.Player!, s.StakeFromTab, $"Bet taken back, blackjack hand {Round}");
            s.Unplaced += s.TotalBet - s.StakeFromTab;
        }
        s.StakeFromTab = 0;
        s.Hands.Clear();
        return OpResult.Success;
    }

    public OpResult CloseBets()
    {
        Events.Clear();
        if (Phase != BjPhase.Betting)
            return OpResult.Fail("Bets are already closed.");
        if (!Seats.Any(s => s.HasBet))
            return OpResult.Fail("Nobody has a bet yet.");
        Snapshot();
        State.Phase = BjPhase.Dealing;
        Events.Add(new BjEvent.BetsClosed(Round));
        return OpResult.Success;
    }

    public OpResult ReopenBets()
    {
        Events.Clear();
        if (Phase != BjPhase.Dealing || DealerCards.Count > 0)
            return OpResult.Fail("Bets can only reopen before the first card.");
        State.Phase = BjPhase.Betting;
        return OpResult.Success;
    }

    // ---------- Cards ----------

    /// <summary>What the next card is for, in words, for the dealer's roll button.</summary>
    public string NextCardFor()
    {
        switch (Phase)
        {
            case BjPhase.Dealing:
                if (DealerCards.Count == 0)
                    return "the dealer's face-up card";
                var (seat, hand) = NextToDeal()!.Value;
                return $"seat {seat.Number}{HandLabel(seat, hand)}, card {seat.Hands[hand].Cards.Count + 1}";
            case BjPhase.PlayerTurns:
                var s = ActiveSeat()!;
                return $"seat {s.Number}{HandLabel(s, State.ActiveHand)}";
            case BjPhase.DealerTurn:
                return "the dealer";
            default:
                return "nothing";
        }
    }

    [IgnoreDataMember]
    public bool WantsCard => Phase switch
    {
        BjPhase.Dealing => true,
        BjPhase.DealerTurn => true,
        // A hand waiting on its second card after a split, or on its one double-down card.
        BjPhase.PlayerTurns => ActiveHand() is { } h && (h.Cards.Count < 2 || h.Doubled),
        _ => false,
    };

    private static string HandLabel(BjSeat s, int hand) => s.Hands.Count > 1 ? $" hand {hand + 1}" : "";

    private (BjSeat Seat, int Hand)? NextToDeal()
    {
        // Two cards to each hand, one seat at a time.
        foreach (var s in Seats.Where(s => s.HasBet))
            for (var h = 0; h < s.Hands.Count; h++)
                if (s.Hands[h].Cards.Count < 2)
                    return (s, h);
        return null;
    }

    /// <summary>
    /// Takes the next card from the dealer's /dice. Where it goes depends on the phase: the dealer's face-up card, the deal,
    /// the hand whose turn it is (a hit, a double down card, or the second card after a split), or the dealer's turn.
    /// </summary>
    public OpResult ApplyCard(Card card)
    {
        Events.Clear();
        if (!Card.IsValidRank(card.Rank))
            return OpResult.Fail($"{card.Rank} isn't a card. The die goes 1 to 13.");
        switch (Phase)
        {
            case BjPhase.Betting:
                return OpResult.Fail("Close bets before dealing.");
            case BjPhase.Settled:
                return OpResult.Fail("This hand is over. Clear the table for the next one.");
            case BjPhase.Dealing:
                Snapshot();
                if (DealerCards.Count == 0)
                {
                    DealerCards.Add(card);
                    var (dt, ds) = DealerTotal();
                    Events.Add(new BjEvent.CardDealt(null, 0, card, dt, ds));
                    if (NextToDeal() == null)
                        FinishDeal();
                    return OpResult.Success;
                }
                var (seat, hand) = NextToDeal()!.Value;
                AddCard(seat, hand, card);
                if (NextToDeal() == null)
                    FinishDeal();
                return OpResult.Success;
            case BjPhase.PlayerTurns:
                Snapshot();
                var s = ActiveSeat()!;
                var h = s.Hands[State.ActiveHand];
                AddCard(s, State.ActiveHand, card);
                if (h.IsBust())
                {
                    h.Result = HandResult.Bust;
                    Events.Add(new BjEvent.Bust(s.Number, State.ActiveHand, h.Total()));
                    Advance();
                }
                else if (h.Doubled || h.Total() == 21)
                {
                    h.Stood = true;
                    Events.Add(new BjEvent.Stood(s.Number, State.ActiveHand, h.Total()));
                    Advance();
                }
                else if (h.Cards.Count == 2 && h.FromSplit)
                {
                    // Second card of a split hand: now the player chooses.
                    Events.Add(new BjEvent.Turn(s.Number, State.ActiveHand, h.Total()));
                }
                return OpResult.Success;
            case BjPhase.DealerTurn:
                Snapshot();
                State.AwaitingSoft17 = false;
                DealerCards.Add(card);
                var (total, soft) = DealerTotal();
                Events.Add(new BjEvent.CardDealt(null, 0, card, total, soft));
                DealerCheck();
                return OpResult.Success;
        }
        return OpResult.Fail("Not now.");
    }

    private void AddCard(BjSeat s, int hand, Card card)
    {
        var h = s.Hands[hand];
        h.Cards.Add(card);
        Events.Add(new BjEvent.CardDealt(s.Number, hand, card, h.Total(), h.Soft()));
    }

    private void FinishDeal()
    {
        // Naturals pay at once.
        foreach (var s in Seats.Where(s => s.HasBet))
        {
            var h = s.Hands[0];
            if (h.IsNatural())
            {
                h.Result = HandResult.Natural;
                h.Stood = true;
                Events.Add(new BjEvent.Natural(s.Number, ReturnFor(s, h)));
            }
        }
        State.Phase = BjPhase.PlayerTurns;
        State.ActiveSeat = null;
        Advance();
    }

    /// <summary>Moves to the next hand that still has choices, or to the dealer's turn.</summary>
    private void Advance()
    {
        State.ClearAsks();
        var seats = Seats.Where(s => s.HasBet).ToList();
        var startSeat = State.ActiveSeat ?? 0;
        var startHand = State.ActiveSeat == null ? -1 : State.ActiveHand;
        foreach (var s in seats.Where(s => s.Number >= startSeat))
        {
            for (var h = s.Number == startSeat ? startHand + 1 : 0; h < s.Hands.Count; h++)
            {
                if (s.Hands[h].IsDone())
                    continue;
                State.ActiveSeat = s.Number;
                State.ActiveHand = h;
                Events.Add(new BjEvent.Turn(s.Number, h, s.Hands[h].Total()));
                return;
            }
        }
        State.ActiveSeat = null;
        State.ActiveHand = 0;
        State.Phase = BjPhase.DealerTurn;
        Events.Add(new BjEvent.DealerTurn());
        // With every hand bust or paid as a natural, the dealer has nothing to play for.
        if (!Seats.Any(s => s.Hands.Any(h => h.Result == HandResult.Pending)))
            Settle();
    }

    // ---------- Player moves ----------

    public static bool CanDouble(IReadOnlyList<BjHand> hands, int hand) =>
        hands.Count == 1 && hand == 0 && hands[0].Cards.Count == 2 && !hands[0].Doubled && !hands[0].FromSplit && !hands[0].IsDone();

    /// <summary>Same rank only (two 8s, two Jacks; not a 10 and a Jack), once per hand.</summary>
    public static bool CanSplit(IReadOnlyList<BjHand> hands, int hand) =>
        hands.Count == 1 && hand == 0 && hands[0].Cards.Count == 2 && hands[0].Cards[0].Rank == hands[0].Cards[1].Rank
        && !hands[0].Doubled && !hands[0].IsDone();

    public static bool CanHitOrStand(IReadOnlyList<BjHand> hands, int hand) =>
        hand < hands.Count && hands[hand].Cards.Count >= 2 && !hands[hand].Doubled && !hands[hand].IsDone();

    /// <summary>Whether the active hand can make a move right now.</summary>
    public bool Can(BjAction action)
    {
        if (Phase != BjPhase.PlayerTurns || ActiveSeat() is not { } s)
            return false;
        return action switch
        {
            BjAction.DoubleDown => CanDouble(s.Hands, State.ActiveHand),
            BjAction.Split => CanSplit(s.Hands, State.ActiveHand),
            _ => CanHitOrStand(s.Hands, State.ActiveHand),
        };
    }

    public OpResult Stand()
    {
        Events.Clear();
        if (!Can(BjAction.Stand))
            return OpResult.Fail("No hand can stand right now.");
        Snapshot();
        var s = ActiveSeat()!;
        var h = s.Hands[State.ActiveHand];
        h.Stood = true;
        Events.Add(new BjEvent.Stood(s.Number, State.ActiveHand, h.Total()));
        Advance();
        return OpResult.Success;
    }

    /// <summary>Takes a second bet equal to the first. The next card is the hand's last.</summary>
    public OpResult DoubleDown(BetSource? source = null)
    {
        Events.Clear();
        if (!Can(BjAction.DoubleDown))
            return OpResult.Fail("Double down is only on the first two cards, and not after a split.");
        var s = ActiveSeat()!;
        var h = s.Hands[0];
        if (PickSource(s, h.Bet, source) is not { } src)
            return OpResult.Fail(NotEnough(s, h.Bet));
        Snapshot();
        Take(s, h.Bet, src, $"Double down {Gil.Format(h.Bet)}");
        h.Bet *= 2;
        h.Doubled = true;
        s.Asked = null;
        Events.Add(new BjEvent.Doubled(s.Number, h.Bet));
        return OpResult.Success;
    }

    /// <summary>Takes a second bet and splits the pair into two hands, each played on its own.</summary>
    public OpResult Split(BetSource? source = null)
    {
        Events.Clear();
        if (!Can(BjAction.Split))
            return OpResult.Fail("Only a pair of the same card can split, once.");
        var s = ActiveSeat()!;
        var h = s.Hands[0];
        if (PickSource(s, h.Bet, source) is not { } src)
            return OpResult.Fail(NotEnough(s, h.Bet));
        Snapshot();
        Take(s, h.Bet, src, $"Split {Gil.Format(h.Bet)}");
        var second = new BjHand { Cards = [h.Cards[1]], Bet = h.Bet, FromSplit = true };
        h.Cards.RemoveAt(1);
        h.FromSplit = true;
        s.Hands.Add(second);
        s.Asked = null;
        State.ActiveHand = 0;
        Events.Add(new BjEvent.Split(s.Number, h.Bet));
        return OpResult.Success;
    }

    /// <summary>A move a player asked for from their plugin. The dealer still carries it out.</summary>
    public OpResult RecordAsk(string player, BjAction action)
    {
        var s = SeatOf(player);
        if (s == null)
            return OpResult.Fail($"{player} asked to {Describe(action)} but isn't seated.");
        if (State.ActiveSeat != s.Number)
            return OpResult.Fail($"Seat {s.Number} asked to {Describe(action)} but it isn't their turn.");
        s.Asked = action;
        return OpResult.Success;
    }

    public static string Describe(BjAction a) => a switch
    {
        BjAction.Hit => "hit",
        BjAction.Stand => "stand",
        BjAction.DoubleDown => "double down",
        _ => "split",
    };

    // ---------- Dealer ----------

    private void DealerCheck()
    {
        var (total, soft) = DealerTotal();
        if (DealerCards.Count == 2 && total == 21)
        {
            Events.Add(new BjEvent.Natural(null, 0));
            Settle();
        }
        else if (total > 21)
        {
            Events.Add(new BjEvent.Bust(null, 0, total));
            Settle();
        }
        else if (total == 17 && soft)
        {
            // House rule: the dealer must stand on a hard 17 but may hit a soft one.
            State.AwaitingSoft17 = true;
            Events.Add(new BjEvent.DealerSoft17());
        }
        else if (total >= 17)
        {
            Events.Add(new BjEvent.Stood(null, 0, total));
            Settle();
        }
    }

    /// <summary>The dealer chooses to stand on a soft 17.</summary>
    public OpResult DealerStand()
    {
        Events.Clear();
        if (Phase != BjPhase.DealerTurn || !State.AwaitingSoft17)
            return OpResult.Fail("The dealer only chooses on a soft 17.");
        Snapshot();
        State.AwaitingSoft17 = false;
        Events.Add(new BjEvent.Stood(null, 0, DealerTotal().Total));
        Settle();
        return OpResult.Success;
    }

    [IgnoreDataMember]
    public bool DealerNatural => DealerCards.Count == 2 && DealerTotal().Total == 21;

    private void Settle()
    {
        var (dealer, _) = DealerTotal();
        var dealerBust = dealer > 21;
        foreach (var h in Seats.SelectMany(s => s.Hands).Where(h => h.Result == HandResult.Pending))
        {
            var mine = h.Total();
            h.Result = h.IsBust() ? HandResult.Bust
                // A dealer natural beats every hand but a player's natural, doubles and splits included.
                : DealerNatural ? HandResult.Lose
                : dealerBust || mine > dealer ? HandResult.Win
                : mine == dealer ? HandResult.Push
                : HandResult.Lose;
        }
        State.Phase = BjPhase.Settled;
        State.ActiveSeat = null;
        State.AwaitingSoft17 = false;
        Events.Add(new BjEvent.Settled(Round));
    }

    // ---------- Payouts ----------

    private long ReturnFor(BjSeat s, BjHand h)
    {
        var mult = h.Result switch
        {
            HandResult.Natural => Rules.NaturalReturn,
            HandResult.Win => Rules.WinReturn,
            HandResult.Push => 1m,
            _ => 0m,
        };
        return (long)Math.Round(h.Bet * mult, MidpointRounding.AwayFromZero);
    }

    /// <summary>Total gil a seat gets back this hand (stakes included). Naturals count as soon as they're dealt.</summary>
    public long Returned(int seat)
    {
        var s = Seat(seat);
        return s.Hands.Sum(h => ReturnFor(s, h));
    }

    /// <summary>Gil still to hand back to a seat for this hand.</summary>
    public long Owed(int seat) => Seat(seat).FreePlay ? 0 : Math.Max(0, Returned(seat) - Seat(seat).PaidOut);

    public OpResult SettleToTab(int seat)
    {
        var s = Seat(seat);
        var owed = Owed(seat);
        if (owed == 0)
            return OpResult.Fail("Nothing is owed.");
        undo.Clear();
        ledger.Adjust(s.Player!, owed, $"Winnings, blackjack hand {Round}");
        s.PaidOut += owed;
        return OpResult.Success;
    }

    public OpResult MarkPaid(int seat)
    {
        var owed = Owed(seat);
        if (owed == 0)
            return OpResult.Fail("Nothing is owed.");
        undo.Clear();
        Seat(seat).PaidOut += owed;
        return OpResult.Success;
    }

    /// <summary>Leaves what a seat is owed on the table as traded gil for the next hand (a push left to ride, for example).</summary>
    public OpResult LeaveOnTable(int seat)
    {
        var owed = Owed(seat);
        if (owed == 0)
            return OpResult.Fail("Nothing is owed.");
        undo.Clear();
        var s = Seat(seat);
        s.PaidOut += owed;
        s.Unplaced += owed;
        return OpResult.Success;
    }

    public IReadOnlyList<BjSeatResult> Results() =>
        Seats.Where(s => !s.IsEmpty && s.HasBet)
            .Select(s => new BjSeatResult(s.Number, s.Player!, s.TotalBet, Returned(s.Number), s.Hands.Select(h => h.Result).ToList(), s.FreePlay))
            .ToList();

    [IgnoreDataMember]
    public bool CanClear => Phase == BjPhase.Settled && Seats.All(s => Owed(s.Number) == 0);

    /// <summary>Saves the hand to history and clears the table. Unplaced gil stays with its seat.</summary>
    public OpResult ClearRound(bool force = false)
    {
        Events.Clear();
        if (Phase != BjPhase.Settled)
            return OpResult.Fail("Finish the hand before clearing the table.");
        if (!CanClear && !force)
            return OpResult.Fail("Some winners haven't been paid yet.");
        History.Add(new BjRoundRecord(Round, DateTime.UtcNow, string.Join(" ", DealerCards), DealerTotal().Total, Results()));
        foreach (var s in Seats)
        {
            s.Hands.Clear();
            s.PaidOut = 0;
            s.StakeFromTab = 0;
            s.Asked = null;
        }
        DealerCards.Clear();
        State.Phase = BjPhase.Betting;
        State.ActiveSeat = null;
        State.ActiveHand = 0;
        State.AwaitingSoft17 = false;
        State.Round++;
        undo.Clear();
        return OpResult.Success;
    }

    /// <summary>Gives back everything bet this hand without a result (a misdeal), and starts it over.</summary>
    public OpResult VoidRound()
    {
        Events.Clear();
        if (Phase == BjPhase.Betting)
            return OpResult.Fail("Nothing to void yet.");
        if (Seats.Any(s => s.PaidOut > 0))
            return OpResult.Fail("Someone has already been paid this hand.");
        foreach (var s in Seats.Where(s => s.HasBet && !s.FreePlay))
        {
            if (s.StakeFromTab > 0)
                ledger.Adjust(s.Player!, s.StakeFromTab, $"Hand voided, blackjack hand {Round}");
            s.Unplaced += s.TotalBet - s.StakeFromTab;
        }
        foreach (var s in Seats)
        {
            s.Hands.Clear();
            s.StakeFromTab = 0;
            s.Asked = null;
        }
        DealerCards.Clear();
        State.Phase = BjPhase.Betting;
        State.ActiveSeat = null;
        State.AwaitingSoft17 = false;
        undo.Clear();
        return OpResult.Success;
    }

    public (int Rounds, long Bet, long Returned, long HouseNet) Summary()
    {
        var paid = History.SelectMany(r => r.Seats).Where(s => !s.FreePlay).ToList();
        return (History.Count, paid.Sum(s => s.TotalBet), paid.Sum(s => s.Returned), History.Sum(r => r.HouseNet));
    }

    // ---------- Undo ----------

    [IgnoreDataMember]
    public bool CanUndo => undo.Count > 0;

    /// <summary>Takes back the last card or move (for a roll in the wrong chat, a misclick and so on). Trades and payouts can't be undone.</summary>
    public void Undo()
    {
        Events.Clear();
        if (undo.Count == 0)
            return;
        var (state, tabs, historyCount) = undo.Pop();
        State = JsonSerializer.Deserialize<BjState>(state)!;
        ledger.Tabs = new Dictionary<string, long>(tabs, StringComparer.OrdinalIgnoreCase);
        if (ledger.History.Count > historyCount)
            ledger.History.RemoveRange(historyCount, ledger.History.Count - historyCount);
    }

    private void Snapshot()
    {
        undo.Push((JsonSerializer.Serialize(State), new Dictionary<string, long>(ledger.Tabs, StringComparer.OrdinalIgnoreCase), ledger.History.Count));
        if (undo.Count > MaxUndo)
        {
            var keep = undo.Take(MaxUndo).Reverse().ToList();
            undo.Clear();
            foreach (var u in keep)
                undo.Push(u);
        }
    }
}

internal static class BjStateExtensions
{
    /// <summary>A new turn clears any old requests.</summary>
    public static void ClearAsks(this BjState state)
    {
        foreach (var s in state.Seats)
            s.Asked = null;
    }
}
