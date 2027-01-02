# What the game's own code says

Findings for Rec Room build `20230414`, read from the installed game files. They answer three questions: what the reward screens expect from the server, whether new accounts get past the device check, and whether an add-on can safely change game rules.

Only names, types, and addresses are listed here. No game code or game file is part of this repository. Names such as `OFOJMMEANHP` are the scrambled names that this exact build uses. They are different in every other build.

## Runtime

| Part | Value |
| --- | --- |
| Engine | Unity 2020.3.33f1, IL2CPP, metadata version 27 |
| Mod loader | BepInEx 6.0.0-be.785+6abdba4 for IL2CPP |
| Interop | Il2CppInterop 1.5.3 |
| Patching library | HarmonyX (`0Harmony`) 2.10.2 |
| .NET inside the game | 6.0.7 |

An add-on for this game is therefore a `net6.0` library for BepInEx 6 IL2CPP. Libraries for BepInEx 5 or Mono do not load.

IL2CPP merges methods with identical machine code. More than 8,000 empty constructors share one address, for example. A patch on a merged method changes every method at that address, so the address must be checked before any patch.

## Rewards: `/api/gamerewards/v1`

The class `OFOJMMEANHP` in `RecNet.Runtime.dll` makes these calls.

| Call | Sent by the game | Answer the game reads |
| --- | --- | --- |
| `GET pending` | Nothing | A list of reward selections |
| `POST request` | Form: `rewardType`, `Message`, `giftContext` | `{ "success": bool, "error": string }` |
| `POST select` | Form: `rewardSelectionId` (Int64), `giftDropId` (Int32) | `{ "success": bool, "error": string }` |

The live message `RewardSelectionReceived` carries one reward selection. The game accepts `PascalCase`, `camelCase`, and lowercase field names, and skips fields that it does not know.

### Reward selection

| Field | Type | LithiumRR server |
| --- | --- | --- |
| `RewardSelectionId` | Int64 | Same |
| `RewardType` | Enum | Same name, always `0` |
| `Message` | String | Same |
| `GiftContext` | Enum | Same |
| `GiftDrop1`, `GiftDrop2`, `GiftDrop3` | Gift drop | Same |
| `Subscriber_GiftDrop3` | Gift drop | Same |
| `CreatedAt` | DateTime | Same |

`RewardType` is one of `FirstActivityOfDay` 0, `DailyChallengesComplete` 1, `PostGameActivity` 2, `PostQuestActivity` 3, `WeeklyCompleteButHaveSkin` 4, `Levelup` 5, `ReferralReward` 6.

### Gift drop

| Field | Type | LithiumRR server |
| --- | --- | --- |
| `GiftDropId` | Int32 | Same |
| `FriendlyName`, `Tooltip` | String | Same |
| `TagList` | String | Not sent, read as empty |
| `ConsumableItemDesc`, `AvatarItemDesc` | String | Same |
| `AvatarItemType` | Optional enum: `Outfit` 0, `HairDye` 1, `CustomOutfit` 2 | Same |
| `AvatarItemId` | Int32 | Not sent, read as 0 |
| `EquipmentPrefabName`, `EquipmentModificationGuid` | String | Same |
| `IsQuery`, `Unique`, `SubscribersOnly` | Boolean | Same |
| `Rarity` | Enum: `None` -1, `Common` 0, `Uncommon` 10, `Rare` 20, `Epic` 30, `Legendary` 50 | Same |
| `CurrencyType` | Enum: `Invalid` 0, `LaserTagTickets` 1, `RecCenterTokens` 2, `LostSkullsGold` 100, `DraculaSilver` 101, `RecRoyale_Season1` 200, `RoomCurrency` 300, `ProgressionEvent` 400 | Same |
| `Currency` | Int32 | Same |
| `Context` | Enum | Same |
| `ItemSetId` | Optional Int32 | Same |
| `ItemSetFriendlyName` | String | Same |

The game picks the kind of gift from the first of these that is set: `AvatarItemDesc`, `ConsumableItemDesc`, `EquipmentPrefabName`, `IsQuery`, then `CurrencyType` with a `Currency` above zero.

### One difference that matters

`POST request` on the server answers `[]`. The game expects an object there, and its reader stops with an error on a list. The game then logs `Failed to create reward for …`. Players still get their reward, because it arrives through `pending` and the live message.

The server should answer `{ "success": true, "error": "" }` instead.

### Settings

- `Rewards.UseRewardSelection` turns the "choose one of three" screen on. The game's own default is off. The LithiumRR server sends `true`.
- `Rewards.SelectionTimeout` is 1,800 seconds. After that the game picks the first gift by itself.

## Device check for new accounts

The game compares a stored device number (DUID) with the PC. When they differ, `CheatManager.CheckForDUIDMismatch(out string)` returns true, and creating an account hangs.

The redirector plugin has a patch in front of this method. With `Suppress DUID Mismatch = true` the method always answers "no mismatch", so new accounts are not affected. Two other settings of the plugin exist only for testing and cause the problem on purpose: `Simulate DUID Mismatch` and `Corrupt Stored DUID`.

The launcher now writes all three settings before every launch: `true`, `false`, `false`.

