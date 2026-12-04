using System.Text.RegularExpressions;
using DealersDevice.Core.Chat;

namespace DealersDevice.Core.Blackjack;

/// <summary>
/// The "[Blackjack]" party chat lines. People read them as sentences, and the player plugin reads the
/// same lines back with <see cref="BjPostParser"/> to show the cards, so the two must stay in step.
/// </summary>
public static class BjPosts
{
    public const string Tag = "[Blackjack]";

    private static string Name(string player) => TablePosts.ShortName(player);

    private static string Who(BlackjackTable t, int? seat, int hand = 0)
    {
        if (seat is not { } n)
            return "Dealer";
        var s = t.Seat(n);
        return $"Seat {n} ({Name(s.Player ?? "?")}){(s.Hands.Count > 1 ? $" hand {hand + 1}" : "")}";
    }

    private static string TotalText(int total, bool soft) => soft ? $"soft {total}" : total.ToString();

    public static string BetsOpen(int round) => $"{Tag} Hand {round}: bets are open! Trade your bet to the dealer.";

    public static string SeatBet(BjSeat s) =>
        $"{Tag} Seat {s.Number} ({Name(s.Player!)}) bets {Gil.Format(s.TotalBet)}{(s.FreePlay ? " free play" : "")}.";

    public static string Tab(int seat, string player, long balance) => $"{Tag} Seat {seat} ({Name(player)}) tab: {Gil.Format(balance)}";

    public static string RoundOver(int round) => $"{Tag} Hand {round} is over.";

    /// <summary>What a player's plugin posts when they press a move button.</summary>
    public static string Ask(int seat, BjAction action) => $"{Tag} Seat {seat} asks: {AskWord(action)}";

    public static string AskWord(BjAction a) => a switch
    {
        BjAction.Hit => "Hit",
        BjAction.Stand => "Stand",
        BjAction.DoubleDown => "Double down",
        _ => "Split",
    };

    /// <summary>One line per seat with a bet: what they bet, what comes back, and the difference.</summary>
    public static IReadOnlyList<string> Results(IEnumerable<BjSeatResult> results)
    {
        var lines = new List<string>();
        foreach (var r in results)
        {
            var verdict = r.Returned > r.TotalBet ? $"wins {Gil.Format(r.Returned)} back on {Gil.Format(r.TotalBet)} bet ({TablePosts.SignedGil(r.Net)})"
                : r.Returned == r.TotalBet ? $"pushes, {Gil.Format(r.TotalBet)} back"
                : r.Returned > 0 ? $"gets {Gil.Format(r.Returned)} back on {Gil.Format(r.TotalBet)} bet ({TablePosts.SignedGil(r.Net)})"
                : $"loses {Gil.Format(r.TotalBet)}";
            lines.Add($"{Tag} Seat {r.Seat} ({Name(r.Player)}) {verdict}{(r.FreePlay ? ", free play" : "")}.");
        }
        return lines;
    }

    /// <summary>Lines for what just happened at the table.</summary>
    public static IReadOnlyList<string> For(BlackjackTable t, IEnumerable<BjEvent> events)
    {
        var lines = new List<string>();
        foreach (var e in events)
        {
            switch (e)
            {
                case BjEvent.BetsClosed c:
                    lines.Add($"{Tag} Hand {c.Round}: bets are closed. Dealing!");
                    break;
                case BjEvent.CardDealt d:
                    lines.Add($"{Tag} {Who(t, d.Seat, d.Hand)} draws {d.Card}, total {TotalText(d.Total, d.Soft)}.");
                    break;
                case BjEvent.Natural n:
                    lines.Add(n.Seat == null
                        ? $"{Tag} Dealer has BLACKJACK!"
                        : $"{Tag} {Who(t, n.Seat)} has BLACKJACK! Pays {Gil.Format(n.Returned)}.");
                    break;
                case BjEvent.Bust b:
                    lines.Add($"{Tag} {Who(t, b.Seat, b.Hand)} busts with {b.Total}.");
                    break;
                case BjEvent.Stood s:
                    lines.Add($"{Tag} {Who(t, s.Seat, s.Hand)} stands on {s.Total}.");
                    break;
                case BjEvent.Doubled d:
                    lines.Add($"{Tag} {Who(t, d.Seat)} doubles down to {Gil.Format(d.Bet)}.");
                    break;
                case BjEvent.Split sp:
                    lines.Add($"{Tag} Seat {sp.Seat} ({Name(t.Seat(sp.Seat).Player ?? "?")}) splits into 2 hands of {Gil.Format(sp.BetEach)}.");
                    break;
                case BjEvent.Turn tu:
                    lines.Add($"{Tag} {Who(t, tu.Seat, tu.Hand)}, your turn on {tu.Total}.");
                    break;
                case BjEvent.DealerTurn:
                    lines.Add($"{Tag} Dealer's turn.");
                    break;
                case BjEvent.DealerSoft17:
                    lines.Add($"{Tag} Dealer has a soft 17.");
                    break;
                case BjEvent.Settled:
                    lines.AddRange(Results(t.Results()));
                    break;
            }
        }
        return lines;
    }
}

