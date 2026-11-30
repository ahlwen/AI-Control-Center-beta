# AI Control Center

<img src="assets/branding/ai-control-center-original.png" alt="AI Control Center lantern and gear emblem" width="96" height="96">

A Windows x64 desktop dashboard for SillyTavern, Ollama, ComfyUI, and Tailscale. Start the services you need for a session, see when their endpoints are ready, and open their interfaces from one window.

![AI Control Center v1.5 dashboard showing Start All selections and an unconfigured Ollama service](docs/screenshots/dashboard.png)

## Install on Windows 11 x64

1. Open the **Releases** section of this repository. Under the v1.5.2 release assets, download **AI-Control-Center-v1.5.2-Public-Windows-x64.zip**.
2. Right-click the ZIP, choose **Extract All**, and open the extracted folder. Keep the executable and its adjacent configuration file together.
3. Run **AIControlCenter.exe**. The app uses the Windows .NET Framework 4.8 runtime and runs under your Windows account. Install separately whichever managed services you intend to use.
4. In first-time setup, choose **Scan for Installations**. For a portable or unusual location, choose **Scan drive / folder** and select its parent folder. Review the candidates, or use **Browse** to supply paths manually.
5. Enable **Manage** for each service you want, select your **Include in Start All** preferences, and choose **Finish setup**. You can revisit these choices in **Settings**.

![First-time setup with service tabs, scan controls, path fields and Start All preference](docs/screenshots/setup.png)

## Use the dashboard

**Start All** launches available, selected services. By default SillyTavern, Ollama, and Tailscale are selected. ComfyUI is available for manual startup. Changing a selection only saves a preference. **Stop All** acts on managed services regardless of their Start All selection. Stopping an AI server can interrupt a generation. Disconnecting Tailscale interrupts remote access.

The service tabs show readiness, individual controls, and logs. The controller checks the listening port and process identity before stopping an externally launched AI server. Open SillyTavern or ComfyUI in Chrome application mode or the default browser. The Tailscale tab exposes connection controls and a copyable remote SillyTavern URL. Remote access requires the service and your network to already allow it.

**Settings** includes startup and exit behavior, tray preferences, ports, service paths and timeouts. The maintenance section checks individual supported installations and asks for confirmation before applying an update. Availability depends on how each service was installed.

## Upgrade from an earlier version

Exit the previous version through its tray menu. Configured shutdown-on-exit actions apply. Extract the new release and replace the executable and adjacent configuration file. On the same Windows account your preferences carry over from `%LOCALAPPDATA%\AIControlCenter\settings.xml`. Moving the application folder does not move your settings.

## Build, test, and package

Use 64-bit Windows PowerShell from the repository root. The build script uses the .NET Framework C# compiler and writes to `publish`. The fixture tests also need Node.js and Git on PATH.

```powershell
.\Build-Windows.ps1
.\tests\Run-Windows.ps1
.\Package-Public.ps1 -Destination ..\AI-Control-Center-v1.5.2-Public-Windows-x64.zip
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
