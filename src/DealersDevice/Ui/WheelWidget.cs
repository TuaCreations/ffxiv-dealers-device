using System.Diagnostics;
using System.Numerics;
using Dalamud.Bindings.ImGui;
using DealersDevice.Core.Roulette;

namespace DealersDevice.Ui;

/// <summary>
/// An American roulette wheel: the creator's wheel art, with its pocket ring turning (falls back to a drawn wheel if the art is missing). It only shows results; it never picks one.
/// <see cref="Spin"/> starts it turning, and <see cref="Land"/> eases it to a stop on the
/// pocket the dealer's /random rolled.
/// </summary>
internal sealed class WheelWidget
{
    private const float SpinSpeed = 2.4f;      // wheel, radians per second
    private const float BallSpeed = -5.5f;     // ball goes the other way
    private const double LandSeconds = 5.0;
    private const float Pointer = -MathF.PI / 2; // the top of the wheel

    private static readonly int Count = Pockets.WheelOrder.Count;
    private static readonly float Step = 2 * MathF.PI / Count;

    private readonly Stopwatch clock = Stopwatch.StartNew();
    private double lastTime;
    private float wheelAngle;
    private float ballAngle = Pointer;

    private bool spinning;
    private (double Start, float WheelFrom, float WheelTo, float BallFrom, float BallTo)? landing;

    public int? Landed { get; private set; }
    public bool IsSpinning => spinning || landing != null;

    public void Spin()
    {
        landing = null;
        Landed = null;
        spinning = true;
    }

    /// <summary>Eases the wheel to a stop with <paramref name="pocket"/> under the pointer.</summary>
    public void Land(int pocket)
    {
        if (!Pockets.IsValid(pocket))
            return;
        if (!spinning && landing == null)
            Spin();
        var index = IndexOf(pocket);
        // Wheel ends with this pocket at the top; it keeps turning forward for a few more turns.
        var wheelTarget = Pointer - index * Step;
        var wheelTo = Forward(wheelAngle, wheelTarget, SpinSpeed * (float)LandSeconds / 3);
        var ballTo = Backward(ballAngle, Pointer, -BallSpeed * (float)LandSeconds / 3);
        landing = (Now, wheelAngle, wheelTo, ballAngle, ballTo);
        spinning = false;
        Landed = pocket;
    }

    /// <summary>Shows a pocket straight away, without the animation.</summary>
    public void ShowAt(int pocket)
    {
        spinning = false;
        landing = null;
        Landed = pocket;
        wheelAngle = Pointer - IndexOf(pocket) * Step;
        ballAngle = Pointer;
    }

    private double Now => clock.Elapsed.TotalSeconds;

    private static int IndexOf(int pocket)
    {
        for (var i = 0; i < Count; i++)
            if (Pockets.WheelOrder[i] == pocket)
                return i;
        return 0;
    }

    /// <summary>The first angle at or past <paramref name="from"/> + <paramref name="minTravel"/> that matches <paramref name="target"/>.</summary>
    private static float Forward(float from, float target, float minTravel)
    {
        var t = target;
        while (t < from + minTravel) t += 2 * MathF.PI;
        while (t - 2 * MathF.PI >= from + minTravel) t -= 2 * MathF.PI;
        return t;
    }

    private static float Backward(float from, float target, float minTravel) => -Forward(-from, -target, minTravel);

    private void Advance()
    {
        var now = Now;
        var dt = (float)Math.Min(0.1, now - lastTime);
        lastTime = now;
        if (spinning)
        {
            wheelAngle += SpinSpeed * dt;
            ballAngle += BallSpeed * dt;
        }
        else if (landing is { } l)
        {
            var t = Math.Clamp((now - l.Start) / LandSeconds, 0, 1);
            var e = 1 - Math.Pow(1 - t, 3); // ease out
            wheelAngle = l.WheelFrom + (l.WheelTo - l.WheelFrom) * (float)e;
            ballAngle = l.BallFrom + (l.BallTo - l.BallFrom) * (float)e;
            if (t >= 1)
                landing = null;
        }
    }

    // Where things sit in the wheel art, in pixels of the 1254 px original. The pocket ring isn't centered in the frame.
    private const float ArtSize = 1254f;
    private static readonly Vector2 ArtCenter = new(626, 599);
    private const float DiscRadius = 440f;   // the turning part: pocket ring and hub
    private const float PocketRadius = 358f; // middle of the colored pockets, where the ball comes to rest
    private const float TrackRadius = 455f;  // the ball track outside the numbers
    private const float BallRadius = 12f;

    private static string ImagePath(string file) => Path.Combine(Services.PluginInterface.AssemblyLocation.Directory!.FullName, "images", file);

    public void Draw(float diameter)
    {
        Advance();
        var start = ImGui.GetCursorScreenPos();
        ImGui.Dummy(new Vector2(diameter, diameter));
        var dl = ImGui.GetWindowDrawList();

        var baseArt = Services.Textures.GetFromFileAbsolute(ImagePath("wheel-base.jpg")).GetWrapOrDefault();
        var discArt = Services.Textures.GetFromFileAbsolute(ImagePath("wheel-disc.png")).GetWrapOrDefault();
        if (baseArt != null && discArt != null)
        {
            DrawArt(dl, start, diameter, baseArt.Handle, discArt.Handle);
            return;
        }
        DrawPlain(dl, start, diameter);
    }

