AI Control Center v1.9.1 - Configuration Recovery

Exit the previous version through its tray menu and extract the Windows x64 ZIP. Keep AIControlCenter.exe and AIControlCenter.exe.config together. Existing production preferences load from %LOCALAPPDATA%\AIControlCenter\settings.xml. Appearance defaults to enabled at 35% intensity.

Personalization
Open Settings > Appearance to select, customize or share a theme. Themes and imported artwork are stored beside your production settings in the themes subfolder.

Configuration recovery
If settings.xml or workflows.xml becomes unreadable or goes missing, review the recovery prompt. Cancel to restore your own trusted copy, or accept the proposed recovery. Automatic service starts are paused for that session. The .bak file holds the previous validated configuration. A replaced damaged primary is kept as .damaged.

First launch
Choose Scan for Installations or enter paths with Browse. Review each service's
candidate list, choose the installation you want to use, then apply your
choices. The folder scan can search a specific portable installation tree.
Scans can be cancelled. Scanning only reads the filesystem and registry.
Choose the services to manage and tick the ones to include in Start All.
Skip any service you do not have. Save to enter the dashboard. You can return
to these controls in Settings. Selecting a different installation can change
which server the controller starts, stops, or updates.

Configuration
SillyTavern takes its startup batch file. Ollama takes its CLI executable.
ComfyUI takes its Python interpreter and installation containing main.py.
Tailscale takes its CLI and optional desktop executable. Use Browse for paths
that contain spaces. Use quotes around individual launch arguments containing
spaces. The {port} placeholder expands to the configured server port. Tailscale
desktop arguments apply only to launching its desktop app. VPN controls use
the CLI. The VPN does not require an AI server port.

Dashboard
Start All uses the selected available services. Its default selection includes
SillyTavern, Ollama, and Tailscale. You can start ComfyUI separately or add it
to the selection. Stop All also acts on managed services excluded from Start
All. Stopping a server can interrupt a generation. Disconnecting Tailscale
interrupts remote access. The Tailscale tab shows VPN state and the remote URL.
Settings includes independent startup and exit options and individual update
controls. Maintenance support depends on the installation method. Review
the available update and confirmation before applying changes.

Security and compatibility in v1.5.1

Run as your normal Windows user. Keep the extracted application and each
managed installation in a location writable only by people you trust.
Scanning checks installation layout. It does not authenticate publishers.
Review the complete path, launch arguments, working directory and actual port
before enabling a service or automatic startup. A settings file can select
programs to execute as your user. Do not import settings from untrusted sources.
Service output is visible in the local UI and may contain private information.

Use a local fixed or removable drive. Network paths and paths through junctions
or symbolic links are unsupported for managed programs. Use the actual local
target. A custom Tailscale path must be selected explicitly if it is outside
the standard locations. A Node listener must match the resolved Node executable
on PATH and the configured server script. If the verified path differs, stop
the service in its own interface. Headless services can require targeted force
termination, which can interrupt writes or active generation.

The scan finds installations; it does not discover custom listening ports.
Enter a service's actual port under Settings > Configure services. The frontend
address controls browser navigation. Remote access still depends on the
service bind address, its authentication, and the existing network policies.
The controller does not configure those policies.

Automatic Git maintenance supports conventional standalone HTTPS checkouts.
Repositories with custom configuration, SSH remotes, or linked worktrees may
require their own updater. Open Stability Matrix yourself for its managed
packages. The controller does not authenticate upstream commit signers or
provide transactional rollback for package, model, or Python environment
changes. Keep a backup before maintenance. Use trusted update sources.

The Windows executable is unsigned. Verify the downloaded ZIP with
Get-FileHash -Algorithm SHA256 and compare it to a checksum obtained through
a trusted channel. Microsoft services the .NET Framework through Windows.
See SECURITY-AUDIT.md in the source release for findings and test limits.

## Startup presets and custom applications

Choose a preset beside **Start All**. The four dashboard switches edit its built-in service membership. **Manage presets** creates, duplicates, renames or removes presets. In the editor, check applications in the order you want them launched and use **Move up** or **Move down** to rearrange them. The last active preset is restored on startup. **Select default** switches to the designated default. Deleting the active preset selects the default, or the first remaining preset if you removed the default. Switching presets never stops an application. Startup automation configured in Settings stays independent of the selector.

Open **Applications → Register** to pick a local executable or a BAT or CMD script. Browse can import a local Windows shortcut to one of these targets. Review its resolved working directory and arguments under **Show advanced options**. Changes to the shortcut after import require reimporting it. Saving the registration does not launch it. Add it to a preset in **Manage presets** or use its individual Start button. Removing a registration removes it from all presets.

An ordinary EXE uses process monitoring and exact executable-path detection by default. Advanced options include an explicit child executable, port, combined process and port, optional loopback HTTP health path, readiness timeout, delay after a custom preset launch, and graceful shutdown. Port-only mode reports listener availability. Combined mode requires the configured executable to own the port. Health probes stay on loopback and do not follow redirects. A delay spaces launches and does not guarantee readiness of a dependent application.

Scripts default to **launch only**. An external script or detached child may be impossible to identify. With duplicate protection enabled, the application remembers a sent launch for the current session. Once you confirm the application has exited, use **Reset launch guard**. Configure a distinct child executable and/or port for stronger detection. Executable path alone cannot distinguish two workloads hosted by the same interpreter. An inaccessible or ambiguous process identity blocks launch where identification is required.

**Stop All** keeps its built-in service behavior. It sends a normal close request only to an eligible custom window launched by this controller with shutdown explicitly enabled. Scripts, launch-only tools, known shared runtimes, and external custom processes are excluded. A custom program can decline the request or prompt to save work.

On first use, v1.7 imports the four existing Start All selections into one Default preset. Workflow data is saved atomically to `workflows.xml` beside `settings.xml`. Existing settings are backed up before migration. Both files can be backed up together. Corrupt workflow XML is reported and retained for recovery.

### Personal testing

Extract the ZIP into a new folder. Exit the running Control Center through the tray (review its stop-on-exit preference first). From the extracted folder run `.\AIControlCenter.exe --preview` to use a separate .acc-preview test profile beside the executable. The normal single-instance lock also applies to preview runs. Keep services unmanaged during first-time setup and register a harmless local application for your first test. The preview profile isolates preferences. Starting or stopping a configured service still acts on the real machine.

The Updates tab includes AI Control Center and managed-service updates. Manual checking is the default. Choose notification, automatic download, or opt-in installation on exit. ZIP hashes verify repository-published bytes. Independent publisher signature verification is not enabled. A verified update replaces the executable and retains a backup in .acc-update. Extract the complete manual ZIP if your installation is elevated, shared, protected or requires a runtime configuration change.

Interrupted update recovery
If AIControlCenter.exe is missing, close the controller and run
.\.acc-update\UpdateWorker.exe --recover-only from this installation folder.
The helper checks the previous executable against the journal before restoring
it. Keep .acc-update intact if recovery fails. Back up the folder, verify the
previous official release ZIP, and extract it to a fresh private directory.
Keep your settings and workflows. For preview profiles, preserve .acc-preview.

The dashboard groups the active preset with Start All and Stop All. Settings groups configuration by purpose and keeps Save Settings visible while scrolling. The Credits tab recognizes ahlwen (creator) and ChatGPT (code).
