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
  "readyForPlay": true
}
```

| Field | Required | Meaning |
| --- | --- | --- |
| `readyForPlay` | Yes | `false` until the Photon App IDs are set on the server |
| `photon.realtimeAppId` | When ready | Photon Realtime App ID |
| `photon.voiceAppId` | When ready | Photon Voice App ID |
| `photon.chatAppId` | No | Photon Chat App ID, or an empty string. The LithiumRR server itself says it is ready only when all three are set |

The launcher ignores every other field, including `baseUrl` and `multiplayerMode`. It never takes a server address from this answer, so the answer cannot send players somewhere else.

App IDs are public: every game client contains them. Never put a Photon secret key, `PHOTON_AUTH_SECRET`, `ADMIN_TOKEN`, or a Railway token in this answer.

The rules are the same as in [`status-api.md`](status-api.md): `https` on port 443, an answer within 5 seconds and under 64 KB, and no redirects.

## Which value wins

For each Photon App ID, the launcher uses the first one it finds:

1. What the player typed under **Settings**, **Advanced (Custom Server)**.
2. The server's latest valid answer. It is saved in `%LOCALAPPDATA%\LithiumRR\server-config.json` and used again when the server cannot be reached.
3. The values built into the launcher.

An answer with `readyForPlay: false` counts as an answer. The built-in values are then not used, and players see "Multiplayer setup in progress on server" until it changes. The launcher asks again every 30 seconds and unlocks **Play** by itself.

An answer that cannot be read, claims to be ready without usable App IDs, or is not HTTP 200 is ignored. The saved answer belongs to one server address and is not used for another.
