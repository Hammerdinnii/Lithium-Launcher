# Progress

| Milestone | State |
| --- | --- |
| 1. Core engine, SHA-256 verifier, sanitized diagnostics | Done |
| 2. Dark desktop UI | In progress |
| 3. Cloud build, checksums, attestations, README | Not started |

## Milestone 1

- Typed settings with owner-controlled defaults in `manifests/server-defaults.json`.
- Status client for `/status` and `/health`.
- Pinned component manifest, verified downloads, zip-slip-safe extraction.
- Build `20230414` detection and offline SHA-1 checking against Steam's own file list.
- DepotDownloader runner with password over stdin, Steam Guard forwarding, and token erasure.
- Redirector config writer, five-step install pipeline, and launch checks that refuse modified components.
- Redacted launcher log and support bundle export.
- 180 tests. Disabling the token cleanup, hash check, or path check makes them fail.
