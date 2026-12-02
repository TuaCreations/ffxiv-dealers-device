using System.Globalization;
using System.Text.RegularExpressions;

namespace DealersDevice.Core;

/// <summary>Short gil amounts as players write them: 250, 100k, 3.6m.</summary>
public static partial class Gil
{
    public static string Format(long gil)
    {
        var sign = gil < 0 ? "-" : "";
        var abs = Math.Abs(gil);
        if (abs >= 1_000_000)
            return sign + (abs / 1_000_000m).ToString("0.###", CultureInfo.InvariantCulture) + "m";
        if (abs >= 1_000)
            return sign + (abs / 1_000m).ToString("0.###", CultureInfo.InvariantCulture) + "k";
        return sign + abs.ToString(CultureInfo.InvariantCulture);
    }

    public static bool TryParse(string? text, out long gil)
    {
        gil = 0;
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var m = AmountRegex().Match(text.Trim().Replace(",", ""));
        if (!m.Success || !decimal.TryParse(m.Groups["n"].Value, NumberStyles.Number, CultureInfo.InvariantCulture, out var n))
            return false;
        var unit = m.Groups["u"].Value.ToLowerInvariant();
        n *= unit switch { "k" => 1_000m, "m" => 1_000_000m, _ => 1m };
        if (n < 0 || n > long.MaxValue / 2 || n != decimal.Truncate(n))
            return false;
        gil = (long)n;
        return true;
    }

    [GeneratedRegex(@"^(?<n>\d+(\.\d+)?)\s*(?<u>[kKmM]?)$")]
    private static partial Regex AmountRegex();
}
