# Decisions

Choices made where the brief left room. Newest entries are at the bottom.

## 1. Repository name

The work lives in `Hammerdinnii/Lithium-Launcher`. The brief said `LithiumRR-Launcher`, but no repository with that name exists on the account. Attestation commands must match the real name, so every link and command uses `Hammerdinnii/Lithium-Launcher`. If the repository is renamed, update `RepositorySlug` in `src/LithiumLauncher.Core/BuildInfo.cs` and the README.

## 2. Default server address

The real LithiumRR address was not provided. The launcher does not guess one, because someone else could register it. Release builds take the address from repository secrets, as section 19 explains. Without them, players enter it in Settings, under Advanced, and the Play page says clearly that it is missing.

A player's settings file stores only values they changed. If the official address moves, a new release reaches everyone who never overrode it.

## 3. Server address rules

The pinned redirector replaces only the host name of `ns.rec.net` requests. It ignores the scheme, port, and path. The launcher therefore accepts only `https://host` on port 443 and explains why anything else is rejected, instead of accepting an address the game would silently ignore.

## 4. Redirector plugin

The launcher uses `RecNetPlugin.dll` from `recflare/patch`, tag `20230414.2`. It is MIT licensed, targets this exact Steam manifest, and documents that it works with any compatible server.

The plugin turns off EasyAntiCheat, TLS certificate checks, and image signature checks inside the game. The README and the Verify Trust page say so. The launcher also forces the plugin's `Debug` option off before every launch, because that option writes passwords and tokens to the game log.

## 5. Steam sign-in and DepotDownloader

DepotDownloader 3.4.0 saves the account name and a Steam refresh token to `account.config` in .NET isolated storage after every sign-in, even without `-remember-password`. Blocking that write makes its sign-in fail. The official, unmodified tool therefore cannot meet a strict "never touches the disk" rule by itself.

The launcher does this instead:

- The password and Steam Guard codes go over standard input. They are never on the command line or in any launcher file or log.
- The tool runs from a new folder each time, so its storage never mixes with a player's own copy of DepotDownloader.
- A watcher overwrites and deletes `account.config` within a fraction of a second, and again when the tool stops.
- On Windows the tool is tied to the launcher and stops if the launcher stops.
- If the PC loses power mid-download, the next launcher start erases the leftover file.

What remains: for a moment, the account name and token exist on disk. Removing that completely would need a patched DepotDownloader built in public CI, with its source published under GPL-2.0.

## 6. Status API

The launcher reads the `/status.json` report that the LithiumRR server already publishes. `/status` is a web page for people. `docs/status-api.md` lists the fields it uses. Only `status` is required. A bad optional value shows as unknown, never as zero. A web page that returns HTTP 200 is not treated as an online server.

## 7. Detecting and checking the game

DepotDownloader records which Steam manifest finished downloading. The launcher reads that record to recognise build `20230414`. File sizes are not used, because the tool creates full-size files before it fills them.

"Verify & Repair" compares each game file with the SHA-1 in Steam's own file list, offline. Steam sign-in is needed only when files are missing or damaged. This finds corruption. It does not prove that nobody edited both a file and the local list.

## 8. Checking installed components

Expected hashes are embedded in the launcher. For archives, every installed file is compared with the pinned archive, which is itself checked first. If the pinned archive is not available, the result is "cannot verify", never "verified". Play is refused when a component was modified. Extra plugins are listed but do not block Play.

## 9. BepInEx's own download

On first launch BepInEx normally downloads Unity reference libraries from `unity.bepinex.dev` without checking a hash. The launcher installs those libraries itself from a pinned entry and turns BepInEx's download off. If the game's Unity version has no pin, setup stops and names the version.

## 10. Launch flags

Screen and VR modes use `+mode:screen` and `+mode:vr`, which players documented on the Steam forums. They are data in `manifests/components.json`, so they can change without code. The game's `.exe` is found by Unity's naming rule (`Name.exe` next to `Name_Data`) because no public source confirms its name for this build.

## 11. Avalonia 11.3

The launcher uses Avalonia 11.3.24. Avalonia 12 needs a newer compiler than the .NET 8 SDK has, which the project used at first. It would build with .NET 10, but a new major version of the window toolkit is not worth the risk right before launch. Avalonia's build-time telemetry is replaced with an empty target in `Directory.Build.targets`.

## 12. A plain single-file build

The release is self-contained, uncompressed, and untrimmed, which makes it about 101 MB. Compression and trimming would shrink it, but packed executables are more likely to be flagged by antivirus tools, and trimming can break the UI in ways tests do not catch. The `.exe` is not code signed, so Windows SmartScreen may warn on first run. The README explains how to check the file instead.

## 13. Look and feel

Near-black neutral surfaces, one crimson accent taken from the colour of a lithium flame, amber only for problems, green only for verified. The "Li" tile is original artwork. No Rec Room logos or images are used.

## 14. Release workflow

- The Windows job builds and tests with read-only access. A separate job holds the write permissions, checks the checksum, attests, and publishes. Code that runs during a build can therefore never publish a release.
- `actions/attest@v4` creates the build provenance. It replaced `actions/attest-build-provenance`.
- On a public repository, the workflow runs the same `gh attestation verify` command that players run, before it publishes anything.
- Published files are never overwritten. A repeated version stops with an error.
- On a private repository, the attestation is skipped and the release is marked as a private pre-release. Section 18 explains this.

## 15. Windows checks in CI

CI runs the tests on Linux and Windows, because the code that ties DepotDownloader to the launcher exists only on Windows. The Windows job also publishes the single `.exe`, starts it, and waits for its window. The release does the same with the file it ships.

## 16. BepInEx build 785

The redirector was compiled against Il2CppInterop 1.5.3. The last BepInEx release on GitHub, `6.0.0-pre.2`, has 1.4.6 and is too old. The launcher pins `6.0.0-be.785` from the official build server, builds.bepinex.dev. It was the newest build when the plugin was released on 5 August 2026, and it contains exactly version 1.5.3. Build 794 moved to 1.6 and was not chosen.

