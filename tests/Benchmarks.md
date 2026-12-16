# WinForms performance checks

From the repository root on Windows x64 with .NET Framework 4.8, run
`./Build-Windows.ps1` then `./tests/Run-Benchmarks.ps1` in Windows PowerShell.
Use an interactive desktop and the same DPI, machine load and revision for comparisons.
The script builds a friend harness alongside a disposable copy in TEMP. It uses its
own XML, update-resume startup suppression, disabled native services and no launches.
Allow five minutes (the CI step limit). Retain the BENCH lines from three trials.

- AUD-011 measures five complete passive observations per trial after warmup.
  Each size mixes process lookups of the running fixture and high TCP ports,
  one custom tab per three registrations and a hidden built-in. Compare elapsed
  time to 2500 ms and CPU ms divided by 25 for percent of one core per interval.
  Investigate sustained costs above 10% of the interval or 5% of a core at ten
  registrations. Evaluate 50 separately as stress. No HTTP or live VPN latency.
- AUD-019 toggles preset membership 30 times at 50 registrations and checks the
  selected custom page. This includes all binding costs and excludes disk saves.
  Below 16 ms per edit the picker alone is unlikely to justify caching.
- AUD-012 sends 1500 lines plus a terminal error from a worker to a selected
  native log. One operation is the whole burst. Inspect throughput against
  1000 lines/s, retention and gaps above 100 ms on a 16 ms UI heartbeat.
- AUD-018 performs 24 five-pixel width steps, pumping paint messages, with
  artwork off and on using an imported custom wallpaper. Compare incremental
  cost against a 16 ms frame budget and count replacements including a 250 ms
  settling period. Timing excludes settling. Check final image dimensions.

Decision guides are diagnostic, not CI timing assertions. CPU is process-wide,
KiB measures managed allocation including the harness, excluding native GDI.
Hosted Windows hardware varies. Repeat before attributing small changes to code.
