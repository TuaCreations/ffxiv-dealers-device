using System.Numerics;
using Dalamud.Bindings.ImGui;
using DealersDevice.Core;
using DealersDevice.Core.Roulette;

namespace DealersDevice.Ui;

/// <summary>A chip on the board: which seat, how much.</summary>
internal readonly record struct Chip(int Seat, long Amount);

/// <summary>
/// The clickable American layout from the house sheet: 0 and 00 on the left, three rows of twelve,
/// "2 to 1" columns on the right, then a street strip, dozens, outside bets and the Prime Line.
/// Click a number, a line between numbers, a corner, the strip under a column, or an outside box.
/// </summary>
internal sealed class BoardWidget
{
    private const float Cols = BoardLayout.Cols;
    private const float RowH = BoardLayout.RowH;
    private const float StripH = BoardLayout.StripH;
    private const float DozenH = BoardLayout.DozenH;
    private const float OutsideH = BoardLayout.OutsideH;
    private const float PrimeH = BoardLayout.PrimeH;

    private static readonly string[] OutsideIds = BoardLayout.OutsideIds;

    private Vector2 origin;
    private float u;

    /// <summary>The creator's table art, when it has loaded; the board is drawn by hand until then.</summary>
    private bool art;
    private Vector2 artSize;

    private static string ArtPath => Path.Combine(Services.PluginInterface.AssemblyLocation.Directory!.FullName, "images", "roulette-table.jpg");

    public float HeightFor(float width) => width / Cols * BoardLayout.Height;

    /// <summary>Draws the board. Returns the spot left-clicked this frame, and sets the right-clicked one.</summary>
    public string? Draw(string id, float width, Func<string, IEnumerable<Chip>> chipsOn, int? focusSeat, int? result, out string? rightClicked)
    {
        rightClicked = null;
        var tex = Services.Textures.GetFromFileAbsolute(ArtPath).GetWrapOrDefault();
        art = tex != null;
        Vector2 size;
        if (art)
        {
            width = MathF.Max(360f, width);
            artSize = new Vector2(width, width / ArtBoard.Aspect);
            size = artSize;
            u = width * ArtBoard.CellWidth;
        }
        else
        {
            u = MathF.Max(18f, width / Cols);
            size = new Vector2(u * Cols, HeightFor(u * Cols));
        }
        origin = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton(id, size);
        var hovered = ImGui.IsItemHovered();
        var spot = hovered ? HitTest(ImGui.GetMousePos()) : null;
        var dl = ImGui.GetWindowDrawList();

        if (art)
        {
            dl.AddImage(tex!.Handle, origin, origin + size);
            DrawArtExtras(dl, result);
        }
        else
        {
            dl.AddRectFilled(origin, origin + size, Palette.U32(Palette.Felt), 6f);
            DrawNumbers(dl, result);
            DrawOutside(dl);
        }

        if (spot != null)
        {
            foreach (var p in spot.Pockets)
            {
                var (a, b) = PocketRect(p);
                dl.AddRectFilled(a, b, Palette.U32(Palette.Hover));
            }
            if (spot.Kind is BetKind.Dozen or BetKind.Column or BetKind.EvenMoney or BetKind.PrimeLine)
            {
                var (a, b) = OutsideRect(spot.Id);
                dl.AddRect(a, b, Palette.U32(Palette.Gold), 0, ImDrawFlags.None, 2f);
            }
            dl.AddCircle(Anchor(spot), u * 0.18f, Palette.U32(Palette.Gold), 16, 2f);
        }

        foreach (var s in BetCatalog.All)
        {
            var chips = chipsOn(s.Id).Where(c => c.Amount > 0).ToList();
            for (var i = 0; i < chips.Count; i++)
                DrawChip(dl, Anchor(s) + new Vector2(i * u * 0.16f, -i * u * 0.12f), chips[i], focusSeat);
        }

        if (spot != null)
        {
            ImGui.BeginTooltip();
            ImGui.TextUnformatted(spot.Id == "Red" ? "Purple (posts as Red)" : spot.Id);
            ImGui.TextColored(Palette.Muted, $"{HouseRules.KindName(spot.Kind)} · covers {spot.Pockets.Count}");
            var mine = chipsOn(spot.Id).Where(c => focusSeat == null || c.Seat == focusSeat).Sum(c => c.Amount);
            if (mine > 0)
                ImGui.TextUnformatted($"On it: {Gil.Format(mine)}");
            ImGui.EndTooltip();
        }

        if (spot != null && ImGui.IsItemClicked(ImGuiMouseButton.Right))
            rightClicked = spot.Id;
        return spot != null && ImGui.IsItemClicked(ImGuiMouseButton.Left) ? spot.Id : null;
    }

