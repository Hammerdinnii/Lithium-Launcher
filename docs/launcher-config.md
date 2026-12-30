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
  "minLauncherVersion": "1.0.0"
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

The launcher ignores every other field, including `baseUrl` and `multiplayerMode`. It never takes a server address from this answer, so the answer cannot send players somewhere else.

## Announcements and updates

All three fields are optional. A server that does not send them works as before. A value that is empty, `null`, or of the wrong type is ignored, and never stops the rest of the answer from working.

- **`announcement`** is plain text. Links are not clickable. Line breaks become spaces, and anything after 500 characters is cut off. A player who dismisses a message does not see it again until its text changes. It is only shown after the server has answered, so an old message never appears while the server is down.
- **`latestLauncherVersion`** shows a notice when the player's version is older. The player can dismiss it once per version.
- **`minLauncherVersion`** shows a stronger notice that cannot be dismissed. It does not lock **Play**. If the server must refuse old launchers, the server has to do that itself.

Versions look like `1.2.0` or `1.2.0-beta.1`. A leading `v` is allowed. A preview version is older than the finished one.

The notice has a button to the GitHub releases page only in public releases. A private test build tells players to ask for the new file instead, because they cannot open the private repository.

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
