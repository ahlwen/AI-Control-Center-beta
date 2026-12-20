# AI Control Center v1.13.2 — Expanded Application Support

Open Settings > Manage Tabs to show, hide or reorder service tabs. Talemate and RisuAI are optional and hidden by default. Register custom applications on the Applications page, then choose Add tab in Manage Tabs. Apply saves the layout immediately. Restore Default Layout brings back the four standard service tabs and keeps Talemate and RisuAI hidden.

Upgrading keeps your existing layout and startup preferences. Removing a tab keeps its application registered. Before returning to an older version, back up your profile. Saving workflows in v1.11.1 can discard the new tab layout.

When Tailscale reports an unknown backend state (NoState) during exit, Close anyway leaves the VPN as it is for this exit. Stay open is the default.

<img src="assets/branding/ai-control-center-original.png" alt="AI Control Center lantern and gear emblem" width="96" height="96">

A Windows x64 desktop dashboard for SillyTavern, Ollama, ComfyUI, and Tailscale, with optional Talemate service and RisuAI desktop integration. Start the applications you need for a session, see service endpoint readiness, and open web interfaces from one window.

![Arcane Workshop dashboard](docs/screenshots/dashboard.png)

## Backup & Diagnostics

Export a portable profile, review a restore or record a troubleshooting session in Settings. [Backup, privacy and reporting guide](docs/backup-and-diagnostics.md)

## Service reliability

Offline means the controller found no verified running service or credible pending instance. Starting means it is waiting for readiness. Ready means the configured check passed. One failed check leaves a previously ready instance displayed as Ready. Two consecutive failures on the same verified instance change it to Unresponsive. A successful check restores Ready. A verified unresponsive service can still be stopped or restarted after its identity is checked again.

Port Conflict means a different or conflicting listener occupies the port. Unknown means the available information cannot establish identity. Error describes a startup or operational failure. Stopping, Not Configured and Not Installed remain distinct. Status details explain timeouts, rejected responses and tracked exits. An exit code is shown only when available. A disappearing external listener does not establish a crash. Tailscale uses connection state. Custom apps use their configured process, endpoint or launch checks. A lightweight check covers only what it observes.

In the preset editor, use “waits for” to add an optional prerequisite. Start All runs members sequentially and checks a prerequisite again before launching its dependents. A failed prerequisite skips affected dependents while independent members can continue. Cancel Startup prevents later launches and leaves started services running. The summary explains any skips. Cycles are rejected. Launch-only apps can depend on other members. Only observable members can be prerequisites. Port-only readiness identifies an available endpoint and cannot establish its owner. Existing presets retain their order and start behavior until you add rules.

The pending-process scan excludes a different executable or unrelated script before requesting working-directory access. A visible, unreadable candidate or matching relative script whose directory has changed may still block startup. A process hidden from Windows enumeration can escape detection before binding. Health and preset readiness do not authorize termination. Automatic restart, parallel startup and changes to external termination policy are deferred.

Before downgrading, exit AI Control Center and copy the entire %LOCALAPPDATA%\AIControlCenter folder to a separate location. Executable rollback leaves the profile in place. A subsequent workflow save in v1.9.1 removes dependency rules and can let a preset start without its prerequisites. Avoid running affected presets or saving workflow changes in the older version. To recover, close the controller, retain a copy of any newer edits, reinstall v1.10.0 and restore the saved workflows.xml from the matching profile. Check the rules before starting the preset. The rotating .bak file can be overwritten by later saves.

## Configuration recovery

If settings.xml or workflows.xml becomes unreadable or goes missing, review the recovery prompt. Cancel to restore your own trusted copy, or accept the proposed recovery. Automatic service starts are paused for that session. The .bak file holds the previous validated configuration. A replaced damaged primary is kept as .damaged.

## Personalization

Choose a theme in **Settings → Appearance**. Customize colors, header and background artwork, sizing, position and opacity. Use **Manage themes** to import or export a portable theme with its artwork. Existing configurations open in Arcane Workshop with their saved artwork preferences. See the [theme guide](THEMES.md).

## Install on Windows 11 x64