The build server does not publish checksums. The pinned hash is the file as downloaded twice on 28 December 2026, and the commit stamped inside it, `6abdba4`, is in the public BepInEx repository.

## 17. Unity library pins

No public source confirms which Unity version build `20230414` uses. The launcher reads it from the player's own game files. `manifests/components.json` pins all 116 matching archives for Unity 2019.4.0 to 2019.4.40, 2020.3.0 to 2020.3.48, and 2021.3.0 to 2021.3.25. Any other version stops setup and names the version, so that its pin can be added.

## 18. Private testing

The repository is private until launch. The release workflow marks a build as public only when the repository is public at build time. Every other build, including local ones, calls itself a private test build on the Verify Trust page and shows no GitHub links or commands.

The launcher does not ask GitHub whether the repository is public. A build made in private never gets an attestation, so it must keep saying so even after the repository opens.

## 19. Server defaults stay out of Git

The server address and Photon App IDs come from repository secrets, or from `manifests/server-defaults.local.json`, which Git ignores. The committed `manifests/server-defaults.json` stays empty. Secrets are used instead of variables because GitHub hides them in build logs, and those logs become public with the repository. The trade-off is that a release's default server address is not visible in the public source. Players can see it in Settings.

## 20. Photon App IDs come from the server

Players should not have to know what Photon is. The launcher reads `/launcher/config.json`, described in `docs/launcher-config.md`, and saves the last valid answer. A player's own value wins, then the server's answer, then the built-in values. A server that says it is not ready also beats the built-in values, because it knows best whether its multiplayer works.

The launcher accepts an answer without a Chat App ID, because the game opens rooms without one. When a server is ready is for the server to decide.

The player's settings file holds only what the player typed. The server's values are never copied into it, so they can change at any time.

## 21. One button for players

The Play page has one main button. It installs everything, then becomes Play. Installing does not wait for the server: everything except the connection settings is installed first, and the launcher writes those settings by itself when the server is ready.

The five technical steps are on Repair & Details. The server address and Photon App IDs are under Advanced (Custom Server), which is closed by default and empty unless the player overrides something.

## 22. Checks before the download

Steam's store page lists 6 GB for Rec Room. The launcher asks for 10 GB free, which leaves room for the added files and for temporary files, plus 0.5 GB for its own tools. The number is `requiredFreeGigabytes` in `manifests/components.json`. When Steam's own file list is already on disk, the launcher uses the exact size from it instead. Files from an earlier, interrupted download count towards the total.

If Windows does not say how much space is free, the launcher does not block the install.

The Steam tool unpacks to about 79 MB. Right after it stops, Windows or an antivirus often still holds its files, so one attempt to delete them failed on a real PC. The launcher now tries for two seconds, and again at the next start.

## 23. Explaining Steam problems

The messages come from reading the source of DepotDownloader 3.4.0, the pinned version. Every known failure has one sentence for the cause and one for what to do. The most specific reason wins, so "wrong password" is never replaced by the general "sign-in failed" line that follows it.

File names in the tool's progress lines are never read as errors. A tool that stops before it even asks for the password is explained by its exit code. Cancelling is the player's own choice, so it is shown as a plain sentence and not as a problem.

Lost connections count only when the tool gives up, because it often recovers by itself. The original lines stay available under "Show technical details", after the same removal of private details as the log.

## 24. Files removed by antivirus tools

After an install, the launcher writes `.lithium-launcher.json` into the game folder. It lists the libraries that were put there. When one is gone later, the launcher says so and offers **Repair Missing Files**.

**Repair & Details** checks the files again every time it is opened.

The same file remembers how many game files the last finished check found missing or damaged. Only another finished check changes that. A cancelled repair, a failed sign-in, or a restart of the launcher can therefore not make a damaged game look verified.

The launcher cannot know who removed a file, so it says "antivirus tools sometimes remove files like this one" and nothing stronger. It does not suggest turning antivirus off or excluding the whole folder.

## 25. Noticing crashes

The Play page shows a recovery banner in two cases: the game closed with an error code in the first 20 seconds, or its log contains a line that means LithiumRR cannot work. The log lines were taken from the pinned BepInEx build itself, so ordinary warnings from the game or from other plugins do not trigger it.

A connection error in the log is only reported when the launcher also cannot reach the server. The game retries by itself, so one failed request means little.

The game writes its own connection and VR errors only to Unity's `Player.log`, in the `AppData\LocalLow` folder. A real start without a headset showed this. The launcher reads that file while the game runs, only for these two kinds of lines. The file is full of player names and room details, so it is never copied, and it is not part of support bundles.

A `Player.log` from an earlier session is ignored by its time. File times are rounded down by a few milliseconds, so the launcher allows a difference of 100 milliseconds. Without that, a new log could look older than the start and would never be read.

The old `LogOutput.log` is renamed to `LogOutput.previous.log` before each start. Without that, an error from yesterday could be blamed for a problem today.

An error code after more than 20 seconds is not reported on its own, because Rec Room can also end with one when a player closes it. The code is still in the launcher log.

The causes are ordered from most to least certain: missing files, then the log, then a missing Windows component, then VR software, then the server. When none fits, the banner says so and shows the code.

## 26. What support bundles remove

- Photon App IDs from every source: the player's own values, the server's answer, its saved copy, and the built-in values.
- The server address, because it is not public during private testing. The saved server answer and the settings file are never part of the bundle.
- Names and folders also in the forms used inside web addresses and JSON, such as `Marta%20Quill`.
- Secrets inside web-encoded text and nested JSON, encoded once or twice. A value ends only at the same kind of quote that opened it. When the end is unclear, too much is removed, not too little.
- Everything that the redirector's `[DUID-PROBE]` lines show. They print the game's saved settings, such as the last room, recent players, and a sign-in lock token. Only the names of the settings stay.
- Names in rooms like `@Name's Dorm`.
- The Steam account name and profile name. They come from the two registry values where the Steam app keeps the last used names. They are read only while exporting and are never saved. The launcher does not open Steam's account files.

