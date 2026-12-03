using Dalamud.Bindings.ImGui;
using DealersDevice.Ui;

namespace DealersDevice.Windows;

/// <summary>The small "Made by Tua Creations" line at the foot of the main windows.</summary>
internal static class Credit
{
    public static void Footer(Plugin plugin)
    {
        ImGui.Separator();
        ImGui.TextColored(Palette.Muted, "Dealer's Device · Made by Tua Creations");
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip("About");
        if (ImGui.IsItemClicked())
            plugin.AboutWindow.IsOpen = true;
    }
}
