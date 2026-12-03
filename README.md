# Dealer's Device

A Dalamud plugin for running in-character games of chance in FFXIV, made by **Tua Creations**.

The first game is **American roulette on `/random 38`** (37 is 0, 38 is 00). The game's own `/random` decides every result. The plugin never makes its own random numbers, and gil only moves through normal trades.

## What it does

**Dealer mode** (`/roulette dealer`)

- Six seats. Seat a player by name or from your target.
- **Trade tracking:** when a trade finishes, the gil you received goes onto that player's seat, ready to place. Gil you hand over is matched to winnings owed, then unplaced gil, then their tab.
- **Clickable board** matching the house layout: numbers, splits (click a line), corners (click where lines cross), streets and six lines (the strip under the numbers), dozens, columns, Prime Line and the outside bets. Max bets are enforced, with a one-bet override that's noted in the ledger.
- **Roll capture:** after you close betting, your own `/random 38` is read from chat. Rolls out of anything else are ignored. A missed roll can be typed in by hand, and is marked that way in the history.
- **Payouts:** each seat shows what it gets back. Trade it over and it's recorded, or put it on the player's tab.
- **Tabs** (house credit), **free play** seats, round history, a session summary and a CSV export of the ledger.
- **Test mode:** tick *Test mode* in the dealer window to try everything alone. Six test players are seated, and you can pretend trades in and out and pretend rolls (a real `/random 38` works too). Posts only show in your own chat log, no gil moves, and your real table, tabs and history are left untouched.
- **Post to chat** (party chat mode): the round buttons post the table to /p (or /s, /y) so players without the plugin can follow. Lines are only sent when you press a button.

**Player mode** (`/roulette player`)

- Follows your dealer's posts and `/random`, and shows the board with everyone's chips.
- A bet slip: click the board to plan bets, then send it to the dealer by tell. The dealer places it after your trade.

**The wheel** (`/roulette wheel`): an American wheel that spins when betting closes and lands on the rolled number.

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
