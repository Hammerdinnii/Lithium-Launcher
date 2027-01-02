# Progress

| Milestone | State |
| --- | --- |
| 1. Core engine, SHA-256 verifier, sanitized diagnostics | Done |
| 2. Dark desktop UI | Done |
| 3. Cloud build, checksums, attestations, README | Done |
| 4. Zero-configuration play | Done |
| 5. Checks before installing and plain-English recovery | Done |
| 6. Crash watcher and support bundle audit | Done |
| 7. VR hint, announcements, shortcut, and clean reinstall | Done |
| 8. .NET 10 and preparation for going public | Done |
| 9. Checks and fixes on a real Windows PC | Done |

## Milestone 1

- Typed settings with owner-controlled defaults in `manifests/server-defaults.json`.
- Status client for `/status.json` and `/health`.
- Pinned component manifest, verified downloads, zip-slip-safe extraction.
- Build `20230414` detection and offline SHA-1 checking against Steam's own file list.
- DepotDownloader runner with password over stdin, Steam Guard forwarding, and token erasure.
- Redirector config writer, five-step install pipeline, and launch checks that refuse modified components.
- Redacted launcher log and support bundle export.
- 180 tests. Disabling the token cleanup, hash check, or path check makes them fail.

## Milestone 2

- Play, Setup & Repair, Settings & Diagnostics, and Verify Trust pages on Avalonia 11.3.
- Steam sign-in and Steam Guard prompts that clear their fields as soon as they are submitted.
- Screen and VR toggle, live status pill, player count, and Weekly Challenge card.
- Headless tests open the real window and run setup, sign-in, cancel, and settings. The suite had 190 tests at this point.

## Milestone 3

- `ci.yml`: restore, Release build, and tests on Linux and Windows for every push and pull request, plus a start-up check of the Windows `.exe`.
- `release.yml`: Windows build, `SHA256SUMS.txt`, build attestation, self-check, and GitHub Release.
- README with player steps, verification commands, and browser-only release steps.
- Both workflows pass `actionlint` and `shellcheck`.
- BepInEx build 785 and 116 Unity library archives are pinned. Setup was run against the real downloads with a stand-in game folder: Unity 2019.4.40, 2020.3.33, and 2021.3.16 completed, and the unpinned 2022.3.5 stopped as intended.
- Private testing: attestations wait until the repository is public, test builds identify themselves, and server defaults come from secrets or an ignored local file.
- 201 tests at this point.

## Milestone 4

- Photon App IDs from `/launcher/config.json`, with a saved copy and a fixed order of fallbacks.
- One button that installs everything behind one progress bar, then becomes Play.
- Technical steps moved to Repair & Details. Server fields moved under Advanced (Custom Server).
- 253 tests.

### Tried with the real game

On 28 December 2026, on Windows 11, against the live server:

- Install turned into Play by itself, with BepInEx, the redirector, and the server's Photon App IDs in place.
- Screen mode: sign-in, Dorm Room, Rec Center, Watch menu, Store, and Weekly Challenge worked. The game closed without a crash.
- VR mode started and signed in. No headset was connected.
- **Not tried:** the Steam download inside the launcher. Steam refused the account's sign-in, so the game files came from the Steam app's own download of the same build and were checked against Steam's checksums.
- **Not tried:** VR in a headset.
- The first start after switching servers showed "error code: name" and then "Login failed". The game had saved the old server's addresses and account. RETRY cleared both, and the next start signed in directly.

## Milestone 5

- Free space and write access are checked before Steam is asked for anything.
- 18 kinds of Steam download problems have their own message and next step.
- "Show technical details" on the Play and Repair & Details pages.
- Libraries that disappear after an install are named and put back with one click.
- 361 tests.

## Milestone 6

- The launcher watches the running game and explains fast crashes and fatal log lines on the Play page.
- One click repairs the game files. Another saves a support bundle.
- Support bundles also contain the previous game log, loader crash reports, and how the last session ended.
- Steam names, the server address, web-encoded folder names, and company names in OneDrive folders are now removed too.
- The game itself was not started for this. Tests use a stand-in process and log lines in the format of the pinned BepInEx build.
- 444 tests.

## Milestone 7

- A hint when VR is selected and no VR software is found. It never blocks Play.
- Announcements and update notices from `/launcher/config.json`. All new fields are optional.
- Update links appear only in public releases.
- **Create Desktop Shortcut** in Settings.
- **Reset / Clean Reinstall Game Files** on Repair & Details, with a confirmation that shows the exact folder.
- Broken text in an answer from the server can no longer stop the status check.
- 512 tests.

## Milestone 8