    // ---------- Geometry ----------

    private Vector2 P(float x, float y)
    {
        if (!art)
            return origin + new Vector2(x * u, y * u);
        var (fx, fy) = ArtBoard.ToArt(x, y);
        return origin + new Vector2(fx, fy) * artSize;
    }

    /// <summary>Number at a grid row (0 is the top row: 3, 6 ... 36) and column (0 to 11).</summary>


    private static (int Row, int Col) CellOf(int n) => (3 - ((n - 1) % 3 + 1), (n - 1) / 3);

    private (Vector2, Vector2) PocketRect(int pocket)
    {
        if (pocket == Pockets.DoubleZero)
            return (P(0, 0), P(1, 1.5f * RowH));
        if (pocket == Pockets.Zero)
            return (P(0, 1.5f * RowH), P(1, 3 * RowH));
        var (row, col) = CellOf(pocket);
        return (P(1 + col, row * RowH), P(2 + col, (row + 1) * RowH));
    }

    private const float StripY = BoardLayout.StripY;
    private const float DozenY = BoardLayout.DozenY;
    private const float OutsideY = BoardLayout.OutsideY;
    private const float PrimeY = BoardLayout.PrimeY;

    private (Vector2, Vector2) OutsideRect(string id)
    {
        switch (id)
        {
            case "1st 12": return (P(1, DozenY), P(5, DozenY + DozenH));
            case "2nd 12": return (P(5, DozenY), P(9, DozenY + DozenH));
            case "3rd 12": return (P(9, DozenY), P(13, DozenY + DozenH));
            case "3rd Column": return (P(13, 0), P(14, RowH));
            case "2nd Column": return (P(13, RowH), P(14, 2 * RowH));
            case "1st Column": return (P(13, 2 * RowH), P(14, 3 * RowH));
            case "Prime Line": return (P(1, PrimeY), P(13, PrimeY + PrimeH));
        }
        var i = Array.IndexOf(OutsideIds, id);
        return (P(1 + 2 * i, OutsideY), P(3 + 2 * i, OutsideY + OutsideH));
    }

    /// <summary>Where a spot's chips sit: a cell centre, a line between cells, a corner, or the strip.</summary>
    private Vector2 Anchor(BetSpot spot)
    {
        static Vector2 Mid((Vector2 A, Vector2 B) r) => (r.A + r.B) / 2;
        switch (spot.Kind)
        {
            case BetKind.Single:
            case BetKind.Split:
            case BetKind.Corner:
                return spot.Pockets.Select(p => Mid(PocketRect(p))).Aggregate(Vector2.Zero, (a, b) => a + b) / spot.Pockets.Count;
            case BetKind.Street:
            case BetKind.SixLine:
                var x = spot.Pockets.Select(p => Mid(PocketRect(p)).X).Average();
                return new Vector2((float)x, P(0, StripY + StripH / 2).Y);
            default:
                return Mid(OutsideRect(spot.Id));
        }
    }

    private BetSpot? HitTest(Vector2 mouse) => art
        ? ArtBoard.HitTest((mouse.X - origin.X) / artSize.X, (mouse.Y - origin.Y) / artSize.Y)
        : BoardLayout.HitTest((mouse.X - origin.X) / u, (mouse.Y - origin.Y) / u);