/// <summary>What a "[Blackjack]" line means to the player plugin.</summary>
public abstract record BjPost
{
    public sealed record BetsOpen(int Round) : BjPost;
    public sealed record BetsClosed(int Round) : BjPost;
    public sealed record SeatBet(int Seat, string Player, long Bet, bool FreePlay) : BjPost;
    /// <param name="Seat">Null for the dealer.</param>
    /// <param name="Hand">0-based; 0 unless the seat has split.</param>
    public sealed record Card(int? Seat, string? Player, int Hand, Blackjack.Card Drawn, int Total) : BjPost;
    public sealed record Natural(int? Seat, long Pays) : BjPost;
    public sealed record Bust(int? Seat, int Hand, int Total) : BjPost;
    public sealed record Stand(int? Seat, int Hand, int Total) : BjPost;
    public sealed record Double(int Seat, long Bet) : BjPost;
    public sealed record Split(int Seat, long BetEach) : BjPost;
    public sealed record Turn(int Seat, string Player, int Hand, int Total) : BjPost;
    public sealed record DealerTurn : BjPost;
    public sealed record Result(int Seat, string Player, long Bet, long Returned) : BjPost;
    public sealed record RoundOver(int Round) : BjPost;
    public sealed record Tab(int Seat, string Player, long Balance) : BjPost;
    public sealed record Ask(int Seat, BjAction Action) : BjPost;
}

/// <summary>Reads <see cref="BjPosts"/> lines back.</summary>
public static partial class BjPostParser
{
    private const string Who = @"(?:Dealer|Seat (?<s>\d) \((?<n>[^)]+)\)(?: hand (?<h>\d))?)";

    public static bool TryParse(string text, out BjPost post)
    {
        post = null!;
        var i = text.IndexOf(BjPosts.Tag, StringComparison.Ordinal);
        if (i < 0)
            return false;
        text = text[i..].Trim();

        Match m;
        if ((m = Open().Match(text)).Success)
            post = new BjPost.BetsOpen(Int(m, "r"));
        else if ((m = Closed().Match(text)).Success)
            post = new BjPost.BetsClosed(Int(m, "r"));
        else if ((m = Over().Match(text)).Success)
            post = new BjPost.RoundOver(Int(m, "r"));
        else if ((m = AskRx().Match(text)).Success && AskAction(m.Groups["a"].Value) is { } action)
            post = new BjPost.Ask(Int(m, "s"), action);
        else if ((m = Bet().Match(text)).Success && Gil.TryParse(m.Groups["g"].Value, out var bet))
            post = new BjPost.SeatBet(Int(m, "s"), m.Groups["n"].Value, bet, m.Groups["free"].Success);
        else if ((m = Draw().Match(text)).Success && Blackjack.Card.TryParse(m.Groups["c"].Value, out var card))
            post = new BjPost.Card(Seat(m), Player(m), Hand(m), card, Int(m, "t"));
        else if ((m = Nat().Match(text)).Success)
            post = new BjPost.Natural(Seat(m), Gil.TryParse(m.Groups["g"].Value, out var pays) ? pays : 0);
        else if ((m = BustRx().Match(text)).Success)
            post = new BjPost.Bust(Seat(m), Hand(m), Int(m, "t"));
        else if ((m = StandRx().Match(text)).Success)
            post = new BjPost.Stand(Seat(m), Hand(m), Int(m, "t"));
        else if ((m = DoubleRx().Match(text)).Success && Gil.TryParse(m.Groups["g"].Value, out var dbl))
            post = new BjPost.Double(Int(m, "s"), dbl);
        else if ((m = SplitRx().Match(text)).Success && Gil.TryParse(m.Groups["g"].Value, out var each))
            post = new BjPost.Split(Int(m, "s"), each);
        else if ((m = TurnRx().Match(text)).Success)
            post = new BjPost.Turn(Int(m, "s"), m.Groups["n"].Value, Hand(m), Int(m, "t"));
        else if (DealerTurnRx().IsMatch(text))
            post = new BjPost.DealerTurn();
        else if ((m = Win().Match(text)).Success && Gil.TryParse(m.Groups["ret"].Value, out var ret) && Gil.TryParse(m.Groups["bet"].Value, out var b1))
            post = new BjPost.Result(Int(m, "s"), m.Groups["n"].Value, b1, ret);
        else if ((m = Push().Match(text)).Success && Gil.TryParse(m.Groups["bet"].Value, out var b2))
            post = new BjPost.Result(Int(m, "s"), m.Groups["n"].Value, b2, b2);
        else if ((m = Lose().Match(text)).Success && Gil.TryParse(m.Groups["bet"].Value, out var b3))
            post = new BjPost.Result(Int(m, "s"), m.Groups["n"].Value, b3, 0);
        else if ((m = TabRx().Match(text)).Success && Gil.TryParse(m.Groups["g"].Value, out var bal))
            post = new BjPost.Tab(Int(m, "s"), m.Groups["n"].Value, bal);
        return post != null;
    }

