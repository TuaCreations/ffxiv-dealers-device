using Dalamud.Bindings.ImGui;
using DealersDevice.Core;

namespace DealersDevice.Ui;

/// <summary>A gil amount box with quick presets.</summary>
internal sealed class AmountPicker
{
    private static readonly long[] Presets = [10_000, 50_000, 100_000, 200_000, 500_000, 1_000_000];
    private string text = "100k";

    public long? Value => Gil.TryParse(text, out var v) && v > 0 ? v : null;

    public void Draw(string label)
    {
        ImGui.SetNextItemWidth(110);
        ImGui.InputText(label, ref text, 16);
        if (Value is { } v)
        {
            ImGui.SameLine();
            ImGui.TextColored(Palette.Muted, $"= {v:N0} gil");
        }
        else if (!string.IsNullOrWhiteSpace(text))
        {
            ImGui.SameLine();
            ImGui.TextColored(Palette.Bad, "Use amounts like 50k or 1.5m");
        }
        foreach (var p in Presets)
        {
            if (ImGui.SmallButton(Gil.Format(p) + "##preset" + label))
                text = Gil.Format(p);
            ImGui.SameLine();
        }
        ImGui.NewLine();
    }

    public void Set(long gil) => text = Gil.Format(gil);
}