- .NET 10 replaces .NET 8, which no longer gets security fixes.
- `SECURITY.md` and a short checklist in the README for making the repository public.
- Every file and commit message in the Git history was searched for passwords, tokens, private keys, real Photon App IDs, Steam IDs, personal folders, personal e-mail addresses, and game files. None were found.
- The published `.exe` was started under Wine 10 and opened its window.
- Support bundles also remove secrets inside web-encoded and nested JSON text.
- 527 tests.

## Milestone 9

Everything from Milestones 5 to 8 was checked again on the Windows 11 PC that has the real game files and logs.

- The crash watcher also follows Unity's `Player.log`. The real logs showed that connection and VR errors appear only there.
- This build needs SteamVR for every headset, and the VR hint now says so.
- Support bundles made from the real logs contained the player's Rec Room name and a damaged `summary.json`. Both are fixed.
- Cancelling an install is no longer shown as a problem.
- The leftover Steam tool of about 75 MB is removed at the next start, even when an antivirus tool holds it for a moment.
- The notice about the Steam mobile app can no longer stay on screen after the sign-in.
- The published `.exe` opened in two seconds, closed cleanly, and left the game folder and the settings unchanged.
- The delete guard refused every folder outside the managed one, such as the Windows folder, the user folder, and an older game copy. Nothing was deleted for this check.
- 581 tests.

## Milestone 10

A full test with the real game, the live server, and a real Steam account.

- The complete Steam download works, with two-factor sign-in approved on the phone.
- The crash banner, the support bundle, and the repair work after the real game was ended by force.
- A failed or cancelled repair is no longer called verified. The launcher names the damaged files.
- The Steam sign-in says that Steam Guard comes next. A player can type a code instead of using the phone.
- Cancel stops the Steam tool right away, also while the tool is silent.
- Support bundles also remove shortened Photon App IDs.
- The repair bar fills up, screen readers read the names of the pages, and the Steam tool no longer fills the log.
- 600 tests.

## Milestone 11

- The first launch after an install says that it takes about a minute and that the black console window must stay open. The note goes away when the mod files are finished, and later launches do not show it.
- 606 tests.

## Milestone 12

- The launcher remembers damaged game files until a check finishes without problems, also after a cancelled repair or a restart.
- 610 tests.

## Milestone 13

Client v1.1, on the branch `feat/gameplay-leap-v1.1`.

- The server can offer game add-ons in `/launcher/config.json`. The launcher installs one only when its SHA-256 matches and checks it again before every launch.
- The Play page has a Live card with the season, the current events, and the latest headline. It links to `/news` and `/register` on the server.
- `LithiumGameplay` is the first add-on: an overlay with the season, the events, the rules of the current room, and a timer. F8 shows it. It does not change the game rules.
- The launcher writes the safe device check settings before every launch, so that new accounts are not affected.
- [`docs/GAMEPLAY_HOOKS_DISCOVERY.md`](docs/GAMEPLAY_HOOKS_DISCOVERY.md) lists what this game build expects from the reward addresses.
- 784 tests.

## Milestone 14

Client v1.1.1.

- The Weekly Spotlight shows its multiplier, such as "Soccer 2×", on the Live card and in the overlay.
- The Live card links to `/www/terms` and `/www/privacy`.
- 791 tests.

## Milestone 15

Client v1.1.2 with dark 2D menus.

- `LithiumGameplay` gives the flat 2D menus dark colors. F7 or a click in the F8 overlay switches them, and the choice is saved.
- The older 3D menus, pictures, and accent buttons stay as they are.
- Orange and red text is brighter on dark, and room and store cards light up under the mouse.
- [`docs/RRUI_DARK_MODE_DISCOVERY.md`](docs/RRUI_DARK_MODE_DISCOVERY.md) explains where the game keeps these colors.
- It was tested in the game in Screen Mode on 20 menu pages. Switching off gave every checked element its exact color and text style back.
- 910 tests.

## Milestone 16

Menu themes, released with v1.2.0.

- The watch has a new section "Lithium UI Theme" under **Settings > Misc**: a switch, the modes Dark, Solid, and Gradient, nine presets, two colors, and the gradient direction. No keyboard is needed.
- F7, the F8 overlay, and the switch in the watch always show the same state.
- Text stays readable on every color. Lithium Dark keeps the colors of v1.1.2.
- It was tested in the game in Screen Mode. After 36 theme changes on six pages, switching off gave every checked element its exact color and text style back.
- 1,051 tests.

## Milestone 17

One-click launcher updates, released with v1.2.0.

