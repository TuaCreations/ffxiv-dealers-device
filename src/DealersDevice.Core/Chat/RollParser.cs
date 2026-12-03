using System.Text.RegularExpressions;

namespace DealersDevice.Core.Chat;

/// <summary>A /random result read from the chat log.</summary>
/// <param name="Roller">Who rolled, or null when the log says "You".</param>
public sealed record Roll(string? Roller, int Value, int? OutOf)
{
    public bool IsSelf => Roller == null;
}

/// <summary>
/// Reads the game's /random messages, such as "Random! You roll a 17 (out of 38)." or
/// "Random! Aria Tide rolls a 17 (out of 38)." The "(out of N)" part may come before or after the roll.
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
            return false;
        var who = m.Groups["who"].Value.Trim();
        roll = new Roll(who.Equals("You", StringComparison.OrdinalIgnoreCase) ? null : who, int.Parse(m.Groups["roll"].Value), outOf);
        return true;
    }

    [GeneratedRegex(@"\(\s*out of\s+(?<n>\d+)\s*\)", RegexOptions.IgnoreCase)]
    private static partial Regex OutOfRegex();

    [GeneratedRegex(@"Random!\s*(?<who>.+?)\s+rolls?\s+an?\s+(?<roll>\d+)", RegexOptions.IgnoreCase)]
    private static partial Regex RollRegex();
}
