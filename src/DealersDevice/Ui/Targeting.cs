using Dalamud.Game.ClientState.Objects.SubKinds;

namespace DealersDevice.Ui;

internal static class Targeting
{
    /// <summary>Your current target as "First Last@World", if it's a player.</summary>
    public static string? TargetName() =>
        Services.Targets.Target is IPlayerCharacter pc
            ? $"{pc.Name.TextValue}@{pc.HomeWorld.Value.Name}"
            : null;
}