- **Update Now** on the Play page downloads the new launcher, checks its SHA-256, replaces the old file, and opens the new version. It shows its progress and can be cancelled. Play, install, and repair wait until it is done.
- No scripts are used. The new version replaces the old file itself. If that fails, or if the new version does not start, the old version comes back with an explanation.
- `eng/Test-SelfUpdate.ps1` updates a real preview program from a folder on the PC: once normally, once with a changed byte, and once with a new version that crashes. GitHub runs it for every push.
- The release workflow also lists the game add-on in `SHA256SUMS.txt` when a draft release holds it.
- The first release with this still has to be installed by hand. Every later one can be installed with one click.
- 1,110 tests.

## Milestone 18

Client v1.2.0 with menu themes and one-click launcher updates.

- The launcher and the add-on `LithiumGameplay` both have version 1.2.0.
- Players with version 1.1.2 or older install this version by hand once.
- 1,251 tests.

## Milestone 19

Client v1.3.0 with sign-up in the launcher and an automatic speedrun timer.

- The launcher and the add-on `LithiumGameplay` both have version 1.3.0.
- **Create account** opens a panel in the launcher. It shows mistakes before sending, counts down after too many tries, and gives the eight recovery codes. They stay hidden until **Show Codes** is clicked. **Copy All Codes** and **Save Backup .txt** work without showing them. [`docs/register-api.md`](docs/register-api.md) describes the request.
- The Live card also links to `/rooms` and `/leaderboards`.
- The F8 overlay names the current activity. Its timer starts in quests and on the Stunt Runner course, and stops in the Dorm, the Rec Center, or any other room.
- F11 saves a best time and takes it back. F6 or a click switches the automatic timer.
- The sign-up was tested against the real server code on the PC, and with a refused name against the live server.
- The timer was tested in the game in Screen Mode, in Golden Trophy joined through the live server. It stops when the loading screen starts on the way out. The Stunt Runner lobby was joined too and is not timed.
- The theme page in the watch was tested again with this version.
- 1,445 tests.

## Milestone 20

Client v1.4.0 with staff panels in the watch.

- The launcher and the add-on `LithiumGameplay` both have version 1.4.0.
- Moderators get the **Lithium Moderation Panel** in **Settings > Misc**, and admins also the **Lithium Admin / Dev Panel**. Both are closed at first. Players see the same page as before.
- The server decides the role. [`docs/staff-api.md`](docs/staff-api.md) describes the requests. The live server has them, and everybody is a player until the server names their account.
- Every button of both panels was pressed against the real server code on the PC, with one account for each role. All of it worked, and every request a player sent by hand was refused.
- [`CLAUDE.md`](CLAUDE.md) has the policy for who may see a new feature.
- `eng/Show-StaffPanels.ps1` shows the panels in the game with made-up answers.
- Tried in the game in screen mode. A regular session on the live server showed no staff controls and no errors, and the theme and the timer worked. Both panels worked with the made-up answers.
- Tried in the game on the live server with a real admin account. Both panels opened, and the status, the item list, the player search and the diagnostics overlay worked. Nothing was changed on the live server.
- 1,607 tests.

## Milestone 21

Speedrun leaderboards, on the branch `feat/speedrun-leaderboards-client`. Not released yet.

- The speedrun timer leaves out the black screen at the start and the fade-out at the end.
- F11 also sends the run to the server, split by activity and squad size. Without the server, everything works as before.
- **Settings > Misc > My Speedrun Ranks** in the watch shows the player's own places. Admins see the number of quarantined scores.
- [`docs/speedrun-api.md`](docs/speedrun-api.md) describes the requests. [`LEADERBOARDS_V2_BRIEFING.md`](LEADERBOARDS_V2_BRIEFING.md) has the steps to build, merge and try it.
- The client code was tried against the real server code over HTTPS on one computer, as a player, a moderator and an admin.
- The add-on itself was not built and not started, because no PC with the game was at hand.
- 1,695 tests.

## Not tested yet

- Everything from Milestone 21 in the game: the new timer signs, sending a run, the ranks in the watch, and the quarantine count.
- The staff panels in VR, as a real moderator, and the buttons that change something on the live server.
- The speedrun timer in a quest that is played to the end, and on the Stunt Runner course joined through the server.
- A sign-up on the live server that makes a real account.
- VR with a headset.
- Typing a Steam Guard code with a real account. The real sign-in was approved on the phone.
- The overlay with a headset. It is drawn on the PC window, so VR players are not expected to see it inside the headset.
- A full match with the overlay open. It was tested in the dorm and in the Paintball lobby.
- Menu themes and their controls with a headset, and the Maker Pen menu while holding the pen.
- A one-click update between two public releases. It was tested with a local release, and the download and its check also with the public `v1.1.2`.
