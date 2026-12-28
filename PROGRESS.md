# Progress

| Milestone | State |
| --- | --- |
| 1. Core engine, SHA-256 verifier, sanitized diagnostics | Done |
| 2. Dark desktop UI | Done |
| 3. Cloud build, checksums, attestations, README | Done |

## Milestone 1

- Typed settings with owner-controlled defaults in `manifests/server-defaults.json`.
- Status client for `/status.json` and `/health`.
- Pinned component manifest, verified downloads, zip-slip-safe extraction.
- Build `20230414` detection and offline SHA-1 checking against Steam's own file list.
- DepotDownloader runner with password over stdin, Steam Guard forwarding, and token erasure.
- Redirector config writer, five-step install pipeline, and launch checks that refuse modified components.
- Redacted launcher log and support bundle export.
- 180 tests. Disabling the token cleanup, hash check, or path check makes them fail.

## Milestone 2

- Play, Setup & Repair, Settings & Diagnostics, and Verify Trust pages on Avalonia 11.3.
- Steam sign-in and Steam Guard prompts that clear their fields as soon as they are submitted.
- Screen and VR toggle, live status pill, player count, and Weekly Challenge card.
- Headless tests open the real window and run setup, sign-in, cancel, and settings. The suite had 190 tests at this point.

## Milestone 3

- `ci.yml`: restore, Release build, and tests on Linux and Windows for every push and pull request, plus a start-up check of the Windows `.exe`.
- `release.yml`: Windows build, `SHA256SUMS.txt`, build attestation, self-check, and GitHub Release.
- README with player steps, verification commands, and browser-only release steps.
- Both workflows pass `actionlint` and `shellcheck`.
- BepInEx build 785 and 116 Unity library archives are pinned. Setup was run against the real downloads with a stand-in game folder: Unity 2019.4.40, 2020.3.33, and 2021.3.16 completed, and the unpinned 2022.3.5 stopped as intended.
- Private testing: attestations wait until the repository is public, test builds identify themselves, and server defaults come from secrets or an ignored local file.
- 201 tests.

## Not tested yet

- A real Steam download and a real game launch. Both need a Windows PC and a Steam account that owns the game.
- The Windows `.exe` on Windows. The first CI run covers this once GitHub Actions can start jobs.
- The release workflow on GitHub. Its scripts were run here one by one.
