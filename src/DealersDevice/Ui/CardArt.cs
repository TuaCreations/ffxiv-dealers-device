using System.Numerics;
using Dalamud.Bindings.ImGui;
using DealersDevice.Core.Blackjack;

namespace DealersDevice.Ui;

/// <summary>Draws the Tua Creations card faces and back.</summary>
internal static class CardArt
{
    /// <summary>Card width over height, from the art.</summary>
    public const float Aspect = 750f / 1050f;

    private static readonly string[] SuitFiles = ["spades", "hearts", "clubs", "diamonds"];

    private static string PathFor(Card? card)
    {
        var file = card is { } c ? $"{SuitFiles[(int)c.Suit]}-{c.Rank}.jpg" : "back.jpg";
        return Path.Combine(Services.PluginInterface.AssemblyLocation.Directory!.FullName, "images", "cards", file);
    }

    /// <summary>Draws a card (or the back, for null) at the cursor and moves past it.</summary>
    public static void Draw(Card? card, float height, Vector2 offset = default)
    {
        var size = new Vector2(height * Aspect, height);
        var pos = ImGui.GetCursorScreenPos() + offset;
        ImGui.Dummy(size);
        DrawAt(ImGui.GetWindowDrawList(), card, pos, size);
        if (card is { } c && ImGui.IsItemHovered())
            ImGui.SetTooltip(c.ToString());
    }

    public static void DrawAt(ImDrawListPtr dl, Card? card, Vector2 pos, Vector2 size)
    {
        var tex = Services.Textures.GetFromFileAbsolute(PathFor(card)).GetWrapOrDefault();
        var rounding = size.X * 0.06f;
        if (tex != null)
        {
            dl.AddImageRounded(tex.Handle, pos, pos + size, Vector2.Zero, Vector2.One, 0xFFFFFFFF, rounding);
        }
        else
        {
            // Art not loaded yet: a plain card with its label.
            dl.AddRectFilled(pos, pos + size, Palette.U32(new Vector4(0.12f, 0.07f, 0.09f, 1)), rounding);
            if (card is { } c)
            {
                var red = c.Suit is Suit.Hearts or Suit.Diamonds;
                dl.AddText(pos + new Vector2(5, 4), Palette.U32(red ? Palette.Bad : Palette.Text), c.ToString());
            }
        }
        dl.AddRect(pos, pos + size, Palette.U32(new Vector4(0, 0, 0, 0.6f)), rounding, ImDrawFlags.None, 1f);
    }

    /// <summary>A row of cards, overlapping a little when there are many.</summary>
    public static Vector2 DrawHand(IReadOnlyList<Card> cards, float height, bool hiddenSecond = false, Vector2 shake = default)
    {
        var width = height * Aspect;
        var step = cards.Count + (hiddenSecond ? 1 : 0) > 4 ? width * 0.55f : width + 4;
        var start = ImGui.GetCursorScreenPos();
        var dl = ImGui.GetWindowDrawList();
        var count = cards.Count + (hiddenSecond ? 1 : 0);
        var total = new Vector2(count == 0 ? width : width + step * (count - 1), height);
        ImGui.Dummy(total);
        if (count == 0)
        {
            dl.AddRect(start, start + new Vector2(width, height), Palette.U32(Palette.Dim(Palette.Line, 0.25f)), width * 0.06f, ImDrawFlags.None, 1f);
            return total;
        }
        for (var i = 0; i < count; i++)
        {
            var card = i < cards.Count ? cards[i] : (Card?)null;
            DrawAt(dl, card, start + shake + new Vector2(step * i, 0), new Vector2(width, height));
        }
        return total;
    }
}
