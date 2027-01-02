# LithiumRR Launcher

The open-source Windows launcher for LithiumRR, a community server for Rec Room build `20230414`.

- Downloads the game from Steam with **your own Steam account**. No game files are stored here or inside the launcher.
- Checks every added component against a fixed SHA-256 before using it. If one does not match, setup stops.
- Shows server status, the player count, and the Weekly Challenge.
- Makes your LithiumRR account with just a username and a password. No email is needed.
- Makes a support `.zip` for Discord with your personal details removed.

## Download and play

You need Windows 10 or 11 (64-bit), a Steam account that has Rec Room in its library, and about 11 GB of free disk space.

1. Open [Releases](https://github.com/Hammerdinnii/Lithium-Launcher/releases/latest) and download `LithiumRR-Launcher-win-x64.exe`.
2. [Check your download](#check-your-download).
3. Run it. There is no installer.
4. Click **Install LithiumRR** and sign in to Steam when asked. The launcher does the rest.
5. When the button changes to **Play**, choose **Screen** or **VR** and click it. VR needs SteamVR, also with a Meta Quest.

There is nothing to configure. If something breaks, the Play page says what happened and what to do. You can also open **Repair & Details** and click **Verify & Repair Files**.

## Check your download

Windows may show a SmartScreen warning because the `.exe` has no paid code-signing certificate. You do not have to trust anyone's word that it is safe. You can check where it came from.

### Prove GitHub built it from this source code

Install the [GitHub CLI](https://cli.github.com), then sign in once with a free GitHub account:

```
gh auth login
```

Open a terminal in your download folder and run:

```
gh attestation verify LithiumRR-Launcher-win-x64.exe --repo Hammerdinnii/Lithium-Launcher
```

`Verification succeeded!` means GitHub's servers built that exact file from this repository. If even one byte was changed, the check fails.

To also require that the official release workflow built it, run:

```
gh attestation verify LithiumRR-Launcher-win-x64.exe --repo Hammerdinnii/Lithium-Launcher --signer-workflow Hammerdinnii/Lithium-Launcher/.github/workflows/release.yml
```

### Check the SHA-256

In PowerShell, in your download folder:

```powershell
(Get-FileHash .\LithiumRR-Launcher-win-x64.exe -Algorithm SHA256).Hash.ToLower()
```

Compare the result with `SHA256SUMS.txt` on the same release page. They must be identical.

### What these checks prove

They prove the file is the one GitHub built from the code you can read here. They do not prove the code is free of bugs, and an antivirus tool can still raise a false alarm on a new file.

## What you should know before using it

**Game protections.** To let this old build reach a community server, the [redirector plugin](https://github.com/recflare/patch) turns off EasyAntiCheat, server certificate checks, and image signature checks inside the game. Do not reuse a password from anywhere else for your LithiumRR account.

**Your Steam sign-in.** Your password and Steam Guard code go straight to [DepotDownloader](https://github.com/SteamRE/DepotDownloader), the open-source tool that downloads the game. The launcher never saves or logs them. DepotDownloader itself writes your account name and a sign-in token to a file for a moment. The launcher overwrites and deletes that file right away, and checks again the next time it starts.

**Your LithiumRR account.** **Create account** on the Play page makes an account on the LithiumRR server. It is separate from your Steam account. Your password goes only to that server, over HTTPS. The launcher never saves or logs it. Afterwards you get eight recovery codes, once. They are the only way back in if you forget your password. They stay hidden until you click **Show Codes**, and you can copy them or click **Save Backup .txt** without showing them. Keep that file private.

The game starts with the account that belongs to your Steam account. To use your new one, click **Switch Account** in the game, then **+**. Enter your username and password, and click **Play**. Keep **Remember password** on if you do not want to type it every time.

**Support bundles.** The export removes your Windows user name, PC name, folder paths, Rec Room and Steam names, Steam IDs and tickets, sign-in tokens, Photon keys, the server address, email addresses, and IP addresses. To remove your Steam names, the launcher asks Windows which names the Steam app used last. It does not save them. Nothing is uploaded. You choose who gets the file.

**Starting over.** **Reset / Clean Reinstall** on Repair & Details deletes the game folder and installs it again. It asks first and shows the exact folder. It only deletes a folder that the launcher itself created. If you chose your own folder and it also holds something else, such as another game, the launcher names it and deletes nothing. Mods and other files you put inside the game's own folders are deleted.

**Add-ons.** The LithiumRR server can offer small add-ons for the game. The launcher installs one only when its SHA-256 matches the server's list, and checks it again before every launch. An add-on is code that runs inside the game, so you trust the server owner with it. Turn off **Use optional LithiumRR add-ons** under Settings if you do not want them. The first one, `LithiumGameplay`, shows an overlay when you press F8. It also gives the flat 2D menus dark colors. F7 switches them on or off. For your own colors and gradients, open the watch and go to **Settings > Misc**. After you sign in to the game, the add-on asks the LithiumRR server whether your account belongs to a moderator or an admin. It uses your game login for that, over HTTPS, and never saves or logs it.

**Speedrun timer.** From version 1.3.0, the F8 overlay starts its timer by itself when you enter a quest or the Stunt Runner course, and stops it when you leave. Press F11 when you finish to save your time, and F11 again to take it back. Your best time is shown next to the timer as `PB`. F6 switches the automatic timer on or off. Your best times are on your PC, in `%LOCALAPPDATA%\LithiumRR\splits.json`.

**Speedrun ranks.** When you save a time with F11, the add-on also sends it to the LithiumRR server, where it can appear on the public leaderboards with your username. It sends the activity, the time, the squad size, when the run started and ended, and the version of the add-on. It waits 8 seconds first, so pressing F11 again in that time sends nothing. Only runs that the automatic timer counted from start to finish are sent. **Settings > Misc > My Speedrun Ranks** in the watch shows your places. To keep your times on your PC, turn F6 off and start the timer yourself with F9.

**Updates.** When a new launcher is out, the Play page shows **Update Now**. The launcher downloads the new version from this repository's release page, compares its SHA-256 with `SHA256SUMS.txt`, replaces itself, and opens again. Your settings and the game stay as they are. If something goes wrong, your old version comes back. Close Rec Room first. Version 1.1.2 and older only have a link, so install version 1.2.0 or newer by hand once.

**After a crash.** While the game runs, the launcher watches whether it closes in the first 20 seconds and reads the game's logs on your PC. If something went wrong, the Play page explains it and offers a repair and a support bundle.

## For the server owner

### Set the server address and Photon App IDs

Keep these out of Git. Leave [`manifests/server-defaults.json`](manifests/server-defaults.json) empty and add them as repository secrets instead: **Settings**, then **Secrets and variables**, then **Actions**, then **New repository secret**.

| Secret | Example |
| --- | --- |
| `LITHIUM_SERVER_URL` | `https://play.your-server.com` |
| `PHOTON_REALTIME_APP_ID` | `00000000-0000-0000-0000-000000000000` |
| `PHOTON_VOICE_APP_ID` | `00000000-0000-0000-0000-000000000000` |
| `PHOTON_CHAT_APP_ID` | `00000000-0000-0000-0000-000000000000` |

The release workflow builds them into the launcher. This keeps them out of the repository, but not out of the `.exe`: anyone who has the launcher can read them, as with any game client. Never add a Railway token, a database password, or a Photon secret key. Only `LITHIUM_SERVER_URL` is needed when your server answers `/launcher/config.json`, because the launcher gets the Photon App IDs from there. [`docs/launcher-config.md`](docs/launcher-config.md) describes that answer and which value wins. The same answer can carry an announcement and the newest launcher version.

The server must also answer the two addresses in [`docs/status-api.md`](docs/status-api.md) for the status, player count, and Weekly Challenge to show. [`docs/register-api.md`](docs/register-api.md) describes the address for new accounts. Without it, the launcher opens the sign-up page in the browser.

### Test while the repository is private

**Build a test `.exe` on your Windows PC.** This uses no GitHub Actions minutes. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) once:

```powershell
winget install Microsoft.DotNet.SDK.10
```

Then open a new PowerShell window in the repository folder and run:

```powershell
dotnet publish src/LithiumLauncher.App -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o publish
```

The result is `publish\LithiumRR-Launcher.exe`.

To build in your own server address and Photon App IDs, first copy `manifests/server-defaults.json` to `manifests/server-defaults.local.json` and fill in the copy. Git ignores the copy, and the build uses it when it exists.

**Or build it on GitHub.** The release workflow also works on a private repository, using your paid Actions minutes. It skips the build attestation and marks the release as a private pre-release. Use a test version such as `v0.1.0-test.1`, so that `v0.1.0` is still free for launch.

Test builds say so on the **Verify Trust** page and show no GitHub links.

### Go public

This takes about two minutes. The code is ready for it: the release workflow notices by itself that the repository is public.

1. Merge the open pull request into `main`, so that visitors see the README, licence, and security policy.
2. Delete old branches, private test releases, and their tags. Test releases have no attestation.
3. Open **Actions** and delete runs you do not want people to see. Old logs become public too.
4. Check that the secret `LITHIUM_SERVER_URL` is set. Without it, players have to type the server address.
5. Make the repository public: **Settings**, then **General**, then **Danger Zone**.
6. Turn on **Private vulnerability reporting** in the security section of **Settings**. [`SECURITY.md`](SECURITY.md) sends people there.
7. Release `v0.1.0` as described below. Attestations and the public Verify Trust page turn on by themselves.

### Release a new version from the browser

1. Open **Actions**, then **Release**, then **Run workflow**.
2. Enter a version such as `v0.1.0` and click **Run workflow**.
3. Wait for both jobs to turn green. The `.exe` and `SHA256SUMS.txt` are then on the Releases page.
4. Set `LAUNCHER_LATEST_VERSION` on the server to the new version. Players then see **Update Now**.

To list the game add-on in `SHA256SUMS.txt` too, first create a draft release for the new tag and upload `LithiumGameplay.dll` to it. Then push the tag. The workflow adds the launcher and publishes the draft.

Installed launchers look for the names `LithiumRR-Launcher-win-x64.exe` and `SHA256SUMS.txt`. Never rename them.

The **Run workflow** button appears once `release.yml` is on the default branch. You can also open **Releases**, then **Draft a new release**, create a new tag such as `v0.1.0`, and publish. The files appear when the build finishes.

A version with a suffix, such as `v0.2.0-beta.1`, is marked as a pre-release. Published files are never replaced. To fix a release, publish a new version.

### Offer a game add-on

1. Raise the version in `LithiumGameplay.csproj` and `ServerHttp.cs`, so that it matches the release and the server's list.
2. On a PC with the game installed and started once, run `dotnet build src/LithiumGameplay -c Release`. The result is `src/LithiumGameplay/bin/Release/net6.0/LithiumGameplay.dll`.
3. Upload that file to a draft release before you push its tag, as described above.
4. Get its SHA-256 with `Get-FileHash` and add an entry to `LAUNCHER_PLUGINS` on the server. [`docs/launcher-config.md`](docs/launcher-config.md#add-ons) lists the fields.

Set `"enabled": false` or empty the list to take an add-on away from every player at their next launch.

### Change a component

Every component's address, version, size, and SHA-256 is in [`manifests/components.json`](manifests/components.json). Change them together. If the hash does not match the download, setup refuses to continue.

## Build it yourself

You need the .NET 10 SDK. It builds and tests on Linux and Windows.

```
dotnet restore
dotnet build --configuration Release
dotnet test --configuration Release
```

To try the self-update on Windows without a release, run this in the repository folder:

```powershell
powershell -ExecutionPolicy Bypass -File eng\Test-SelfUpdate.ps1
```

It builds two versions of a preview and opens the older one. The release it finds is a folder on your PC, so nothing is downloaded and your own launcher is not touched. `-Problem Checksum` and `-Problem Start` show what happens when an update goes wrong. `-Automatic` clicks through all three cases by itself.

| Folder | Contents |
| --- | --- |
| `src/LithiumLauncher.Core` | Settings, downloads, verification, setup, launch, and diagnostics |
| `src/LithiumLauncher.App` | The Avalonia desktop app |
| `src/LithiumGameplay.Core` | The live info from the server, the timer, the overlay text, the dark menu colors, and the logic of the staff panels |
| `src/LithiumGameplay` | The game add-on. Not part of the solution, because it needs files from the installed game |
| `tests` | Unit, redaction, setup, update, and window tests, and the update preview |
| `manifests` | Pinned components and server defaults |

[`DECISIONS.md`](DECISIONS.md) explains why things work the way they do. To report a security problem, see [`SECURITY.md`](SECURITY.md).

## Licence

[MIT](LICENSE). Other projects used here are listed in [`THIRD_PARTY_NOTICES.md`](THIRD_PARTY_NOTICES.md).

LithiumRR is a community project. It is not affiliated with or endorsed by Rec Room Inc., Valve, or Unity.
