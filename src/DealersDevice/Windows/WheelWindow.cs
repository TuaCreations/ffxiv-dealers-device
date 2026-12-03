using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using DealersDevice.Core.Roulette;
using DealersDevice.Ui;

namespace DealersDevice.Windows;

internal sealed class WheelWindow : Window
{
    private readonly Plugin plugin;
    private readonly WheelWidget wheel = new();

    public WheelWindow(Plugin plugin) : base("Roulette Wheel###DealersDeviceWheel", ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse)
    {
        this.plugin = plugin;
        Size = new Vector2(360, 410);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints { MinimumSize = new Vector2(200, 240), MaximumSize = new Vector2(1200, 1260) };
    }

    public void Spin(bool show)
    {
        wheel.Spin();
        if (show)
            IsOpen = true;
    }

    public void Land(int pocket) => wheel.Land(pocket);

    public override void Draw()
    {
        var avail = ImGui.GetContentRegionAvail();
        var d = MathF.Min(avail.X, avail.Y - ImGui.GetTextLineHeightWithSpacing() * 1.5f);
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (avail.X - d) / 2);
        wheel.Draw(MathF.Max(120, d));

        var text = wheel.Landed is { } p && !wheel.IsSpinning ? Pockets.Describe(p)
            : wheel.IsSpinning ? (wheel.Landed == null ? "No more bets..." : "Spinning...")
            : "Waiting for the next spin";
        var color = wheel.Landed is { } q && !wheel.IsSpinning ? Palette.Pocket(q) with { W = 1 } : Palette.Muted;
        if (wheel.Landed is { } r && !wheel.IsSpinning && Pockets.Color(r) == PocketColor.Black)
            color = Palette.Text;
        ImGui.SetCursorPosX((avail.X - ImGui.CalcTextSize(text).X) / 2 + ImGui.GetStyle().WindowPadding.X);
        ImGui.TextColored(color, text);
    }
}
