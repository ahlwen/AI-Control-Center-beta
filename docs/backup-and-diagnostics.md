# Backup and troubleshooting

Open **Settings > Backup & Diagnostics**. All exports stay on the computer until you choose to share them.

## Service tab preferences

Open **Settings > Manage Tabs**. Select a service and press **Space** to change visibility. Use **Move up** and **Move down** to change the order. Choose a registered application under **Available applications** and select **Add tab**. **Remove tab** returns it to that list and keeps the registration.

Choose **Apply** to save and refresh the dashboard immediately. **Restore Default Layout** asks for confirmation and updates the preview list. You can still choose **Cancel** to discard all edits.

Both backup modes include the ordered `ServiceTabs` entries in `workflows.xml`. Each entry stores visibility and a built-in key or registered application ID. Portable exports retain these links when they replace application names and paths. The dashboard displays visible service tabs in saved order, followed by Settings, Applications, Updates and Credits. When the tabs exceed the available width, use the selector above them to jump to any page.

Profiles without a layout start with Ollama, ComfyUI, SillyTavern and Tailscale visible in that order. Loading alone leaves the file unchanged. Resetting the layout restores these defaults and removes custom tab entries while keeping registrations and presets. Utility pages stay outside the layout.

Loading and saving keep the first entry for each known ID, discard stale references and append missing built-ins as visible. Hide a service with `Visible="false"` to retain its position. Visibility has no effect on startup, monitoring or shutdown.

## Moving a profile

Choose **Export configuration**. The default privacy-minimized backup preserves preferences, custom registrations, preset order and dependency rules, and custom theme palettes. It replaces machine-specific paths and labels, clears custom arguments and endpoint details, and removes custom artwork. Program targets use placeholder paths under Reconnect on the Windows drive. Reconnect them on the destination. Nonstandard preset identifiers are regenerated in this mode.

For a full personal backup, choose **Yes** at the private-fields prompt. This includes original identifiers, arguments, addresses, paths, names, custom themes and embedded artwork. Any of these may identify you or contain credentials. Keep this package private. Backups are ordinary ZIP containers with the .accbackup extension. They are not encrypted. The package carries its format number, source application version and a SHA-256 record for each component. The checks identify damaged bytes; they do not identify who created the backup.

Choose **Restore configuration** and select a trusted backup. Stage it, then reopen the controller. Before monitoring begins, review the programs, scripts, startup options, custom registrations and preset members. Review the active and default presets, monitoring mode, launch guard, close permissions, timeouts and tray behavior. Start All membership is separate from automatic startup. Correct paths for this computer or turn off management of an unavailable built-in service. Custom programs with missing targets can also be corrected in Applications later. Save the review and confirm the restore to apply it. The restore replaces the saved settings, workflows and managed custom theme collection. It does not install managed software. Automatic service starts and the opening updater check are paused for that session. A normal later launch uses the reviewed preferences.

The controller saves a full, private **previous-profile.accbackup** beside settings.xml before applying a restore. After interruption, startup checks the recovery archives before offering retry or rollback. If only cleanup was interrupted, you can keep the verified installed profile. If completion cannot be verified and the staged backup is missing or invalid, you can roll back or cancel. If the previous snapshot is unavailable during an interrupted restore, startup stays blocked until a trusted copy is recovered. Cancel exits without activating the partial profile. After a successful restore, use Restore configuration to select the previous-profile file if needed. Copy it elsewhere to keep it past the next restore. The existing XML .bak generations and executable updater recovery remain separate.

Packages are limited to 64 MiB, 64 custom themes, 14 MiB per theme and 256 KiB per XML component. Existing image and XML validation limits still apply. An oversized profile remains intact when export is refused.

## Troubleshooting

Start Debug Session, reproduce the problem and stop the session. **Review / export diagnostic report** shows the rows that can be shared. Uncheck any row to omit it from both the human-readable and JSON reports and the optional debug log. The package always identifies its application version, format version and UTC generation time. The latest bounded controller decisions are available without recording. A debug session retains additional observations in memory. It stops at 15 minutes or 2,048 events. Starting a new session replaces the old session. Delete debug session clears the recording. Closing the controller clears all in-memory troubleshooting history.

The report uses service types, states, predefined decision categories, numeric codes, local timestamps expressed in UTC, and optional hardware model and version information. “Unavailable” means the value could not be established. An unknown model, missing version metadata, denied Windows inspection or missing GPU monitoring can all produce unavailable fields. Free VRAM is estimated from the last available sample. No new readiness probes are made for the report. Raw service logs, launch arguments, terminal output, tailscale addresses, URLs, machine names and user directories are excluded. Local dashboard logs can contain those details; review manually before copying them. Hardware and combinations of installed versions can still identify an unusual system.

Use **Report an issue** to open GitHub. Describe the expected behavior, what happened, and how to reproduce it. Drag the reviewed diagnostic ZIP into the issue only if you want to share it publicly. Never attach a full configuration backup to a public issue.

### Recovery before restore

If either configuration component needs repair, the controller offers its existing recovery review before applying a staged restore. Review the named recovery file. If a component has no valid recovery copy, restore stops. Supply a trusted copy, or discard the staged restore and complete normal configuration recovery before trying again. Restore an unavailable selected custom theme or choose an installed theme before taking a full backup. Startup remains paused throughout review. A genuinely empty profile can initialize with explicit approval.

Debug recordings disappear when the controller closes. Export before closing if you need the session. Personal testing was waived for this release. Native Windows fixture testing covered rollback and interrupted writes; physical power loss and every combination of installations and hardware remain unverified.
