# What Odyle costs beside the game

Measured for [#128](https://github.com/oldbear24/odyle-windows/issues/128) on 25 December 2026, on a mid-range desktop processor with 16 threads, Windows 11 and .NET 10.0.14, while the game was running.

**The second's own work is negligible and stays as it is.** Every state costs 0.2 to 0.7 % of one core while nothing comes in, and the steps of reading that 1.12.0 follows each second cost 0.01 ms. **The party list was not**: each change of one player built every row again, which grew with the room. From 1.12.1 only the changed row is drawn (`RowList`).

## As it runs

50 real seconds in each state: two rooms with 20 other players, a run open on the card, your characters and the checklist open. *In play* adds a reading from the game each second, a heartbeat of each player every 20 seconds and another reading of one of them every 10 seconds. The card alone (*idle*) has no other players.

| State | One core, 1.10.0 | 1.12.0 | 1.12.1 | Garbage an hour, 1.12.0 | 1.12.1 | Longest stop of the window's thread, 1.12.0 | 1.12.1 |
| --- | --- | --- | --- | --- | --- | --- | --- |
| Tray, nothing coming in | 0.2 % | 0.2 % | 0.2 % | 0.2 GB | 0.2 GB | 2 ms | 3 ms |
| Tray, in play | 5.3 % | 6.3 % | **1.6 %** | 17.5 GB | **4.2 GB** | 68 ms | 36 ms |
| Card, idle, with readings | 0.5 % | 0.5 % | 0.5 % | 1.0 GB | 1.0 GB | 12 ms | 13 ms |
| Card with the party, nothing coming in | 0.3 % | 0.3 % | 0.3 % | 0.7 GB | 0.7 GB | 8 ms | 6 ms |
| Card with the party, in play | 6.1 % | 5.8 % | **1.7 %** | 17.7 GB | **4.6 GB** | 73 ms | 44 ms |
| Compact mode, nothing coming in | 0.7 % | 0.6 % | 0.7 % | 1.4 GB | 1.4 GB | 18 ms | 22 ms |
| Compact mode, in play | 1.6 % | 1.5 % | 1.6 % | 4.4 GB | 4.3 GB | 39 ms | 43 ms |

One core is a sixteenth of this processor. The garbage is short-lived: in play 1.12.1 collected it 8 times a minute, each time stopping for about 5 ms (1.12.0 31 times for 13 ms). In the party's 50 seconds one player had just loaded a map, so that row counted the seconds and every heartbeat built the whole list again; that is what a room that is playing looks like.

## One second and one message

A few hundred seconds one after another, the time on the window's thread with the layout and drawing it causes, in ms:

| 1.12.1 | Median | p99 | Garbage |
| --- | --- | --- | --- |
| A second in the tray | 4.8 | 8.9 | 185 KB |
| A second of the card, idle | 3.4 | 6.7 | 104 KB |
| A second of the card with the party | 5.7 | 9.9 | 319 KB |
| A second in compact mode | 5.7 | 17 | 308 KB |
| The same with a reading (tray, idle, party, compact) | 9.6, 3.8, 8.4, 6.0 | 21, 7, 13, 14 | 690, 230, 770, 590 KB |

| Card with the party, mean (p99) | 20 players, 1.12.0 | 1.12.1 | 40, 1.10.0 | 1.12.1 | 80, 1.10.0 | 1.12.1 |
| --- | --- | --- | --- | --- | --- | --- |
| A player's changed reading | 60 (133) | **6** (20) | 112 (165) | **10** (34) | 216 (265) | **7** (20) |
| A player's heartbeat | 14 (79) | **3.5** (8) | 50 (189) | **8** (11) | 75 (262) | **5** (9) |
| A heartbeat while one player is stale | 29 (84) | **5** (21) | 71 (148) | **11** (63) | 112 (293) | **7** (54) |

At each +15 of the game everyone's reader sends a reading: 80 of them kept the window's thread busy for 2 seconds when they came at once and for 17 when they came one by one, now for half a second at most. 1.10.0 and 1.12.0 measure the same.

By part, a second of the card with the party: the next run 2.3 ms (nearly all of it the layout of its countdown), the clock 1.0, the state beside the value 0.7, your characters 0.2, everything else (the steps of reading, the Discord status, the checklist, the retries) under 0.05 each. In compact mode the strip is the most expensive with 2.5 ms. Neither its rebuilt countdowns nor the grouping of the party is kept from one second to the next: there is nothing a player could notice to save.

What compact mode can leave out, its column and hidden names (1.13.0) cost nothing worth naming: measured one after the other, a second of compact mode took 6.3 ms and 308 KB in 1.12.1, 6.3 ms and 310 KB in 1.13.0, 6.5 ms and 310 KB with the players under each other, and 6.4 ms and 328 KB with names hidden. The tool makes every room anew each second, so there every name is masked again each time; the app masks a room only when something in it changed (`NameMask`).

## What this leaves out

- **What the graphics card and WPF's render thread do.** The card is laid out and drawn in a message-only window, which Windows never shows, so nothing is composed or presented. The whole card painted by the processor instead takes 13 ms (compact mode too, the idle card 2 ms); on screen only what changed is painted, by the graphics card. The acrylic background and the fading in the game are not measured.
- **The capture and the decoder**, which work on their own threads and by the game's traffic; sending a reading; writing the Discord status to Discord.
- **.NET compiling its hot code** in the first minutes after a start, 1 to 12 % of one core during these runs, on a thread of its own.

As a check from outside, the released 1.10.0 used 0.5 to 1.4 % of one core beside the game, capture and decoder included, 0.2 % of it on the window's thread in a quiet moment.

## Running it again

Nothing opens, sounds, is captured or sent; times depend on the PC, so no check fails on them.

```powershell
dotnet build tests/Odyle.Reader.Checks -c Release
# tray, idle, party or compact, or growth for rooms of 40 and 80 players; "compact+names" hides the names, "compact+column" is the column
./tests/Odyle.Reader.Checks/bin/Release/net10.0-windows/Odyle.Reader.Checks.exe --measure-tick party
# 50 real seconds; "-quiet" leaves the readings and messages out
./tests/Odyle.Reader.Checks/bin/Release/net10.0-windows/Odyle.Reader.Checks.exe --measure-seconds party
```

The tool is `tests/Odyle.Reader.Checks/TickMeasure.cs`. For an older version, copy it into a checkout of that version, add its two options to `Program.cs` and take out what that version does not have (before 1.12.0: `Reader` and `Moments`).
