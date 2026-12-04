using System.Numerics;
using System.Reflection;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Windowing;
using DealersDevice.Ui;

namespace DealersDevice.Windows;

internal sealed class AboutWindow : Window
{
    private static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "";

    public AboutWindow() : base("About Dealer's Device###DealersDeviceAbout", ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoCollapse)
    {
    }

    public override void Draw()
    {
        var logo = Path.Combine(Services.PluginInterface.AssemblyLocation.Directory!.FullName, "images", "tua-creations.png");
        var tex = Services.Textures.GetFromFileAbsolute(logo).GetWrapOrDefault();
        if (tex != null)
        {
            ImGui.SetCursorPosX((ImGui.GetContentRegionAvail().X - 180) / 2 + ImGui.GetCursorPosX());
            ImGui.Image(tex.Handle, new Vector2(180, 180));
        }
        ImGui.TextUnformatted($"Dealer's Device {Version}");
        ImGui.TextUnformatted("Created by Tua Creations.");
        ImGui.Spacing();
        ImGui.TextColored(Palette.Muted, "Roulette and blackjack for in-character tables. The game's");
        ImGui.TextColored(Palette.Muted, "/random and /dice decide every result, and gil only moves through normal trades.");
        ImGui.Spacing();
        if (ImGui.Button("Close"))
            IsOpen = false;
    }
}
