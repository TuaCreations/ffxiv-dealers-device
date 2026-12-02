using System.Text;
using Dalamud.Plugin.Services;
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
    private readonly Queue<string> queue = new();
    private readonly Configuration config;
    private DateTime nextSend = DateTime.MinValue;

    public ChatSender(Configuration config)
    {
        this.config = config;
        Services.Framework.Update += OnUpdate;
    }

    public int Pending => queue.Count;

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

    public void Clear() => queue.Clear();

    private void Enqueue(string command)
    {
        command = command.Replace('\n', ' ').Replace('\r', ' ').Trim();
        if (Encoding.UTF8.GetByteCount(command) > MaxBytes)
        {
            Services.Log.Warning($"Chat line too long, not sent: {command}");
            return;
        }
        queue.Enqueue(command);
    }

    private void OnUpdate(IFramework framework)
    {
        if (queue.Count == 0 || DateTime.UtcNow < nextSend || !Services.ClientState.IsLoggedIn)
            return;
        SendNow(queue.Dequeue());
        nextSend = DateTime.UtcNow.AddSeconds(Math.Max(0.5, config.PostGapSeconds));
    }

    private static unsafe void SendNow(string command)
    {
        var text = Utf8String.FromString(command);
        try
        {
            // Strip anything the chat box wouldn't accept from a keyboard, and refuse the line if that changed it.
            text->SanitizeString((AllowedEntities)0x27F, null);
            if (text->ToString() != command)
            {
                Services.Log.Warning($"Chat line had characters the game won't take, not sent: {command}");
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