A Windows account called "User" used to make the check withhold every line that contained that word. The replacement text itself is now skipped, so those lines survive.

After the removal, the whole bundle is checked again. If a second pass would still change anything, no file is written.

## 27. Looking for VR software

When VR is selected, the launcher looks for an active OpenXR runtime, SteamVR, and the Meta Quest Link app. It reads the registry and checks that the program file really exists, because uninstallers leave entries behind. If something is missing, it shows a hint with a **Switch to Screen** button. **Play** stays available, because other VR software may exist that the launcher does not know.

This build of Rec Room starts VR only through SteamVR. The game folder contains no other VR plugin, and the log of a real start shows that it tries nothing else. That is why the Meta Quest Link app alone is not enough, and the hint says so. A replacement for SteamVR counts when it is registered in the same place.

The check runs again every 30 seconds while VR is selected, so the hint goes away by itself.

## 28. Announcements and versions from the server

The fields are described in `docs/launcher-config.md`. Text from the server is shown as plain text without links, and hidden control characters are removed. The launcher remembers dismissed messages as checksums in `dismissed-notices.json`, not as text.

An old launcher is told so but not locked out. A typing mistake in `minLauncherVersion` would otherwise lock out every player at once.

The launcher never downloads or installs an update by itself. Players should be able to check a new file first, as the README explains.

## 29. Deleting the game folder

A clean reinstall deletes a folder only when all of this is true:

- The normal folder rules allow it: no whole drive, no Windows folder, no Steam library.
- It is not a link to another folder.
- It does not contain the player's personal folders, the launcher's own data, or the launcher itself.
- It is the launcher's default folder, or `.lithium-launcher.json` in it says that the launcher created it at exactly this path. A receipt copied into another folder does not count.
- In a folder the player chose, everything at the top level comes from Steam's file list, BepInEx, or the launcher. A player can pick an empty `D:\Games` and add other games later, so the receipt alone is not enough. If Steam's file list cannot be read, nothing is deleted.

A game folder that existed before is therefore never deleted, even when the launcher installed files into it.

The folder is renamed first and then deleted. If the game or another program still has a file open, the rename fails and nothing is lost. Links inside the folder are removed without following them. Antivirus tools can hold a new file open for a moment. Deleting the game folder and the temporary Steam tool folder is therefore tried 8 times over two seconds before the launcher gives up.

## 30. .NET 10

Microsoft stopped fixing .NET 8 on 10 November 2026. The launcher carries its own copy of .NET, so players would have received a version without security fixes. .NET 10 has long-term support until November 2028.

The change is one line in `Directory.Build.props`, one in `global.json`, and one in each workflow. All tests passed on both versions, and both published files opened their window under Wine. The .NET 10 file was then tested on a real Windows 11 PC, where it opened in two seconds. The `.exe` grew from 95 to 101 MB. Players do not need to install anything. Building it needs the .NET 10 SDK.

To go back, revert the commit "Move to .NET 10".

## 31. Two-factor sign-in

Steam checks the password first and Steam Guard after it. A code cannot be asked for on the first page, because Steam sends email codes only after the password was accepted. The first page says so instead.

With the Steam Mobile App, Steam asks for approval on the phone. **Type a code instead** stops the Steam tool and starts it again with `-no-mobile`, its own option for this. The password stays in memory for the second start and is erased after it.

The Steam tool writes to two separate streams, so an older line can arrive after the notice about the phone. Lines that belong to the time before the approval do not end the wait.

On Windows, a read from a silent program cannot be cancelled. Cancel therefore ends the Steam tool first, and the read ends with it.

## 32. The first-launch note

On its first start, BepInEx builds its own copies of the game's code files. This takes about a minute and shows only a black console window. Closing that window ends the game.

BepInEx writes `BepInEx/interop/assembly-hash.txt` last, when this work is finished. The launcher shows the note while that file is missing. Nothing is saved in the launcher's own settings, so a new install or a cleared folder shows the note again by itself.

## 33. Add-ons that the server can offer

**Date / Task:** 2026-12-30, client v1.1.

**Question:** How can the server deliver a game add-on without being able to run anything it likes on a player's PC?

**Chosen Answer & Reasoning:** `/launcher/config.json` can list add-ons, each with a fixed SHA-256. The launcher downloads a file only over `https`, only from GitHub or the server itself, and moves it into the game folder only after the SHA-256 matches. It checks every file again before each launch. The full rules are in [`docs/launcher-config.md`](docs/launcher-config.md).

- A wrong or incomplete entry is ignored and logged. One typing mistake on the server must not lock every player out.
- A required add-on that fails its check stops the launch. An optional one is skipped, and the Play page says so.
- A file that no longer matches, or that the server no longer lists, is moved to `removed-plugins`. It is not deleted.
- Add-ons are used only with the server address built into the launcher. A server that a player typed in under Advanced can never install one.

The SHA-256 protects against a changed download. It does not protect against someone who controls the server itself, because that person can also change the list.

**Rejected Alternative:** Building the add-on into the launcher. Every small fix would then need a new launcher release.

**How to Revert / Tune:** Send `"plugins": []` from the server. The limits are constants at the top of `src/LithiumLauncher.Core/Plugins/PluginInstaller.cs` and `ServerPlugin.cs`.

## 34. The extra GitHub download address

**Date / Task:** 2026-12-30, client v1.1.

**Question:** GitHub sends release downloads on to `release-assets.githubusercontent.com`, which is not one of the three planned addresses. Should the launcher follow?

**Chosen Answer & Reasoning:** Yes, but only as a redirect that starts at `github.com`. Without it, no file from a GitHub release can be downloaded. The server cannot name this address directly, and the SHA-256 check still applies.

**Rejected Alternative:** Allowing every `githubusercontent.com` address. That would include files that any GitHub user can upload.

