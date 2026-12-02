using DealersDevice.Core.Roulette;
using System.Text;
using System.Text.RegularExpressions;

namespace DealersDevice.Core.Chat;

/// <summary>
/// The party chat lines the dealer posts. People read them as plain sentences, and the player
/// plugin reads the same lines back with <see cref="PostParser"/>, so the two must stay in step.
/// </summary>
public static class TablePosts
{
    public const string Tag = "[Roulette]";

    /// <summary>The game drops chat lines over 500 bytes, so lines are kept well under that.</summary>
    public const int MaxLineBytes = 400;

    public static string BetsOpen(int round) => $"{Tag} Round {round}: bets are open! Place your bets and mark ready.";

    public static string BetsClosed(int round) => $"{Tag} Round {round}: bets are closed. No more bets!";

    public static string Result(int pocket) => $"{Tag} Result: {Pockets.Describe(pocket)}";

    public static string Cleared(int round) => $"{Tag} Round {round} is over. Table cleared.";

    public static string Tab(int seat, string player, long balance) =>
        $"{Tag} Seat {seat} ({ShortName(player)}) tab: {Gil.Format(balance)}";

    /// <summary>One or more lines listing a seat's bets, split to stay under the chat limit.</summary>
    public static IReadOnlyList<string> SeatBets(Seat seat)
    {
        if (seat.IsEmpty)
            return [];
        var name = $"{Tag} Seat {seat.Number} ({ShortName(seat.Player!)}){(seat.FreePlay ? " free play" : "")}";
        var head = name + ":";
        var items = seat.Bets
            .GroupBy(b => b.SpotId, StringComparer.OrdinalIgnoreCase)
            .Select(g => $"{Gil.Format(g.Sum(b => b.Amount))} on {g.Key}")
            .ToList();
        if (items.Count == 0)
            return [$"{head} no bets"];
        return Pack(head, name + " more:", items, ", ");
    }

    /// <summary>One line per seat with bets: what they bet, what comes back, and the difference.</summary>
    public static IReadOnlyList<string> Payouts(IEnumerable<SeatResult> results)
    {
        var lines = new List<string>();
        foreach (var r in results)
        {
            var verdict = r.Returned > 0
                ? $"wins {Gil.Format(r.Returned)} back on {Gil.Format(r.TotalBet)} bet ({SignedGil(r.Net)})"
                : $"loses {Gil.Format(r.TotalBet)}";
            lines.Add($"{Tag} Seat {r.Seat} ({ShortName(r.Player)}) {verdict}{(r.FreePlay ? ", free play" : "")}.");
        }
        return lines;
    }

    public static string SignedGil(long gil) => (gil >= 0 ? "+" : "") + Gil.Format(gil);

    /// <summary>"Aria Tide@Gilgamesh" posts as "Aria Tide", which is how others see the name in chat.</summary>
    public static string ShortName(string player) => player.Contains('@') ? player[..player.IndexOf('@')] : player;

    /// <summary>Joins items after a head, starting a new line (with <paramref name="moreHead"/>) before the byte limit.</summary>
    internal static IReadOnlyList<string> Pack(string head, string moreHead, IReadOnlyList<string> items, string sep)
    {
        var lines = new List<string>();
        var sb = new StringBuilder(head);
        var first = true;
        foreach (var item in items)
        {
            var add = (first ? " " : sep) + item;
            if (!first && Encoding.UTF8.GetByteCount(sb + add) > MaxLineBytes)
            {
                lines.Add(sb.ToString());
                sb.Clear().Append(moreHead);
                add = " " + item;
            }
            sb.Append(add);
            first = false;
        }
        lines.Add(sb.ToString());
        return lines;
    }
}

/// <summary>A bet slip a player sends to the dealer by tell: "[Roulette] Bet slip: 100k on 17, 1m on Red".</summary>
public static partial class BetSlip
{
    public const string Prefix = TablePosts.Tag + " Bet slip:";

    public static IReadOnlyList<string> Format(IEnumerable<(string SpotId, long Amount)> bets) =>
        TablePosts.Pack(Prefix, Prefix, bets.Select(b => $"{Gil.Format(b.Amount)} on {b.SpotId}").ToList(), ", ");

    public static bool TryParse(string text, out List<(string SpotId, long Amount)> bets)
    {
        bets = [];
        var i = text.IndexOf(Prefix, StringComparison.OrdinalIgnoreCase);
        if (i < 0)
            return false;
        bets = PostParser.ParseBetList(text[(i + Prefix.Length)..]);
        return bets.Count > 0;
    }
}

