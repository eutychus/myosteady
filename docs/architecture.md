# Architecture

This is a concise map of the implementation. The binding design is [docs/superpowers/specs/2026-12-15-myosteady-design.md](superpowers/specs/2026-12-15-myosteady-design.md); the research that shaped it is in [reports/Tremor assistive mouse software.md](../reports/Tremor%20assistive%20mouse%20software.md).

## Component map

```text
┌──────────────────────────── Windows app (Myosteady.App, net10.0-windows) ───────────────────────────┐
│                                                                                                     │
│  SettingsWindow (WPF)  ──calls──▶  AppController  ──uses──▶  SettingsStore (%APPDATA%\Myosteady)    │
│  ClickIndicatorWindow  ◀─updates──       │                  UpdateService (Velopack, direct builds)  │
│  TrayIconService / HotkeyService         │                  StartupService (HKCU Run, direct builds) │
│  ForegroundAppSampler (250 ms timer)     │                                                           │
│  MouseHookService (dedicated thread) ──▶ InputPipeline (Core) ──▶ SendInputInjector (SendInput)      │
└─────────────────────────────────────────────────────────────────────────────────────────────────────┘
                                                   │ references
┌──────────────────────────── Core (Myosteady.Core, net10.0, pure) ───────────────────────────────────┐
│  Filters: OneEuroFilter2D, ExponentialLowPassFilter2D, MovingAverageFilter2D, FilterPresetTable      │
│  TremorEngine: raw virtual position → filter → leaky deadband → absolute integer target              │
│  ClickGate: Idle/Pending/Held per button; physical up passes through after Held                     │
│  InputPipeline: bypass/warp/exclusion/calibration/gate routing, fail-open injection decisions        │
│  Calibration: TremorCalibrator (125 Hz resample, detrend, Hann, 3–12 Hz DFT, strength suggestion)    │
│  Settings: AppSettings, JSON/kebab-case enums, validator, exclusion matcher                          │
│  Simulation: synthetic tremor/paths + BenchmarkRunner                                                │
└─────────────────────────────────────────────────────────────────────────────────────────────────────┘
```

## Input data flow

1. `MouseHookService` runs `WH_MOUSE_LL` on its own message-pumping thread. The callback does no file I/O, process lookup, or UI work. It extracts the cursor position, event time, button, and injected flag, then invokes `AppController.HandleHookEvent`.
2. Injected events (`LLMHF_INJECTED` / `LLMHF_LOWER_IL_INJECTED`) always pass through. The pipeline uses them to update its notion of the actual cursor position and detects external cursor warps.
3. `AppController` serializes all calls into `InputPipeline` with one lock. `InputPipeline` receives the cursor position (`pt`) and keeps `lastActual` = the system cursor position after the previous event.
4. On a physical move, the raw delta is `pt - lastActual`. If filtering is active and synced, `TremorEngine` adds the delta to its double-precision virtual raw position and runs the chosen filter. The target is quantized to an integer only after filtering.
5. If the target equals `lastActual` (deadband hold), the physical move is suppressed. Otherwise the pipeline asks `SendInputInjector` to inject an absolute virtual-desktop move; the physical event is suppressed. On injection failure or invalid screen metrics, the engine resyncs and the physical event passes through unchanged.
6. A single physical delta larger than 250 px is treated as a cursor warp; the engine resyncs to `pt` and passes the event through. Re-enabling after bypass, pausing, calibration, exclusions, or Remote Desktop also resyncs on the first physical move, so old lag never reappears as a jump.
7. Buttons: gated presses are suppressed while `Pending`. A timer fires after the hold time (`ClickTick`); if still pending, `SendInput` injects button-down and the gate becomes `Held`. Releasing before the hold cancels the press. Once `Held`, the **physical up passes through unchanged** — no second injection is needed and there is no way to strand a button down. Wheel and non-gated buttons pass through.
8. Foreground app names are sampled on a 250 ms background timer, not in the hook. Excluded apps and Remote Desktop sessions cause the pipeline to pass input through and reset pending gates.

## Absolute injection and DPI

`SendInputInjector.MoveAbsolute` converts the virtual-desktop pixel target into `SendInput`'s 0–65535 absolute space using `InputMath.NormalizeAbsolute`: `round((coord - origin) * 65535 / (size - 1))`, with `MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK`. This avoids re-applying Windows pointer acceleration to deltas that already include ballistics. The manifest declares `PerMonitorV2` DPI awareness so hook and virtual-screen coordinates use the same physical-pixel space; the settings window separately converts its work area to WPF DIPs.