**How to Revert / Tune:** `src/LithiumLauncher.Core/Plugins/PluginSource.cs`.

## 35. Optional add-ons are on by default

**Date / Task:** 2026-12-30, client v1.1.

**Question:** Should a player have to turn optional add-ons on first?

**Chosen Answer & Reasoning:** No. The only planned add-on shows nothing until the player presses F8, so installing it changes nothing on screen. **Use optional LithiumRR add-ons** under Settings turns them off. Required add-ons are always used.

**Rejected Alternative:** Off by default. Almost nobody would find the overlay.

**How to Revert / Tune:** `OptionalPlugins` in `src/LithiumLauncher.Core/Configuration/LauncherConfig.cs`.

## 36. LithiumGameplay shows rules but does not change them

**Date / Task:** 2026-12-30, client v1.1.

**Question:** Should the add-on apply the server's room rules, such as more enemy health?

**Chosen Answer & Reasoning:** No. A patch needs an exact method with one clear meaning, and none of the rules had one. In Rec Room, one player's game also hosts the match for everybody, so a change in one copy would make players disagree. The add-on contains no Harmony patches. For the tougher room rules, the overlay says that it does not change enemies. [`docs/GAMEPLAY_HOOKS_DISCOVERY.md`](docs/GAMEPLAY_HOOKS_DISCOVERY.md) lists what was found.

**Rejected Alternative:** Patching `Enemy.Awake`. The result can be overwritten by the host and covers only part of the rules.

**How to Revert / Tune:** Nothing to turn off. A later patch belongs in its own class in `src/LithiumGameplay`, with its own setting that starts as off.

## 37. How the overlay behaves

**Date / Task:** 2026-12-30, client v1.1.

**Question:** How can an overlay be useful without getting in the way or crashing the game?

**Chosen Answer & Reasoning:**

- It starts hidden. F8 shows it, F9 starts and stops the timer, and F10 resets it. All keys can be changed in `BepInEx/config/net.lithiumrr.gameplay.cfg`.
- It sits on the right, below the game's microphone and avatar buttons, so that those stay free.
- It is drawn with Unity's `OnGUI` and never touches the game's menus.
- `OnGUI` draws on the PC window only. In VR, the overlay is not expected to be visible inside the headset.
- Every step is guarded. After an error the overlay hides, and after three errors it stays off until the next start.
- The live info loads in the background with a five-second limit. Without a connection the game starts as usual.
- The game remembers the last room after it closes. The overlay shows a room only after one was loaded in this session.
- The timer is started by hand. The game has no single, clear signal for the start of every kind of match.

**Rejected Alternative:** Adding a panel to the game's own watch menu. It would break with the smallest difference in the menu.

**How to Revert / Tune:** Keys, size, position, and **Show at start** are in the settings file above. Colors, spacing, and the error limit are at the top of `src/LithiumGameplay/Hud.cs`. The text is in `src/LithiumGameplay.Core/HudContent.cs`.

## 38. Two projects for the add-on

**Date / Task:** 2026-12-30, client v1.1.

**Question:** The add-on needs files from the installed game to build. How can GitHub build and test the repository without them?

**Chosen Answer & Reasoning:** Everything that does not need the game is in `src/LithiumGameplay.Core`. It is part of the solution, is tested like the rest, and is also used by the launcher's Live card. `src/LithiumGameplay` holds only the part that talks to the game. It is not in the solution, so it must be built on a PC with the game installed.

The add-on file is therefore not covered by GitHub's build proof. The SHA-256 in the server's list is what players rely on.

**Rejected Alternative:** Putting the game's interop files into the repository. They are made from the game's own code and must not be shared.

**How to Revert / Tune:** `dotnet build src/LithiumGameplay -c Release`, with `-p:GameDirectory=<folder>` when the game is somewhere else.

## 39. Device check settings are written before every launch

**Date / Task:** 2026-12-30, client v1.1.

**Question:** The redirector has two test settings that make creating an account hang. Should the launcher rely on their default values?

**Chosen Answer & Reasoning:** No. The launcher writes the safe values for all three device check settings each time. A settings file from an older test can then no longer lock a new player out.

**Rejected Alternative:** Writing them only when the file is new.

**How to Revert / Tune:** `src/LithiumLauncher.Core/Redirector/RedirectorConfig.cs`.

## 40. Dark 2D menus through the game's own palette

**Date / Task:** 2026-12-31, dark mode for the flat 2D menus.

**Question:** Should the add-on recolor each menu element, or change the colors at their source?

**Chosen Answer & Reasoning:** At their source. The flat 2D menus all read one palette, and the game has an event that makes every open menu read it again. The add-on makes a dark copy of the palette, points the game to it, and raises that event. Menus that open later are dark from the first frame. The game's own palette is never written to, so switching off is exact.

- The older 3D menus have no part that reads the palette, so they cannot change.
- Pictures, masks, and accent colors stay as they are. `src/LithiumGameplay.Core/MenuColors.cs` has the rules and limits.
- The game's own light or dark setting is not used, because the game saves it. It would stay behind after the add-on is removed.
- One page gradient is hard-coded in the game. A small check every 0.35 seconds finds it, inside live menus only.
- It is on by default. F7 or a click on the overlay row switches it, and the choice is saved.

[`docs/RRUI_DARK_MODE_DISCOVERY.md`](docs/RRUI_DARK_MODE_DISCOVERY.md) has the findings behind this.

**Rejected Alternative:** Recoloring every image and text inside the menu canvases. Older 3D buttons can sit inside such a canvas, and it would need a search through all elements again and again.

**How to Revert / Tune:** `DarkMode2D` and the key are in `BepInEx/config/net.lithiumrr.gameplay.cfg`. The colors and limits are at the top of `src/LithiumGameplay.Core/MenuColors.cs`. The time between checks is at the top of `src/LithiumGameplay/MenuTheme.cs`. To remove the feature, delete the `StartMenuTheme` call in `src/LithiumGameplay/Plugin.cs`.

