AI Control Center v1.5.1 for Windows x64

Extract all files to a folder of your choice, then run AIControlCenter.exe.
Windows 11 x64 supplies the .NET Framework runtime. No build tools are needed.
Install any AI services you want to use separately.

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

Upgrading or moving
Exit the running Control Center through the tray menu, taking your configured
shutdown-on-exit options into account. Copy the extracted executable and its
.config file together into your chosen folder. On the same Windows account,
existing preferences are loaded from %LOCALAPPDATA%\AIControlCenter\settings.xml.
On another PC or account, use setup to select that computer's installations.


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
