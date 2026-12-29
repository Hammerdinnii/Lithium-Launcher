# Third-party notices

LithiumRR Launcher is MIT licensed. See [LICENSE](LICENSE).

## Downloaded on the player's PC, never bundled

The launcher downloads these projects from their own release pages and build servers and checks each file against the SHA-256 in [`manifests/components.json`](manifests/components.json). None of them is stored in this repository or inside the launcher.

| Project | Licence | Source |
| --- | --- | --- |
| DepotDownloader | GPL-2.0 | https://github.com/SteamRE/DepotDownloader |
| BepInEx 6 (IL2CPP) | LGPL-2.1 | https://github.com/BepInEx/BepInEx, built files from https://builds.bepinex.dev |
| RecNet Plugin (`20230414` redirector) | MIT, Copyright (c) 2026 djdevin | https://github.com/recflare/patch |
| Unity reference libraries for BepInEx | Hosted by the BepInEx project | https://unity.bepinex.dev |

DepotDownloader runs as a separate program. The launcher does not link to it.

## Included in the launcher

| Project | Licence | Source |
| --- | --- | --- |
| .NET runtime | MIT | https://github.com/dotnet/runtime |
| Avalonia | MIT | https://github.com/AvaloniaUI/Avalonia |
| SkiaSharp | MIT | https://github.com/mono/SkiaSharp |
| Skia | BSD-3-Clause | https://skia.org |
| HarfBuzz | MIT (Old MIT) | https://github.com/harfbuzz/harfbuzz |
| ANGLE | BSD-3-Clause | https://chromium.googlesource.com/angle/angle |
| .NET Community Toolkit | MIT | https://github.com/CommunityToolkit/dotnet |
| MicroCom | MIT | https://github.com/kekekeks/MicroCom |
| Tmds.DBus | MIT | https://github.com/tmds/Tmds.DBus |
| Inter typeface | SIL Open Font License 1.1 | https://github.com/rsms/inter |

## Reference

[recflare/launcher](https://github.com/recflare/launcher) (MIT, Copyright (c) 2026 ScyteScripts) was read as a reference. No code from it is included.

## Rec Room

Rec Room and its assets belong to their owner. This project is not affiliated with or endorsed by Rec Room Inc., Valve, or Unity. This repository contains no game files. Players download the game with their own Steam account.
