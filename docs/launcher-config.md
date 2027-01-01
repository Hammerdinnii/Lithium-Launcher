# Launcher config

The launcher reads one more public address on the LithiumRR server, so that players never have to type a Photon App ID. It needs no login.

## `GET /launcher/config.json`

```json
{
  "baseUrl": "https://play.your-server.com",
  "multiplayerMode": "photon",
  "photon": {
    "realtimeAppId": "00000000-0000-0000-0000-000000000000",
    "voiceAppId": "00000000-0000-0000-0000-000000000000",
    "chatAppId": "00000000-0000-0000-0000-000000000000"
  },
  "readyForPlay": true,
  "announcement": "Double XP this weekend. Join us on Saturday at 20:00 UTC.",
  "latestLauncherVersion": "1.2.0",
  "minLauncherVersion": "1.0.0",
  "plugins": [
    {
      "id": "lithium-gameplay",
      "version": "1.1.0",
      "downloadUrl": "https://github.com/Hammerdinnii/Lithium-Launcher/releases/download/v1.1.0/LithiumGameplay.dll",
      "sha256": "0000000000000000000000000000000000000000000000000000000000000000",
      "required": false,
      "enabled": true
    }
  ]
}
```

| Field | Required | Meaning |
| --- | --- | --- |
| `readyForPlay` | Yes | `false` until the Photon App IDs are set on the server |
| `photon.realtimeAppId` | When ready | Photon Realtime App ID |
| `photon.voiceAppId` | When ready | Photon Voice App ID |
| `photon.chatAppId` | No | Photon Chat App ID, or an empty string. The LithiumRR server itself says it is ready only when all three are set |
| `announcement` | No | One short message for the top of the Play page |
| `latestLauncherVersion` | No | Newest launcher version, such as `1.2.0` |
| `minLauncherVersion` | No | Oldest launcher version that still works with the server |
| `launcherDownloadUrl` | No | Another place to get the newest launcher. See [One-click updates](#one-click-updates) |
| `launcherSha256` | No | SHA-256 of that file, in 64 lowercase hex digits |
| `plugins` | No | Game add-ons that the launcher installs. See [Add-ons](#add-ons) |

The launcher ignores every other field, including `baseUrl` and `multiplayerMode`. It never takes a server address from this answer, so the answer cannot send players somewhere else.

## Announcements and updates

All three fields are optional. A server that does not send them works as before. A value that is empty, `null`, or of the wrong type is ignored, and never stops the rest of the answer from working.

- **`announcement`** is plain text. Links are not clickable. Line breaks become spaces, and anything after 500 characters is cut off. A player who dismisses a message does not see it again until its text changes. It is only shown after the server has answered, so an old message never appears while the server is down.
- **`latestLauncherVersion`** shows a notice when the player's version is older. The player can dismiss it once per version.
- **`minLauncherVersion`** shows a stronger notice that cannot be dismissed. It does not lock **Play**. If the server must refuse old launchers, the server has to do that itself.

Versions look like `1.2.0` or `1.2.0-beta.1`. A leading `v` is allowed. A preview version is older than the finished one.

The notice has **Update Now** and a link to the GitHub releases page only in public releases. A private test build tells players to ask for the new file instead, because they cannot open the private repository.

## One-click updates

**Update Now** needs nothing new from the server. The launcher takes the version from the notice and does this:

1. It asks GitHub for the release with the tag `v` plus that version, such as `v1.2.0`.
2. It reads the SHA-256 of `LithiumRR-Launcher-win-x64.exe` from `SHA256SUMS.txt` in the same release. Without it, nothing is downloaded.
3. It downloads the launcher to `%LOCALAPPDATA%\LithiumRR\Updates`. Only `github.com`, `objects.githubusercontent.com`, and `release-assets.githubusercontent.com` are allowed.
4. It checks that the file is a Windows program and that its SHA-256 matches. Otherwise it deletes the file.
5. The new version replaces the old file and opens. If that fails, the old version comes back.

Set `LAUNCHER_LATEST_VERSION` only after the release is published. Until then, players see that the version is not on the release page yet.

The LithiumRR server does not send `launcherDownloadUrl` and `launcherSha256` today. If it sends both, the launcher uses them instead of GitHub, and the server's own address is allowed too. They belong to `latestLauncherVersion`. A file that breaks a rule is refused, and the launcher does not fall back to GitHub. A launcher that uses a server address from **Advanced (Custom Server)** ignores both fields.

## Add-ons

Each entry in `plugins` is one `.dll` file for `BepInEx/plugins`. The LithiumRR server fills the list from its `LAUNCHER_PLUGINS` setting. An empty list, or no list, means no add-ons.

| Field | Required | Rule |
| --- | --- | --- |
| `id` | Yes | The file name without `.dll`. 1 to 64 letters, digits, dots, dashes, or underscores, starting with a letter or digit |
| `version` | Yes | Such as `1.2.3` |
| `downloadUrl` | Yes | `https` on port 443, at `github.com`, `objects.githubusercontent.com`, or the server's own address |
| `sha256` | Yes | 64 lowercase hex digits |
| `required` | No | `true` stops the launch when the file cannot be installed. Default `false` |
| `enabled` | No | `false` takes the add-on away from players again. Default `true` |

The launcher ignores an entry that breaks a rule, writes that to its log, and uses the others. At most 20 entries are read. `RecNetPlugin` cannot be used as an `id`, because that file is the redirector.

Before every launch, the launcher does this for each add-on:

1. It compares the installed file with `sha256`. If they match, nothing is downloaded.
2. Otherwise it downloads the file to a temporary name. A file over 32 MB or a download over 60 seconds is stopped.
3. It moves the file into place only when its SHA-256 matches.

GitHub sends release downloads on to `release-assets.githubusercontent.com`. The launcher follows that one redirect, but the address cannot be used in the list.

An installed add-on that does not match, or that is no longer in the list, is moved to `%LOCALAPPDATA%\LithiumRR\removed-plugins`. Other files that a player added are not touched, unless they have the same name as an add-on in the list.

Players can turn optional add-ons off with **Use optional LithiumRR add-ons** under Settings. A launcher that uses a server address from **Advanced (Custom Server)** installs no add-ons at all.

## Public by design

App IDs are public: every game client contains them. Never put a Photon secret key, `PHOTON_AUTH_SECRET`, `ADMIN_TOKEN`, or a Railway token in this answer.

The rules are the same as in [`status-api.md`](status-api.md): `https` on port 443, an answer within 5 seconds and under 64 KB, and no redirects.

## Which value wins

For each Photon App ID, the launcher uses the first one it finds:

1. What the player typed under **Settings**, **Advanced (Custom Server)**.
2. The server's latest valid answer. It is saved in `%LOCALAPPDATA%\LithiumRR\server-config.json` and used again when the server cannot be reached.
3. The values built into the launcher.

An answer with `readyForPlay: false` counts as an answer. The built-in values are then not used, and players see "Multiplayer setup in progress on server" until it changes. The launcher asks again every 30 seconds and unlocks **Play** by itself.

An answer that cannot be read, claims to be ready without usable App IDs, or is not HTTP 200 is ignored. The saved answer belongs to one server address and is not used for another.
