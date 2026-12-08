# Dealer's Device

A Dalamud plugin for running in-character games of chance in FFXIV, made by **Tua Creations**.

Two games share one table of player tabs:

- **American roulette on `/random 38`** (37 is 0, 38 is 00), with `/roulette`.
- **Blackjack on `/dice 13`** in party chat, with `/blackjack`.

The game's own `/random` and `/dice` decide every result. The plugin never makes its own random numbers (blackjack suits are picked only for looks), and gil only moves through normal trades.

## What it does

**Dealer mode** (`/roulette dealer`)

- Six seats. Seat a player by name or from your target.
- **Trade tracking:** when a trade finishes, the gil you received goes onto that player's seat, ready to place. Gil you hand over is matched to winnings owed, then unplaced gil, then their tab.
- **Clickable board** on the creator's table art (purple for red), matching the house layout: numbers, splits (click a line), corners (click where lines cross), streets and six lines (the bottom edge of the bottom row, or the line between two columns there), dozens, columns, Prime Line and the outside bets. Max bets are enforced, with a one-bet override that's noted in the ledger.
- **Roll capture:** after you close betting, your own `/random 38` is read from chat. Rolls out of anything else are ignored. A missed roll can be typed in by hand, and is marked that way in the history.
- **Payouts:** each seat shows what it gets back. Trade it over and it's recorded, or put it on the player's tab.
- **Tabs** (house credit), **free play** seats, round history, a session summary and a CSV export of the ledger.
- **Test mode:** tick *Test mode* in the dealer window to try everything alone. Six test players are seated, and you can pretend trades in and out and pretend rolls (a real `/random 38` works too). Posts only show in your own chat log, no gil moves, and your real table, tabs and history are left untouched.
- **Post to chat** (party chat mode): the round buttons post the table to /p (or /s, /y) so players without the plugin can follow. Lines are only sent when you press a button.

**Player mode** (`/roulette player`)

- Follows your dealer's posts and `/random`, and shows the board with everyone's chips.
- A bet slip: click the board to plan bets, then send it to the dealer by tell. The dealer places it after your trade.

**The wheel** (`/roulette wheel`): the table's own wheel art. Its pocket ring spins when betting closes, and the ball drops into the rolled number. "Red" pockets and bets show purple to match the art.

## Blackjack

Played in a party, up to 7 players. Each card is the dealer's `/dice 13`: 1 is an Ace (1 or 11), 2 to 10 count as themselves, and 11 to 13 (J, Q, K) count as 10. The deck is endless, so the dealer's plugin picks a suit for looks and posts it, and every player sees the same card.

**Dealer** (Blackjack tab)

- Seat up to 7 players, record trades (shared with roulette's trade tracking: trades go to whichever game's tab is open) and place each bet within the table limits.
- **Roll buttons** send `/p` then `/dice 13` (editable in settings). The card is read from your roll in party chat and goes where it belongs: your face-up card, two cards to each seat, the hand whose turn it is, then your own draws.
- **Moves:** Hit, Stand, Double down (one extra bet, one card, then stand) and Split (same card only, once, each hand played on its own). A player's request from their plugin shows next to the hand with a *Do it* button.
- Naturals pay 2.5x at once. Wins pay 2x, pushes return the bet (or leave it on the table for the next hand). You stand on a hard 17 and choose on a soft 17. A dealer natural beats every hand except a player's natural, doubles and splits included.
- **Undo** the last card or move, **void** a misdealt hand, type in a missed roll, and pay out by trade, tab or *Leave on table*.
- **Macros:** every macro from Tua's Macros is a button. Edit them in the *Blackjack macros* tab, with `/wait`, `<wait.N>` and `{player}`, `{seat}`, `{card}`, `{total}`, `{bet}`, `{payout}`, `{dealer}`.
- **Limits:** minimum, maximum and per-VIP limits in 10k steps, in *Blackjack settings*.
- Test mode covers blackjack too: test players, pretend trades and requests, and roll buttons that pick a card locally.

**Player** (Blackjack tab in player mode)

