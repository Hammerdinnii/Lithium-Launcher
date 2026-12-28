# Status API

The launcher reads two public addresses on the LithiumRR server. Neither needs a login.

## `GET /status`

```json
{
  "schemaVersion": 1,
  "online": true,
  "maintenance": false,
  "playersOnline": 42,
  "playersMax": 200,
  "message": "Double tokens in Quests all weekend.",
  "weeklyChallenge": {
    "title": "Golden Trophy",
    "description": "Finish The Quest for the Golden Trophy.",
    "reward": "500 tokens",
    "endsAt": "2027-01-04T00:00:00Z"
  }
}
```

| Field | Required | Meaning |
| --- | --- | --- |
| `online` | Yes | `true` when players can join |
| `maintenance` | No | `true` shows "Maintenance", whatever `online` says |
| `playersOnline` | No | Whole number, zero or more |
| `playersMax` | No | Whole number, zero or more |
| `message` | No | One short line, up to 280 characters |
| `weeklyChallenge` | No | Leave it out or use `null` when there is none |
| `weeklyChallenge.title` | Yes, inside a challenge | Challenge name |
| `weeklyChallenge.description` | No | What to do |
| `weeklyChallenge.reward` | No | What players get |
| `weeklyChallenge.endsAt` | No | ISO 8601 time with a time zone |

The launcher ignores fields it does not know, so you can add more.

## `GET /health`

```json
{ "status": "ok" }
```

The launcher asks for both addresses together. `ok` and `healthy` count as healthy. If this address answers with an HTTP 5xx error while the server is online, the launcher shows "Unstable". Any other answer, or none, is ignored and `/status` decides alone. If only this address works, the launcher also shows "Unstable".

## Rules for both

- Serve them over `https` on port 443.
- Answer within 5 seconds, in under 64 KB.
- Do not redirect. The launcher does not follow redirects.
