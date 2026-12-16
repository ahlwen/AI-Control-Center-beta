# AI Control Center audit closure — unreleased stabilization branch

Original [v1.12.0 audit](https://github.com/ahlwen/AI-Control-Center-beta/blob/a85cac421c72174940f8f2e0e3ff9f8f6d68097f/CODEBASE_AUDIT_v1.12.0.md). Development baseline `feature/v1.12.1-stabilization` at `cd7a54f44953926d62d0ffaa4de777a317db3b25`. Work branch `feature/v1.13-audit-closure`. The historical audit remains on its own branch.

Fixed means the identified path changed and has supporting verification. Mitigated means a residual exposure remains. Measurements apply to these workloads only. The original audit contained no Critical finding.

## Prior stabilization work retained

| ID · original severity | Original issue and disposition | Implementation commit and automated evidence | Remaining limit |
|---|---|---|---|
| AUD-001 High | Unsaved edits affected exit. **Fixed** | 7d27773 stages edits until validation and persistence succeed. Reliability fixtures exercise rejected, saved and setup settings and exit policy. | Theme and workflow actions still apply independently. |
| AUD-002 High | Launch-only exit left registrations locked. **Fixed** | 4f5571e separates duplicate-launch protection from owned process lifetime. Workflow fixtures exercise exit, reset and registration changes. | Reset requires user intent. Detached processes cannot be inferred from launcher exit. |
| AUD-003 High | Stop All lost failures before VPN disconnect. **Fixed** | 83ec241 aggregates failures and requires consent before proceeding. Reliability fixtures cover refusal, multiple failures, hidden tabs and VPN choices. | Fake adapters cannot verify live network transitions. |
| AUD-004 High | Restore cleanup could offer a broken retry. **Fixed** | 699c669 checks recovery inputs and recognizes committed pairs before cleanup. Support and reliability fixtures interrupt promotion and damage staged inputs. | Unrecoverable copies still require manual intervention. |
| AUD-005 High | Production and CI build paths diverged. **Fixed** | 38cc11c shares x64 build and package verification. Windows jobs check assembly, archive and simulated rollback. 3415029 enables this branch. | Publication credentials and delivery are separate. |
| AUD-006 Medium | Migration bypassed startup gate. **Fixed** | 4da5520 runs production startup decisions on legacy and incomplete profiles in support tests. | Disposable XML samples cover known formats. |
| AUD-007 Medium | Archive tests accepted unrelated rejections. **Fixed** | fe9c7a6 checks reasons and boundaries with valid surrounding entries in support tests. | Targeted cases cannot exhaust all damaged archives. |
| AUD-008 Medium | Restore preview omitted consequential policies. **Fixed** | 15ebad9 includes monitoring, ownership, startup and shutdown choices in review. Support tests compare preview fields. | User comprehension needs manual review. UX-001 label retained at cd7a54f with normal and enlarged font tests. |
| AUD-009 Medium | Maintenance could wait forever. **Mitigated** | 5cce7f4 bounds command execution and pipe draining. Reliability tests exercise success, timeout, cancellation and owned helper cleanup. | Interrupted packages can require repair. Unowned descendants are deliberately left alone. |

## Remediation decisions

| ID · original severity | Original issue and disposition | Implementation commit and automated evidence | Remaining limit |
|---|---|---|---|
| AUD-010 Medium | Late background callbacks during disposal. **Mitigated** | 3071a32 cancels passive work, waits up to 2.5 seconds and guards late publication. Reliability fixtures delay GPU completion and failure across disposal, monitor while closing and repeat exit. | A blocked OS query can outlast the wait. Physical GPU driver and tray timing need manual checks. |
| AUD-013 Medium | Command eligibility and outcomes read controls. **Fixed** | 525168e uses preset keys, service observations and stored outcomes. 075d2a6 targets the exact overload in the Windows fixture. Stale switch, disabled page and cosmetic caption checks join lifecycle tests. | Observations can change between refresh and action. Existing process verification remains mandatory. |
| AUD-014 Medium | Positional legacy flags could drift. **Fixed** | cfc75f6 maps XML names and accessors by service identity. Support tests round-trip all 16 combinations with independent tab order and check malformed and unknown data. | Future built-ins need explicit mapping and fixtures. |
| AUD-015 Medium | Nested project obscured ownership. **Mitigated** | 56c6b62 documents root ownership in AGENTS.md. Root project and build script enumerate the same 31 sources. Tests and packaging consume root output. SECURITY-AUDIT.md references the historical path. | Retained v1.9 tree because external links cannot be excluded. Select the root project explicitly. |
| AUD-016 Low | Two apparently unused helpers. **Fixed** | 2e8416e removes only MainForm.ParsePort and Identity.OllamaPath. Repository search found definitions only in active code, no reflection strings, XML, designer, friend-test or packaging use. Root compilation and discovery fixtures cover active paths. | Unsupported third-party reflection is unknowable. |
| AUD-017 Low | UI checks selected pages by index. **Fixed** | 9043f6c uses page keys, utility membership and draft IDs in UI, workflow and theme fixtures. Ordering assertions remain where order is the behavior under test. | Private field names remain test dependencies. |
| AUD-011 Medium | Repeated machine-wide monitoring. **Investigated — No Change Justified** | 77bbac0 and 9d5eaca measure real passive cycles. No snapshot sharing or identity changes. | Memory traffic grows at 50 registrations. Recheck on a busy workstation with slow HTTP health endpoints. |
| AUD-012 Medium | Per-line synchronous dispatch. **Mitigated** | afc3534 schedules one flush per service with backpressure at 32 Ki characters. Reliability tests check hidden output from two producers, per-stream order, final error and truncation. | Finite display history. Concurrent streams are ordered by arrival. Producers can slow under overload. |
| AUD-018 Low | Full bitmap per resize event. **Mitigated** | 22fc6c4 and b0005e2 retain the previous image during a drag, redraw after 90 ms idle and dispose the timer. Theme fixture checks reuse and settled size. | Artwork may briefly lag during a drag. High DPI and driver-specific costs still need review. |
| AUD-019 Low | Unrelated navigation rebinding. **Investigated — No Change Justified** | 77bbac0 and 9d5eaca measure complete binding including navigation and check selection. Existing tab sequence comparison stays in place. | Extreme lists and unusually long names may behave differently. |

## Native measurement

Follow [the protocol](tests/Benchmarks.md). [Baseline](https://github.com/ahlwen/AI-Control-Center-beta/actions/runs/49887662436) measured 77bbac0 before changing performance paths. Medians of three trials on GitHub-hosted Windows Server 2022, Release x64, with times per operation. Polling and binding were repeated as controls. Hosted runs use different machines. No Linux timing was used.

[Repeat at b0005e2](https://github.com/ahlwen/AI-Control-Center-beta/actions/runs/49888802594). Each pair is baseline → repeat.

| Workload | Elapsed ms | Process CPU ms | Managed KiB |
|---|---:|---:|---:|
| Poll 1 | 1.48 → 1.73 | 3.13 → 0.00 | 392 → 320 |
| Poll 10 | 9.09 → 7.63 | 9.38 → 9.38 | 3839 → 3069 |
| Poll 50 | 42.53 → 35.77 | 46.88 → 40.63 | 19145 → 15330 |
| Preset bind | 4.39 → 4.41 | 4.17 → 4.17 | 43 → 43 |
| 1,501-line burst | 1964.35 → 58.19 | 1937.50 → 46.88 | 8330 → 6361 |
| Resize without artwork | 1.05 → 1.07 | 0.65 → 0.65 | 9 → 9 |
| Resize with custom artwork | 27.52 → 5.18 | 27.34 → 4.56 | 50 → 10 |

At 10 registrations polling used about 0.38% of one core per 2.5 s interval, and under 2% at 50. CPU samples have coarse resolution. Zero means below sampling resolution. No speedup attributed to unchanged monitoring or binding. Revisit allocation pressure before increasing the polling rate.

The output burst was CPU-bound below 1,000 lines/s. Batching improved throughput substantially. Worst observed heartbeat gap increased from 45 to 60 ms, below the 100 ms guide. These short bursts cannot predict continuous overload. A resize burst replaced the wallpaper six times before and once after. Per-step measurements exclude the final settled repaint. Managed counts exclude native images.

## Verification and residual risk

- [Shutdown checkpoint](https://github.com/ahlwen/AI-Control-Center-beta/actions/runs/49885865684) passed. [Initial state fixture](https://github.com/ahlwen/AI-Control-Center-beta/actions/runs/49886422215) hit an ambiguous inherited Windows SetState lookup. The exact signature fixed the fixture without removing assertions. [Architecture and cleanup rerun](https://github.com/ahlwen/AI-Control-Center-beta/actions/runs/49887421373) passed with 597 PASS lines.
- The post-change run above passed with 602 PASS lines including 98 reliability, 41 theme and 142 support checks. Other suites cover service fixtures, workflow registration, launch guards, dependency order, tabs, archive and migration gates, tray and VPN behavior, maintenance and updater flows. Counts include repeated checks across configurations.
- Simulated Windows upgrade uses the pinned published v1.12.0 ZIP and isolated profiles. Both update passes verified recovery paths including restored prior startup. No update on a personal installation, production feed publication, or live service or VPN session is certified here.
- Existing settings and workflow XML, backup formats, IDs, default layout, process ownership rules, service exit policies and updater package structure remain in force. No destructive migration. The control layer now reads operational state and maps legacy flags by key. The historical project is retained. Update UI callbacks respect form lifetime without altering the installer protocol.
- **12 Fixed, 5 Mitigated, 2 Investigated — No Change Justified.** Keep the fixture gates and repeat measurements before further tuning. Manually test long log sessions, GPU polling during exit, high-DPI resize, restore on a disposable profile, VPN refusal and a real upgrade on a backed-up installation. Test publication and real rollback separately under developer approval.

The versioned candidate's own CI status and artifact digest belong to its GitHub Actions run. This report records the pre-version verification checkpoint.