- Shows the dealer's cards and every seat's hands with the Tua Creations card art.
- **Cards window** (`/blackjack cards`, or the button in the Blackjack tab): a separate, resizable window with a card size slider, for dealer and players alike. Players' move buttons are there too.
- On your turn, **Hit**, **Stand**, **Double down** and **Split** buttons post your request to party chat. The dealer still rolls and carries it out.
- Natural blackjacks sparkle and busts flash and shake.

`/roulette about` shows the credits.

## House rules

| Bet | Multiplier | Max bet | Max return |
| --- | --- | --- | --- |
| Single number (1 to 36, 0, 00) | 36x | 100k | 3.6m |
| Split (2 numbers next to each other, or 0/00) | 18x | 200k | 3.6m |
| Street (3 in a row) | 12x | 300k | 3.6m |
| Corner (4 in a square) | 9x | 400k | 3.6m |
| Six line | 6x | 600k | 3.6m |
| Dozen, Column, Prime Line (2, 3, 5, 7, 11, 13, 17, 19, 23, 29, 31) | 3x | 1m | 3m |
| Red/Black, Odd/Even, 1-18/19-36 | 2x | 1m | 2m |

The multiplier is the total handed back, stake included. On 0 or 00, every outside bet loses. Red is 1, 3, 5, 7, 9, 12, 14, 16, 18, 19, 21, 23, 25, 27, 30, 32, 34 and 36, the standard American layout, so colors alternate around the wheel. Multipliers and max bets can be changed in the dealer's House rules tab.

## Chat formats

The dealer's posts are plain sentences that the player plugin also reads back:

```
[Roulette] Round 4: bets are open! Place your bets and mark ready.
[Roulette] Seat 2 (Aria Tide): 100k on 17, 200k on Split 17/20, 1m on Red
[Roulette] Round 4: bets are closed. No more bets!
[Roulette] Result: 17 Black, Odd, 1-18, 2nd 12
[Roulette] Seat 2 (Aria Tide) wins 3.6m back on 1.3m bet (+2.3m).
[Roulette] Seat 2 (Aria Tide) tab: 4.1m
[Roulette] Round 4 is over. Table cleared.
```

A player's slip arrives by tell as `[Roulette] Bet slip: 100k on 17, 1m on Red`.

Blackjack posts look like this:

```
[Blackjack] Hand 3: bets are open! Trade your bet to the dealer.
[Blackjack] Seat 1 (Aria Tide) bets 100k.
[Blackjack] Hand 3: bets are closed. Dealing!
[Blackjack] Dealer draws 9♥, total 9.
[Blackjack] Seat 1 (Aria Tide) draws 8♣, total 8.
[Blackjack] Seat 1 (Aria Tide) draws 8♦, total 16.
[Blackjack] Seat 1 (Aria Tide), your turn on 16.
[Blackjack] Seat 1 asks: Split
[Blackjack] Seat 1 (Aria Tide) splits into 2 hands of 100k.
[Blackjack] Seat 1 (Aria Tide) hand 1 draws 3♠, total 11.
[Blackjack] Dealer's turn.
[Blackjack] Dealer stands on 17.
[Blackjack] Seat 1 (Aria Tide) pushes, 200k back.
[Blackjack] Hand 3 is over.
```

If the game won't take a suit symbol, the line goes out with a letter instead (`9H`), which the player plugin reads too.

## Building

Requires the .NET 10 SDK and Dalamud (API 15) installed through XIVLauncher.

```
dotnet test tests/DealersDevice.Core.Tests
dotnet build src/DealersDevice -c Release
```

Then add `src/DealersDevice/bin/Release/DealersDevice.dll` under `/xlsettings` → Experimental → Dev Plugin Locations, and enable it in `/xlplugins`.

`DealersDevice.Core` holds the rules, bookkeeping and chat formats with no game dependencies, so it is fully unit tested. `DealersDevice` is the Dalamud plugin: chat and trade hooks, and the ImGui windows.

## Credits

Created by **Tua Creations**.
