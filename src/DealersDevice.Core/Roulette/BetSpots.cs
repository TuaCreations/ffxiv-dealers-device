namespace DealersDevice.Core.Roulette;

public enum BetKind
{
    Single,
    Split,
    Street,
    Corner,
    SixLine,
    Dozen,
    Column,
    PrimeLine,
    EvenMoney,
}

/// <summary>One place on the board a bet can go.</summary>
/// <param name="Id">Stable id, also the label used in chat posts (e.g. "17", "Split 17/20", "Red").</param>
public sealed record BetSpot(string Id, BetKind Kind, IReadOnlySet<int> Pockets)
{
    public bool Wins(int pocket) => Pockets.Contains(pocket);
    public override string ToString() => Id;
}

/// <summary>Every bet spot on the house board.</summary>
public static class BetCatalog
{
    public static readonly IReadOnlyList<int> PrimeNumbers = new[] { 2, 3, 5, 7, 11, 13, 17, 19, 23, 29, 31 };

    public static IReadOnlyList<BetSpot> All { get; }
    private static readonly Dictionary<string, BetSpot> ById;

    static BetCatalog()
    {
        var spots = new List<BetSpot>();
        void Add(string id, BetKind kind, IEnumerable<int> pockets) =>
            spots.Add(new BetSpot(id, kind, new HashSet<int>(pockets)));

        // Single numbers: 1 to 36, then 0 and 00.
        for (var n = 1; n <= 36; n++)
            Add(Roulette.Pockets.Label(n), BetKind.Single, [n]);
        Add("0", BetKind.Single, [Roulette.Pockets.Zero]);
        Add("00", BetKind.Single, [Roulette.Pockets.DoubleZero]);

        // Splits: neighbours across a street (n, n+1) and along the board (n, n+3), plus 0/00.
        Add("Split 0/00", BetKind.Split, [Roulette.Pockets.Zero, Roulette.Pockets.DoubleZero]);
        for (var n = 1; n <= 36; n++)
        {
            if (n % 3 != 0)
                Add($"Split {n}/{n + 1}", BetKind.Split, [n, n + 1]);
            if (n + 3 <= 36)
                Add($"Split {n}/{n + 3}", BetKind.Split, [n, n + 3]);
        }

        // Streets: 1-3, 4-6 ... 34-36.
        for (var s = 1; s <= 34; s += 3)
            Add($"Street {s}-{s + 2}", BetKind.Street, [s, s + 1, s + 2]);

        // Corners: the square whose lowest number is n.
        for (var n = 1; n <= 32; n++)
            if (n % 3 != 0)
                Add($"Corner {n}/{n + 1}/{n + 3}/{n + 4}", BetKind.Corner, [n, n + 1, n + 3, n + 4]);

        // Six lines: two neighbouring streets.
        for (var s = 1; s <= 31; s += 3)
            Add($"Line {s}-{s + 5}", BetKind.SixLine, Enumerable.Range(s, 6));

        Add("1st 12", BetKind.Dozen, Enumerable.Range(1, 12));
        Add("2nd 12", BetKind.Dozen, Enumerable.Range(13, 12));
        Add("3rd 12", BetKind.Dozen, Enumerable.Range(25, 12));

        // Columns ("2 to 1"): 1st is 1, 4 ... 34; 2nd is 2, 5 ... 35; 3rd is 3, 6 ... 36.
        Add("1st Column", BetKind.Column, Enumerable.Range(0, 12).Select(i => 1 + 3 * i));
        Add("2nd Column", BetKind.Column, Enumerable.Range(0, 12).Select(i => 2 + 3 * i));
        Add("3rd Column", BetKind.Column, Enumerable.Range(0, 12).Select(i => 3 + 3 * i));

        Add("Prime Line", BetKind.PrimeLine, PrimeNumbers);

        var red = Roulette.Pockets.HouseRed;
        Add("Red", BetKind.EvenMoney, Enumerable.Range(1, 36).Where(red.Contains));
        Add("Black", BetKind.EvenMoney, Enumerable.Range(1, 36).Where(n => !red.Contains(n)));
        Add("Odd", BetKind.EvenMoney, Enumerable.Range(1, 36).Where(n => n % 2 == 1));
        Add("Even", BetKind.EvenMoney, Enumerable.Range(1, 36).Where(n => n % 2 == 0));
        Add("1-18", BetKind.EvenMoney, Enumerable.Range(1, 18));
        Add("19-36", BetKind.EvenMoney, Enumerable.Range(19, 18));

        All = spots;
        ById = spots.ToDictionary(s => s.Id, StringComparer.OrdinalIgnoreCase);
    }

    public static BetSpot Get(string id) =>
        ById.TryGetValue(id, out var spot) ? spot : throw new KeyNotFoundException($"No bet spot '{id}'.");

    public static bool TryGet(string id, out BetSpot spot)
    {
        if (ById.TryGetValue(id.Trim(), out var found))
        {
            spot = found;
            return true;
        }
        spot = null!;
        return false;
    }

    public static BetSpot Single(int pocket) => Get(Roulette.Pockets.Label(pocket));

    /// <summary>The split between two pockets, in either order, if they are neighbours.</summary>
    public static BetSpot? SplitOf(int a, int b) =>
        All.FirstOrDefault(s => s.Kind == BetKind.Split && s.Pockets.Count == 2 && s.Pockets.Contains(a) && s.Pockets.Contains(b));

    public static BetSpot? CornerOf(int lowest) =>
        TryGet($"Corner {lowest}/{lowest + 1}/{lowest + 3}/{lowest + 4}", out var s) ? s : null;

    public static BetSpot? StreetOf(int first) => TryGet($"Street {first}-{first + 2}", out var s) ? s : null;

    public static BetSpot? LineOf(int first) => TryGet($"Line {first}-{first + 5}", out var s) ? s : null;
}