## 41. Orange text keeps its color on dark

Replaced by section 42.

**Date / Task:** 2026-12-31, dark mode for the flat 2D menus.

**Question:** Orange card titles and outlined buttons have less contrast on a dark page. Should they get a lighter orange?

**Chosen Answer & Reasoning:** Not now. Accent colors are part of how the game looks, and the rule is to leave them alone. They can be read, but less easily than on the light page.

Two cases are handled. A light button whose colored text would be unreadable on dark keeps its light look. The gray label of a disabled orange button gets light.

**Rejected Alternative:** A lighter orange for `CardPrimary` and the `Secondary` button.

**How to Revert / Tune:** `Text` and `MinContrast` in `src/LithiumGameplay.Core/MenuColors.cs`.

## 42. Brighter orange text and lit cards on dark

**Date / Task:** 2027-01-01, client v1.1.2.

**Question:** How much brighter should orange text and a card under the mouse be on a dark page?

**Chosen Answer & Reasoning:** As bright as a fixed contrast needs, and no brighter.

- **Warm text** (red to orange) gets brighter until its contrast is 4.5 on the lightest dark surface. Its hue stays the same. Text that is already bright enough does not change. Solid orange buttons and other accent surfaces stay as they are.
- **Cards** have a see-through black layer under the mouse. On dark it made the card darker. The dark palette uses a light gray for it, so the card lights up. The game mixes colors in linear light, so this gray must be darker than it looks on paper. A lighter one made the orange title on a lit card hard to read.
- **Light buttons that became dark** get a contrast of at least 1.6 under the mouse and 2.1 when pressed.

Switching with a menu open also reset two things that the game sets itself: the gold of the rating stars and the capital letters in the bottom bar. The add-on now applies the palette in use once more before a switch. A text that changes then was colored by the game, and it keeps that color. Text style and spacing are put back as well.

**Rejected Alternative:** One fixed orange for all warm text. Errors would no longer look red.

**How to Revert / Tune:** `WarmTextContrast`, `HoverContrast`, `PressedContrast`, and `Glow` at the top of `src/LithiumGameplay.Core/MenuColors.cs`.

## 43. Theme controls inside the watch

**Date / Task:** 2027-01-01, menu themes in Settings > Misc.

**Question:** How do the theme controls get into the watch so that they look native and work with the mouse and in VR?

**Chosen Answer & Reasoning:** As copies of the controls that are already on the same page. They have the right look, follow the theme, and answer to the same pointer.

- The copies lose every part that belongs to game settings before they become active.
- The section is added once per page, when the page appears.
- Every control is a button. Nobody has to type a color, because there is no keyboard in VR.
- F7, the overlay, and the switch in the watch all write the same setting. Each of them shows a change right away.

**Rejected Alternative:** A window of its own. It would not be visible in VR, and it would need its own buttons, scrolling, and pointer.

**How to Revert / Tune:** `src/LithiumGameplay/ThemeSection.cs` has the layout. The swatches and step sizes are in `src/LithiumGameplay.Core/ThemeChoice.cs`. To remove the section, delete the `ShowSections` call in `src/LithiumGameplay/MenuTheme.cs`. F7 and the overlay keep working.

## 44. Gradients as a small texture

**Date / Task:** 2027-01-01, menu themes in Settings > Misc.

**Question:** How can a menu page show a gradient without a new shader and without a trace after switching off?

**Chosen Answer & Reasoning:** An extra image behind the page content, with a texture of 128 x 128 that the add-on paints itself. The original background is never changed. Switching off deletes the image, the sprite, and the texture.

The game's own gradient part was tried first. It stayed white on a new image.

**Rejected Alternative:** Putting the texture on the game's own background images. Each of them would have to be restored exactly, and the game reuses these pages.

**How to Revert / Tune:** `Size` in `src/LithiumGameplay.Core/GradientImage.cs`. The smallest page size that gets a gradient is at the top of `src/LithiumGameplay/GradientLayer.cs`.

## 45. Any color, but always readable

**Date / Task:** 2027-01-01, menu themes in Settings > Misc.

**Question:** Players can choose any color. What happens when text would be hard to read on it?

**Chosen Answer & Reasoning:** The add-on adjusts the other colors, and the chosen color only when nothing else helps.

- One or two colors become a full set of tones with a text contrast of at least 4.5.
- Bright colors get dark text. Orange and red text gets darker there, and brighter on dark colors.
- A gradient between a dark and a bright color is pulled to one side, because one text color has to work on all of it.
- Lithium Dark keeps the exact colors of v1.1.2. 2.8 million random colors gave the same result in the old and the new code.
- A broken color in the settings file leads to Lithium Dark and one line in the log.

**Rejected Alternative:** A fixed list of safe colors. It is simpler, but then "custom" would not be true.

**How to Revert / Tune:** The contrast values are at the top of `src/LithiumGameplay.Core/ThemeTones.cs` and `src/LithiumGameplay.Core/MenuColors.cs`. The presets are in `src/LithiumGameplay.Core/ThemePresets.cs`.

## 46. The new version swaps itself in

**Date / Task:** 2027-01-01, one-click launcher updates.

**Question:** Windows does not let a running program overwrite its own file. Who replaces it, and what happens when that fails?

**Chosen Answer & Reasoning:** The downloaded new launcher does it, without any script.

1. The open launcher downloads the new version to `%LOCALAPPDATA%\LithiumRR\Updates`, checks it, and starts it with `--apply-update`. It closes only after the new version has answered. If the new version does not start, nothing changes.
2. The new version waits up to 15 seconds for the old one to close. It copies itself next to the old file and compares the copy. Only then does it rename the old file to `.old` and the copy to the old name. The launcher is therefore never half written.
3. It starts the new launcher. That launcher deletes `.old` and the downloaded file after its window has opened.

If a step fails, `.old` gets its name back and the old version opens with an explanation. This also happens when the new version closes with an error while it starts.

