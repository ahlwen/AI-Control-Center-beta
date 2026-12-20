# v1.13.2 release notes

## Candidate status

This Windows x64 release is based on v1.13.1. The GitHub API confirms v1.13.1 is published as a stable release with Windows x64 ZIP and SHA-256 assets. The public Releases page displayed stale v1.13.0 information during initial preparation; the API release record and the `main` branch both confirm v1.13.1.

Talemate defaults are based on its current Windows release documentation and launcher: `C:\AI\Talemate`, `start.bat`, frontend port 8082, backend port 5050, and `http://localhost:8082`. Talemate's `start.bat` checks for embedded Python/uv and can call `install.bat` on first launch. This is Talemate's own behavior. AI Control Center does not download or install Talemate.

RisuAI detection looks for the installed `RisuAI.exe` in scanned directories and uninstall locations. When a path is selected manually, AI Control Center launches the selected executable and closes only the process it owns.

## Manual release-candidate checklist

1. Install over a copied v1.13.1 profile. Confirm themes, service paths, presets, tab visibility/order, custom registrations, tray settings, update preference, and GPU metrics remain intact.
2. Open **Settings → Manage Tabs**. Confirm Talemate and RisuAI are hidden initially, can be enabled separately, reordered, hidden again, and retain their settings.
3. With Talemate absent, scan installations and verify no application path is required for ordinary startup. Configure an invalid folder, then the actual extracted Windows Talemate folder and its `start.bat`. With both optional apps unmanaged, verify stale invalid paths/ports do not block settings save; when managed, confirm errors name the app and field.
4. Start Talemate on free ports. Confirm the startup script, frontend and backend status, timeout messaging, Unicode log output under a `cp1252` Windows locale, and no repeated websocket `InvalidUpgrade` tracebacks. Check Open Talemate and Restart. Repeat with either configured port occupied by an unrelated process; verify it reports conflict and leaves that process running.
5. With Talemate running, stop it and confirm its window/console and child processes exit. Repeat with a partial startup and with the frontend or backend stopped separately. Confirm no shared Python or Node process is terminated.
6. Configure RisuAI using setup scanning and manual executable selection. Start it twice and confirm no duplicate process. Stop it and observe graceful window closure. Verify an externally started RisuAI instance is not terminated.
7. Enable each application's Start All participation independently. Verify Start All and Stop All with all, one, and neither application selected.
8. Export, re-import, back up, and restore the profile. Verify both app paths, ports, optional-tab visibility/order, and preset participation survive.
9. Recheck SillyTavern, Ollama, ComfyUI, Tailscale shutdown confirmation, system tray, themes, diagnostics, updater, and rollback on the candidate build.

Automated coverage uses isolated fixtures and mocks. It cannot validate real Talemate/RisuAI installer layouts, provider setup, live frontend/backend startup, or third-party process shutdown; those checks require the applications installed on Windows.
