# Lithium Launcher

The Windows launcher for LithiumRR (Avalonia, .NET 10) and `LithiumGameplay`, a BepInEx add-on for Rec Room build `20230414`.
Read `README.md` for the folders, `PROGRESS.md` for open items, and `DECISIONS.md` for why things are the way they are.

## Commands

- `dotnet test -c Release` builds the launcher and runs every test. It must pass without warnings before a push
- `dotnet build src/LithiumGameplay -c Release` builds the add-on. It needs an installed game, and the solution build leaves it out
- `SteamSessionTests`, `InstallPipelineTests`, `AppFlowTests`, `AppTests`, `AppLiveTests` and `AppUpdateTests` share one real token file, so never
  run them in two processes at once

## Rules

- **Nothing from Rec Room's game files**, no secrets and no personal paths in Git.
- **No Harmony patches.** The add-on only reads the game and adds its own controls.
- **Logic goes into `src/LithiumGameplay.Core`**, which has no Unity in it and is tested. `src/LithiumGameplay` only draws and clicks.
- **Nothing may search the whole scene in every frame.**

## Feature Visibility & Security Policy

Decide who may use a new feature before writing it. `Hammerdinnii/LithiumRR` has the same policy for the server.

- **`FeatureAudience.Public`:** purely local, cosmetic or read-only player features, such as Dark Mode, custom themes, the
  speedrun timer and the player's own speedrun ranks.
- **`FeatureAudience.Mod`:** player and room safety tools only. Never the economy, item grants or server settings.
- **`FeatureAudience.Admin`:** dev tools that change the server, economy and item testing, permanent bans, emergency server
  switches, debug overlays, and everything that is unfinished.
- **Without an explicit audience, a new feature is `FeatureAudience.Admin`.**
- **Hiding a control is never security.** The server must check the role on every single action. The add-on only hides what would
  be refused anyway.
- **When in doubt, the user is a player.** No answer, an error, a wrong format or a logout means: no staff controls, no staff
  hotkeys, no log lines.

Every section in **Watch > Settings > Misc** and every overlay tool is registered in
`src/LithiumGameplay.Core/LithiumFeatureRegistry.cs`. `docs/staff-api.md` and
`docs/speedrun-api.md` describe the requests and the answers.