The names of the files that may be deleted or replaced are checked, not trusted. `--cleanup-update` only deletes a launcher file directly inside `Updates`. `--apply-update` only works for a file that was started from there.

**Rejected Alternative:** A batch file or PowerShell script. Antivirus tools often block these, and they are harder to test. Copying straight onto the old name was rejected too, because a full disk or a power cut would leave a broken file.

**How to Revert / Tune:** `src/LithiumLauncher.Core/Updates/LauncherSwap.cs` has the steps, and `SwapOptions` has the times. To go back to the link only, remove the **Update Now** button from `src/LithiumLauncher.App/Views/PlayView.axaml`.

## 47. What the launcher trusts for its own update

**Date / Task:** 2027-01-01, one-click launcher updates.

**Question:** How does the launcher know that a downloaded update is the right file?

**Chosen Answer & Reasoning:** The release must list its SHA-256, and the file must match it exactly.

- The server only names a version. The launcher then looks up that release of this repository on GitHub.
- Downloads use HTTPS and come only from GitHub's release addresses. Each redirect is checked before it is followed.
- Without a checksum, nothing is downloaded. A file that does not match is deleted and never started.
- The file is checked again right before it starts, and it is locked from that check until it runs.
- The server may also send `launcherDownloadUrl` and `launcherSha256`. They only count for the server address that is built into the launcher. A server that a player typed in cannot offer a program.

The checksum is on the same release page as the file. It protects against damaged and swapped downloads, but not against someone who controls the GitHub account. The build attestation covers that, and players can still check it by hand.

**Rejected Alternative:** Checking the build attestation inside the launcher. It needs the GitHub CLI or a large extra library.

**How to Revert / Tune:** `src/LithiumLauncher.Core/Updates/ReleaseFinder.cs` and `PluginSource.IsAllowedForUpdate`. Keep the names `LithiumRR-Launcher-win-x64.exe` and `SHA256SUMS.txt` in every release. Launchers that are already installed look for them.

## 48. The add-on joins the checksums through a draft release

**Date / Task:** 2027-01-01, one-click launcher updates.

**Question:** `SHA256SUMS.txt` should also list `LithiumGameplay.dll`. GitHub cannot build that file, because it needs the installed game. How does it get into the list?

**Chosen Answer & Reasoning:** Upload the add-on to a draft release before pushing the tag. The release workflow adds its checksum to the list, uploads the launcher, and publishes the draft. Without an add-on, the list holds only the launcher, and the update still works.

**Rejected Alternative:** Replacing `SHA256SUMS.txt` after the release. Its attestation would no longer match.

**How to Revert / Tune:** The step "Add the game add-on to the checksums" in `.github/workflows/release.yml`.

## 49. Making an account inside the launcher

**Date / Task:** 2027-01-01, v1.3 launcher and overlay polish.

**Question:** How does a new player make a LithiumRR account without leaving the launcher, and what happens when something goes wrong?

**Chosen Answer & Reasoning:** **Create account** opens a panel over the page. It sends one request to `/launcher/register`, described in [`docs/register-api.md`](docs/register-api.md).

- The launcher checks the same username and password rules as the server before it sends anything. The server still decides.
- An error about the username or password is shown right at that field. After too many tries, the button counts down.
- If the server has no such address, one click opens its `/register` page instead.
- If no clear answer arrives, the launcher does not say that it failed, because the account may exist. It sends the player to the sign-in page.
- The password fields are emptied as soon as an account is made. Passwords and recovery codes are never logged or saved. The codes only reach a file when the player clicks **Save Backup .txt**.
- The password only travels over HTTPS and does not follow redirects.
- The codes are hidden until the player clicks **Show Codes**, because others may see the screen. Saving and copying work without showing them. **Done** stays locked until the player has shown, copied, or saved them, because the server gives them only once.
- The launcher does not update itself while that page is open.

**Rejected Alternative:** Saving the codes automatically. Anyone with access to the PC could then take over the account, and the player would not know that the file exists.

**How to Revert / Tune:** `src/LithiumLauncher.Core/Accounts/AccountRules.cs` has the limits and `AccountClient.cs` has the timeout. `AreCodesShown` and `HasCodes` in `src/LithiumLauncher.App/ViewModels/CreateAccountViewModel.cs` control the hidden codes. To go back to the website, let `CreateAccount` in `src/LithiumLauncher.App/ViewModels/LiveViewModel.cs` call `Open(null, "register")`.

## 50. Finding out which activity is running

**Date / Task:** 2027-01-01, v1.3 launcher and overlay polish.

**Question:** How does the overlay know that a quest or a Stunt Runner course has started, without patching the game?

**Chosen Answer & Reasoning:** It asks Unity for the active scene and compares its number in every frame. It reads the name only when the number changes.

- The list of scene names comes from the game's own room table in build `20230414`. Unknown scenes get a readable name from their file name.
- All scenes of one quest count as the same activity, and the empty loading scene counts as nothing. Changing rooms inside a quest therefore never restarts the timer.
- The Stunt Runner lobby is not timed. Only the course is.

**Rejected Alternative:** `SceneManager.activeSceneChanged`. It worked in a test, but it needs a native callback that must stay alive as long as the game runs. Asking gives the same result with less that can break.

**How to Revert / Tune:** `src/LithiumGameplay.Core/GamePlaces.cs` has the list. `AutoSpeedrunTimer = false` in `BepInEx/config/net.lithiumrr.gameplay.cfg` turns the automatic timer off.

## 51. A best time needs a key press

**Date / Task:** 2027-01-01, v1.3 launcher and overlay polish.

**Question:** When does a time become a personal best?

**Chosen Answer & Reasoning:** When the player presses F11. Pressing it again takes the time back.

The add-on can see that a player left a quest, but not whether they won. If leaving saved the time, giving up after ten seconds would become an unbeatable best. F11 also works after the walk back to the Rec Center, because the timer stops when the player leaves. A time left over from another activity is never saved.

