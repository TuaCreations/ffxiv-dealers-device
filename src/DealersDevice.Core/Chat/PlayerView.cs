using DealersDevice.Core.Roulette;

namespace DealersDevice.Core.Chat;

/// <summary>
/// The table as a player's plugin sees it, rebuilt from the dealer's posts and /random roll.
/// It only takes lines that the plugin has already checked came from the player's chosen dealer.
/// </summary>
public sealed class PlayerView
{
    public int Round { get; private set; }
    public RoundPhase Phase { get; private set; } = RoundPhase.Betting;
    public int? Result { get; private set; }
    public Dictionary<int, TablePost.SeatBets> SeatBets { get; } = [];
    public Dictionary<int, TablePost.Payout> Payouts { get; } = [];
    public Dictionary<string, long> Tabs { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Raised when betting closes (start the wheel) and when the result is known (land it).</summary>
    public event Action? BettingClosed;
    public event Action<int>? ResultKnown;

    public void Apply(TablePost post)
    {
        switch (post)
        {
            case TablePost.BetsOpen o:
                Reset(o.Round);
                break;
            case TablePost.BetsClosed c:
                Round = c.Round;
                Phase = RoundPhase.Closed;
                BettingClosed?.Invoke();
                break;
            case TablePost.Result r:
                ApplyRoll(r.Pocket);
                break;
            case TablePost.Cleared c:
                Reset(c.Round + 1);
                break;
            case TablePost.SeatBets s:
                // A long list arrives over several lines; the "more" lines add to the first.
                if (s.More && SeatBets.TryGetValue(s.Seat, out var prev))
                    SeatBets[s.Seat] = prev with { Bets = [.. prev.Bets, .. s.Bets] };
                else
                    SeatBets[s.Seat] = s with { More = false };
                break;
            case TablePost.Payout p:
                Payouts[p.Seat] = p;
                break;
            case TablePost.Tab t:
                Tabs[t.Player] = t.Balance;
                break;
        }
    }

    /// <summary>The dealer's own /random result, read straight from the roll message.</summary>
    public void ApplyRoll(int pocket)
    {
        if (!Pockets.IsValid(pocket) || Result == pocket)
            return;
        Result = pocket;
        Phase = RoundPhase.Rolled;
        ResultKnown?.Invoke(pocket);
    }

    public TablePost.SeatBets? SeatOf(string player) =>
        SeatBets.Values.FirstOrDefault(s => TableNames(s.Player, player));

    private static bool TableNames(string a, string b) => RouletteTable.NamesMatch(a, b);

    private void Reset(int round)
    {
        Round = round;
        Phase = RoundPhase.Betting;
        Result = null;
        SeatBets.Clear();
        Payouts.Clear();
    }
}
