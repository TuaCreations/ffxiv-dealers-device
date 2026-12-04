using System.Text.RegularExpressions;

namespace DealersDevice.Core.Chat;

/// <summary>A /random result read from the chat log.</summary>
/// <param name="Roller">Who rolled, or null when the log says "You".</param>
/// <param name="IsDice">A /dice line, which names nobody: the roller is the line's sender.</param>
public sealed record Roll(string? Roller, int Value, int? OutOf, bool IsDice = false)
{
    public bool IsSelf => Roller == null;
}

/// <summary>
/// Reads the game's /random messages, such as "Random! You roll a 17 (out of 38)." or
/// "Random! Aria Tide rolls a 17 (out of 38)." Also reads /dice lines posted to a chat channel,
/// such as "Random! 7", "Random! 7 (out of 13)" or "Random! (1-13) 7". The "(out of N)" part may come before or after the roll.
/// </summary>
public static partial class RollParser
{
    public static bool TryParse(string text, out Roll roll)
    {
        roll = null!;
        if (string.IsNullOrEmpty(text) || !text.Contains("Random!", StringComparison.Ordinal))
            return false;

        int? outOf = null;
        var oo = OutOfRegex().Match(text);
        if (oo.Success)
        {
            outOf = int.Parse(oo.Groups["n"].Value);
            text = text.Remove(oo.Index, oo.Length);
        }

        var m = RollRegex().Match(text);
        if (!m.Success)
        {
            // /dice in a chat channel: "Random! (die icon) 7", the sender is the roller.
            var d = DiceRegex().Match(text);
            if (!d.Success)
                return false;
            if (outOf == null && d.Groups["max"].Success)
                outOf = int.Parse(d.Groups["max"].Value);
            roll = new Roll(null, int.Parse(d.Groups["roll"].Value), outOf, true);
            return true;
        }
        var who = m.Groups["who"].Value.Trim();
        roll = new Roll(who.Equals("You", StringComparison.OrdinalIgnoreCase) ? null : who, int.Parse(m.Groups["roll"].Value), outOf);
        return true;
    }

    [GeneratedRegex(@"\(\s*out of\s+(?<n>\d+)\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex OutOfRegex();

    [GeneratedRegex(@"Random![^\d(]*(?:\(\s*\d+\s*-\s*(?<max>\d+)\s*\)[^\d]*)?(?<roll>\d+)[^\d]*$")]
    private static partial Regex DiceRegex();

    [GeneratedRegex(@"Random!\s*(?<who>.+?)\s+rolls?\s+an?\s+(?<roll>\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex RollRegex();
}