**Rejected Alternative:** Reading the game's own "quest complete" signal. That needs a Harmony patch, and this project has none.

**How to Revert / Tune:** All keys are in `BepInEx/config/net.lithiumrr.gameplay.cfg`. The rules are in `src/LithiumGameplay.Core/SpeedrunTimer.cs`.

## 52. Where best times are kept

**Date / Task:** 2027-01-01, v1.3 launcher and overlay polish.

**Question:** Where do best times go, and what if the file is broken?

**Chosen Answer & Reasoning:** In `%LOCALAPPDATA%\LithiumRR\splits.json`, next to the game folder. A clean reinstall deletes the game folder but keeps this file.

- It holds the activity, the time in milliseconds, and the date. It has no names and no account details.
- Each change is written to a temporary file first and then swapped in, so a crash cannot leave half a file.
- A missing or broken file is no problem for the game. Good entries are still used. Before a broken file is replaced, it is copied to `splits.json.bad`.

**Rejected Alternative:** The add-on's settings file. BepInEx rewrites it, and a reinstall deletes it.

**How to Revert / Tune:** `src/LithiumGameplay.Core/PersonalBests.cs`. Deleting `splits.json` resets all best times.

## 53. When a run ends if the player leaves

**Date / Task:** 2027-01-01, v1.3 test in the real game.

**Question:** At which moment does the timer stop when a player leaves a quest?

**Chosen Answer & Reasoning:** When the game shows its empty loading scene. In a real run through Golden Trophy, the timer only stopped once the Rec Center had loaded, 4.9 seconds after the player left. A time saved with F11 after leaving was therefore too long.

- The overlay remembers the time at the first empty scene. It uses that time if the next room is not part of the quest.
- If the next room is part of the same quest, the run goes on and the loading screen counts.
- About 2 seconds of fade-out still count, because the quest scene stays active until the screen is black and the game has disconnected.
- F11 in the loading screen also uses the time from before it. F9 and F10 still do exactly what they say.
- The loading screen at the start still counts, about 4.5 seconds on the test computer, because the timer starts as soon as the quest scene is there.

**Rejected Alternative:** Stopping the clock in the loading scene and starting it again in the next room. The time on the screen would then jump inside a quest.

**How to Revert / Tune:** `StopWhereLeft` in `src/LithiumGameplay.Core/SpeedrunTimer.cs`.

**Update, 2027-01-02:** Section 59 takes the black screen at the start and the fade-out at the end out of the time.

## 54. How the add-on knows who is staff

**Date / Task:** 2027-01-02, staff panels in the watch.

**Question:** How does the add-on find out the role, and what does it do when it is not sure?

**Chosen Answer & Reasoning:** It asks `GET /lithium/staff/me` after each login. Only a complete answer that fits together makes somebody a moderator or an admin. Everything else means player.

- A player gets no panel, no key, and no log line. The page in the watch is the same as before.
- Whoever was staff in this login is asked about again after such an answer, because a server that restarts can answer 404 for a moment.
- The account number is checked in every frame, which costs almost nothing. After a logout or an account change the panels are gone at once, and answers that are still on the way are ignored.
- `LithiumFeatureRegistry` lists every tool with its audience. A tool without an audience is for admins only, and a tool that is not in the list is invisible for everybody.
- No tool needs a capability, so the role alone decides. The server had no fixed names when this was written. It sends some now, and they can be required later.

**Rejected Alternative:** Keeping the last known role while the server is down. A moderator who lost the role could then keep the panel. Nothing in it would work anyway.

**How to Revert / Tune:** `src/LithiumGameplay.Core/LithiumFeatureRegistry.cs` for who sees what. The times are constants at the top of `src/LithiumGameplay.Core/StaffDesk.cs`. To switch everything off, remove `StartStaffMenu` from `src/LithiumGameplay/Plugin.cs`.

## 55. How the add-on reads the login

**Date / Task:** 2027-01-02, staff panels in the watch.

**Question:** How can the add-on prove to the server who is playing, without a patch and without keeping the login around?

**Chosen Answer & Reasoning:** It uses the same method as the game itself. For every request, the game makes a short-lived copy of its login and wipes it afterwards. The add-on does the same for each of its own requests.

- It waits until the first room has loaded, so it never touches the login before the game has set it up.
- The login is kept in a `SessionToken`, which shows `(hidden)` whenever it is turned into text. If a server answer contains the login, the whole answer is dropped.
- Requests go to the configured HTTPS address only and never follow a redirect. They use the certificate check of .NET, which the redirector plugin does not turn off.

**Rejected Alternative:** Watching the game's own requests for the login. That needs a Harmony patch, and it would see far more than needed.

**How to Revert / Tune:** `src/LithiumGameplay/GameWorld.cs`. The scrambled names are explained in [`docs/GAMEPLAY_HOOKS_DISCOVERY.md`](docs/GAMEPLAY_HOOKS_DISCOVERY.md).

## 56. What needs a second press

**Date / Task:** 2027-01-02, staff panels in the watch.

**Question:** Which staff buttons ask again?

**Chosen Answer & Reasoning:** Everything that touches another player or the whole server, and everything that deletes something: warn, temporary ban, permanent ban, unban, unlist, clear scores, set the Spotlight, and pause sign-ups. Tokens, items, and the box cap only change the own account, so one press is enough.

- The second press must come within 5 seconds. Under the button, the panel says exactly what will happen, with the name of the player or the room.
- If the player, the reason, the length, or the room changes in between, it asks again.
- A second press within 0.35 seconds does not count, because a VR hand can tremble.

**Rejected Alternative:** A window with Yes and No. The game's own dialogs belong to its menu system, and an add-on that adds pages to it can break them.

**How to Revert / Tune:** `Window` and `Tremble` in `src/LithiumGameplay.Core/ConfirmGuard.cs`. In `src/LithiumGameplay.Core/StaffDesk.cs`, `Act` takes `null` instead of a text for a button that should not ask.

