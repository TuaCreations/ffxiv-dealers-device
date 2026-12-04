using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace DealersDevice.Ui;

/// <summary>
/// Little effects on top of a hand: gold sparkles and "BLACKJACK!" for a natural, a red flash, shake and "BUST" for a bust.
/// Each effect is keyed by hand ("dealer", "seat3-0") and drawn over the area the hand was drawn in.
/// </summary>
internal sealed class CardEffects
{
    private const double NaturalSeconds = 3.0;
    private const double BustSeconds = 1.8;

    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly Dictionary<string, (bool Natural, double Start, int Seed)> active = [];

    public bool Enabled { get; set; } = true;

    public static string Key(int? seat, int hand = 0) => seat is { } s ? $"seat{s}-{hand}" : "dealer";

    public void Trigger(string key, bool natural)
    {
        if (Enabled)
            active[key] = (natural, clock.Elapsed.TotalSeconds, Random.Shared.Next());
    }

    public void Clear() => active.Clear();

    private double? Age(string key, out bool natural)
    {
        natural = false;
        if (!active.TryGetValue(key, out var e))
            return null;
        var age = clock.Elapsed.TotalSeconds - e.Start;
        natural = e.Natural;
        if (age > (e.Natural ? NaturalSeconds : BustSeconds))
        {
            active.Remove(key);
            return null;
        }
        return age;
    }

    /// <summary>How far to nudge a busting hand this frame.</summary>
    public Vector2 Shake(string key)
    {
        if (Age(key, out var natural) is not { } age || natural || age > 0.5)
            return Vector2.Zero;
        var fade = (float)(1 - age / 0.5);
        return new Vector2(MathF.Sin((float)age * 70f) * 6f * fade, 0);
    }

    /// <summary>Draws any effect for this hand over the rectangle it was drawn in.</summary>
    public void Draw(string key, Vector2 min, Vector2 max)
    {
        if (Age(key, out var natural) is not { } age)
            return;
        var dl = ImGui.GetWindowDrawList();
        var size = max - min;
        var center = min + size / 2;
        if (natural)
            DrawNatural(dl, key, min, size, center, (float)age);
        else
            DrawBust(dl, min, max, center, (float)age);
    }

    private void DrawNatural(ImDrawListPtr dl, string key, Vector2 min, Vector2 size, Vector2 center, float age)
    {
        var t = age / (float)NaturalSeconds;
        var fade = t < 0.75f ? 1f : 1 - (t - 0.75f) / 0.25f;

        // Soft gold glow.
        dl.AddRectFilled(min - new Vector2(6), min + size + new Vector2(6), Palette.U32(Palette.Gold with { W = 0.18f * fade * (0.7f + 0.3f * MathF.Sin(age * 8)) }), 10f);

        // Sparkles that drift up and twinkle.
        var rng = new Random(active[key].Seed);
        for (var i = 0; i < 26; i++)
        {
            var x = (float)rng.NextDouble();
            var y0 = (float)rng.NextDouble();
            var speed = 0.25f + (float)rng.NextDouble() * 0.5f;
            var phase = (float)rng.NextDouble() * 6.28f;
            var y = y0 - age * speed;
            y -= MathF.Floor(y);
            var p = min + new Vector2(x * size.X, y * size.Y);
            var twinkle = 0.5f + 0.5f * MathF.Sin(age * 9 + phase);
            var r = (1.5f + 3f * twinkle) * (0.6f + 0.4f * fade);
            var col = Palette.U32(new Vector4(1f, 0.85f + 0.15f * twinkle, 0.35f + 0.5f * twinkle, fade * (0.5f + 0.5f * twinkle)));
            dl.AddLine(p - new Vector2(r * 1.8f, 0), p + new Vector2(r * 1.8f, 0), col, 1.2f);
            dl.AddLine(p - new Vector2(0, r * 1.8f), p + new Vector2(0, r * 1.8f), col, 1.2f);
            dl.AddCircleFilled(p, r * 0.6f, col, 8);
        }

        // "BLACKJACK!" pops in, then settles.
        var pop = MathF.Min(1, age / 0.25f);
        var scale = 1.6f + 0.6f * (1 - pop) + 0.08f * MathF.Sin(age * 6);
        Banner(dl, "BLACKJACK!", center, scale, Palette.Gold with { W = fade }, new Vector4(0.25f, 0.1f, 0, 0.85f * fade));
    }

    private static void DrawBust(ImDrawListPtr dl, Vector2 min, Vector2 max, Vector2 center, float age)
    {
        var t = age / (float)BustSeconds;
        var fade = 1 - t;
        var flash = age < 0.15f ? 0.55f : 0.35f * fade;
        dl.AddRectFilled(min - new Vector2(4), max + new Vector2(4), Palette.U32(new Vector4(0.85f, 0.05f, 0.05f, flash)), 8f);
        // A crack across the hand.
        var crack = Palette.U32(new Vector4(1, 0.85f, 0.85f, 0.8f * fade));
        var w = max.X - min.X;
        var h = max.Y - min.Y;
        Vector2 P(float x, float y) => min + new Vector2(x * w, y * h);
        Vector2[] points = [P(0.05f, 0.3f), P(0.3f, 0.45f), P(0.45f, 0.35f), P(0.62f, 0.6f), P(0.8f, 0.5f), P(0.95f, 0.7f)];
        for (var i = 1; i < points.Length; i++)
            dl.AddLine(points[i - 1], points[i], crack, 2f);
        var scale = 1.8f + 0.5f * MathF.Max(0, 1 - age / 0.2f);
        Banner(dl, "BUST", center, scale, new Vector4(1f, 0.3f, 0.25f, fade), new Vector4(0.15f, 0, 0, 0.85f * fade));
    }

    private static void Banner(ImDrawListPtr dl, string text, Vector2 center, float scale, Vector4 color, Vector4 shadow)
    {
        var font = ImGui.GetFont();
        var fontSize = ImGui.GetFontSize() * scale;
        var size = ImGui.CalcTextSize(text) * scale;
        var pos = center - size / 2;
        for (var dx = -2; dx <= 2; dx += 2)
            for (var dy = -2; dy <= 2; dy += 2)
                dl.AddText(font, fontSize, pos + new Vector2(dx, dy), Palette.U32(shadow), text);
        dl.AddText(font, fontSize, pos, Palette.U32(color), text);
    }
}
