# v1.13.3 — Windows Git Update Compatibility

This maintenance hotfix addresses two Git updater issues shared by supported Git-managed SillyTavern and ComfyUI installations:

- Isolated Git commands now use repository-local `core.autocrlf` when configured, with a command-scoped Windows default when it is absent. System and global Git configuration remain isolated, and `.gitattributes` and tracked-file safeguards remain active.
- After a validated fast-forward succeeds, ACC advances only the matching `refs/remotes/origin/<branch>` reference. The branch, upstream, and origin URL are checked again, and `git update-ref` uses the previously observed reference value as a compare-and-swap guard. Failed updates and local modifications do not advance it.
- If `HEAD` already matches the validated live remote but the matching tracking ref is an ancestor, a user-initiated update check offers a narrowly scoped repair. ACC re-fetches and validates the commit, confirms the ref can advance, and uses compare-and-swap. Passive checks never change refs, and the repair does not stop the service or modify working files.

The change does not alter either application’s source, saved Git configuration, or user data.

## SillyTavern 1.20.1 compatibility

The installed SillyTavern checkout is 1.20.1. ACC previously updated it through the application updater and it started successfully; an ACC-managed restart also succeeded, and a disposable test chat remained visible after restart. The updater’s resulting `HEAD` was `591f1ebe607ef8939317be695b4c6235b98ae4fc`, while the local `origin/release` reference remained at `82b64a45c34facbc98ff4b9f33c067d3ccab6a17`. A read-only check still sees that mismatch and a clean tracked working tree. It was not changed manually. Current network access cannot resolve GitHub, so the live remote head could not be rechecked in this environment.

ACC configuration backups cover ACC settings, workflows, and themes; they do not snapshot SillyTavern data. SillyTavern 1.20.0 introduced persistent-data and configuration migrations. ACC’s Git fast-forward and application updater do not roll back those migrations, so an older application version may not be able to read data changed by a newer release. Do not treat Git rollback as a backup of application data.

The prior 1.20.1 acceptance run confirmed that the installed Node.js 26.13.1 met the application’s `>=20` engine requirement; it did not upgrade Node.js. ACC’s Ollama health check succeeded. ComfyUI at `localhost:8188` refused the connection, and Tailscale reported disconnected. Personas and World Info data were not exhaustively inspected. Those connectivity and data checks remain unresolved.

## Verification status

- The disposable Git updater integration tests passed: successful fast-forward updates `HEAD` and `origin/release`; both resolve to the validated commit; a simulated merge failure, a stale remote result, and tracked local edits leave the tracking reference unchanged; a subsequent check reports current.
- The regression suite also covers the exact residual state where `HEAD` is current and `origin/release` is stale: a passive check leaves it untouched, while a user-confirmed repair advances only the tracking ref and keeps the running service and working tree unchanged.
- The full Windows integration suite passed, including CRLF regression, optional applications, settings, service, security, and updater integration checks.
- The standard updater suite passed 55 checks. Backup and diagnostics passed 142 checks. Themes passed 41 checks. UI, migration, workflow, Tailscale exit, and Arcane Cycles checks passed.
- The local reliability suite did not complete. It stopped when its fixture attempted to launch a copied `node.exe` and Windows returned “The file cannot be accessed by the system.” Defender status and event-log queries are unavailable in this environment, so the cause is unconfirmed. No security settings were changed and that local fixture was not rerun.
- GitHub-hosted Windows workflow [50720477150](https://github.com/ahlwen/AI-Control-Center-beta/actions/runs/50720477150) passed on commit `c302f563`. It verified the published v1.13.2 ZIP against its SHA-256, completed 59 release-specific update checks, updated v1.13.2 to v1.13.3, and confirmed rollback startup with the original profile. Hosted reliability fixtures passed.
- GitHub's upload action emitted Node.js 20 deprecation warnings; artifact upload completed successfully. These warnings do not affect the test result.
- RC2 and real-world acceptance through the AI Control Center update button remain pending. ComfyUI/Tailscale connectivity and exhaustive persona/World Info compatibility checks also remain unresolved.
