# Speedrun API

The add-on `LithiumGameplay` sends finished speedruns to the LithiumRR server and shows your places in the watch, under **Settings > Misc > My Speedrun Ranks**. Without these requests on the server, the timer and the best times on the PC work as before.

Every request goes to the server address from `BepInEx/config/net.rec.plugin.cfg`, over HTTPS only. It carries the login of the game as `Authorization: Bearer …`. The add-on never follows a redirect, and never saves, shows or logs that login.

## Send a run

`POST /lithium/speedruns/submit`

```json
{
  "activityKey": "GoldenTrophy",
  "category": "solo",
  "timeMs": 754321,
  "achievedRank": "",
  "startedAt": "2027-01-02T12:00:00.000Z",
  "finishedAt": "2027-01-02T12:12:34.321Z",
  "clientVersion": "1.4.0"
}
```

| Field | Meaning |
| --- | --- |
| `activityKey` | `GoldenTrophy`, `Jumbotron`, `CrimsonCauldron`, `IsleOfLostSkulls`, `Crescendo`, or `StuntRunner` |
| `category` | `solo` for 1 player, `duo` for 2, `trio` for 3, `squad` for 4 or more |
| `timeMs` | Whole milliseconds |
| `achievedRank` | Always empty so far, because the add-on does not read the rank of a quest |
| `startedAt`, `finishedAt` | UTC. The time between them is `timeMs` |
| `clientVersion` | Version of the add-on |

```json
{
  "ok": true,
  "status": "verified",
  "activityKey": "GoldenTrophy",
  "category": "solo",
  "timeMs": 754321,
  "isPersonalBest": true,
  "rank": 3,
  "bestTimeMs": 754321
}
```

`status` is `verified` or `quarantined`. A quarantined run waits for an admin and has no `rank` yet. The add-on only believes an answer with the same activity, category and time that it sent.

| Answer | Line in the overlay, after a new best |
| --- | --- |
| `verified` | `PB Saved! Global #3 (Solo)`. For any other time: `Time Submitted - Rank #12 (Solo)` |
| `quarantined` | `Saved locally - pending rank verification` |
| `401`, `408`, `429`, `5xx`, or no answer within 10 seconds | The same line. It tries again after 30 seconds, then 1, 2 and 4 minutes, and gives up 8 minutes after the finish |
| `400`, `403` | `Saved locally - this time is not ranked` |
| `404`, any other status, or a wrong format | `Saved locally - this server has no ranks yet` |

None of this writes a line into the log of the game. A time that could not be sent is kept in memory only, never on the disk, and only for the account that ran it.

## My ranks

`GET /lithium/speedruns/me`

```json
{
  "accountId": 12,
  "username": "Ada",
  "season": "2027-S1",
  "bests": [{ "activityKey": "GoldenTrophy", "title": "Golden Trophy", "category": "solo", "timeMs": 754321, "time": "12:34.32", "rank": 3, "entries": 12, "achievedRank": "", "date": "2027-01-02T12:12:40.000Z" }],
  "pending": [{ "activityKey": "StuntRunner", "title": "Stunt Runner", "category": "solo", "timeMs": 80000, "time": "01:20.00", "date": "2027-01-02T12:12:40.000Z" }],
  "recent": []
}
```

The panel uses `accountId`, `bests` and the number of `pending` entries. An answer for another account is not shown. The panel asks when it opens, when **Refresh** is pressed, and after a run was sent while it is open.