1. Download the Windows x64 package from GitHub Releases, or use the ZIP supplied for development testing.
2. Right-click the ZIP, choose **Extract All**, and open the extracted folder. Keep the executable and its adjacent configuration file together.
3. Run **AIControlCenter.exe**. The app uses the Windows .NET Framework 4.8 runtime and runs under your Windows account. Install separately whichever managed services you intend to use.
4. In first-time setup, choose **Scan for Installations**. For a portable or unusual location, choose **Scan drive / folder** and select its parent folder. Review the candidates, or use **Browse** to supply paths manually.
5. Enable **Manage** for each service you want, select your **Include in Start All** preferences, and choose **Finish setup**. You can revisit these choices in **Settings**.

![First-time setup with service tabs, scan controls, path fields and Start All preference](docs/screenshots/setup.png)

## Use the dashboard

**Start All** launches available, selected services. By default SillyTavern, Ollama, and Tailscale are selected. ComfyUI is available for manual startup. Changing a selection only saves a preference. **Stop All** acts on managed services regardless of their Start All selection. Stopping an AI server can interrupt a generation. Disconnecting Tailscale interrupts remote access.

The service tabs show readiness, individual controls, and logs. The controller checks the listening port and process identity before stopping an externally launched AI server. Open SillyTavern or ComfyUI in Chrome application mode or the default browser. The Tailscale tab exposes connection controls and a copyable remote SillyTavern URL. Remote access requires the service and your network to already allow it.

**Settings** includes startup and exit behavior, tray preferences, ports, service paths and timeouts. The Updates tab checks individual supported installations and asks for confirmation before applying an update. Availability depends on how each service was installed.

## Optional Talemate and RisuAI

Manage visibility and ordering in **Settings → Manage Tabs**. Talemate uses the selected Windows installation directory and startup script. Its frontend and backend ports default to 8082 and 5050. The controller checks both endpoints and keeps shutdown scoped to the process tree from its managed launcher. Talemate's own `start.bat` can install its bundled runtime and dependencies on its first run; AI Control Center does not install Talemate itself.

RisuAI is handled as a desktop application. Select `RisuAI.exe` in setup or Settings. Start All participation is opt-in. Stop first requests a normal window close and only then terminates the process launched by AI Control Center.

For test scope and the manual installed-application checklist, see [v1.13.2 release-candidate notes](docs/release-candidate-v1.13.2.md).

## Upgrade from v1.5.2

Exit the previous version through its tray menu and extract the Windows x64 ZIP. Keep AIControlCenter.exe and AIControlCenter.exe.config together. Existing production preferences load from %LOCALAPPDATA%\AIControlCenter\settings.xml. Appearance defaults to enabled at 35% intensity.

## Build, test, and package

Use 64-bit Windows PowerShell from the repository root. The build script uses the .NET Framework C# compiler and writes to `publish`. The fixture tests also need Node.js and Git on PATH.

```powershell
.\Build-Windows.ps1
.\tests\Run-Windows.ps1
.\Package-Public.ps1 -Destination ..\ArcaneWorkshop-Windows-x64.zip
```

Choose a new destination for the ZIP. The packaging script includes the executable, runtime configuration, end-user README, changelog, and license. The Windows fixture suite covers discovery, setup, service controls, frontend launching, Tailscale, and maintenance. Live VPN changes, real third-party upgrades, and hardware readings require integration testing with those installations.

## License

The controller, tests, documentation, and application screenshots are released under the [MIT License](LICENSE). See the [third-party review](docs/third-party.md) for the scope of the release.


## Security and compatibility in v1.5.1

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

Use a separate Windows user account to test with an independent profile.


The Updates tab includes AI Control Center and managed-service updates. Manual checking is the default. Choose notification, automatic download, or opt-in installation on exit. ZIP hashes verify repository-published bytes. Independent publisher signature verification is not enabled. [Update preferences, recovery, security and release guide](docs/automatic-updates.md)

The dashboard groups the active preset with Start All and Stop All. Settings groups configuration by purpose and keeps Save Settings visible while scrolling. The Credits tab recognizes ahlwen (creator) and ChatGPT (code).