    private void DrawArt(ImDrawListPtr dl, Vector2 start, float diameter, ImTextureID baseArt, ImTextureID discArt)
    {
        var k = diameter / ArtSize;
        dl.AddImage(baseArt, start, start + new Vector2(diameter, diameter));

        // Turn the pocket ring. In the art, pocket 0 is at the top and the wheel order runs clockwise,
        // so the art's turn is how far the wheel has moved from the pointer.
        var c = start + ArtCenter * k;
        var r = DiscRadius * k;
        var turn = wheelAngle - Pointer;
        var (sin, cos) = MathF.SinCos(turn);
        Vector2 Corner(float x, float y) => c + new Vector2(x * cos - y * sin, x * sin + y * cos) * r;
        dl.AddImageQuad(discArt, Corner(-1, -1), Corner(1, -1), Corner(1, 1), Corner(-1, 1),
            new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1), 0xFFFFFFFF);

        // The ball rides the outer track while spinning, then drops into the pocket under the pointer.
        var rest = PocketRadius * k;
        var track = TrackRadius * k;
        var ballR = IsSpinning ? track : rest;
        if (landing is { } l)
        {
            var t = (float)Math.Clamp((Now - l.Start) / LandSeconds, 0, 1);
            var drop = Math.Clamp((t - 0.55f) / 0.45f, 0, 1);
            ballR = track + (rest - track) * drop * drop;
        }
        var ball = c + Dir(ballAngle) * ballR;
        var size = MathF.Max(3, BallRadius * k);
        dl.AddCircleFilled(ball + new Vector2(size * 0.25f, size * 0.3f), size, Palette.U32(new Vector4(0, 0, 0, 0.45f)), 20);
        dl.AddCircleFilled(ball, size, Palette.U32(new Vector4(0.93f, 0.93f, 0.95f, 1)), 20);
        dl.AddCircleFilled(ball - new Vector2(size * 0.3f, size * 0.35f), size * 0.4f, Palette.U32(new Vector4(1, 1, 1, 0.9f)), 12);
    }

    private void DrawPlain(ImDrawListPtr dl, Vector2 start, float diameter)
    {
        var c = start + new Vector2(diameter / 2);
        var outer = diameter / 2 - 4;
        var rim = outer * 0.92f;
        var pocketsOuter = outer * 0.86f;
        var pocketsInner = outer * 0.6f;
        var hub = outer * 0.42f;

        dl.AddCircleFilled(c, outer, Palette.U32(new Vector4(0.35f, 0.2f, 0.08f, 1)), 96);
        dl.AddCircleFilled(c, rim, Palette.U32(new Vector4(0.18f, 0.1f, 0.04f, 1)), 96);

        for (var i = 0; i < Count; i++)
        {
            var pocket = Pockets.WheelOrder[i];
            var a0 = wheelAngle + (i - 0.5f) * Step;
            var a1 = a0 + Step;
            dl.PathClear();
            dl.PathArcTo(c, pocketsOuter, a0, a1, 6);
            dl.PathArcTo(c, pocketsInner, a1, a0, 6);
            dl.PathFillConvex(Palette.U32(Palette.Pocket(pocket)));
            dl.AddLine(c + Dir(a0) * pocketsInner, c + Dir(a0) * pocketsOuter, Palette.U32(Palette.Gold), 1f);

            var label = Pockets.Label(pocket);
            var mid = wheelAngle + i * Step;
            var size = ImGui.CalcTextSize(label);
            dl.AddText(c + Dir(mid) * ((pocketsOuter + pocketsInner) / 2) - size / 2, Palette.U32(Palette.Text), label);
        }

        dl.AddCircle(c, pocketsOuter, Palette.U32(Palette.Gold), 96, 1.5f);
        dl.AddCircle(c, pocketsInner, Palette.U32(Palette.Gold), 96, 1.5f);
        dl.AddCircleFilled(c, hub, Palette.U32(new Vector4(0.45f, 0.28f, 0.1f, 1)), 64);
        for (var k = 0; k < 4; k++)
        {
            var a = wheelAngle + k * MathF.PI / 2;
            dl.AddLine(c - Dir(a) * hub * 0.8f, c + Dir(a) * hub * 0.8f, Palette.U32(Palette.Gold), 3f);
        }
        dl.AddCircleFilled(c, hub * 0.2f, Palette.U32(Palette.Gold), 24);

        // Pointer at the top, and the ball.
        var tip = c + Dir(Pointer) * (pocketsOuter + 2);
        dl.AddTriangleFilled(tip, tip + new Vector2(-7, -14), tip + new Vector2(7, -14), Palette.U32(Palette.Gold));
        var ballR = IsSpinning ? rim * 0.97f : (pocketsOuter + pocketsInner) / 2 + (pocketsOuter - pocketsInner) * 0.3f;
        if (landing is { } l)
        {
            var t = (float)Math.Clamp((Now - l.Start) / LandSeconds, 0, 1);
            ballR = rim * 0.97f + (((pocketsOuter + pocketsInner) / 2 + (pocketsOuter - pocketsInner) * 0.3f) - rim * 0.97f) * t * t;
        }
        dl.AddCircleFilled(c + Dir(ballAngle) * ballR, outer * 0.035f + 2, Palette.U32(new Vector4(0.97f, 0.97f, 0.97f, 1)), 16);
    }

    private static Vector2 Dir(float a) => new(MathF.Cos(a), MathF.Sin(a));
}