**Update, 2027-01-02:** The first try in the game showed the text at the top of the card, out of sight and pushing the button away between the two presses. Only the server status is shown at the top now. Everything else is below the buttons. The rows that open the panels end in `+` and `–`, because the font of the menus has no triangles.

## 57. Clearing the own test scores

**Date / Task:** 2027-01-02, staff panels in the watch.

**Question:** The server can clear one room or all rooms. Which one does **Clear My Test Leaderboards** do?

**Chosen Answer & Reasoning:** Only the room you are in, and the panel names it before the second press. Real scores in other rooms stay.

**Rejected Alternative:** All rooms. One wrong press would delete every real score of an admin, and there is no way back.

**How to Revert / Tune:** `ClearMyScores` in `src/LithiumGameplay.Core/StaffDesk.cs`. The request without a room is already there: `ClearOwnScoresAsync(token, null)`.

## 58. Trying the panels before the server is ready

**Date / Task:** 2027-01-02, staff panels in the watch.

**Question:** How can the panels be seen in the game while the server does not have these requests yet?

**Chosen Answer & Reasoning:** With a separate add-on in `eng/StaffPreview` that answers the requests itself. It is never released. `eng/Show-StaffPanels.ps1` installs it, opens the game once, and puts everything back.

**Rejected Alternative:** A hidden setting in the real add-on that changes the role or the server address. Players could find it, and the login could go to a wrong address.

**How to Revert / Tune:** Delete `eng/StaffPreview` and `eng/Show-StaffPanels.ps1`.

## 59. When a run really starts and ends

**Date / Task:** 2027-01-02, speedrun leaderboards.

**Question:** The timer counted about 4.5 seconds of black screen at the start and about 2 seconds of fade-out at the end. How can it leave them out without a patch?

**Chosen Answer & Reasoning:** It watches two things the add-on already read for other reasons.

| Moment | Sign | Without the sign |
| --- | --- | --- |
| Start | The own account appears in the game's list of players in the room. The clock then starts again at zero | The time counts from the quest scene, as before |
| End | `RL_LastRoomLoadStartTime` changes while the quest scene is still active, because the game starts to load the next room | The time ends at the empty loading scene, as before |

| | Before, measured in section 53 | Now, expected | Now, measured |
| --- | --- | --- | --- |
| Black screen at the start | About 4.5 seconds too long | At most 0.1 seconds too long | Not yet |
| Fade-out at the end | About 2 seconds too long | At most 0.2 seconds too long | Not yet |

The signs were tested with made-up times only, because no PC with the game was at hand. The log says after each start and each way out how much was left out, so one run in the game fills in the last column. If a sign behaves differently than expected, the timer falls back to the old behavior:

- The start moves only within the first 30 seconds. A player who is in the list at once loses nothing.
- The sign at the end counts only if the quest scene is gone within 8 seconds. A load inside the same quest stays part of the run.
- F9, F10 and F11 always win over both signs.
- If the list of players cannot be read, one line in the log says so, and the timer goes from scene to scene until the next start of the game.

**Rejected Alternative:** Always taking off 4.5 and 2 seconds. These numbers are from one PC. A faster PC would get times that are too good.

**How to Revert / Tune:** `LongestBlackScreen`, `LongestFadeOut` and `Observe` in `src/LithiumGameplay.Core/SpeedrunTimer.cs`. Without the call of `WatchRun` in `src/LithiumGameplay/Hud.cs`, everything is as it was in section 53.

## 60. Which runs are sent to the server

**Date / Task:** 2027-01-02, speedrun leaderboards.

**Question:** When does a time go to the server, and which times are left out?

**Chosen Answer & Reasoning:** When the player presses F11, as in section 51. This covers quests and the Stunt Runner course. The add-on still cannot see by itself that a quest was won or a course was finished, so it never sends a run on its own.

- It waits 8 seconds, so F11 can be taken back before anything leaves the PC. After that, taking it back only changes the time on the PC, and the overlay says so.
- Every finished run is sent, not only a new best, because the daily and weekly boards start again at zero.
- Only a run that the automatic timer counted without a break is sent. A timer started by hand could start late. Stopping it with F9 at the finish line is fine.
- The category is the most players seen at one moment of the run. Counting only at the end would turn a run with a helper who left early into a solo run.
- Without an answer it tries again for 8 minutes, in memory only. After a logout or an account switch the waiting times are dropped, so a time never lands on another account.
- The best time on the PC is saved first and never depends on the server.

**Rejected Alternative:** Sending a run when the player leaves the quest. Giving up after ten minutes would then count as a finished run.

**How to Revert / Tune:** The times are constants at the top of `src/LithiumGameplay.Core/SpeedrunDesk.cs`. [`docs/speedrun-api.md`](docs/speedrun-api.md) has the requests. Without `StartSpeedrunRanks` in `src/LithiumGameplay/Plugin.cs`, nothing is sent and the watch has no ranks.

## 61. Who sees the speedrun ranks and the quarantine

**Date / Task:** 2027-01-02, speedrun leaderboards.

**Question:** Who sees what in the watch?

**Chosen Answer & Reasoning:**

- **My Speedrun Ranks** is for everybody. It only reads the player's own places. It starts closed and asks the server only when it is opened. It uses the controls of the staff panels, sits between the theme and those panels, and has plain ASCII text, because the font of the menus lacks many signs.
- **Quarantined Scores** is a number in the admin panel. It needs the admin role and the capability `admin.leaderboards.quarantine`. Moderators and players never see it, and the add-on never asks for it on their behalf.
- Approving and rejecting stay on the admin website. There is room there to see the player, the old score and the reason.

**Rejected Alternative:** Showing players why a time is waiting. That would tell cheaters which check they met.

**How to Revert / Tune:** `src/LithiumGameplay.Core/LithiumFeatureRegistry.cs`, `SpeedrunPanels.cs` and `StaffPanels.cs`.