    private static int Int(Match m, string g) => int.Parse(m.Groups[g].Value);
    private static int? Seat(Match m) => m.Groups["s"].Success ? Int(m, "s") : null;
    private static string? Player(Match m) => m.Groups["n"].Success ? m.Groups["n"].Value : null;
    private static int Hand(Match m) => m.Groups["h"].Success ? Int(m, "h") - 1 : 0;

    private static BjAction? AskAction(string word) => word.Trim().ToLowerInvariant() switch
    {
        "hit" => BjAction.Hit,
        "stand" => BjAction.Stand,
        "double down" or "double" => BjAction.DoubleDown,
        "split" => BjAction.Split,
        _ => null,
    };

    [GeneratedRegex(@"^\[Blackjack\] Hand (?<r>\d+): bets are open")]
    private static partial Regex Open();

    [GeneratedRegex(@"^\[Blackjack\] Hand (?<r>\d+): bets are closed")]
    private static partial Regex Closed();

    [GeneratedRegex(@"^\[Blackjack\] Hand (?<r>\d+) is over")]
    private static partial Regex Over();

    [GeneratedRegex(@"^\[Blackjack\] Seat (?<s>\d) asks: (?<a>[A-Za-z ]+)")]
    private static partial Regex AskRx();

    [GeneratedRegex(@"^\[Blackjack\] Seat (?<s>\d) \((?<n>[^)]+)\) bets (?<g>[\d.,]+[km]?)(?<free> free play)?")]
    private static partial Regex Bet();

    [GeneratedRegex(@"^\[Blackjack\] " + Who + @" draws (?<c>\S+), total (?:soft )?(?<t>\d+)")]
    private static partial Regex Draw();

    [GeneratedRegex(@"^\[Blackjack\] " + Who + @" has BLACKJACK!(?: Pays (?<g>[\d.,]+[km]?))?")]
    private static partial Regex Nat();

    [GeneratedRegex(@"^\[Blackjack\] " + Who + @" busts with (?<t>\d+)")]
    private static partial Regex BustRx();

    [GeneratedRegex(@"^\[Blackjack\] " + Who + @" stands on (?<t>\d+)")]
    private static partial Regex StandRx();

    [GeneratedRegex(@"^\[Blackjack\] Seat (?<s>\d) \((?<n>[^)]+)\) doubles down to (?<g>[\d.,]+[km]?)")]
    private static partial Regex DoubleRx();

    [GeneratedRegex(@"^\[Blackjack\] Seat (?<s>\d) \((?<n>[^)]+)\) splits into 2 hands of (?<g>[\d.,]+[km]?)")]
    private static partial Regex SplitRx();

