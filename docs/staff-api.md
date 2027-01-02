# Staff API

The add-on `LithiumGameplay` shows two staff panels in the watch, under **Settings > Misc**. The server decides who sees them. Players see nothing.

| Role | Panels |
| --- | --- |
| `player` | None |
| `mod` | **Lithium Moderation Panel** |
| `admin` | **Lithium Moderation Panel** and **Lithium Admin / Dev Panel** |

**Who has which role?** The server reads it from two variables, `LITHIUM_ADMIN_ACCOUNTS` and `LITHIUM_MOD_ACCOUNTS`. Both take account IDs or usernames, separated by commas. Use IDs, because a name can change. With both empty, everybody is a player. A change counts after the server has restarted.

**Hiding a panel protects nothing.** The server must check the role on every single request below, also when the add-on would never send it.

Every request goes to the server address from `BepInEx/config/net.rec.plugin.cfg`, over HTTPS only. It carries the login of the game as `Authorization: Bearer …`. The add-on never follows a redirect, and never saves or logs that login.

## Who am I

`GET /lithium/staff/me`

```json
{
  "role": "mod",
  "isMod": true,
  "isAdmin": false,
  "accountId": 12,
  "username": "Ada",
  "capabilities": []
}
```

| Field | Required | Meaning |
| --- | --- | --- |
| `role` | Yes | `player`, `mod`, or `admin`, in lower case |
| `isMod`, `isAdmin` | Yes | Must fit the role. For `admin`, `isMod` may be either |
| `capabilities` | Yes | List of texts. It may be empty |
| `accountId` | No | If given, it must be the account that is playing. The server leaves it out for players |
| `username` | No | Not used yet |

The add-on asks once after each login, and staff every 5 minutes again. **Everything else than a complete and matching answer means `player`:** no panels, no keys, no log lines.

| Answer | What happens |
| --- | --- |
| `role` is `player`, `403`, `404`, any other status, or a wrong format | Player until the next login. Whoever was staff in this login is asked about again, as in the next row |
| `401`, `429`, `5xx`, no answer within 5 seconds | Player, and it asks again after 1, 2, 4, 8, and then every 15 minutes |
| Logout or another account | Player at once, and answers that are still on the way are ignored |

## Moderators and admins

| Request | Body |
| --- | --- |
| `GET /lithium/mod/status` | |
| `GET /lithium/mod/players/search?q=Ada` | |
| `POST /lithium/mod/players/warn` | `{ "targetUsername", "reason" }` |
| `POST /lithium/mod/players/temp-ban` | `{ "targetUsername", "durationMinutes", "reason" }`, 1 to 10080 minutes |
| `POST /lithium/mod/rooms/unlist` | `{ "roomId", "reason" }` |
| `POST /lithium/mod/leaderboards/clear` | `{ "targetUsername", "roomId", "statChannel"?, "reason" }` |

## Admins only

| Request | Body |
| --- | --- |
| `GET /lithium/admin/status` | |
| `POST /lithium/admin/tokens/grant` | `{ "amount", "targetUsername"? }` |
| `GET /lithium/admin/items/quick-list?q=hat&limit=20&offset=0` | |
| `POST /lithium/admin/items/grant` | `{ "itemId", "targetUsername"? }` |
| `POST /lithium/admin/rewards/reset-daily-cap` | `{ "targetUsername"? }` |
| `POST /lithium/admin/spotlight/set` | `{ "activity" }`, the key of the activity, such as `golden-trophy` |
| `POST /lithium/admin/leaderboards/clear-self` | `{ "roomId"?, "statChannel"? }`. The panel always sends the current room |
| `GET /lithium/admin/leaderboards/quarantine?limit=1` | |
| `POST /lithium/admin/players/ban` | `{ "targetUsername", "reason" }` |
| `POST /lithium/admin/players/unban` | `{ "targetUsername" }` |
| `POST /lithium/admin/signups/toggle` | `{ "paused" }` |

A grant is at most 100,000 tokens. Nobody can act on their own rank or a higher one: moderators only on players, and admins on players and moderators.

Fields with `?` are left out when they have no value. Without `targetUsername`, an admin request is for the caller's own account. `itemId` is sent back as the same type, number or text, that the list had.

## Answers

The server uses the first spelling. The add-on was written before the server was ready and also accepts the others.

**Status**

```json
{ "onlinePlayers": 7, "totalAccounts": 1234, "spotlight": "Soccer", "signupsPaused": false, "emailConfigured": false }
```

| Field | Also accepted |
| --- | --- |
| `onlinePlayers` | `playersOnline`, `online`, `players.online` |
| `totalAccounts` | `accounts`, `accounts.total`, `players.registered` |
| `spotlight` | `spotlight.title`, `spotlight.activity`, `spotlight.name` |
| `signupsPaused` | `signUpsPaused`, `signups.paused`, `registration.paused`, `registrationPaused` |
| `emailConfigured` | `email.configured`, `mail.configured`, `mailConfigured` |

The last two are only for admins. An optional list `activities` with `key` and `title` replaces the built-in names for the Spotlight. A missing field is shown as unknown.

**Lists.** Either the bare list, or an object with it inside:

```json
{ "players": [{ "username": "Ada", "accountId": 12 }] }
```

```json
{ "items": [{ "itemId": "avatar:hat-1", "name": "Red Hat" }] }
```

**Quarantined scores.** Only the number is used, so the add-on asks for one entry:

```json
{ "total": 3, "items": [] }
```

Admins see it as **Quarantined Scores: 3** under **Leaderboard Checks**. Deciding happens on the admin website, not in the game.

**Actions.** Any `2xx` counts as done. An optional `message` is shown in the panel.

**Refusals.** Send `{ "error": "protected_room", "message": "Official rooms cannot be unlisted." }` with a `4xx` status. The `message` is shown in the panel. After `401` all staff tools close, and after `403` the add-on asks for the role again.

If an action gets no answer within 10 seconds, the panel says that it may or may not have worked. The add-on never repeats an action by itself.

## Capabilities

Each tool is registered in `src/LithiumGameplay.Core/LithiumFeatureRegistry.cs` with its audience and, if wanted, the name of a capability. Only the number of quarantined scores needs one, `admin.leaderboards.quarantine`, so it stays hidden on a server without that queue. For everything else the role decides. The server sends one name for each tool, such as `mod.players.warn`. To require one, add its name there:

```csharp
registry.Register(TempBanPlayer, FeatureAudience.Mod, "mod.players.temp-ban");
```

The tool then only shows when the role is high enough **and** `capabilities` has exactly that text.

## Try all three roles on your PC

1. **Without the game.** This covers the roles, all failures, every request, and both panels:

   ```powershell
   dotnet test -c Release --filter "FullyQualifiedName~Staff|FullyQualifiedName~FeatureRegistry"
   ```

2. **In the game, without a server.** Close Rec Room and run this with `player`, `mod`, or `admin`. It opens the game once with made-up answers. When you close the game, the add-on from before is put back:

   ```powershell
   powershell -ExecutionPolicy Bypass -File eng/Show-StaffPanels.ps1 -Role mod
   ```

   No request leaves your PC for the staff tools. The rest of the game uses its normal server.

3. **With the real server.** Sign up an account for each role, put the IDs into the two variables, and restart the server. Also try a request by hand as a player. It must be refused.
