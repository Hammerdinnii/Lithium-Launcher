# Morning briefing, 29 December 2026

All five milestones are finished and pushed to `feat/launcher-v1`. 581 of 581 tests pass on your Windows PC, with 0 build warnings.

**Not tested: the real Steam download, VR in a headset, and a real crash of the game.** `RecRoom.exe` was never started, nobody signed in to Steam, and nothing on Railway was changed.

The new launcher is ready at `publish\LithiumRR-Launcher.exe`. It opened in two seconds on this PC and closed cleanly. You do not need to build anything for the tests below.

## Test 1: Steam download (about 11 GB free)

1. Close Rec Room. Start `publish\LithiumRR-Launcher.exe`. The status at the top right should say **Online**.
2. Open **Settings** and copy the current install folder into a note. Then choose a **new, empty folder** and click **Save settings**. Your existing game folder stays as it is.
3. On **Play**, click **Install LithiumRR** and sign in to Steam.
4. Wait until the button says **Play**, choose **Screen**, and click it. Screen mode is the simplest first test.

If Steam refuses the sign-in like last time, the Play page now says why. Click **Show technical details** for the original lines.

To go back to your existing game copy, paste the old folder from your note into **Settings** and save.

## Test 2: VR

1. Connect the headset. With a Meta Quest, start Quest Link first.
2. **Open SteamVR and wait until it shows the headset as ready.** This build of Rec Room starts VR only through SteamVR, also with a Meta Quest.
3. In the launcher, choose **VR** and click **Play**.

If the game does not find the headset, a banner on the Play page says so. Click **Export Safe Support Bundle (.zip)** there and keep the file. It has your personal details removed.

SteamVR is installed on this PC, so the amber "SteamVR was not found" hint does not appear here.

## What changed

A cloud session had already pushed its own version of all five milestones. Its work was reviewed and kept. The last rows are what a real Windows PC, real logs, and real game files added.

| Milestone | Commit | Result |
| --- | --- | --- |
| 1. Checks before installing, Steam messages, antivirus detection | `82a8d45` | Steam problems explained, one-click **Repair Missing Files** |
| 2. Crash watcher, support bundle | `d17e467`, `770eb73`, `93c5004` | Banner on Play with the likely cause, a repair, and a bundle |
| 3. VR hint, announcements, shortcut, clean reinstall | `3df2dfd`, `2caa4a8` | The new server fields are optional and described in `docs/launcher-config.md` |
| 4. Going public | `8fa0e5c` | `SECURITY.md` added, checklist in the README |
| 4. .NET 10 | `dee5730` | See below |
| Fixes for 1 and 3 | `b7028f4`, `f926231` | Clean cancel, more Steam messages, leftover Steam tool removed, VR check no longer confused by installed VR software |
| Fixes for 2 and 3 | `1055ae6`, `28d9afe` | Real connection and VR errors are found, SteamVR is named, Rec Room names removed from bundles |
| Fixes for 1 and 3 | `61ca3f9` | Reliable clean reinstall, no stuck Steam phone notice |

## .NET

The launcher now uses .NET 10. Microsoft stopped fixing .NET 8 on 10 November 2026, and the launcher ships its own copy of .NET.

The .NET 10 SDK (10.0.405) installed without administrator rights or a restart. It is in the `.dotnet` folder of your Windows user, and only this session uses it. **A plain `dotnet build` in your own terminal still finds only .NET 8 and stops.** To build yourself, install the SDK once, then open a new PowerShell window:

```powershell
winget install Microsoft.DotNet.SDK.10
```

```powershell
dotnet publish src/LithiumLauncher.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish
```

## Before you make the repository public

The checklist is in the README under [Go public](README.md#go-public) and takes about two minutes. All files and all commits were searched again, also for the real Photon App IDs, Steam names, Steam ID, PC name, Windows account, and server address of this PC. None were found. `release.yml` skips the attestation while the repository is private and turns it on by itself afterwards.

Three things need your decision:

- **Co-author lines.** The commits made on your PC contain one. If you choose **Squash and merge**, you can delete the `Co-authored-by` line in the message box. The old commits stay visible on the pull request page.
- **Pull request text.** Read the description of pull request 1 once more. It was written before this work.
- **This file.** Delete `MORNING_BRIEFING.md` before you go public.

GitHub Actions still cannot start jobs because of the budget for private repositories. That limit does not apply to public repositories. The local branch `backup/milestone-1-local` is only a safety copy and was never pushed. You can delete it.
