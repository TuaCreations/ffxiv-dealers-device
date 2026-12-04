using System.Text;
using Dalamud.Plugin.Services;
using DealersDevice.Core.Blackjack;
using FFXIVClientStructs.FFXIV.Client.System.String;
using FFXIVClientStructs.FFXIV.Client.UI;

namespace DealersDevice.Game;

/// <summary>
/// Sends chat lines the dealer asked for, one at a time with a short gap.
/// Nothing is ever queued without a button press in the plugin.
/// </summary>
internal sealed class ChatSender : IDisposable
{
    private const int MaxBytes = 500;
    /// <summary>A command to send, or (with no command) a pause before the next one.</summary>
    private readonly Queue<(string? Command, double Wait)> queue = new();
    private readonly Configuration config;
    private DateTime nextSend = DateTime.MinValue;

    public ChatSender(Configuration config)
    {
        this.config = config;
        Services.Framework.Update += OnUpdate;
    }

    public int Pending => queue.Count(q => q.Command != null);

    public string ChannelCommand => config.PostChannel switch
    {
        ChatChannel.Say => "/s",
        ChatChannel.Yell => "/y",
        _ => "/p",
    };

    /// <summary>Posts lines to the table's chat channel.</summary>
    public void Post(IEnumerable<string> lines)
    {
        foreach (var line in lines)
            Enqueue($"{ChannelCommand} {line}");
    }

    public void Post(string line) => Post([line]);

    /// <summary>Sends lines as tells to one player ("First Last@World").</summary>
    public void Tell(string player, IEnumerable<string> lines)
    {
        foreach (var line in lines)
            Enqueue($"/tell {player} {line}");
    }

    /// <summary>Runs a macro's lines and waits, in order.</summary>
    public void Run(IEnumerable<MacroStep> steps)
    {
        foreach (var step in steps)
        {
            if (step.Command != null)
                Enqueue(step.Command);
            else if (step.WaitSeconds > 0)
                queue.Enqueue((null, step.WaitSeconds));
        }
    }

    /// <summary>Sends commands exactly as written, one per line (such as "/p" then "/dice 13").</summary>
    public void Commands(string lines)
    {
        foreach (var line in lines.Replace("\r", "").Split('\n'))
            if (line.Trim().Length > 0)
                Enqueue(line.Trim());
    }

    public void Clear() => queue.Clear();

    private void Enqueue(string command)
    {
        command = command.Replace('\n', ' ').Replace('\r', ' ').Trim();
        if (Encoding.UTF8.GetByteCount(command) > MaxBytes)
        {
            Services.Log.Warning($"Chat line too long, not sent: {command}");
            return;
        }
        queue.Enqueue((command, 0));
    }

    private void OnUpdate(IFramework framework)
    {
        if (queue.Count == 0 || DateTime.UtcNow < nextSend || !Services.ClientState.IsLoggedIn)
            return;
        var (command, wait) = queue.Dequeue();
        if (command == null)
        {
            nextSend = DateTime.UtcNow.AddSeconds(wait);
            return;
        }
        SendNow(command);
        nextSend = DateTime.UtcNow.AddSeconds(Math.Max(0.5, config.PostGapSeconds));
    }

    private static unsafe void SendNow(string command)
    {
        var text = Utf8String.FromString(command);
        try
        {
            // Strip anything the chat box wouldn't accept from a keyboard, and refuse the line if that changed it.
            text->SanitizeString((AllowedEntities)0x27F, null);
            if (text->ToString() != command && command.Contains(BjPosts.Tag) && Card.WithSuitLetters(command) is var plain && plain != command)
            {
                // Card suits the game won't take go out as letters ("7H"), which the player plugin also reads.
                text->Dtor(true);
                text = Utf8String.FromString(plain);
                text->SanitizeString((AllowedEntities)0x27F, null);
                command = plain;
            }
            if (text->ToString() != command)
            {
                Services.Log.Warning($"Chat line had characters the game won't take, not sent: {command}");
                Services.Chat.PrintError($"[Dealer's Device] Not sent, the game won't take some characters in: {command}");
                return;
            }
            UIModule.Instance()->ProcessChatBoxEntry(text, IntPtr.Zero, false);
        }
        finally
        {
            text->Dtor(true);
        }
    }

    public void Dispose() => Services.Framework.Update -= OnUpdate;
}
