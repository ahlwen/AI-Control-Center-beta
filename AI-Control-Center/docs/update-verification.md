# v1.8.0 verification

The Windows x64 compiler build and project build succeeded. The legacy MSBuild installation used the local framework assemblies because the v4.8 targeting pack was unavailable. The release ZIP comes from the PowerShell compiler build.

| Verification | Result |
| --- | --- |
| Existing integration suite | 101 checks passed, including service lifecycle, Tailscale fixtures, presets, guarded launches, settings, and existing maintenance. Restricted host network inspection used the existing fixture adapter. |
| Updater suite | 35 checks passed. Metadata parsing, numeric versions, stable-only filtering, opt-in policy, redirect allowlist, API errors, truncated transfers, digest and filename rules, ZIP entry restrictions, version refusal, free-space threshold and transaction recovery use local fixtures. |
| Native Windows filesystem and processes | Exchanged an isolated v1.8.0 executable for a v1.8.1 fixture built from the same application. Both a hidden start-and-exit probe and a restarted main window acknowledged readiness. A real failure to load fixture settings caused a verified rollback. Locked-file replacement failed safely. The configured Ollama stand-in retained its PID and launch count. |
| Persistence | Settings and preset fixture files had identical hashes before and after update. A separate migration smoke test preserved every existing preference in a private copy. |
| UI regression | Native smoke checks covered all six main tabs, setup, minimum-size resizing, tray minimize/restore, shortcut import, and the workflow editor. |
| Package | Inspected all five ZIP entries, archive integrity, x64 PE header, SHA-256 sidecar and common secret/personal-path patterns. |
| Host restrictions | A native Framework process could not reach GitHub over HTTPS under this sandbox. The network error was handled. The installation preflight also refused the shared writable test directory. The successful filesystem exchange tests exercised the installation transaction directly in disposable fixtures. |

A live internet-delivered update, full helper handoff from a production installation, a real power outage, an exhausted physical drive, hosted Actions execution and independent publisher signature verification were not exercised. Simulated interrupted transaction states and the low-space threshold cover the corresponding decision paths. The startup acknowledgement covers initialization, not all future application behavior. No user installation or production service was used as an update target.