/// <summary>What a dealer's post means to the player plugin.</summary>
public abstract record TablePost
{
    public sealed record BetsOpen(int Round) : TablePost;
    public sealed record BetsClosed(int Round) : TablePost;
    public sealed record Result(int Pocket) : TablePost;
    public sealed record Cleared(int Round) : TablePost;
    /// <param name="More">True for the extra lines of a long list, which add to the line before.</param>
    public sealed record SeatBets(int Seat, string Player, bool FreePlay, List<(string SpotId, long Amount)> Bets, bool More = false) : TablePost;
    public sealed record Payout(int Seat, string Player, long Bet, long Returned) : TablePost;
    public sealed record Tab(int Seat, string Player, long Balance) : TablePost;
}

/// <summary>Reads <see cref="TablePosts"/> lines back.</summary>
public static partial class PostParser
{
    public static bool TryParse(string text, out TablePost post)
    {
        post = null!;
        var i = text.IndexOf(TablePosts.Tag, StringComparison.Ordinal);
        if (i < 0)
            return false;
        text = text[i..].Trim();

        Match m;
        if ((m = OpenRegex().Match(text)).Success)
            post = new TablePost.BetsOpen(int.Parse(m.Groups["r"].Value));
        else if ((m = ClosedRegex().Match(text)).Success)
            post = new TablePost.BetsClosed(int.Parse(m.Groups["r"].Value));
        else if ((m = ClearedRegex().Match(text)).Success)
            post = new TablePost.Cleared(int.Parse(m.Groups["r"].Value));
        else if ((m = ResultRegex().Match(text)).Success && Pockets.TryParseLabel(m.Groups["p"].Value, out var pocket))
            post = new TablePost.Result(pocket);
        else if ((m = TabRegex().Match(text)).Success && Gil.TryParse(m.Groups["g"].Value, out var bal))
            post = new TablePost.Tab(int.Parse(m.Groups["s"].Value), m.Groups["n"].Value, bal);
        else if ((m = WinRegex().Match(text)).Success && Gil.TryParse(m.Groups["ret"].Value, out var ret) && Gil.TryParse(m.Groups["bet"].Value, out var bet))
            post = new TablePost.Payout(int.Parse(m.Groups["s"].Value), m.Groups["n"].Value, bet, ret);
        else if ((m = LoseRegex().Match(text)).Success && Gil.TryParse(m.Groups["bet"].Value, out var lost))
            post = new TablePost.Payout(int.Parse(m.Groups["s"].Value), m.Groups["n"].Value, lost, 0);
        else if ((m = SeatRegex().Match(text)).Success)
            post = new TablePost.SeatBets(int.Parse(m.Groups["s"].Value), m.Groups["n"].Value,
                m.Groups["free"].Success, ParseBetList(m.Groups["bets"].Value), m.Groups["more"].Success);
        return post != null;
    }

    /// <summary>Parses "100k on 17, 200k on Split 17/20". Unknown spots are skipped.</summary>
    public static List<(string SpotId, long Amount)> ParseBetList(string text)
    {
        var bets = new List<(string, long)>();
        foreach (var part in text.Split(','))
        {
            var m = BetRegex().Match(part.Trim());
            if (m.Success && Gil.TryParse(m.Groups["g"].Value, out var amount) && amount > 0
                && BetCatalog.TryGet(m.Groups["spot"].Value.Trim().TrimEnd('.'), out var spot))
                bets.Add((spot.Id, amount));
        }
        return bets;
    }

    [GeneratedRegex(@"^\[Roulette\] Round (?<r>\d+): bets are open")]
    private static partial Regex OpenRegex();

    [GeneratedRegex(@"^\[Roulette\] Round (?<r>\d+): bets are closed")]
    private static partial Regex ClosedRegex();

    [GeneratedRegex(@"^\[Roulette\] Round (?<r>\d+) is over")]
    private static partial Regex ClearedRegex();

    [GeneratedRegex(@"^\[Roulette\] Result: (?<p>\d{1,2})\b")]
    private static partial Regex ResultRegex();

    [GeneratedRegex(@"^\[Roulette\] Seat (?<s>\d) \((?<n>[^)]+)\) tab: (?<g>[\d.,]+[km]?)")]
    private static partial Regex TabRegex();

    [GeneratedRegex(@"^\[Roulette\] Seat (?<s>\d) \((?<n>[^)]+)\) wins (?<ret>[\d.,]+[km]?) back on (?<bet>[\d.,]+[km]?) bet")]
    private static partial Regex WinRegex();

    [GeneratedRegex(@"^\[Roulette\] Seat (?<s>\d) \((?<n>[^)]+)\) loses (?<bet>[\d.,]+[km]?)")]
    private static partial Regex LoseRegex();

    [GeneratedRegex(@"^\[Roulette\] Seat (?<s>\d) \((?<n>[^)]+)\)(?<free> free play)?(?<more> more)?:(?<bets>.*)$")]
    private static partial Regex SeatRegex();

    [GeneratedRegex(@"^(?<g>[\d.]+[kKmM]?) on (?<spot>.+)$")]
    private static partial Regex BetRegex();
}
