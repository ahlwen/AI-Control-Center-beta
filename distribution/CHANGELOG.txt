# Changelog

## v1.13.3 — Windows Git Line Ending Compatibility

- Fix false detection of modified tracked files when isolated Git updates encounter Windows CRLF working files.
- Resolve repository-local `core.autocrlf` when present; otherwise apply a Windows-compatible setting per Git command while retaining system and global configuration isolation.
- After a successful fast-forward, synchronize only the validated `origin/<branch>` tracking ref using compare-and-swap. A user-confirmed repair also reconciles an already-current checkout with a stale tracking ref. Passive checks never change refs; failed updates and local modifications leave the tracking ref untouched.
- Keep `.gitattributes` behavior and the existing tracked-file update safeguards.

## v1.13.2 — Expanded Application Support

- Added optional Talemate and RisuAI tabs. Both are hidden by default and preserve their configured paths and tab positions when hidden.
- Added Talemate start, stop, restart, two-port readiness checks, configurable ports and startup script, launch logging, and owned process-tree shutdown.
- Added RisuAI desktop start/stop controls, executable selection, duplicate launch protection, graceful window close, and optional startup-preset participation.
- Added Talemate and RisuAI installation scanning to setup and profile-compatible settings fields. No new runtime dependencies.
- Fixed managed Talemate validation to accept its Windows `.bat`/`.cmd` startup script. Kept RisuAI executable checks, added application-and-field-specific setup errors, and skipped inactive optional-app validation when management is off.
- Forced UTF-8 for Talemate's Python output and AI Control Center log capture so Unicode startup messages do not crash on Windows `cp1252` consoles.
- Stopped sending HTTP health probes to Talemate's WebSocket-only backend port; readiness now uses the uniquely verified backend listener, avoiding repeated `InvalidUpgrade` tracebacks.
- Added regression coverage for optional layouts and updated service workflow expectations.

The Windows x64 package includes no additional runtime dependencies. Talemate and RisuAI remain optional and disabled by default.

## v1.13.1 — GPU Monitoring Hotfix

- Fixed NVIDIA GPU and VRAM monitoring incorrectly reporting unavailable.
- Improved NVIDIA executable discovery through Windows PATH.
- Improved compatibility with NVIDIA monitoring queries.
- Added automatic recovery from temporary monitoring failures.
- Improved hardware monitoring diagnostics.
- Added regression tests for GPU monitoring.
- No new runtime dependencies; existing profiles and updater behavior remain compatible.

## v1.13.0 — Stability & Maintenance

- Settings take effect after a successful save. Launch-only applications can be edited again after their launcher exits and the launch guard is reset.
- Stop All identifies services that could not stop, even on hidden tabs. If any stop fails, you choose whether to disconnect Tailscale.
- Background monitoring shuts down more reliably. Maintenance commands can time out or be cancelled.
- Import / Restore Configuration previews monitoring, startup and shutdown choices. Recovery checks available copies after an interruption.
- Service logs update in batches and custom wallpaper redraws after resizing settles.
- Windows builds now share release checks, with expanded tests for backup archives, upgrades and rollback.
- Existing profiles, backups, presets, applications, tab layouts and themes remain supported. No new runtime dependencies are required.

## v1.12.0 - Customizable Service Tabs

- Choose which service tabs appear and change their order in Settings > Manage Tabs. Apply changes immediately or restore the default layout.
- Add dedicated tabs for registered applications. Each tab shows the application's current status and available controls, including launch guards for launch-only applications.
- Use the tab selector when the dashboard runs out of space. Settings, Applications, Updates and Credits remain available.
- Keep the existing layout on upgrade. Both backup modes preserve tab preferences. Hiding or removing a tab leaves registrations, startup presets and running services unchanged.

## v1.11.1 - Tailscale Shutdown Fix

- Corrected passive Tailscale status reporting and exit verification. Close anyway is available for an unresolved NoState observation.

## v1.11.0 - Backup & Diagnostics Update

- Added reviewed portable profile backups and interruption-safe restore with a full local rollback copy.
- The v1.11.0 pre-publication restore correction requires reviewed recovery before replacing a damaged profile and protects the rollback snapshot.
- Added optional bounded debug sessions, previewable diagnostic packages and community issue reporting.

