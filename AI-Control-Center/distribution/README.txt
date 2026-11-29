AI Control Center v1.5 for Windows x64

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