## Threading and fail-open behavior

| Work | Thread | Notes |
|---|---|---|
| Hook callback, pipeline, `SendInput` | `Myosteady.MouseHook` | Tiny critical section; never waits on the UI. Lock held only for pipeline math/injection decisions. |
| Click hold timer | Thread pool `System.Threading.Timer` | Takes the pipeline lock; injects button-down if still pending. |
| Foreground/RDP sampling | Thread pool timer (250 ms) | No logging of process names. Calls pipeline state update, then posts UI refreshes. |
| Hook watchdog | Thread pool timer (30 s) | If no callbacks arrived since the previous check, posts a quiet reinstall to the hook thread. Recovers from Windows silently removing a timed-out hook without injecting probe input. If input is flowing, the hook is demonstrably alive and is left alone. |
| Calibration | UI timer + hook-thread samples | Filtering and click guard are suspended; samples are appended under the pipeline lock and analyzed when 5 s elapse. |
| UI, tray, updates | WPF dispatcher / task thread | Controller events are marshaled to the dispatcher. |

Every failure path passes input through: no hook, pipeline exception in callback, injection returning zero, invalid virtual screen, guard injection failure, or explicit pause/emergency off. Synthetic failures trigger a tray notification and turn filtering off. The hook only registers a low-level mouse hook; there is no keyboard hook, driver, service, or elevation.

## State and storage

```text
%APPDATA%\Myosteady\
  settings.json        # normalized AppSettings (camelCase, kebab-case enum strings)
  settings.json.corrupt-<utc>   # only if an unreadable file had to be backed up
  logs\app.log         # lifecycle and error messages only; rotates at ~1 MB
```

`%APPDATA%` (Roaming) is used because Velopack owns `%LOCALAPPDATA%\Myosteady` for the pack ID `Myosteady`.

Settings are applied immediately and saved with a 400 ms debounce (critical changes such as enable/disable save immediately). `SettingsValidator` clamps all ranges and normalizes exclusions; `AppSettingsJson.Deserialize` only parses, so round-trips preserve raw input and callers normalize before use.

## Updates, Store flavor, and signing hooks

- Direct builds call `VelopackApp.Build().Run()` as the first statement in `Program.Main`, then use `UpdateManager` with `GithubSource("https://github.com/eutychus/myosteady")`, `ExplicitChannel = "stable"`. Automatic checks run 8 s after startup when enabled; manual checks work from Settings. `ApplyUpdatesAndRestart` requires a downloaded update; errors are non-fatal and logged.
- `STORE_BUILD` (`dotnet build -p:StoreBuild=true`) omits the Velopack startup hook, hides update/startup controls, and leaves updates to the Store MSIX. The service code compiles in both flavors; no Store build has been submitted yet.
- `scripts/check.sh` compiles both flavors. Release packaging only runs on `push` to `main`, creates a draft release first, verifies assets (`*Setup*.exe`, `*.nupkg`, `releases.stable.json`, `SHA256SUMS.txt`), then publishes. Signing is intentionally not wired to credentials yet; see [signing.md](signing.md).

## Why these algorithms

- One Euro (Casiez et al., CHI 2012) is speed-adaptive: low cutoff at rest raises with speed, so it removes jitter without the fixed 100–300 ms drag of a heavy low-pass. We apply one shared cutoff using filtered derivative magnitude rather than independent per-axis cutoffs so diagonal movement feels consistent.
- Fixed low-pass is the transparent, predictable "heavy" option, analogous to IBM's adapter and early hardware filters.
- Moving average is a time-window FIR-style filter included for comparison with classic designs. Its frequency response has notches and uneven bands, which the synthetic benchmark illustrates.
- The click guard reflects the strongest human evidence in the research: click stabilization and drag handling matter as much as filtering. The physical-up-passes-through rule is a deliberate safety simplification over injecting both down and up.
- Calibration uses a 125 Hz uniform resample, linear detrend, Hann-windowed 3–12 Hz DFT for frequency, and time-domain detrended RMS for jitter. Pure-tone tests give accurate frequency and amplitude; real users should treat the result as a starting point only.

## Deferred by design

WFLC/FLC adaptive cancellation, notch filters, Kalman/wavelet denoising, machine-learning stabilizers, dwell clicking, switch access, icon targeting, per-device profiles, localization, kernel drivers, UIAccess/elevation, and MSIX submission are outside v0.1.0. Each has a research/roadmap note in the design or [ml-roadmap.md](ml-roadmap.md).
