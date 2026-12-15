# Builder review — Myosteady design

_Reviewed 2026-12-15 against `docs/superpowers/specs/2026-12-15-myosteady-design.md`, `reports/Tremor assistive mouse software.md`, and the research notes._

## 1. Questions only the owner can answer

1. **Windows runtime verification before the first push to `main`.** No Windows GUI is available to the builder, yet a push to `main` publishes and tags v0.1.0 immediately. Who runs the `docs/testing.md` manual checklist (which Windows 10/11 x64 machine or VM), and should the first version-bump push wait for the result? This decides whether a Windows smoke-test gate exists before release or v0.1.0 ships runtime-untested with the limitation stated; CI can compile/package but cannot exercise hook, injection, tray, or overlay.

2. **Does "Start with Windows" resume filtering at login?** `enabled` is stored in settings, but goal 4 says filtering "never runs silently". On login through the `--tray` Run key, should a previously enabled app resume filtering with only the tray indicator, or always start paused? This changes the startup flow, tray/status wording, and whether `enabled: true` is persisted as an active state.

3. **Support link until GitHub Sponsors is active.** The design already asks whether `github.com/sponsors/eutychus` will be enabled. Until then, should the About/Support button and `.github/FUNDING.yml` still point there, or only to the README `#support` section? Not blocking core implementation; blocking the About/Support release detail.

The stray `eutychus/invalid` repository is housekeeping, not a builder blocker.

## 2. Contradictions, omissions and risks to resolve before implementation

1. **One state model for master switch, guard, calibration, and bypass (contradiction).** Defaults set `enabled: false` and `clickGuardEnabled: true`; goal 6 says input passes through unchanged whenever filtering is off; §7.2 says disabling "the guard or filtering" cancels pending timers; the tray says "Pause filtering"; calibration says "all events pass through unchanged" but names only filtering as bypassed. Decide and write down: master off disables both filter and guard (so first run has guard off despite `clickGuardEnabled: true`), and calibration/exclusion/RDP suspend both. One effective-state definition would remove the ambiguity.

2. **`lastActual` and resync are underspecified (cursor jumps).** §7.3 only says injected move events update `lastActual`. Passed-through physical moves (filtering off, excluded, warp, `SendInput` failure, calibration) also move the cursor; if `lastActual`/engine state is not updated on those paths, the next delta contains all passed-through motion as one jump. Also, "if it differs from `lastActual`, inject ..., then suppress the physical event" reads as if suppression depends on the target differing: when the deadband holds the target, the physical move must still be suppressed or the cursor moves by the raw delta. State that `lastActual` is updated on every path and physical moves are suppressed whenever filtering is active, whether or not injection is needed.

3. **DPI awareness and absolute-coordinate mapping are missing (mixed-DPI breakage).** The manifest must be PerMonitorV2 so hook `pt`, `GetCursorPos`, and `SendInput` absolute coordinates share physical pixels; otherwise mixed-DPI desktops misplace the pointer. Specify normalization against `SM_XVIRTUALSCREEN`/`SM_YVIRTUALSCREEN`/`SM_CXVIRTUALSCREEN`/`SM_CYVIRTUALSCREEN` (rounding and clamping), and resync on display/metrics changes.

4. **Hook-thread stalls and silent hook removal (safety / anti-goal).** Reading the foreground process name every 200 ms must not run inside the hook callback; use a worker thread and a cached result so the callback stays well under `LowLevelHooksTimeout`. Same for log writes. The design lists "a hook that silently stops working" as a failure condition but provides no detection: add a watchdog (heartbeat from the hook, reinstall/fail-open, tray error state) or explicitly document the limitation and what the user sees.

5. **Click gate serialization and fault paths (stuck or orphan button).** `System.Threading.Timer` ticks on a pool thread and races physical release/disable on the hook thread. Require one lock covering state transition plus `SendInput` (or process ticks on the hook thread), and no injection after cancel. Define:
   - Pending cancelled by disable/exclusion/foreground change must swallow the matching physical up; otherwise an orphan up is delivered.
   - If injected button-up `SendInput` fails, pass the physical up through; never leave a button down.
   - `Reset()`/session change while Held must inject up before clearing state.
   - Double-click acceptance: the design asserts gated clicks can form double-clicks, but each gated down is delayed by `holdMs` and the up is not. Test at 80 ms and 400 ms hold with default and slow system double-click settings; if the OS double-click window erodes, either adapt the gate or document the limitation.

6. **Velopack integration omissions and data-path collision.**
   - `VelopackApp.Build().Run()` must be first in `Main`, before the single-instance mutex and UI, or install/update/uninstall hooks and apply-on-restart will not work.
   - `%LOCALAPPDATA%\Myosteady\settings.json` and `logs\` sit in Velopack's default per-user install root for pack ID `Myosteady` (`%LocalAppData%\Myosteady`, which contains `current\`). Being outside `current` is necessary but not sufficient: verify update/uninstall behavior against the pinned `vpk` and move app data to a location Velopack does not own.
   - Ensure the `HKCU\...\Run` value points to the stable exe path (Velopack's `current` junction) and that uninstall removes it; verify on Windows.

7. **Release workflow can strand a half-published release.** If the workflow creates the GitHub release and a later upload step fails, the next push sees `v<version>` exists and exits, leaving an incomplete release (possibly without `releases.stable.json`) that never retries. Create the release as a draft, upload and verify all Velopack assets, channel feed, checksums, then publish. Also pick `vpk upload github` vs `gh release create` explicitly and test the skip path.

8. **Hotkeys tied to a hidden window.** `Ctrl+Alt+P` and `Ctrl+Alt+Esc` registered on the hidden settings window silently die if that window is ever closed/destroyed. Keep a persistent hidden window/`HwndSource` for hotkey registration and surface `RegisterHotKey` failure (shortcut taken).

9. **Smaller gaps**
   - `docs/ml-roadmap.md` content is unspecified; derive it from the research notes (no clinical mouse-input dataset; synthetic and self-report proxies only; dataset licenses such as PADS NC-SA kept out of the repo; no shipped model in v0.1; governance before any collection) instead of inventing.
   - Calibration bypass must suspend the click guard too, not only filtering. Define the timestamp source for `dt` (hook `time` is a 32-bit tick; handle wrap or use `Stopwatch`) and the initial interval before any valid `dt` exists.
   - "Pause for 5 minutes" is transient state absent from the settings model; fine to keep in memory, but specify what the tray toggle and hotkey do during it.
   - The highest-risk assumption is still the Windows hook plus absolute `SendInput` path (gain, ordering, mixed DPI, high-rate mice); the research report calls for a prototype first. Treat a Windows spike as the first milestone before UI polish, since Linux tests do not validate it.

## 3. Verdict

**Nearly ready.** The core contracts (engine, filters, presets, click-gate states, calibration thresholds, settings shape, CI/release constraints) are specific and testable. No owner-level product ambiguity remains beyond Windows verification timing, login-resume behavior, and the funding URL. Resolve items 1–6 (state model, resync/suppression, DPI manifest, hook-thread safety, gate concurrency, Velopack lifecycle/path) in the design or a short implementation spec before coding the Windows pipeline, and make the Windows hook/injection spike the first milestone before any push that would auto-release v0.1.0.