    [GeneratedRegex(@"^\[Blackjack\] Seat (?<s>\d) \((?<n>[^)]+)\)(?: hand (?<h>\d))?, your turn on (?<t>\d+)")]
    private static partial Regex TurnRx();

    [GeneratedRegex(@"^\[Blackjack\] Dealer's turn")]
    private static partial Regex DealerTurnRx();

    [GeneratedRegex(@"^\[Blackjack\] Seat (?<s>\d) \((?<n>[^)]+)\) (?:wins|gets) (?<ret>[\d.,]+[km]?) back on (?<bet>[\d.,]+[km]?) bet")]
    private static partial Regex Win();

    [GeneratedRegex(@"^\[Blackjack\] Seat (?<s>\d) \((?<n>[^)]+)\) pushes, (?<bet>[\d.,]+[km]?) back")]
    private static partial Regex Push();

    [GeneratedRegex(@"^\[Blackjack\] Seat (?<s>\d) \((?<n>[^)]+)\) loses (?<bet>[\d.,]+[km]?)")]
    private static partial Regex Lose();

    [GeneratedRegex(@"^\[Blackjack\] Seat (?<s>\d) \((?<n>[^)]+)\) tab: (?<g>[\d.,]+[km]?)")]
    private static partial Regex TabRx();
}

/// <summary>A hand as the player plugin sees it.</summary>
public sealed class BjViewHand
{
    public List<Card> Cards { get; } = [];
    public long Bet { get; set; }
    public bool Doubled { get; set; }
    public bool Done { get; set; }
    public bool FromSplit { get; set; }
    public bool Natural { get; set; }
    public bool Bust { get; set; }
    public int Total => HandMath.Evaluate(Cards).Total;

    internal BjHand AsHand() => new() { Cards = [.. Cards], Bet = Bet, Doubled = Doubled, FromSplit = FromSplit, Stood = Done };
}

public sealed class BjViewSeat
{
    public int Number { get; init; }
    public string Player { get; set; } = "";
    public bool FreePlay { get; set; }
    public List<BjViewHand> Hands { get; } = [];
    public BjPost.Result? Result { get; set; }
}

