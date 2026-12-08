using Dalamud.Game.Command;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using DealersDevice.Game;
using DealersDevice.Windows;

namespace DealersDevice;

/// <summary>
/// Dealer's Device, made by Tua Creations.
/// Dealer and player companion for in-character games of chance. The game's /random decides every result.
/// </summary>
public sealed class Plugin : IDalamudPlugin
{
    private const string Command = "/roulette";
    private const string BlackjackCommand = "/blackjack";

    internal Configuration Config { get; }
    internal ChatSender Sender { get; }
    internal TradeWatcher Trades { get; }
    internal ChatListener Listener { get; }
    internal Dealer Dealer { get; }
    internal Player Player { get; }

    internal WindowSystem Windows { get; } = new("DealersDevice");
    internal DealerWindow DealerWindow { get; }
    internal PlayerWindow PlayerWindow { get; }
    internal WheelWindow WheelWindow { get; }
    internal HandsWindow HandsWindow { get; }
    internal AboutWindow AboutWindow { get; }

    public Plugin(IDalamudPluginInterface pluginInterface)
    {
        pluginInterface.Create<Services>();
        Config = Services.PluginInterface.GetPluginConfig() as Configuration ?? new Configuration();

        Sender = new ChatSender(Config);
        Trades = new TradeWatcher();
        Listener = new ChatListener();

        WheelWindow = new WheelWindow(this);
        AboutWindow = new AboutWindow();
        Dealer = new Dealer(this);
        Player = new Player(this);
        DealerWindow = new DealerWindow(this);
        PlayerWindow = new PlayerWindow(this);
        Windows.AddWindow(DealerWindow);
        Windows.AddWindow(PlayerWindow);
        Windows.AddWindow(WheelWindow);
        HandsWindow = new HandsWindow(this);
        Windows.AddWindow(HandsWindow);
        Windows.AddWindow(AboutWindow);

        Trades.TradeFinished += Dealer.OnTrade;
        Listener.Rolled += Dealer.OnRoll;
        Listener.Rolled += Player.OnRoll;
        Listener.SlipReceived += Dealer.OnSlip;
        Listener.TablePosted += Player.OnPost;
        Listener.BlackjackPosted += Dealer.Blackjack.OnPost;
        Listener.BlackjackPosted += Player.OnBlackjackPost;

        Services.Commands.AddHandler(Command, new CommandInfo(OnCommand)
        {
            HelpMessage = "Open the roulette table. Add \"dealer\", \"player\", \"wheel\" or \"about\".",
        });
        Services.Commands.AddHandler(BlackjackCommand, new CommandInfo(OnBlackjackCommand)
        {
            HelpMessage = "Open the blackjack table. Add \"cards\" for the big cards window.",
        });
        Services.PluginInterface.UiBuilder.Draw += Windows.Draw;
        Services.PluginInterface.UiBuilder.OpenMainUi += OpenMain;
        Services.PluginInterface.UiBuilder.OpenConfigUi += OpenMain;
    }

    internal void OpenMain()
    {
        if (Config.Mode == PluginMode.Dealer)
            DealerWindow.IsOpen = true;
        else
            PlayerWindow.IsOpen = true;
    }

    internal void SwitchMode(PluginMode mode)
    {
        Config.Mode = mode;
        Config.Save();
        DealerWindow.IsOpen = mode == PluginMode.Dealer;
        PlayerWindow.IsOpen = mode == PluginMode.Player;
    }

    private void OnBlackjackCommand(string command, string args)
    {
        if (args.Trim().Equals("cards", StringComparison.OrdinalIgnoreCase) || args.Trim().Equals("hands", StringComparison.OrdinalIgnoreCase))
        {
            HandsWindow.Toggle();
            return;
        }
        if (Config.Mode == PluginMode.Dealer)
            Config.DealerGame = GameKind.Blackjack;
        else
            Config.PlayerGame = GameKind.Blackjack;
        Config.Save();
        OpenMain();
        DealerWindow.Focus(GameKind.Blackjack);
        PlayerWindow.Focus(GameKind.Blackjack);
    }

    private void OnCommand(string command, string args)
    {
        switch (args.Trim().ToLowerInvariant())
        {
            case "dealer":
                SwitchMode(PluginMode.Dealer);
                break;
            case "player":
                SwitchMode(PluginMode.Player);
                break;
            case "wheel":
                WheelWindow.Toggle();
                break;
            case "about":
                AboutWindow.Toggle();
                break;
            default:
                if (Config.Mode == PluginMode.Dealer)
                    Config.DealerGame = GameKind.Roulette;
                else
                    Config.PlayerGame = GameKind.Roulette;
                OpenMain();
                DealerWindow.Focus(GameKind.Roulette);
                PlayerWindow.Focus(GameKind.Roulette);
                break;
        }
    }

    public void Dispose()
    {
        Services.Commands.RemoveHandler(Command);
        Services.Commands.RemoveHandler(BlackjackCommand);
        Services.PluginInterface.UiBuilder.Draw -= Windows.Draw;
        Services.PluginInterface.UiBuilder.OpenMainUi -= OpenMain;
        Services.PluginInterface.UiBuilder.OpenConfigUi -= OpenMain;
        Windows.RemoveAllWindows();
        Listener.Dispose();
        Trades.Dispose();
        Sender.Dispose();
        Dealer.Save();
        Config.Save();
    }
}
