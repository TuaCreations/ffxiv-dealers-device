using System.Text.RegularExpressions;

namespace DealersDevice.Core.Blackjack;

/// <summary>One thing a macro does: send a chat line, or wait.</summary>
public sealed record MacroStep(string? Command, double WaitSeconds)
{
    public static MacroStep Send(string command) => new(command, 0);
    public static MacroStep Wait(double seconds) => new(null, seconds);
}

/// <summary>
/// The dealer's blackjack macros, written like in-game macros: one chat line per line, "/wait 2" lines and
/// "&lt;wait.2&gt;" at the end of a line. A line without a command goes to party chat.
/// {player}, {seat}, {card}, {total}, {bet}, {payout} and {dealer} are filled in from the table when sent.
/// </summary>
public static partial class Macros
{
    /// <summary>The macros from Tua's Macros, in table order.</summary>
    public static readonly IReadOnlyList<string> Names =
    [
        "Blackjack Rules", "Collecting Bets", "Bets Collected", "Dealer Draw", "Player Draw", "Player Hit", "Player Stand",
        "Split", "Hit Hand 1", "Hit Hand 2", "Double Down", "Double Down Draw", "Player Bust", "Player Natural BJ",
        "Dealer's Turn", "Dealer Stand", "Dealer Bust", "Dealer BJ", "Hand Out Winnings", "Drop Party", "Table Full", "Self Announce",
    ];

    /// <summary>Starting text. Rules, Collecting Bets, Player Hit and Player Stand come from Tua's Macros; the rest are starters to make your own.</summary>
    public static readonly IReadOnlyDictionary<string, string> Defaults = new Dictionary<string, string>
    {
        ["Blackjack Rules"] = string.Join("\n",
            "/scheme",
            "/p  Blackjack Rules rule! I will roll a d 13 for the dealer's revealed card, then I will draw each hand.  I will then go around the table and you can play.",
            "/wait 2",
            "/p You may hit your hand, stand, Double Down, or if your numbers match? You get a pizza, I mean you can split your hand.",
            "/wait 2",
            "Split Rules: Your bet will be collected and each hand treated SEPARATELY.",
            "/wait 2",
            "Double Down Rules:  I will collect your bet, then draw a SINGLE card and you will be forced to stand.  And no, not on your head.",
            "/wait 2",
            "Card Values: (1) Is an Ace and has a value of 1 or 11.  (2-9) These have values equal to themselves. (10-13) are all 10s.",
            "/wait 2",
            "Natural Blackjack pays 250% of bet instantly!",
            "/wait 2",
            "Dealer must stand on a HARD 17, meaning the value of the cards must equal 17 and no other number.  A (1) and a (6) is a soft 17 and dealer can choose to hit. <wait.2>",
            "Bets are 10k-1m (In 10k increments. Higher for VIPs) Lets have some fun and play!"),
        ["Collecting Bets"] = string.Join("\n",
            "/p ♤  '  ...AND TOMESTONE FREQUENCIES♤ <se.7>",
            "/cwlinkshell8 ♤  '  ♤ <se.7>",
            "/blowkiss"),
        ["Bets Collected"] = "/p Bets are in! No more bets, here come the cards!",
        ["Dealer Draw"] = "/p The house draws its card. Let's see what fate has for me...",
        ["Player Draw"] = "/p {player}, here come your cards!",
        ["Player Hit"] = "/p ♦♦ ME!!  Look at those noodle arms, pfft.  Couldnt bend a blade of grass♦♦",
        ["Player Stand"] = "/p ♣♣  ME!  Yep.  Sounds kinky.  Sign me up.♣♣",
        ["Split"] = "/p {player} splits! Two hands, two bets, twice the fun. Hand 1 first!",
        ["Hit Hand 1"] = "/p Hit on hand 1 for {player}!",
        ["Hit Hand 2"] = "/p Hit on hand 2 for {player}!",
        ["Double Down"] = "/p {player} doubles down to {bet}! One card, then you stand.",
        ["Double Down Draw"] = "/p Here's your one and only card, {player}. Good luck!",
        ["Player Bust"] = "/p Ouch! {player} busts with {total}. Better luck next hand!",
        ["Player Natural BJ"] = "/p BLACKJACK! {player} wins {payout} right off the deal! <se.1>",
        ["Dealer's Turn"] = "/p Everyone has played. Now it's the house's turn!",
        ["Dealer Stand"] = "/p The house stands on {total}.",
        ["Dealer Bust"] = "/p The house busts with {total}! Everyone still in wins! <se.1>",
        ["Dealer BJ"] = "/p The house has BLACKJACK! Sorry friends, unless you have one too.",
        ["Hand Out Winnings"] = "/p Winners, come see me for your gil! Ties can take their bet back or leave it for the next hand.",
        ["Drop Party"] = "/p Thanks for playing! The table is closing. Please leave the party when you're ready.",
        ["Table Full"] = "/p The table is full! I'll let you know when a seat opens up.",
        ["Self Announce"] = "/p Welcome to {dealer}'s Blackjack table! Trade me your bet to get dealt in. Bets are 10k to 1m.",
    };

    /// <summary>Commands that only work inside an in-game macro and mean nothing when sent from here.</summary>
    private static readonly string[] MacroOnly = ["/micon", "/macroicon", "/mlock", "/macrolock", "/macroerror", "/macrocancel"];

    /// <summary>Turns a macro's text into chat lines and waits, filling in the placeholders.</summary>
    public static List<MacroStep> Parse(string text, IReadOnlyDictionary<string, string>? values = null, string channel = "/p")
    {
        var steps = new List<MacroStep>();
        foreach (var raw in text.Replace("\r", "").Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0)
                continue;

            var w = WaitLine().Match(line);
            if (w.Success)
            {
                steps.Add(MacroStep.Wait(ParseSeconds(w.Groups["n"].Value)));
                continue;
            }

            double after = 0;
            var tail = WaitTag().Match(line);
            if (tail.Success)
            {
                after = ParseSeconds(tail.Groups["n"].Value);
                line = line[..tail.Index].TrimEnd();
            }

            if (MacroOnly.Any(c => line.StartsWith(c + " ", StringComparison.OrdinalIgnoreCase) || line.Equals(c, StringComparison.OrdinalIgnoreCase)))
                continue;

            line = Fill(line, values);
            if (line.Length > 0)
                steps.Add(MacroStep.Send(line.StartsWith('/') ? line : $"{channel} {line}"));
            if (after > 0)
                steps.Add(MacroStep.Wait(after));
        }
        return steps;
    }

    public static string Fill(string line, IReadOnlyDictionary<string, string>? values)
    {
        if (values == null)
            return line;
        return Placeholder().Replace(line, m => values.TryGetValue(m.Groups["k"].Value.ToLowerInvariant(), out var v) ? v : m.Value);
    }

    private static double ParseSeconds(string s) =>
        double.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v)
            ? Math.Clamp(v, 0, 60)
            : 1;

    [GeneratedRegex(@"^/wait\s+(?<n>[\d.]+)\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex WaitLine();

    [GeneratedRegex(@"<wait\.(?<n>[\d.]+)>\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex WaitTag();

    [GeneratedRegex(@"\{(?<k>[A-Za-z]+)\}")]
    private static partial Regex Placeholder();
}
