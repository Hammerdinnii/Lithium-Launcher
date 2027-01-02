# Leaderboards v2 briefing

What changed in both repositories on 2 January 2027, and how to merge and try it. Nothing here is released, deployed or merged yet.

| | Server, `Hammerdinnii/LithiumRR` (private) | Launcher and add-on, this repository |
| --- | --- | --- |
| Branch | `feat/leaderboards-v2` | `feat/speedrun-leaderboards-client` |
| Base | `7252812deef96e04bcb584c8b89760e226764d10` | `32aba70e76dbd7bf0bf46947f97ef57e18c28fd9` |
| Tests | 1,034 passed. With every server on PostgreSQL: 1,028 passed, 1 skipped, and the same 5 fail as on `main` | 1,695 passed, 0 warnings |

## What is new

**On the server**

- Every wall board keeps its all-time scores. Next to them there are boards for today, this week and the season `2027-S1`. They are separate records, so they never overwrite an all-time score.
- Speedrun boards for Golden Trophy, Rise of Jumbotron, Crimson Cauldron, Isle of Lost Skulls, Crescendo, and Stunt Runner, each split into solo, duo, trio and squad.
- Impossible values are refused. Unusual ones wait in a quarantine queue. Nobody is banned by it. An admin approves or rejects them under **Quarantine** in `/admin`. The limits are only written down in the private repository.
- `/leaderboards` has the tabs **RRO Walls** and **Speedruns**, period and squad filters, and a player search. The front page shows the world records, and a player's page shows their best places and times.
- Database version 13 adds three tables and changes none of the old ones. Deleting an account also empties them.

**In the add-on**

- The timer leaves out the black screen at the start and the fade-out at the end.
- F11 saves the best time on the PC as before, and sends the run to the server 8 seconds later.
- **Settings > Misc > My Speedrun Ranks** in the watch shows your own places.
- Admins see the number of quarantined scores in their panel. Moderators and players do not.

[`docs/speedrun-api.md`](docs/speedrun-api.md) has the requests. [`DECISIONS.md`](DECISIONS.md), sections 59 to 61, has the reasons.

## Wall channels

| Activity | Channels |
| --- | --- |
| Stunt Runner | 1 to 6: time of each course. 7: total run time |
| The five quests | 1: wins. 2: enemy kills |
| Paintball | 1: wins. 2: hits. 3: CTF wins. 4: Team Battle wins |
| Laser Tag | 1: wins. 2: player tags. 3: bot tags |
| Rec Royale | 1: wins. 2: player tags |
| Dodgeball | 1: wins. 2: hits |
| Soccer | 1: wins. 2: goals |
| Paddleball | 1: wins. 2: points |
| Disc Golf | 1: holes under par |
| Bowling, Rec Rally, Showdown, Charades | None known, so they have no wall board. The list names them without guessing a channel |

For Stunt Runner the lowest value is best, shown as `00:48.25`. Everywhere else the highest is best, shown as `1,234`.

Boards in players' own rooms work as before. A projector and its settings are saved in both databases.

## Timer

| | Before | Expected now | Measured in the game |
| --- | --- | --- | --- |
| Black screen at the start | About 4.5 seconds too long | At most 0.1 seconds too long | Not yet |
| Fade-out at the end | About 2 seconds too long | At most 0.2 seconds too long | Not yet |

If the game does not give the signs for this, the timer counts from scene to scene as before. Two things stay as they were: the add-on cannot see by itself that a quest was won, so F11 ends a run, and a timer started by hand is saved on the PC but not ranked.

## Not done

- **No new `LithiumGameplay.dll`.** It can only be built on a PC with the installed game. That also leaves open its SHA-256, the test in the game, and the measured timer values. The code of the add-on was compiled against stand-ins for the game's types. That finds typing mistakes, not wrong behavior.
- The requests were tried with the real client code against the real server code, over HTTPS on one computer. Not through the game.

## Build the add-on

Close Rec Room first. In PowerShell, in the folder of this repository:

```powershell
git fetch origin feat/speedrun-leaderboards-client
git switch feat/speedrun-leaderboards-client
dotnet test -c Release
dotnet build src/LithiumGameplay -c Release
(Get-FileHash src/LithiumGameplay/bin/Release/net6.0/LithiumGameplay.dll -Algorithm SHA256).Hash.ToLower()
```

The add-on still calls itself 1.4.0. Raise `ClientVersion` in `src/LithiumGameplay.Core/ServerHttp.cs` and `Version` in `src/LithiumGameplay/LithiumGameplay.csproj` before it is released.

## Merge

The server comes first. The old add-on does not notice the new server, and the new add-on copes with the old server.

1. Make a backup of the database.
2. Merge `feat/leaderboards-v2` into `main` in the private repository and let it deploy. The new tables are made at the first start. No variable is needed. `LEADERBOARD_SEASON` is only there to name another season.
3. Check `/health`, `/leaderboards`, and **Quarantine** in `/admin`.
4. Merge `feat/speedrun-leaderboards-client` into `main` here. This alone changes nothing for players.
5. Raise the version, build the add-on, and release it as described in the README. Then put its new SHA-256 into `LAUNCHER_PLUGINS` on the server.

To go back, deploy the server version from before. It refuses to start with a newer database, so restore the backup from step 1 with it. For the add-on, put the old entry back into `LAUNCHER_PLUGINS`.

## Try it in the game

This starts the game once with the new add-on and puts the old one back when you close it. The launcher would put the old one back at once.

```powershell
$game = Join-Path $env:LOCALAPPDATA 'LithiumRR\Game'
$addOn = Join-Path $game 'BepInEx\plugins\lithium-gameplay.dll'
$old = Join-Path $env:TEMP 'lithium-gameplay.before.dll'
Copy-Item $addOn $old
Copy-Item src/LithiumGameplay/bin/Release/net6.0/LithiumGameplay.dll $addOn -Force
$env:SteamAppId = $env:SteamGameId = '471710'
$program = Get-ChildItem $game -Filter *.exe | Where-Object { Test-Path (Join-Path $game ($_.BaseName + '_Data')) } | Select-Object -First 1
Start-Process $program.FullName -ArgumentList '+mode:screen' -WorkingDirectory $game -Wait
Copy-Item $old $addOn -Force
```

1. Sign in and press F8. Enter Golden Trophy alone. The clock must jump to zero when the picture appears. The log `BepInEx/LogOutput.log` says `Speedrun start: … s of black screen not counted.`
2. Leave the quest without pressing F9 or F11. The log line of the next scene says how much fade-out was not counted. If it says nothing, the sign for it did not come. Write both numbers into the table in `DECISIONS.md`, section 59.
3. Play a quest to the end and press F11 at the finish. After 8 seconds the overlay must show a place, or that the time is waiting for a check.
4. Press F11 twice within 8 seconds on another run. Nothing may arrive on the server.
5. Open **Settings > Misc** in the watch. Above the staff panels there is **My Speedrun Ranks**. Open it, try Solo to Squad, and press Refresh.
6. Do one run with a second player. It must count as duo.
7. As an admin, open the admin panel and compare **Quarantined Scores** with the website. As a moderator and as a player, check that it is not there.