    /// <summary>On the art: the winning pocket's outline and the Prime Line box, which the art doesn't have.</summary>
    private void DrawArtExtras(ImDrawListPtr dl, int? result)
    {
        if (result is { } r)
        {
            var (a, b) = PocketRect(r);
            dl.AddRect(a, b, Palette.U32(Palette.Gold), 3f, ImDrawFlags.None, 3f);
            dl.AddRectFilled(a, b, Palette.U32(Palette.Gold with { W = 0.18f }), 3f);
        }
        var (pa, pb) = OutsideRect("Prime Line");
        dl.AddRectFilled(pa, pb, Palette.U32(new Vector4(0.07f, 0.05f, 0.09f, 0.85f)), 3f);
        dl.AddRect(pa, pb, Palette.U32(new Vector4(0.75f, 0.7f, 0.8f, 0.8f)), 3f);
        CenteredText(dl, (pa + pb) / 2, "PRIME LINE  2 · 3 · 5 · 7 · 11 · 13 · 17 · 19 · 23 · 29 · 31", Palette.Text);
    }

    // ---------- Drawing ----------

    private void DrawNumbers(ImDrawListPtr dl, int? result)
    {
        var line = Palette.U32(Palette.Line);
        for (var p = 1; p <= Pockets.Count; p++)
        {
            var (a, b) = PocketRect(p);
            var inset = new Vector2(u * 0.06f);
            dl.AddRectFilled(a + inset, b - inset, Palette.U32(Palette.Pocket(p)), 3f);
            dl.AddRect(a, b, line);
            if (result == p)
                dl.AddRect(a + inset, b - inset, Palette.U32(Palette.Gold), 3f, ImDrawFlags.None, 3f);
            CenteredText(dl, (a + b) / 2, Pockets.Label(p), Palette.Text);
        }
        for (var i = 0; i < 3; i++)
        {
            var (a, b) = OutsideRect(i switch { 0 => "3rd Column", 1 => "2nd Column", _ => "1st Column" });
            dl.AddRect(a, b, line);
            CenteredText(dl, (a + b) / 2, "2 to 1", Palette.Text);
        }
        // Street strip with tick marks between columns.
        dl.AddRect(P(1, StripY), P(13, StripY + StripH), Palette.U32(Palette.Dim(Palette.Line, 0.4f)));
        for (var c = 1; c < 12; c++)
            dl.AddLine(P(1 + c, StripY), P(1 + c, StripY + StripH * 0.35f), Palette.U32(Palette.Dim(Palette.Line, 0.4f)));
    }

    private void DrawOutside(ImDrawListPtr dl)
    {
        var line = Palette.U32(Palette.Line);
        foreach (var id in new[] { "1st 12", "2nd 12", "3rd 12", "Prime Line" }.Concat(OutsideIds))
        {
            var (a, b) = OutsideRect(id);
            if (id == "Red" || id == "Black")
                dl.AddRectFilled(a + new Vector2(u * 0.08f), b - new Vector2(u * 0.08f), Palette.U32(id == "Red" ? Palette.Red : Palette.Black), 3f);
            dl.AddRect(a, b, line);
            var label = id == "Prime Line" ? "Prime Line  2 · 3 · 5 · 7 · 11 · 13 · 17 · 19 · 23 · 29 · 31" : id;
            CenteredText(dl, (a + b) / 2, label, Palette.Text);
        }
    }

    private void DrawChip(ImDrawListPtr dl, Vector2 at, Chip chip, int? focusSeat)
    {
        var alpha = focusSeat == null || focusSeat == chip.Seat ? 1f : 0.35f;
        var r = u * 0.26f;
        dl.AddCircleFilled(at, r, Palette.U32(Palette.Dim(Palette.Seat(chip.Seat), alpha)), 20);
        dl.AddCircle(at, r, Palette.U32(Palette.Dim(new Vector4(1, 1, 1, 1), alpha)), 20, 1.5f);
        dl.AddCircle(at, r * 0.72f, Palette.U32(Palette.Dim(new Vector4(1, 1, 1, 0.7f), alpha)), 20, 1f);
        CenteredText(dl, at, Gil.Format(chip.Amount), Palette.Dim(new Vector4(0.05f, 0.05f, 0.05f, 1f), alpha));
    }

    private static void CenteredText(ImDrawListPtr dl, Vector2 center, string text, Vector4 color)
    {
        var size = ImGui.CalcTextSize(text);
        dl.AddText(center - size / 2, Palette.U32(color), text);
    }
}
