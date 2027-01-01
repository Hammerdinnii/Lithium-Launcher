# Security

## Report a problem

Please do not open a public issue for a security problem. Use GitHub's private form instead: open the **Security** tab of this repository and choose **Report a vulnerability**. Only the maintainer can read it.

Helpful details:

- the launcher version, shown at the bottom left of the window
- what happened, and what you expected
- the steps to repeat it

Never send your Steam password, a Steam Guard code, or a sign-in token. Nobody from this project will ask for them. A support bundle from **Settings** is safe to attach, because personal details are removed from it first.

This is a volunteer project, so there is no promised response time and no reward.

## Supported versions

Only the newest release gets fixes.

## What belongs here

- A way to make the launcher install or start a file that does not match its pinned SHA-256
- A way to make **Update Now** install anything but a checked release of this repository
- A Steam password, Steam Guard code, or sign-in token that is saved, logged, or left behind
- Personal details that survive in a support bundle
- A way to make the launcher write or delete outside its own folders
- A problem in the release workflow or in the build attestation

## What belongs somewhere else

- The game server: ask the LithiumRR team on Discord.
- [DepotDownloader](https://github.com/SteamRE/DepotDownloader), [BepInEx](https://github.com/BepInEx/BepInEx), or the [redirector plugin](https://github.com/recflare/patch): report it to that project. If the launcher should pin a different version because of it, please report it here too.
- Rec Room itself, and Steam: contact their makers.

## Known and accepted

- The redirector plugin turns off EasyAntiCheat, server certificate checks, and image signature checks inside the game. This old build cannot reach a community server without that. The [README](README.md#what-you-should-know-before-using-it) says so to every player.
- DepotDownloader writes a sign-in token to disk for a moment. The launcher overwrites and deletes that file, and checks again at the next start. [`DECISIONS.md`](DECISIONS.md) describes the remaining risk.
- The `.exe` has no paid code-signing certificate, so Windows may warn about it. The README explains how to check a download.
- **Update Now** checks the SHA-256 from the release page, not the build attestation. [`DECISIONS.md`](DECISIONS.md) explains why.
- The server address and Photon App IDs can be read from the released launcher, as with any game client.
