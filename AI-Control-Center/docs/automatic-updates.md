# Automatic application updates

Version 1.8 introduces self-update for portable Windows x64 installations. Install 1.8 manually when upgrading from 1.7. **Settings â†’ AI Control Center updates** shows the installed version, available version, release notes, progress and installation controls. Managed-service maintenance remains a separate feature.

| Preference | Behavior |
| --- | --- |
| Manual checks only (default) | Check for updates, download, then approve Install and restart. |
| Automatically check and notify | Check after startup and every 24 hours while open. Show a tray notification for a newer stable release. |
| Download and ask before installing | Download and verify the package automatically. Installation requires the Install and restart action. |
| Download and install on exit | Requires explicit opt-in. A true user exit installs a fully staged update. Minimize-to-tray keeps the controller running. A hidden startup check exits after the new version confirms readiness. |

Use a local, private, writable installation directory and run as a standard user. Automatic install requires at least 100 MiB of free space. A manual download remains available for protected, shared, elevated or incompatible installations. Failed checks can be retried from Settings. Automatic checks use GitHub's public latest stable release endpoint without credentials. The latest designation must point to the intended stable version. GitHub outages, authorization errors and rate limits do not trigger a fallback download from another site.

## What happens on installation

The controller streams into a temporary file, checks the package against the named checksum and GitHub's asset digest, and validates the archive and embedded x64 assembly. A temporary copy of the current executable under `.acc-update` runs in helper mode under the same Windows account. The helper waits for the controller to exit, takes an exclusive transaction lock, rechecks the current official release online, and validates the staged bytes again. If GitHub is unavailable at installation time, the update stops.

The helper atomically replaces only `AIControlCenter.exe`, retaining the previous executable. The adjacent runtime configuration must already match the package exactly. README, license and changelog files from the original extraction stay in place. Open release notes in Settings or extract the full manual ZIP for updated documentation. A future format or runtime configuration change needs a manual upgrade.

An update-specific exit skips Stop on Exit and Tailscale disconnect. The restarted controller skips automatic service starts. Existing services continue independently. Process handles and session-only launch guards are in memory. Monitorable external services can be rediscovered. Check launch-only applications before starting them again after a restart.

The new process must create its real main form, initialize service monitoring, and signal readiness within 60 seconds. The helper restores the previous executable if startup fails.

### Recovering an interrupted update

The helper flushes a journal with both executable hashes, copies and verifies the previous executable in `.acc-update/previous.exe`, and only then replaces the application. Recovery accepts an absent target or the exact recorded replacement. If the installed file already matches the original hash, it can finish without a backup. Otherwise it copies the backup, verifies the copy against the journal, restores it beside the existing runtime configuration and checks the installed bytes before removing the journal. The backup survives recovery.

If the controller is present, launch it to resume recovery. If the executable is missing, close all controller instances and run the following from PowerShell in the installation folder:

```powershell
& '.\.acc-update\UpdateWorker.exe' --recover-only
```

The standalone helper uses the installation containing its own staging directory, takes the install lock and performs recovery offline. It leaves the controller closed. Launch the restored executable normally. If interrupted, run the same command again.

If recovery reports a lock, close the process using the file and retry. For a missing helper, invalid journal, mismatched backup or unknown installed file, keep the entire installation and staging folder intact. Copy them to a private backup location. Obtain the previous working version from the official release, verify its ZIP checksum and extract it to a fresh private folder. Launch the verified executable there using the same profile mode. For a preview, copy the preserved `.acc-preview` folder before launching with `--preview`. Keep all settings and workflow XML files. Never launch an unverified backup or remove the journal to force a rollback.

## Trust and signing

Only the fixed official repository's HTTPS API and expected release asset paths are accepted. Asset redirects are limited to the specified GitHub delivery hosts. The client rejects unsupported tags, drafts, prereleases, non-increasing versions, ambiguous assets, missing digests, oversized responses, invalid ZIP layouts, changed runtime configuration and unexpected assemblies. File extraction uses predetermined local names. No executable command, path or URL from release notes is interpreted.

The SHA-256 sidecar and the API digest verify that the delivered bytes match the published asset. Both trust the same repository. An attacker controlling the repository can publish a malicious executable with matching hashes. The client does not verify an independent publisher signature. It also assumes a trustworthy Windows account, OS and installation directory.

GitHub artifact attestations are a possible no-paid-certificate option for public repositories. Adopting them would require a reviewed signing workflow and client verification bound to this repository and workflow identity. An independently held offline signing key is another option and requires a maintainer-controlled key, backup and rotation procedure. Neither verification scheme is enabled in 1.8. No signing key or authentication token ships in the application.

## Preparing a future release

1. Set the assembly version, file version, visible version and manifest consistently. Use a three-part stable tag such as `v1.8.1` with assembly revision zero. Keep the update handshake compatible.
2. Run `tests/Run-Windows.ps1` and `tests/Run-Updates.ps1` on Windows. Run the UI and migration smoke tests as appropriate.
3. From the project directory, run `.\Prepare-Release.ps1 -Tag v1.8.1 -Destination .\release-assets` into an empty folder. Alternatively, manually dispatch **Prepare Windows release assets** on the intended ref once that workflow is present on the default branch. Its read-only repository token builds and uploads a workflow artifact. It cannot create or publish a release.
4. Review the exact ZIP and checksum. Upload the inner ZIP and its adjacent ASCII SHA-256 file to a draft GitHub release. The names must be `AI-Control-Center-vX.Y.Z-Windows-x64.zip` and that filename plus `.sha256`. The checksum line is lowercase hex, two spaces, and the ZIP filename. GitHub supplies the asset digest, size, state, tag and release notes as update metadata. No separately editable manifest is needed.
5. After maintainer approval, merge, target the approved commit, publish as a stable release, mark it Latest, and compare GitHub's displayed SHA-256 with the local file. Installed clients ignore drafts. Keep manual Windows downloads available.

## Testing the development build

Extract into a new private directory. Exit the running controller first, taking account of its stop-on-exit preferences. Run `.\AIControlCenter.exe --preview`. This version keeps preview settings and presets under `.acc-preview` beside the preview executable. Standard launches retain the existing production profile. Leave services unmanaged to explore the UI without controlling your real servers. A draft v1.8.0 cannot be installed through the public stable feed. The dedicated tests exercise a private local v1.8.0-to-v1.8.1 upgrade without publishing test tags or releases.

