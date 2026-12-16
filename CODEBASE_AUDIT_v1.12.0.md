# AI Control Center v1.12.0 codebase audit

[Source at main and v1.12.0](https://github.com/ahlwen/AI-Control-Center-beta/tree/7490357ad07185bc9bc6acc8fafa9bd901a39bbd) · `7490357ad07185bc9bc6acc8fafa9bd901a39bbd`

## Executive assessment

The application has useful safety boundaries around process identity, profile writes and executable replacement. The largest remaining risks are inconsistent decisions across UI actions, incomplete recovery states and two different paths to a Windows build. Keep the current application and storage formats. First make the runtime use only accepted settings, fix launch state transitions and test interruption at every restore boundary. There is no evidence here that calls for an emergency release or wholesale rewrite.

|Critical|High|Medium|Low|Total|
|---:|---:|---:|---:|---:|
|0|5|10|4|19|

**Top five by practical impact**

1. AUD-001 — Edits can change shutdown behavior even when saving fails.
2. AUD-002 — A launch-only registration can remain locked until restart.
3. AUD-003 — Stop All can disconnect remote access after an incomplete stop without showing a combined result.
4. AUD-004 — A restore interrupted during cleanup can offer a retry that cannot work.
5. AUD-005 — The full Windows release checks are tied to the old feature branch. The manual preparation path rebuilds after testing.

## Evidence and limits

This is a static review. The GitHub tree contains 158 files. I checked 140 text blobs against their Git object IDs, inventoried 18 binary assets by path and object ID, and distinguished the root project from the 69 files under `AI-Control-Center/`. I traced entry points, event subscriptions, XML and data contracts, profile and update transitions, build inputs, scripts, test doubles and assertions. Line numbers below are one-based in the pinned tree. Paths start at the repository root unless qualified. The root has 31 C# sources and 14 files contributing to MainForm. The project explicitly selects its compilation inputs.

[Windows run 49730633347](https://github.com/ahlwen/AI-Control-Center-beta/actions/runs/49730633347) passed for `2dd9418cf045e60b71996ce8789e86246a05d74c`. Its Git tree and the merge tree are both `3096a296ed8113f2e594aa8392b810eaaf6400b0`. This supports using the existing Windows results, including the simulated v1.11.1 upgrade and rollback, as baseline evidence. The developer also reported successful Windows 11 service and layout checks. I did not run the application, execute fixtures, access personal profiles, perform an update or repeat those tests. A real installed upgrade and rollback are outside this evidence.

**Confidence** describes the evidence for the issue. Confirmed means a reachable code path or directly observed repository fact. Likely means the impact depends on operating conditions. Possible means a specific timing or workload still needs reproduction. Severity reflects practical harm and reach. Difficulty estimates one focused change with tests. Regression risk estimates how easily that change could disturb existing behavior.

## Architecture and safeguards

|Area|Flow and boundary worth preserving|
|---|---|
|Boot and exit|Program.Main dispatches worker modes, gates the instance with a mutex, checks the installer journal, then reviews restores and file recovery before constructing the form. Shown suppresses automatic service startup during recovery and update restarts. Tray hiding, update handoff and ordinary shutdown have distinct meanings. See AIControlCenter.cs:118–130,305–345, Lifecycle.cs:532–563 and UpdatePanel.cs:91–99.|
|WinForms and tabs|The UI is built in code. TabManager edits a copy. WorkflowUI saves and rebinds. ServiceTabs reuses built-in pages, retains dedicated Tailscale controls, keys custom views by registration ID, appends utility pages, preserves selection when possible, updates overflow navigation and disposes obsolete custom views. See TabManager.cs:11–37,139–180, WorkflowUI.cs:19–22,46–56 and ServiceTabs.cs:20–40,74–117. Hiding a page must never imply service shutdown.|
|Profiles and presets|Workflows.cs:59–98,107–178 keeps dependency order separate from tab order. Missing layout defaults to built-ins. Normalization keeps the first valid entry, skips stale IDs and appends missing built-ins. Invalid preset references deliberately fail validation. ProfileFiles.cs:48–116,119–200 uses exclusive access, revision checks, flushed and validated staging, backups, damaged copies and reviewed recovery. Preserve older backup names and two-file setup replay.|
|Processes and networking|Installations.cs:18–98 discovers candidates. Workflows.cs:26–48 distinguishes stored configuration from launch-time checks. WorkflowRuntime.cs:43–125 shares observation and actions between Applications and custom tabs. Lifecycle.cs:35–106,348–362,433–515 uses local probes, constrained batch arguments and fresh identity checks before stopping. Preserve the distinction between a launcher, a listening process and an owned window.|
|Tailscale|Tailscale.cs:71–86,113–143,158–188,191–242 separates probes, changes and exit decisions. VpnDesktop.cs:44–51 deals with Windows service state. A timeout leaves an outstanding change tracked to avoid a second command. Unknown status requires a decision. Treat this as a deliberate ownership safeguard.|
|Themes and diagnostics|Personalization.cs:25–53 and VisualTheme.cs:58–95,126–138 handle fallback, bounded images and staged theme writes. SupportReport.cs:25–36,54–70,95–106 and SupportUI.cs:51–65,103–159 use structured events, section review, hardware filtering and explicit consent for private exports. Debug rows also appear in the Markdown and JSON when selected. Treat the entire archive as sensitive.|
|Self-update|ReleaseFeed.cs:35–55,68–120 checks release metadata, transfer constraints, GitHub digest and checksum. UpdateInstall.cs:40–89,108–177 restricts execution context and package contents, verifies copies and uses journal recovery. Keep software replacement separate from profile restoration. Maintenance.cs:79–206 updates external tools under different rules.|

### Defensive review

The relevant trust decisions are selecting local programs, accepting a portable profile and trusting the release publisher. A valid local path cannot establish publisher identity. EXE arguments and batch arguments have different semantics. Preserve shortcut validation, local-file checks, command restrictions, XML reader limits (Safety.cs:12–43,80–89), archive name and expansion checks (PortableProfile.cs:105–139), and review before activation. Integrity values from the release account share one trust source. They detect mismatches but do not independently authenticate a publisher. Protect release access and retain review of the exact artifact digest. No evidence of compromised packages or exposure of actual user data was found. No live security testing was performed.

## Critical

No confirmed critical issue met the threshold. In particular, the recovery problem below retains an undo path when the previous snapshot is valid. Permanent profile loss was not demonstrated.

## High Priority

### AUD-001 — Settings can take effect before a successful save

**High · Confirmed · Difficulty Medium · Regression High**

**Evidence.** AIControlCenter.cs:238–255, AddTextSetting and AddCheckSetting invoke setters on every edit. Save catches validation or write errors and returns without reverting the shared settings. Lifecycle.cs:537–554, OnClosing reads MinimizeToTray and StopOnExit from that object. Configure passes it to Setup (AIControlCenter.cs:276–292, Setup.cs:27), which copies it for the paired save in ProfileFiles.cs:119–130.

**Impact.** Checking Stop on exit and closing without saving can stop servers. A failed save leaves the same exposure. Completing setup can also persist unrelated pending edits.

**Action and verification.** Bind these fields to a draft, validate and persist it before applying changes. Keep explicitly live theme and workflow actions separate. Test unchecked → checked → close, rejected validation, revision conflict, setup while dirty and successful save. Verify both disk contents and the shutdown decision.

### AUD-002 — Launch-only registrations stay locked after exit

**High · Confirmed · Difficulty Small · Regression Medium**

**Evidence.** WorkflowRuntime.cs:101–113, StartCustomCore sets Requested and Sent. ObserveCustomCore disposes the exited launcher then returns for launch-only apps at lines 48–59, bypassing the normal Requested resets at 87–95. WorkflowUI.cs:104–116,132–137, WireAppActions resets Sent and CanStart. ManageApp still rejects Requested. With detection disabled, reset is hidden and the Sent check also applies.

**Impact.** A user can follow the instructions to clear the guard and still be unable to edit or remove the registration in that session. Removing its tab alone does not repair the state.

**Action and verification.** Limit readiness timestamps to monitored launches. Separate the optional launch guard from live ownership when checking edits. Exercise successful launch, exit, guard reset, edit and removal for both detection settings and automatic script mode. Preserve refusal while an owned process is alive.

### AUD-003 — Stop All loses failure information before VPN disconnect

**High · Confirmed · Difficulty Medium · Regression High**

**Evidence.** AIControlCenter.cs:161 wires Stop All. Lifecycle.cs:514–529, StopGroup collects failures, but StopAllManaged ignores its Boolean and proceeds to ChangeVpn(false) when managed and available. OnClosing at 547–552 checks the result but directs users to service tabs that can be hidden. WorkflowRuntime.cs:116–125 returns false on a refused or timed-out window close.

**Impact.** A server may still be running when remote access goes away. Users may have to find a hidden page to identify what failed. This applies to reported failures. Intentionally unmanaged applications are a separate case.

**Action and verification.** Carry failed service names and reasons to an always-visible summary. On partial failure offer an explicit disconnect choice before dropping connectivity. Test refused closure, hidden pages, missing CLI, successful stop and explicit exit with a fake VPN adapter.

### AUD-004 — Restore cleanup can leave a broken retry choice

**High · Possible · Difficulty Medium · Regression High**

**Evidence.** PortableProfile.cs:146–181, Finish validates the old snapshot, promotes themes and both documents, then deletes restore.pending before restore.active. SupportUI.cs:70–85, RestoreGate treats an active marker as interrupted and reads the pending file on Yes. AIControlCenter.cs:324–328 offers that retry. tests/SupportChecks.cs:64 interrupts after theme promotion, earlier than this boundary.

**Impact.** An interruption or failed second deletion leaves an active marker without a retry payload. Retrying cannot read it. Undo can still restore previous-profile.accbackup, potentially discarding an already completed restore. No actual interruption was observed.

**Action and verification.** Recognize the active-only state explicitly. Validate installed data and offer safe completion or verified undo with a clear explanation. Avoid simply reversing the deletes, which would make a staged restore appear new. Inject failures around each promotion and cleanup, restart twice, and check profile hashes, undo and automatic-start suppression.

### AUD-005 — Windows release paths provide different guarantees

**High · Confirmed · Difficulty Medium · Regression Medium**

**Evidence.** .github/workflows/windows-test-build.yml:3–14,48–114 restricts even manual execution to the feature ref, uses Run-CIUpdates, packages tested output and pins the candidate and prior release. .github/workflows/prepare-windows.yml:3–28 runs a smaller suite and calls Run-Updates directly, then Prepare-Release.ps1:7 rebuilds without UseExistingBuild. tests/Run-CIUpdates.ps1:1–33 handles elevated runners. UpdateInstall.cs:40–42 rejects elevation.

**Impact.** Main and future pull requests lack equivalent automatic evidence. A manual preparation can encounter a privilege mismatch or package different bytes from those tested. The successful v1.12.0 run used the fuller path.

**Action and verification.** Reuse one Windows build and test sequence across PRs and preparation. Parameterize candidate and prior version with explicit checks. Package once, compare the archived executable hash to the tested output and retain the standard-user fixture. Validate with an artifact-only run and a deliberately mismatched version in isolation.

## Medium Priority

### AUD-006 — The migration fixture bypasses the startup decision

**Medium · Confirmed · Difficulty Small · Regression Medium**

**Evidence.** tests/Verify-Migration.ps1:5–28 invokes the MainForm constructor directly and checks the pre-v1.4 backup only if present. Program.Main in AIControlCenter.cs:322–332 first calls ProfileFiles.Review. For settings alone, ProfileFiles.cs:147–151,168–198 can recreate missing workflows from legacy flags after approval. Dashboard.cs:74 runs its migration only if workflows are still missing.

**Impact.** The fixture can pass while production users see a different prompt, backup set and startup decision. Workflows.Default (Workflows.cs:141–145) still maps the legacy flags. No lost membership was demonstrated.

**Action and verification.** Keep the constructor test as a narrow compatibility test. Add the real gate sequence in a disposable profile with approve, decline, missing file, damaged file and second startup. Assert required backup existence, member IDs, default tabs and startup suppression for each case.

### AUD-007 — Negative archive checks can pass for the wrong reason

**Medium · Confirmed · Difficulty Small · Regression Low**

**Evidence.** tests/SupportChecks.cs:15–16,32–35,74–82, Reject accepts every exception. In the oversized XML case, Archive writes the same 262145 bytes to format.txt first, then both XML files and large.dat. PortableProfile.cs:16,118–123, Read rejects format.txt above 8192 bytes before it reaches either XML entry. The extra name is also independently invalid.

**Impact.** A broken XML size check or unrelated file failure can leave the suite green.

**Action and verification.** Start with a valid archive, vary one property, and check the expected validation category. Exercise valid XML immediately below, at and above the limit with consistent metadata. Keep a separate unexpected-name case. Fail the fixture on environmental errors.

### AUD-008 — Restore consent omits consequential settings

**Medium · Confirmed · Difficulty Small · Regression Low**

**Evidence.** SupportUI.cs:13–47, ReviewProfile displays custom paths, arguments and health paths, then asks the user to trust monitoring settings. It shows preset counts. Workflows.cs:14–25,34–48 includes mode, port, Detect, AllowClose, delay and timeout. WorkflowRuntime.cs:54–79 uses those choices.

**Impact.** A user moving a legitimate backup between PCs cannot fully check what will be monitored or eligible for closing from the confirmation screen. Startup is paused for the first session and ownership checks still apply.

**Action and verification.** Show a read-only summary of effective monitoring, close policy and default preset members before approval. Reuse existing objects and avoid exposing private arguments in diagnostics. Compare preview against the restored plan for launch-only, port and owned-window cases.

### AUD-009 — Maintenance can hold the busy state indefinitely

**Medium · Likely · Difficulty Medium · Regression High**

**Evidence.** Maintenance.cs:29–60, Command limits the Git remote listing to 30 seconds and otherwise awaits WaitForExit without a deadline. Maintain at 244 onward awaits the operation. Lifecycle.cs:226–234,539–540, Run resets busy on completion and OnClosing rejects ordinary exit during a busy operation.

**Impact.** A stalled child can prevent service actions and ordinary close even though the UI message pump continues. The controller cannot safely assume an interrupted installation is reversible.

**Action and verification.** Bound read-only checks first. For mutating steps show elapsed time and offer a safe wait or documented recovery decision. Avoid automatically terminating installers. Use a fixture that stalls before and during a write and verify re-entry and close behavior.

### AUD-010 — Form shutdown has more than one background lifetime

**Medium · Possible · Difficulty Medium · Regression Medium**

**Evidence.** Lifecycle.cs:235–243,532–548, Tick awaits poll and then independently awaits RefreshGpu. Closing drains poll only. AIControlCenter.cs:297–299 updates controls after asynchronous work, including in the fallback. Lines 118–130 cancel other work. The refresh timer is stopped and tray hidden at Lifecycle.cs:534. UpdatePanel.cs:52–55 explicitly disposes its daily timer. ServiceTabs.cs:26–27 explicitly disposes retained pages.

**Impact.** A delayed GPU continuation can overlap disposal. Timer, tray and process resources can survive until collection or process exit. A persistent leak or crash has not been reproduced.

**Action and verification.** Track GPU work through shutdown, guard post-await UI updates and centralize disposal of form-owned timers, notification icon and process wrappers. Detach output handlers when relinquishing ownership. Never kill a service solely to dispose its wrapper. Repeat open/close with delayed GPU output, tray hiding and leave-running mode while recording handles.

### AUD-011 — Serial monitoring repeats machine-wide queries

**Medium · Likely · Difficulty Medium · Regression High**

**Evidence.** AIControlCenter.cs:119–120 sets a 2.5-second timer. Lifecycle.cs:38–59,192–204,235–240 sequentially inspects services, VPN and custom apps and skips overlap. WorkflowRuntime.cs:32–40,61–79,128–136 enumerates by process name and queries ports per applicable registration. Identity.cs:42–65, Listeners reads IPv4 and IPv6 TCP tables for one port at a time.

**Impact.** Multiple port monitors repeat native enumeration. Slow probes delay later applications even when their own checks are fast. The interval is not a freshness guarantee.

**Action and verification.** Measure pass duration, table reads and age of the last displayed sample at 1, 10 and 50 registrations with a slow endpoint. If material, share a read-only table snapshot within one passive pass. Always recheck identity for launch, stop and ownership changes. Test PID reuse and cancellation.

### AUD-012 — Redirected output competes with the UI message pump

**Medium · Likely · Difficulty Medium · Regression Medium**

**Evidence.** Lifecycle.cs:390–394 subscribes to both output streams. AIControlCenter.cs:301–302, Log uses synchronous Invoke per line, appends to the control and replaces a large substring after 90,000 characters. A hidden service still has its log control.

**Impact.** A noisy server can consume UI time and delay draining its pipes. The text bound helps memory use but leaves per-line dispatch overhead.

**Action and verification.** Measure input latency and retained lines under burst output. If needed, drain bounded batches on the UI thread with at most one scheduled flush, a clear truncation indicator and safe disposal. Verify hidden tabs, simultaneous streams and form close.

### AUD-013 — Service decisions depend on presentation controls

**Medium · Confirmed · Difficulty Large · Regression High**

**Evidence.** AIControlCenter.cs:73–89,296 places process state and buttons in Service and formats endpoint details in SetState. Lifecycle.cs:208–222, ControlsForState computes group availability from enabled buttons and checked switches. StartPresetMember at 279–290 returns s.Detail.Text on failure. ServiceTabs.cs:20–28,74–108 keeps built-in views alive across layout changes.

**Impact.** Changing captions, disabling a control for a dialog or later deferring view creation can affect preset reporting or command availability. This is a coupling cost. The current hidden-page implementation preserves the controls.

**Action and verification.** Begin with a small result containing status and reason. Compute eligibility from runtime state and membership. Let both buttons and preset reporting consume these values. Compare identical actions for visible, hidden and reordered pages before moving any process code.

### AUD-014 — Legacy membership mapping depends on multiple positional arrays

**Medium · Confirmed · Difficulty Medium · Regression High**

**Evidence.** Dashboard.cs:14–15,27–32,44–60 pairs keys with XML names, flags and captions. AIControlCenter.cs:282–288, Configure pairs another Boolean array with serviceKeys. Workflows.cs:109–115,141–145 uses a different order for BuiltIns and corresponding flags. WorkflowUI.cs:46–54 mirrors membership back into settings.

**Impact.** The existing arrays align within their respective call sites. A future insertion or reorder in only one place could silently apply a legacy preference to a different service.

**Action and verification.** Map legacy flags by explicit service key in one helper. Keep default display order and dependency order separate. Exercise all 16 combinations through legacy import, setup and save with tabs independently permuted.

### AUD-015 — A second historical application tree obscures build ownership

**Medium · Confirmed · Difficulty Small · Regression Low**

**Evidence.** AI-Control-Center/AIControlCenter.cs:16–19 and AI-Control-Center/Workshop.cs:13 identify v1.9.0. The nested project has separate code, tests and build files. The root AIControlCenter.csproj:6–13,24–31 selects root sources and branding explicitly. The old tree is outside this compile list.

**Impact.** Recursive searches mix different implementations. A contributor can open the wrong project or diagnose an already changed behavior. The current root release does not compile both copies.

**Action and verification.** Identify external consumers first. Document the canonical project and scope automation to it. Preserve the historical tree until its provenance and distribution use are settled. Compare root compile and packaging inputs before any later archive decision.

## Low Priority

### AUD-016 — Two unused method candidates

**Low · Confirmed · Difficulty Small · Regression Low**

**Evidence.** MainForm.ParsePort in AIControlCenter.cs:256 and Identity.OllamaPath in Identity.cs:132–142 occur only at their declarations in the active application, tests and scripts. Neither is a framework override, event subscription, serialized member or named reflection target. Installations.cs:18–26,144 resolves Ollama through configured roots or Discovery.OnPath.

**Impact.** The older path search and parsing helper suggest alternative policies to maintainers.

**Action and verification.** These are the only high-confidence dead methods identified within repository scope. Before separate removal, check external reflection consumers of the internal helper, compile the root project and run setup, executable-discovery and port-validation tests. Do not change the active lookup policy.

### AUD-017 — UI captures assume default page positions

**Low · Confirmed · Difficulty Small · Regression Low**

**Evidence.** tests/Verify-UI.ps1:23–33,50 selects indices 0, 5 and 4 and labels captures Applications or Settings. ServiceTabs.cs:74–105 appends utilities after a variable set of pages. tests/WorkflowChecks.cs:16–54 and tests/Integration.cs:154 exercise layout behavior separately.

**Impact.** The default fixture can keep passing while a customized fixture selects or captures the wrong page. This is a test assumption, independent of production navigation.

**Action and verification.** Select pages by stable reference and assert identity before capture. Retain one independent default-order assertion. Repeat with all built-ins hidden and several custom pages.

### AUD-018 — Resizing repeatedly repaints the wallpaper

**Low · Likely · Difficulty Small · Regression Low**

**Evidence.** Personalization.cs:29–36,118, RefreshWallpaper disposes the previous image, allocates a full-size bitmap and draws it on each SizeChanged when artwork is active.

**Impact.** Large windows and continuous resizing may produce GDI allocation churn. Disposal is already present.

**Action and verification.** Profile drag-resize at high DPI. Coalesce redraws only if frame latency or allocation counts justify it. Check final dimensions, intensity changes, disabled artwork and disposal.

### AUD-019 — Preset edits rebuild unrelated navigation lists

**Low · Confirmed · Difficulty Small · Regression Medium**

**Evidence.** WorkflowUI.cs:19–22,46–56, SaveWorkflows calls BindWorkflows, which repopulates lists and invokes RenderServiceTabs. ServiceTabs.cs:74–117 avoids replacing an unchanged page sequence but still rebinds custom views and clears and refills the picker.

**Impact.** Membership-only edits perform avoidable UI work, especially with long lists. No visible slowdown was measured.

**Action and verification.** Count rebinding and selection events before optimizing. Skip picker population when page identities and captions match. Exercise renames, removed registrations, live reorder and overflow selection to prevent stale labels.

## Retention decisions and test coverage

The dead-code review combined source and script searches with checks for indirect entry points. The following are exclusions from AUD-016, not additional findings.

|Candidate|Disposition and confidence|
|---|---|
|Identity.PendingServer, Identity.cs:188|Confirmed fixture use in tests/ReliabilityChecks.cs:392–399. Retain until equivalent production-path tests replace those assertions.|
|StartupPreset.ShouldSerializeDependencies, Workflows.cs:64|Confirmed XML serialization convention. Retain for compact, compatible output. Also retain public XML fields populated by serializers, GitHub data members in ReleaseFeed.cs:19 and settings accessed by name in SupportUI.cs:17–33.|
|ArcaneTheme.cs:125,187 and controls constructed in ServiceTabs.cs:42–72|Confirmed framework overrides and runtime UI wiring. No standalone designer call is required. Keep the hidden built-in controls and disposal handlers.|
|WriteSelection, Dashboard.cs:19–40,74|Confirmed migration caller with null. The individual-change branch appears legacy. Preserve the migration until AUD-006 establishes which old inputs still require it. README.md:5,29 warns that saving with v1.11.1 can discard new tab preferences. Preserve a full profile copy before downgrading.|
|Framework assemblies, AIControlCenter.csproj:15–23|Confirmed uses include dynamic shortcut access (Workflows.cs:28), WMI (SupportReport.cs:104), ServiceController (VpnDesktop.cs:44), HTTP, compression and serialization. No dependency identified for safe removal.|
|Branding and screenshots|AIControlCenter.csproj:11,27–30, ThemePainting.cs:10–17 and AIControlCenter.cs:22–26 use embedded logical names. No direct active reference found for assets/branding/arcane-workshop-original.png or docs/screenshots/settings.png. Possible editorial sources. Keep pending provenance review.|

No additional class, field, property, event handler, resource or compatibility shim met the removal threshold. Static searches cannot rule out external reflection or distribution scripts.

**Test strategy.** Keep the real Windows process, archive, theme, restore-gate, VPN exit and update fixtures. tests/Integration.cs:48–67 uses an overridden daemon and reflection into private form members. Those checks are useful for controller decisions and sensitive to renames. Pair them with a small native smoke path for startup, save, close and reopen. Use the same valid profile factory for success and one-change failure cases. Preserve tests/WorkflowChecks.cs:36–124,124–219 for live controls and model round trips. Keep simulated updater rollback and profile downgrade tests separate. Compare settings, registrations, preset rules, layout and theme hashes across isolated restart tests. Never run these checks against a developer profile.

## Improvement roadmap

Estimates are rough engineer-days including focused tests, excluding release scheduling. Each step can be reviewed independently. High regression risk calls for a characterization test before changing behavior.

|Phase|Scope and order|Dependencies and completion evidence|
|---|---|---|
|1 — Safety and Reliability|10–16 days. Establish equivalent Windows checks (005), correct the migration and archive fixtures (006–007), then isolate Settings (001), fix launch state (002), surface stop outcomes (003), test restore boundaries (004), improve review (008) and bound maintenance checks (009).|Needs an isolated Windows account, previous release fixture and agreed partial-stop policy. Require failed-save, restart, interrupted-restore and standard-user package checks. Preserve existing profile formats and leave-running behavior.|
|2 — Targeted Cleanup|2–4 days. Replace positional screenshot navigation (017), clarify root project ownership (015) and review the two unused helpers individually (016).|Depends on Phase 1 build evidence and external consumer checks. Compare compile inputs, screenshots and release file lists. No historical tree deletion is assumed.|
|3 — Architectural Improvements|7–12 days. Separate status and command decisions from controls (013), then centralize legacy mappings (014) and close down form-owned work consistently (010).|Use Phase 1 decision tests and Phase 2 navigation checks. Require parity across hidden pages, all membership combinations and repeated shutdown. Keep the existing WinForms form and persistence types.|
|4 — Optional Enhancements|1–2 days for measurement, then 2–6 days only where justified. Profile polling (011), log bursts (012), wallpaper rendering (018) and rebinding (019).|Depends on stable lifecycle boundaries and a repeatable Windows workload. Record before/after latency, table reads, UI dispatch counts and GDI handles. Skip changes with negligible benefit.|

## Residual uncertainty

Windows scheduling, real service prompts, protected processes, Tailscale account states, high-DPI layout, sustained memory use, interrupted NTFS operations and recovery following power loss require native reproduction. Binary artwork was inventoried without visual inspection. Static inspection cannot establish timing, production publisher controls, external use of old projects or performance savings. The audit changed no application, workflow, configuration, package, release or tag.