## v1.10.0 - Service Reliability Update

- Added service-specific health explanations, sustained-failure detection, tracked exit reporting and cancellation of stale observations.
- Added optional sequential preset dependencies, cancellation and a startup summary.
- Corrected false pending-process uncertainty from unrelated Node and Python runtimes.
- Before downgrading, back up the profile. Saving workflows in v1.9.1 drops dependency rules.

## v1.9.1 - Configuration Recovery

- Settings and startup workflows are validated before saving. An invalid or stale save leaves the working file intact.
- The app keeps a validated backup of each configuration file. If settings or workflows are missing or damaged, it shows the recovery options before startup. Automatic service starts are paused for the recovered session.
- Interrupted setup can resume with service settings and startup presets together. Recovery preserves damaged files for troubleshooting.
- A temporarily unavailable custom theme falls back to Arcane Workshop and retains the selected theme identifier.

## v1.9.0 - Personalization Update

- Added a shared theme engine with Arcane Workshop, Orbital Command, Cozy Cottage, Midnight and Daylight.
- Customize colors, import artwork and share portable themes from Settings > Appearance.
- Theme imports validate package contents, image dimensions and color values. Missing or damaged selected themes fall back to Arcane Workshop.

## v1.8.1 - Interface Refinements

- Grouped preset controls and separated frontend shortcuts.
- Moved application and service maintenance into Updates, reorganized Settings, and added a Credits tab.
- Preserves existing profiles, presets and opt-in automatic update behavior.

## v1.8.0 - Automatic Updates

- Added public GitHub stable-release checks, release notes, download progress and four update preferences. Manual checking is the default.
- Added a short-lived Windows update helper with package verification, atomic executable replacement, backup, startup confirmation and rollback. Update exits preserve running services.
- Added isolated Windows upgrade and failure fixtures, a maintainer packaging command and a manual build-only GitHub Actions workflow.

## v1.7.0 - Workflow Management

Community feedback inspired named startup presets and a generic launcher for local applications. The Arcane Workshop dashboard retains its existing service controls and adds a compact preset selector, ordered membership, a default preset, and an Applications tab. Custom registrations support process, port, combined, HTTP-assisted and launch-only monitoring. Existing Start All selections migrate automatically. Use the optional `--preview` argument for an isolated test profile.


## v1.6.0 — Arcane Workshop

- Added the supplied lantern artwork, embedded as a compact JPEG alongside the existing multi-resolution application icon. The full-resolution original PNG is included in the source.
- Added a cached, proportional workshop backdrop, dark tabs and logs, semantic action buttons, checked inclusion switches, status colors and live CPU, RAM and VRAM meters.
- Applied the palette throughout the service, VPN, maintenance and setup interfaces. Standard Windows file and message dialogs retain native behavior.
- Settings includes an artwork switch, intensity from 0 to 100 percent, and Restore defaults. Save Settings persists the choices. The default is enabled at 35 percent.
- Retains the existing production settings location and single-instance lock.


## v1.5.2 — Branding update

A distinctive fantasy-inspired lantern and gear now identify AI Control Center in Explorer, the taskbar, the tray, and setup windows. The icon is embedded in the executable.

## v1.5.1 — Security and reliability update

- Resolve monitoring and maintenance helpers by installed location. Verify local program paths, script resolution, Node identity, and executable types.
- Reject malformed or oversized settings and invalid ports. Limit scan size and skip linked paths. Retain existing preferences and the dashboard layout.
- Restrict Git configuration, protocols, hooks and remotes. Open Stability Matrix manually. Keep VPN addresses out of the connection history.
- Remove broadcast console shutdown, bound diagnostics, and keep incomplete ZIP files out of the final release path.


## v1.5 — First public GitHub release

- Discover existing service installations, review multiple matches, and scan a selected drive or folder. Scans support cancellation.
- Configure service paths, working directories, launch arguments, and applicable ports through first-time setup or Settings.
- Choose which services to manage. Missing installations can be skipped while the remaining services continue to operate.
- Retain existing per-user settings and dashboard Start All selections when upgrading.
- Distribute the compiled Windows x64 application separately from its source. Both packages include the MIT license.
