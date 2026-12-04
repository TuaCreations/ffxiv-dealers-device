using System.Numerics;
using Dalamud.Bindings.ImGui;
using DealersDevice.Core.Roulette;

namespace DealersDevice.Ui;

internal static class Palette
{
    public static readonly Vector4 Felt = new(0.02f, 0.33f, 0.13f, 1f);
    /// <summary>The "red" pockets show purple, to match the creator's wheel art.</summary>
    public static readonly Vector4 Red = new(0.44f, 0.21f, 0.62f, 1f);
    public static readonly Vector4 Black = new(0.08f, 0.08f, 0.08f, 1f);
    public static readonly Vector4 Green = new(0.0f, 0.5f, 0.18f, 1f);
    public static readonly Vector4 Line = new(0.95f, 0.95f, 0.9f, 0.9f);
    public static readonly Vector4 Text = new(1f, 1f, 1f, 1f);
    public static readonly Vector4 Gold = new(0.95f, 0.78f, 0.25f, 1f);
    public static readonly Vector4 Hover = new(1f, 1f, 0.6f, 0.28f);
    public static readonly Vector4 Muted = new(0.65f, 0.65f, 0.65f, 1f);
    public static readonly Vector4 Good = new(0.45f, 0.85f, 0.45f, 1f);
    public static readonly Vector4 Bad = new(0.95f, 0.45f, 0.4f, 1f);

    /// <summary>Seat colors, matching the house sheet's ready seats.</summary>
    private static readonly Vector4[] SeatColors =
    [
        new(0.88f, 0.40f, 0.40f, 1f),
        new(0.58f, 0.77f, 0.49f, 1f),
        new(0.95f, 0.76f, 0.20f, 1f),
        new(0.56f, 0.49f, 0.76f, 1f),
        new(0.72f, 0.72f, 0.72f, 1f),
        new(0.44f, 0.66f, 0.86f, 1f),
        new(0.40f, 0.82f, 0.74f, 1f),
    ];

    /// <summary>Seat 0 is the player's own unsent bet slip.</summary>
    public static Vector4 Seat(int seat) => seat <= 0 ? Gold : SeatColors[(seat - 1) % SeatColors.Length];

    public static Vector4 Pocket(int pocket) => Pockets.Color(pocket) switch
    {
        PocketColor.Red => Red,
        PocketColor.Black => Black,
        _ => Green,
    };

    public static uint U32(Vector4 c) => ImGui.GetColorU32(c);

    public static Vector4 Dim(Vector4 c, float alpha) => c with { W = c.W * alpha };
}
