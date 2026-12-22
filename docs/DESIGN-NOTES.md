# PrePlay Design Notes

## State and safety labels

- `K1` - Game Mode and Steam reconciliation must remain level-triggered and prevent duplicate transitions.
- `K2` - Process matching and grouping must stay path-aware where generic runtimes are involved.
- `K3` - Security checks must remain strict; protected or launch-critical processes must never be closed by a saved rule.
- `K4` - Game launchers and launch-critical application paths must remain protected during automatic activation.
- `K5` - Saved close rules and ignored-app rules must not overlap.
- `K6` - With unsaved-window protection on, a process that shows a visible window after `WM_CLOSE` must never be terminated, even if it started hidden.
- `O1` - Prefer graceful `WM_CLOSE` before forced process termination.
- `O2` - Hold process handles while closing to reduce PID reuse risks.
- `O3` - Preserve supported restore paths for Store, Squirrel, and direct Win32 applications.
- `O4` - Session and configuration writes must be atomic with recovery data.
- `O5` - UI refresh and restore actions must avoid duplicate or stale operations.
- `O6` - Window collection should be limited to relevant top-level windows.
- `O9` - Memory and CPU metrics should use process memory counters and OS memory gain where available.