## Can an add-on change the game rules?

The server's `/lithium/gameplay/config` describes room rules, such as enemy health or revives. This table shows what was found for each one.

| Rule | Closest match | Safe to change? |
| --- | --- | --- |
| Enemy health | `RecRoom.Core.AI.Enemy.maxHealth` | No. `Awake` can overwrite it with values from the player who hosts the match |
| Enemy speed | `Enemy.movementSpeed`, `Enemy.patrolSpeed` | No, for the same reason |
| Damage to players | `Enemy.GetPlayerAttackDamage`, used by `GameCombatManager.MasterRequestEnemyOnPlayerDamage` | No. It covers melee only. The path for ranged attacks was not found |
| Revives | `GameCombatManager.AddReviveSettings`, `AddReviveMode` | No. No single method means "number of revives" |
| Party size, team size | None | No |
| Match length, respawn time | `GameTimerManager` shows a timer but does not set the length | No |

The rule for this project is strict: a patch is only added when its method is exact and has one clear meaning. No rule passed. **`LithiumGameplay` therefore contains no Harmony patches** and does not change enemies, damage, teams, or timers.

There is a second reason. In Rec Room, one player's game hosts the match for everybody. A change in one player's copy would either do nothing or make that player's game disagree with the others.

## What the add-on reads

| Need | Source |
| --- | --- |
| Current room | Unity `PlayerPrefs`: `RL_LastLoadedRoomId`, `RL_LastLoadedRoomName` |
| Has a room been loaded in this session? | `RL_LastRoomLoadStartTime` changes with every load. The room values stay saved after the game closes, so the add-on ignores them until this value changes |
| When does a run really start? | The own account is in `Player.GetAllPlayers`, asked every 0.05 seconds while the timer waits for it, for at most 30 seconds |
| When does the way out begin? | `RL_LastRoomLoadStartTime` changes while the quest scene is still active, asked every 0.2 seconds |
| How many players took part? | The most account numbers in `Player.GetAllPlayers` at one moment of the run |
| Server address | `BepInEx/config/net.rec.plugin.cfg`, `RecNet NameServer Host` |
| Current scene | Unity `SceneManager.GetActiveScene()`: its number in every frame, and its name when the number changes |

It only reads these values. The overlay is drawn with Unity's `OnGUI` and never touches the game's own menus.

## Scene names

Room names such as `^GoldenTrophy` are not scene names. These come from the game's own room table, `AGRoomRuntimeConfig` in `resources.assets`:

| Scene | Activity |
| --- | --- |
| `dormroom2`, `reccenter` | Dorm Room, Rec Center |
| `Quest_additive`, then `Quest_Foyer`, `Quest_Armory`, `Quest_Hallway1` to `5`, and others | Golden Trophy |
| `Quest_Goblin2_…` | Crimson Cauldron |
| `Quest_Scifi_…` | Rise of Jumbotron |
| `Quest_Pirate1_…` | Isle of Lost Skulls |
| `Quest_Dracula1_…` | Crescendo of the Blood Moon |
| `StuntRunner_Lobby` | The Stunt Runner lobby |
| `StuntRunner_additive`, `StuntRunner_Course1` to `6` | The Stunt Runner course |
| `StuntRunner_Baseroom` | The empty Stunt Runner base room |
| `eventroom`, `Basement` | The Lounge, Maker Room |
| `empty`, `main_root` | Loading, no room |

The scenes that end in `_additive` are loaded first. `src/LithiumGameplay.Core/GamePlaces.cs` has the full list.

The game itself does not use F6. It names F11 only in a sample from the Oculus library.

## Repeat this for another build

1. Start the game once, so that BepInEx creates `BepInEx/interop`.
2. List the types in `BepInEx/interop/*.dll`. They hold all names, types, and method addresses.
3. Look for the plain-text field names, such as `RewardSelectionId`. Those stay readable, while class names are scrambled again in every build.

## Who is playing

The staff panels need to know which account is playing and who else is in the room. Everything here is only read.

| Name | Where | Meaning |
| --- | --- | --- |
| `MKKJLGPDDKJ.MNJIAALEJGP` | `RecNet.Runtime` | Number of the account that is playing, or -1 after a logout |
| `MKKJLGPDDKJ.PBHJFJIHNMK` | `RecNet.Runtime` | Finds a known account by its number, without asking the server |
| `DFDECAEJBIO.IFLBINMGADC` | `RecNet.Runtime` | Username of an account |
| `NOFHIODEAHA.LPEEPHBCCMM` | `RecNet.Runtime` | Whether there is a login. It can stay true after a logout |
| `NOFHIODEAHA.PCBILGBKEEG` | `RecNet.Runtime` | Makes a short-lived copy of the login: `EKJCBGGAFCG` has the text as UTF-8, `ODCOGNPDKPM` its length. `Dispose` wipes the copy and must be called exactly once |
| `Player.GetAllPlayers` | `Assembly-CSharp` | Everybody in the room. The game's own moderation page uses it too. The speedrun timer counts players with it |
| `Player.BFDJCMEJFIH` | `Assembly-CSharp` | Account number of a player |

The buffer with the login can be longer than the login itself, so the length must be used.
