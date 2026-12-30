# Status API

The launcher reads two public addresses on the LithiumRR server. Neither needs a login.

## `GET /status.json`

This is the server's own status report. The web page at `/status` shows the same figures to people, so the launcher does not read it.

```json
{
  "status": "ok",
  "summary": "All 3 checks passed",
  "players": { "online": 42, "registered": 310 },
  "weekly": {
    "theme": "Crescendo of the Blood Moon",
    "endsAt": "2027-01-04T00:00:00.000Z",
    "challenges": [
      "Complete Crescendo of the Blood Moon",
      "Defeat 25 enemies in Crescendo of the Blood Moon"
    ],
    "reward": "Maker Pen (Gold)"
  }
}
```

| Field | Required | Meaning |
| --- | --- | --- |
| `status` | Yes | `ok` shows "Online", `degraded` shows "Unstable" |
| `summary` | No | Shown only when `status` is `degraded` |
| `players.online` | No | Whole number, zero or more |
| `weekly` | No | Leave it out or use `null` when there is none |
| `weekly.theme` | Yes, inside `weekly` | Challenge name |
| `weekly.challenges` | No | What to do. The first five are shown, one per line |
| `weekly.reward` | No | What players get |
| `weekly.endsAt` | No | ISO 8601 time with a time zone |

The launcher ignores fields it does not know, so you can add more.

### Optional extras

The server does not send these today. The launcher understands them if it ever does, and they win over the fields above.

| Field | Meaning |
| --- | --- |
| `online` | `true` or `false`. Replaces `status` |
| `maintenance` | `true` shows "Maintenance", whatever the other fields say |
| `message` | One short line for players, up to 280 characters |
| `playersOnline`, `playersMax` | Whole numbers, zero or more |
| `weeklyChallenge` | An object with `title`, `description`, `reward`, and `endsAt`. Only `title` is required |

## `GET /health`

```json
{ "status": "ok" }
```

The launcher asks for both addresses together. `ok` and `healthy` count as healthy. If this address answers with an HTTP 5xx error while the server is online, the launcher shows "Unstable". Any other answer, or none, is ignored and `/status.json` decides alone. If only this address works, the launcher also shows "Unstable".

## Rules for both

- Serve them over `https` on port 443.
- Answer within 5 seconds, in under 64 KB.
- Do not redirect. The launcher does not follow redirects.
