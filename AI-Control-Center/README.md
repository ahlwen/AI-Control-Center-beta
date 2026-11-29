# AI Control Center

A Windows x64 desktop dashboard for SillyTavern, Ollama, ComfyUI, and Tailscale. Start the services you need for a session, see when their endpoints are ready, and open their interfaces from one window.

![AI Control Center v1.5 dashboard showing Start All selections and an unconfigured Ollama service](docs/screenshots/dashboard.png)

## Install on Windows 11 x64

1. Open the **Releases** section of this repository. Under the v1.5 release assets, download **AI-Control-Center-v1.5-Public-Windows-x64.zip**.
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
.\Package-Public.ps1 -Destination ..\AI-Control-Center-v1.5-Public-Windows-x64.zip
```

Choose a new destination for the ZIP. The packaging script includes the executable, runtime configuration, end-user README, changelog, and license. The Windows fixture suite covers discovery, setup, service controls, frontend launching, Tailscale, and maintenance. Live VPN changes, real third-party upgrades, and hardware readings require integration testing with those installations.

## License

The controller, tests, documentation, and application screenshots are released under the [MIT License](LICENSE). See the [third-party review](docs/third-party.md) for the scope of the release.
