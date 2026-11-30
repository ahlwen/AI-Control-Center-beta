**AI-Assisted Development Disclaimer**

AI Control Center was developed using ChatGPT with my guidance, feedback, and hands-on testing. I am not a professional programmer. This project was originally created for personal use and is being shared freely with the community. Bugs and compatibility issues may exist. Anyone interested in improving, modifying, or continuing development is welcome to do so under the MIT license. This application has undergone functional testing but has not received an independent security audit. Users are encouraged to review the source code before use. Contributions, security reviews, and improvements from experienced developers are welcome.

# AI Control Center

<img src="AI-Control-Center/assets/branding/ai-control-center-original.png" alt="AI Control Center lantern and gear emblem" width="96" height="96">

**A lightweight Windows dashboard for managing your local AI environment.**

AI Control Center simplifies the process of running multiple local AI services by bringing them together into a single, easy-to-use application.

Originally developed as a personal utility to eliminate the inconvenience of manually launching and managing multiple AI services, it is now available to the community as a free, open-source application.

## Interface refinements in v1.8.1

The dashboard groups startup presets with service controls. The Updates tab brings application and service updates together, Settings keeps Save Settings visible, and Credits recognizes ahlwen and ChatGPT.

## Automatic Updates in v1.8.0

Version 1.8.0 introduced stable-release notifications and verified portable updates. See the [update and recovery guide](AI-Control-Center/docs/automatic-updates.md).

## Workflow Management in v1.7.0

Organize your built-in services and local Windows applications into named startup presets. See the [workflow and registration guide](AI-Control-Center/README.md#startup-presets-and-custom-applications) for migration, monitoring modes and preview testing.

## Download

[Download AI Control Center — Windows x64](https://github.com/ahlwen/AI-Control-Center-beta/releases)

**Current release:** [v1.8.1 - Interface Refinements](https://github.com/ahlwen/AI-Control-Center-beta/releases/tag/v1.8.1)

## Recommended Installation Location

For automatic updates to work securely, install AI Control Center in a private directory accessible to your Windows user account.

Recommended location:

`%LOCALAPPDATA%\AIControlCenter`

If the updater reports **"Other accounts have write access"**, your installation directory does not meet its security requirements.

To resolve this:

1. Exit AI Control Center completely.
2. Move the application and its configuration files into a private installation directory.
3. Launch AI Control Center from the new location.
4. Retry the update.

Alternatively, you can manually install updates using the ZIP provided on the GitHub Releases page.

This security safeguard is intentional and helps protect the application against unauthorized executable modifications.

## Supported Services

| Service | Function |
|---|---|
| SillyTavern | AI chat and roleplaying interface |
| Ollama | Local language model hosting |
| ComfyUI | AI image generation |
| Tailscale | Secure remote connectivity |

Services are installed separately. AI Control Center manages your existing installations.

## Features

- **Unified Dashboard** — Monitor and manage your AI services from one interface.
- **Automatic Installation Discovery** — Scan your computer for supported AI services.
- **Custom Installation Paths** — Support for standard, portable, and custom installation directories.
- **Individual Service Controls** — Start and stop services independently.
- **Customizable Start All** — Choose which services launch together using individual dashboard toggles.
- **Stop All** — Shut down all managed services.
- **External Process Detection** — Detect supported services started outside AI Control Center.
- **Tailscale Integration** — Launch, connect, disconnect, and monitor Tailscale.
- **Remote Access** — Easily copy your remote SillyTavern address for use on other devices.
- **System Tray Integration** — Keep the application accessible without cluttering your desktop.
- **Service Logging** — Monitor service output and troubleshoot startup problems.
- **Persistent Settings** — Automatically retain your configuration and preferences.
- **Guided First-Time Setup** — Quickly configure your environment on a new installation.

## Installation

1. Download the Windows x64 ZIP from the Releases page.
2. Extract the ZIP to a directory of your choice.
3. Launch `AIControlCenter.exe`.
4. Use the automatic installation scanner or manually configure your service paths.
5. Select which services you want included in Start All.

Keep `AIControlCenter.exe.config` alongside the executable. Use a trusted local folder and run as your normal Windows user. Verify the ZIP checksum before upgrading. The scanner finds installations; enter any custom listening port yourself. Review the [security and compatibility notes](AI-Control-Center/README.md#security-and-compatibility-in-v151).

You do not need to install every supported service. AI Control Center can manage whichever services you have available.

## System Requirements

- Windows 11 x64
- Required Windows .NET Framework runtime
- At least one supported AI service installed separately

Hardware requirements for individual AI services depend on their respective applications and models.

## Design Philosophy

AI Control Center is designed to remain lightweight, practical, and unobtrusive.

It is not intended to replace SillyTavern, Ollama, ComfyUI, or Tailscale. Instead, it provides a convenient way to manage these independent applications together.

The goal is simple: spend less time managing your AI environment and more time actually using it.

## Development Status

AI Control Center is currently in public beta.

Version 1.5.1 passed 78 isolated Windows checks. A separate migration test preserved existing settings. The [AI-assisted security review](AI-Control-Center/SECURITY-AUDIT.md) identifies the remaining risks and live scenarios that still require testing.

Testing across additional Windows installations is ongoing. Some live service operations and hardware-specific behaviors have not yet been independently verified.

## Feedback and Bug Reports

Feedback, suggestions, and bug reports are welcome.

When reporting an issue, please include:

- AI Control Center version
- Windows version
- Affected service
- Description of the problem
- Steps to reproduce the issue
- Relevant screenshots or logs, with personal information removed

Please use the repository's Issues section.

## License

AI Control Center is free and open-source software released under the MIT License.

## Disclaimer

AI Control Center is an independent project and is not officially affiliated with SillyTavern, Ollama, ComfyUI, or Tailscale.

All third-party applications remain subject to their respective licenses and terms.

---

Built out of a desire to make local AI just a little less complicated.

## Screenshots

### Main Dashboard

<img width="1000" alt="Dashboard" src="AI-Control-Center/docs/screenshots/dashboard.png" />

### First-Time Setup

<img width="850" alt="Setup" src="AI-Control-Center/docs/screenshots/setup.png" />

![Downloads](https://img.shields.io/github/downloads/ahlwen/AI-Control-Center-beta/total)
