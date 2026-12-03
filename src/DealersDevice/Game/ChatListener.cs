using Dalamud.Game.Chat;
using Dalamud.Game.Text.SeStringHandling;
using Dalamud.Game.Text.SeStringHandling.Payloads;
using DealersDevice.Core.Chat;

namespace DealersDevice.Game;

/// <summary>Reads the chat log for /random rolls, the dealer's table posts and players' bet slips.</summary>
internal sealed class ChatListener : IDisposable
{
    /// <summary>A /random roll. The name is null when you rolled.</summary>
    public event Action<string?, Roll>? Rolled;

    /// <summary>A "[Roulette]" table post, with the sender's name.</summary>
    public event Action<string, TablePost>? TablePosted;

    /// <summary>A bet slip sent by tell, with the sender's name.</summary>
    public event Action<string, List<(string SpotId, long Amount)>>? SlipReceived;

    public ChatListener() => Services.Chat.ChatMessage += OnChat;

    private void OnChat(IHandleableChatMessage message)
    {
        try
        {
            var text = message.Message.TextValue;
            if (text.Contains("Random!", StringComparison.Ordinal))
            {
                if (RollParser.TryParse(text, out var roll))
                {
                    // Cross-world names carry a world tag in the text; the player payload has the clean name.
                    var name = roll.IsSelf ? null : PlayerName(message.Message) ?? roll.Roller;
                    Rolled?.Invoke(name, roll);
                }
                return;
            }

            if (!text.Contains(TablePosts.Tag, StringComparison.Ordinal))
                return;
            var sender = PlayerName(message.Sender) ?? Clean(message.Sender.TextValue);
            if (BetSlip.TryParse(text, out var slip))
                SlipReceived?.Invoke(sender, slip);
            else if (PostParser.TryParse(text, out var post))
                TablePosted?.Invoke(sender, post);
        }
        catch (Exception e)
        {
            Services.Log.Error(e, "Couldn't read a chat message.");
        }
    }

    private static string? PlayerName(SeString s) =>
        s.Payloads.OfType<PlayerPayload>().FirstOrDefault() is { } p
            ? $"{p.PlayerName}@{p.World.Value.Name}"
            : null;

    /// <summary>Drops party numbers and icons the game puts in front of names.</summary>
    private static string Clean(string name) =>
        new string(name.Where(c => char.IsLetter(c) || c is ' ' or '\'' or '-').ToArray()).Trim();

    public void Dispose() => Services.Chat.ChatMessage -= OnChat;
}
