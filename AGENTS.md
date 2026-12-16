# AI Control Center development guide

## Source ownership

The root `AIControlCenter.csproj`, root C# files, `tests/`, and root build scripts own the current Windows application. The nested `AI-Control-Center/` directory is a historical v1.9.0 snapshot. Keep it out of production project discovery, packaging and test searches. Its assembly metadata identifies 1.9.0 and its build script uses its own sources. The root project and build script select explicit root inputs. The Windows workflow builds that project, and Package-Public.ps1 reads only root publish output, distribution files and LICENSE.

Retain the snapshot at its existing path. SECURITY-AUDIT.md refers to that historical directory for earlier tagged sources. External links and downstream consumers cannot be ruled out. Do not run the older executable against an active profile.

## Build and test

Use 64-bit Windows PowerShell from the repository root with the .NET Framework x64 compiler. Put Node.js and Git on PATH for the fixtures.

```powershell
.\Build-Windows.ps1
.\tests\Run-Windows.ps1
```

The test runner rebuilds the app, compiles fixture executables and runs Integration.exe in a temporary directory. Build-Windows.ps1 invokes Framework64\v4.0.30319\csc.exe with an explicit source list. Keep syntax compatible with that compiler and add new source files to the appropriate script. Keep publish output and local profiles out of commits.

- Extend tests/Integration.cs for dashboard and lifecycle behavior and tests/WorkflowChecks.cs for registrations and presets. Check tests/Features.cs, tests/Portability.cs and tests/SecurityChecks.cs for related coverage.
- Exercise UI changes on Windows with an isolated profile. Check existing and fresh profiles, restart, busy controls and shutdown. Report which checks ran. Live VPN changes, third-party upgrades and hardware readings need separate integration testing.
- For release packaging, use Package-Public.ps1 with a new ZIP destination. See README.md for prerequisites and THEMES.md for appearance changes.

## UI and service ownership

- AIControlCenter.cs contains the WinForms entry point, AppSettings and part of MainForm. Trace BuildServices, BuildUI and AddServiceTab before changing page construction. MainForm is partial across files. Dashboard.cs connects the dashboard switches to the active preset.
- Ollama, ComfyUI and SillyTavern use Service objects with direct references to status, action and log controls. Preserve these bindings when moving pages. Tailscale.cs builds a separate VPN page and handles VPN state.
- Use settingsPage and vpnPage for dashboard navigation and service keys for Setup validation. Keep selection independent of tab position. ArcaneTabControl defaults to 118 × 36 items and BuildUI sets 103 × 36 on the dashboard. Check overflow, keyboard navigation and long labels.
- Route actions through the existing Run and lifecycle paths. Preserve cancellation, busy and exit guards, readiness checks and process identity checks in Lifecycle.cs and Identity.cs. A listening port alone does not establish ownership. Preserve the Tailscale NoState exit prompt and its Stay open default.

## Registrations and profiles

- Workflows.cs defines RegisteredApp, StartupPreset and dependency validation. Use built-in keys (`ollama`, `comfy`, `tavern`, `tailscale`) and RegisteredApp.Id for references. Names can change. Keep preset launch order independent of display order.
- Follow WorkflowEditor.cs and WorkflowUI.cs for registration. Review resolved shortcut targets, working directories and arguments. Saving an EXE, BAT or CMD registration must never launch it. Use Workflows.Copy and SaveWorkflows so rule removal confirmation, persistence, background cancellation and rebinding stay together.
- WorkflowRuntime.cs tracks custom state by ID. Reuse ObserveCustom, StartCustom and CloseCustom. Honor CanStart and CanClose, launch-only script guards, loopback probe restrictions and graceful close permissions. Registration removal must clean up preset references.
- The default profile is under `%LOCALAPPDATA%\AIControlCenter`. AppSettings uses settings.xml and Workflows uses workflows.xml. Use ProfileFiles.cs for revision checks and recovery. Preserve existing XML names and supply defaults for missing fields. Check copy, validation, save/reload and portable restore for any new persisted data.
- PortableProfile.cs explicitly selects archive entries. Review docs/backup-and-diagnostics.md and SupportReport.cs before changing exports or diagnostics. Keep private paths and arguments out of reports.
