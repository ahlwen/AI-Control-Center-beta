# v1.8.0 verification

The Windows x64 compiler build and project build succeeded. The legacy MSBuild installation used the local framework assemblies because the v4.8 targeting pack was unavailable. The release ZIP comes from the PowerShell compiler build.

| Verification | Result |
| --- | --- |
| Existing integration suite | 101 checks passed, including service lifecycle, Tailscale fixtures, presets, guarded launches, settings, and existing maintenance. Restricted host network inspection used the existing fixture adapter. |
| Updater suite | 52 checks passed. Metadata parsing, numeric versions, stable-only filtering, opt-in policy, redirect allowlist, API errors, truncated transfers, digest and filename rules, ZIP entry restrictions, version refusal, free-space threshold and transaction recovery use local fixtures. |
| Native Windows filesystem and processes | Exchanged an isolated v1.8.0 executable for a v1.8.1 fixture built from the same application. Both a hidden start-and-exit probe and a restarted main window acknowledged readiness. A real failure to load fixture settings caused a verified rollback. Locked-file replacement failed safely. The configured Ollama stand-in retained its PID and launch count. |
| Persistence | Settings and preset fixture files had identical hashes before and after update. A separate migration smoke test preserved every existing preference in a private copy. |
| UI regression | Native smoke checks covered all six main tabs, setup, minimum-size resizing, tray minimize/restore, shortcut import, and the workflow editor. |
| Package | Inspected all five ZIP entries, archive integrity, x64 PE header, SHA-256 sidecar and common secret/personal-path patterns. |
| Host restrictions | A native Framework process could not reach GitHub over HTTPS under this sandbox. The network error was handled. The installation preflight refused the shared writable test directory. A private disposable directory with an inheritable current-user ACL passed the full standalone recovery preflight. |

A live internet-delivered update, full helper handoff from a production installation, a real power outage, an exhausted physical drive, hosted Actions execution and independent publisher signature verification were not exercised. Simulated interrupted transaction states and the low-space threshold cover the corresponding decision paths. The startup acknowledgement covers initialization, not all future application behavior. No user installation or production service was used as an update target.


## Release-blocker retest

The corrected x64 distribution is still v1.8.0. Its ZIP SHA-256 is
`6352636cfd6c7a1ce8fd07dec1ea11a4b33a79a187c89ba3425a474f27a785ff`.
The executable extracted from that ZIP has SHA-256
`d09a2e55559277c983ae1c3aa71d3771d35ca1fcd85ce1536a6a03de00b4b9d2`.
The sidecar, ZIP CRCs, and all five entries were compared with the packaging inputs.

| Interruption or failure | Result on disposable Windows installations |
| --- | --- |
| Journal written before backup, or verified backup already present before swap | An intact original was recognized and the journal retired. |
| Original moved away and replacement absent | Invoked the packaged executable as the staged helper with no primary executable or adjacent config. The recovered file and retained backup matched the packaged executable. The updater suite also compared the bytes directly and repeated standalone recovery. |
| Missing, truncated or wrong-version backup, malformed journal, unexpected target | Restoration refused. The failed-restore fixture retained its journal and recovery evidence. |
| Replacement present before startup confirmation | Restored the original. A separate native launch with invalid fixture settings exercised real failed startup and rollback. |
| Windows lock prevents rollback | Recovery failed safely, retained the backup and journal, and succeeded after lock release. |
| Journal locked during cleanup after restoration | Both known-good copies survived. Retrying completed journal cleanup. |

The disk states at transaction boundaries were constructed deliberately. File copies, replacement, Windows locks, the helper process and its filesystem operations were real. These checks do not simulate a disk controller losing acknowledged writes. The corrected build also passed all 101 existing checks, migration, workflow editor and native window/tray smoke tests. The external service fixture remained running.
