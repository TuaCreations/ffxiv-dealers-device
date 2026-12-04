namespace DealersDevice.Core.Blackjack;

public enum Suit { Spades, Hearts, Clubs, Diamonds }

/// <summary>A card. Rank is the dealer's /dice 13 result: 1 is an Ace, 11 to 13 are Jack, Queen and King.</summary>
public readonly record struct Card(int Rank, Suit Suit)
{
    public static readonly string[] SuitSymbols = ["♠", "♥", "♣", "♦"];

    public bool IsAce => Rank == 1;

    /// <summary>Blackjack value, counting an Ace as 1.</summary>
    public int Value => Rank == 1 ? 1 : Math.Min(Rank, 10);

    public string RankLabel => Rank switch { 1 => "A", 11 => "J", 12 => "Q", 13 => "K", _ => Rank.ToString() };

    public string SuitSymbol => SuitSymbols[(int)Suit];

    public override string ToString() => RankLabel + SuitSymbol;

    public static bool IsValidRank(int rank) => rank is >= 1 and <= 13;

    /// <summary>The suit as a letter (S, H, C, D), for chat that won't take the symbols.</summary>
    public static readonly string[] SuitLetters = ["S", "H", "C", "D"];

    /// <summary>Swaps suit symbols for letters ("7♥" to "7H").</summary>
    public static string WithSuitLetters(string text)
    {
        for (var i = 0; i < SuitSymbols.Length; i++)
            text = text.Replace(SuitSymbols[i], SuitLetters[i]);
        return text;
    }

    /// <summary>Reads "7♥", "10♦", "K♠" or "A♣", or with suit letters ("7H", "10D").</summary>
    public static bool TryParse(string text, out Card card)
    {
        card = default;
        text = text.Trim();
        if (text.Length < 2)
            return false;
        var suitIndex = Array.IndexOf(SuitSymbols, text[^1..]);
        if (suitIndex < 0)
            suitIndex = Array.FindIndex(SuitLetters, l => l.Equals(text[^1..], StringComparison.OrdinalIgnoreCase));
        if (suitIndex < 0)
            return false;
        var rank = text[..^1] switch
        {
            "A" => 1,
            "J" => 11,
            "Q" => 12,
            "K" => 13,
            var n => int.TryParse(n, out var v) && v is >= 2 and <= 10 ? v : 0,
        };
        if (rank == 0)
            return false;
        card = new Card(rank, (Suit)suitIndex);
        return true;
    }
}

public static class HandMath
{
    /// <summary>Best total of a hand, and whether an Ace is being counted as 11 (a soft hand).</summary>
    public static (int Total, bool Soft) Evaluate(IEnumerable<Card> cards)
    {
        var total = 0;
        var aces = false;
        foreach (var c in cards)
        {
            total += c.Value;
            aces |= c.IsAce;
        }
        return aces && total + 10 <= 21 ? (total + 10, true) : (total, false);
    }

    /// <summary>An Ace and a 10-value card as the first two cards.</summary>
    public static bool IsNatural(IReadOnlyList<Card> cards) => cards.Count == 2 && Evaluate(cards).Total == 21;
}

/// <summary>
/// Picks a suit for a rolled card. The suit is only for show: the rank comes from the game's /dice,
/// and the dealer's plugin posts the suit it picked so every player sees the same card.
/// </summary>
public static class SuitPicker
{
    public static Suit Pick() => (Suit)Random.Shared.Next(4);
}