/// <summary>
/// The blackjack table as a player's plugin sees it, rebuilt from the dealer's posts.
/// It only takes lines the plugin has already checked came from the player's chosen dealer.
/// </summary>
public sealed class BjView
{
    public int Round { get; private set; }
    public BjPhase Phase { get; private set; } = BjPhase.Betting;
    public List<Card> DealerCards { get; } = [];
    public bool DealerNatural { get; private set; }
    public bool DealerBust { get; private set; }
    public SortedDictionary<int, BjViewSeat> Seats { get; } = [];
    public int? ActiveSeat { get; private set; }
    public int ActiveHand { get; private set; }
    public Dictionary<string, long> Tabs { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>A natural blackjack (seat, or null for the dealer), for the effects.</summary>
    public event Action<int?>? NaturalShown;

    /// <summary>A bust (seat and hand, or null for the dealer), for the effects.</summary>
    public event Action<int?, int>? BustShown;

    public void Apply(BjPost post)
    {
        switch (post)
        {
            case BjPost.BetsOpen o:
                Reset(o.Round);
                break;
            case BjPost.RoundOver o:
                Round = o.Round;
                Phase = BjPhase.Settled;
                ActiveSeat = null;
                break;
            case BjPost.BetsClosed c:
                if (Phase == BjPhase.Settled || c.Round != Round && Seats.Count == 0)
                    Reset(c.Round);
                Round = c.Round;
                Phase = BjPhase.Dealing;
                break;
            case BjPost.SeatBet b:
            {
                // The dealer didn't post "bets are open": a new bet after a finished hand starts the next one.
                if (Phase == BjPhase.Settled)
                    Reset(Round + 1);
                var s = SeatFor(b.Seat, b.Player);
                s.FreePlay = b.FreePlay;
                if (s.Hands.Count == 0)
                    s.Hands.Add(new BjViewHand());
                s.Hands[0].Bet = b.Bet;
                break;
            }
            case BjPost.Card c when c.Seat == null:
                if (Phase == BjPhase.Betting)
                    Phase = BjPhase.Dealing;
                DealerCards.Add(c.Drawn);
                break;
            case BjPost.Card c:
            {
                var s = SeatFor(c.Seat!.Value, c.Player);
                while (s.Hands.Count <= c.Hand)
                    s.Hands.Add(new BjViewHand());
                s.Hands[c.Hand].Cards.Add(c.Drawn);
                break;
            }
            case BjPost.Natural n when n.Seat == null:
                DealerNatural = true;
                NaturalShown?.Invoke(null);
                break;
            case BjPost.Natural n:
                if (Hand(n.Seat!.Value, 0) is { } nh)
                {
                    nh.Natural = true;
                    nh.Done = true;
                }
                NaturalShown?.Invoke(n.Seat);
                break;
            case BjPost.Bust b:
                if (b.Seat == null)
                    DealerBust = true;
                else if (Hand(b.Seat.Value, b.Hand) is { } bh)
                {
                    bh.Bust = true;
                    bh.Done = true;
                }
                BustShown?.Invoke(b.Seat, b.Hand);
                break;
            case BjPost.Stand st when st.Seat != null:
                if (Hand(st.Seat.Value, st.Hand) is { } sh)
                    sh.Done = true;
                break;
            case BjPost.Double d:
                if (Hand(d.Seat, 0) is { } dh)
                {
                    dh.Bet = d.Bet;
                    dh.Doubled = true;
                }
                break;
            case BjPost.Split sp:
                if (Seats.TryGetValue(sp.Seat, out var ss) && ss.Hands.Count == 1 && ss.Hands[0].Cards.Count == 2)
                {
                    var first = ss.Hands[0];
                    var second = new BjViewHand { Bet = sp.BetEach, FromSplit = true };
                    second.Cards.Add(first.Cards[1]);
                    first.Cards.RemoveAt(1);
                    first.FromSplit = true;
                    first.Bet = sp.BetEach;
                    ss.Hands.Add(second);
                    ActiveSeat = sp.Seat;
                    ActiveHand = 0;
                }
                break;
            case BjPost.Turn t:
                SeatFor(t.Seat, t.Player);
                Phase = BjPhase.PlayerTurns;
                ActiveSeat = t.Seat;
                ActiveHand = t.Hand;
                break;
            case BjPost.DealerTurn:
                Phase = BjPhase.DealerTurn;
                ActiveSeat = null;
                break;
            case BjPost.Result r:
                Phase = BjPhase.Settled;
                ActiveSeat = null;
                SeatFor(r.Seat, r.Player).Result = r;
                break;
            case BjPost.Tab t:
                Tabs[t.Player] = t.Balance;
                break;
        }
    }

    public BjViewSeat? SeatOf(string player) =>
        Seats.Values.FirstOrDefault(s => Roulette.RouletteTable.NamesMatch(s.Player, player));

    /// <summary>Whether this seat can ask for a move right now, by the same rules the dealer's table uses.</summary>
    public bool Can(int seat, BjAction action)
    {
        if (Phase != BjPhase.PlayerTurns || ActiveSeat != seat || !Seats.TryGetValue(seat, out var s))
            return false;
        var hands = s.Hands.Select(h => h.AsHand()).ToList();
        return action switch
        {
            BjAction.DoubleDown => BlackjackTable.CanDouble(hands, ActiveHand),
            BjAction.Split => BlackjackTable.CanSplit(hands, ActiveHand),
            _ => BlackjackTable.CanHitOrStand(hands, ActiveHand),
        };
    }

    private BjViewHand? Hand(int seat, int hand) =>
        Seats.TryGetValue(seat, out var s) && hand < s.Hands.Count ? s.Hands[hand] : null;

    private BjViewSeat SeatFor(int seat, string? player)
    {
        if (!Seats.TryGetValue(seat, out var s))
            Seats[seat] = s = new BjViewSeat { Number = seat };
        if (!string.IsNullOrEmpty(player))
            s.Player = player;
        return s;
    }

    private void Reset(int round)
    {
        Round = round;
        Phase = BjPhase.Betting;
        DealerCards.Clear();
        DealerNatural = false;
        DealerBust = false;
        Seats.Clear();
        ActiveSeat = null;
        ActiveHand = 0;
    }
}
