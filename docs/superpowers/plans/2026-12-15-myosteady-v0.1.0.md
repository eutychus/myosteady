# Myosteady v0.1.0 Implementation Plan

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Ship a free, open-source, user-mode Windows tremor-assistive mouse app with three filters, a hold-to-click guard, calibration, app exclusions, tray UI, per-user updater, documented Store/signing paths, and a verified public GitHub release.

**Architecture:** A pure, testable .NET 10 core library (`Myosteady.Core`) owns filters, the virtual-position tremor engine, click-gate state machine, calibration, settings, and simulation. A WPF/WinForms app (`Myosteady.App`) adds the tray icon, accessible settings window, `WH_MOUSE_LL` hook thread, `SendInput` absolute injection, hotkeys, foreground-app sampler, overlay, and Velopack updates. GitHub Actions tests PRs and builds/packages/releases only on `push` to `main`.

**Tech Stack:** C# 14 / .NET 10 LTS, WPF + WinForms `NotifyIcon`, Win32 P/Invoke, xUnit, Velopack, GitHub Actions, WSL-interop Windows smoke testing.

**Spec:** `docs/superpowers/specs/2026-12-15-myosteady-design.md`

## Global Constraints

- Windows 10 1809+ / 11 x64; `asInvoker`, no admin, no driver, no service, no UIAccess.
- .NET 10 LTS; MIT license; no paid/runtime-required third-party dependencies.
- Pointer deltas are processed in memory only; no keyboard hook, screen capture, analytics, or default raw trace logging.
- Filtering is off on first run; default on-enable tuning is Balanced + One Euro + left-click guard. All bypass/failure paths pass input through.
- Pinned product version: `0.1.0` in `Directory.Build.props`; repository `github.com/eutychus/myosteady`, pack ID `Myosteady`.
- GitHub release triggers: `push` to `main` only; no `workflow_dispatch`, tag, or schedule release triggers.
- API signatures in Interfaces blocks are binding across tasks; do not rename them.

## Review Focus (uncovered input classes to pin with tests)

1. **Timestamp anomalies:** duplicate, backward, huge, or very first event timestamps must not produce NaN, jumps, or unbounded lag.
2. **Passed-through and warp moves:** after any bypass, exclusion, deadband hold, display change, or >250 px jump, `lastActual` and the engine must stay aligned so the next delta does not include prior motion.
3. **Release/disable races:** releasing, disabling, excluding, or calibrating while a click is `Pending` must suppress an orphan up; releasing while `Held` must pass the physical up through.
4. **Invalid persisted settings:** out-of-range numbers, unknown enum strings, null lists, duplicates, `.EXE` suffixes, and corrupt JSON must clamp/fallback rather than crash.
5. **Calibration degeneracy:** empty, sparse, stationary, single-axis, and non-tremor inputs must not report a confident frequency or apply a preset; calibration must suspend both filter and guard.

---

### Task 1: Bootstrap repository, solution, and local SDK

**Files:**
- Create: `.gitignore`, `.editorconfig`, `Directory.Build.props`, `global.json`, `Myosteady.sln`, `src/Myosteady.Core/Myosteady.Core.csproj`, `src/Myosteady.App/Myosteady.App.csproj`, `tests/Myosteady.Core.Tests/Myosteady.Core.Tests.csproj`, `tools/Myosteady.Sim/Myosteady.Sim.csproj`, `scripts/bootstrap.sh`
- Test: initial `tests/Myosteady.Core.Tests/SmokeTests.cs`

**Interfaces:**
- Produces: solution/project layout, `net10.0` core/tests/sim, `net10.0-windows` WPF app with `<EnableWindowsTargeting>true</EnableWindowsTargeting>`, `<Version>0.1.0</Version>`, `<ApplicationManifest>app.manifest</ApplicationManifest>`, xUnit test project.

- [ ] Install .NET 10 SDK to `~/.dotnet` with `dotnet-install.sh` (channel 10.0); verify `dotnet --version` is 10.0.4xx.
- [ ] `git init -b main`; add MIT `.gitignore` (bin/obj/artifacts/.dotnet/.vs/*.user/screenshots), `.editorconfig`, `global.json` roll-forward, `Directory.Build.props` (Nullable enable, ImplicitUsings, TreatWarningsAsErrors, Version 0.1.0, authors).
- [ ] Scaffold Core (classlib net10.0), App (WPF net10.0-windows + UseWindowsForms true + EnableWindowsTargeting + asInvoker PerMonitorV2 manifest), Tests (xUnit), Sim (console net10.0) and add to solution. Keep all project references acyclic: App → Core, Tests → Core, Sim → Core.
- [ ] Write `scripts/bootstrap.sh` to install SDK into `.tools/dotnet` when `dotnet` is missing; make scripts executable.
- [ ] Add smoke test `SmokeTests.SolutionBuilds` asserting `1 + 1 == 2`; run `dotnet test` — PASS.
- [ ] Run `dotnet build Myosteady.sln -c Release` — PASS (WPF compiles on Linux).
- [ ] Commit bootstrap.

### Task 2: Geometry, filters, and parameter presets

**Files:**
- Create: `src/Myosteady.Core/Geometry.cs`, `Filters/ITremorFilter2D.cs`, `Filters/OneEuroFilter2D.cs`, `Filters/ExponentialLowPassFilter2D.cs`, `Filters/MovingAverageFilter2D.cs`, `Filters/FilterAlgorithm.cs`, `Filters/TuningPreset.cs`, `Filters/FilterPresetTable.cs`
- Test: `tests/Myosteady.Core.Tests/FilterTests.cs`, `PresetTests.cs`

**Interfaces:**
- Produces:
  - `readonly record struct Vec2(double X, double Y)` with `+ - *`, `Length`, `Distance(Vec2, Vec2)`, `Lerp`; `readonly record struct IntPoint(int X, int Y)`.
  - `interface ITremorFilter2D { Vec2 Filter(Vec2 position, double dtSeconds); void Reset(); }`
  - `OneEuroFilter2D(double minCutoffHz, double beta, double derivativeCutoffHz = 1.0)`
  - `ExponentialLowPassFilter2D(double cutoffHz)`
  - `MovingAverageFilter2D(double windowSeconds)`
  - `enum FilterAlgorithm { OneEuro, LowPass, MovingAverage }`, `enum TuningPreset { Feather, Balanced, Strong, Custom }`.
  - `FilterPresetTable.MinCutoffHz(int strength)`, `.Beta(int strength)`, `.LowPassCutoffHz(int strength)`, `.MovingAverageWindowMs(int strength)`, `.StrengthFor(TuningPreset)`, `.Match(FilterAlgorithm algorithm, int strength) -> TuningPreset`.

**Tests/assertions:**
- `OneEuro_FirstSamplePassThrough`; `OneEuro_RestAttenuatesSixHzSinusoid` (6 Hz, 6 px amplitude, 125 Hz, 10 s steady-state: output amplitude < 40% input); `OneEuro_FastRampTracksCloserThanFixedLowPass`; `OneEuro_ResetClearsState`; `OneEuro_InvalidDtOrNonFiniteInputIsSafe` (NaN/Infinity positions do not poison output).
- `LowPass_AttenuatesSixHzAndTracksDc`; `LowPass_CutoffHalfAmplitudeAtCutoff` (within 10% after settling).
- `MovingAverage_AveragesWindowAndPrunesOldSamples`; `MovingAverage_IrregularIntervalsUsesTimeWindow`.
- `PresetTable_MatchesSpecValues` (1/2/5/8/10 values from spec table); `PresetTable_ClampsStrength`; `PresetTable_MatchesFeatherBalancedStrong`.
- Verify tests fail before implementation, then pass.

### Task 3: Virtual-position engine with deadband and resync

**Files:**
- Create: `src/Myosteady.Core/TremorEngine.cs`, `FilterFactory.cs`
- Test: `tests/Myosteady.Core.Tests/TremorEngineTests.cs`

**Interfaces:**
- `FilterFactory.Create(FilterAlgorithm, int strength) -> ITremorFilter2D`.
- `sealed class TremorEngine(ITremorFilter2D filter, double pointerSpeedScale = 1.0, double deadbandPx = 1.0)`: `Vec2 RawPosition`, `Vec2 FilteredPosition`, `IntPoint Target`, `long LastTimestampMs`, `void Resync(int x, int y)`, `IntPoint Update(int dx, int dy, long timestampMs)`.
- Constructor clamps speed scale to `[0.5, 1.0]`, deadband `[0, 20]`; initial state is `Resync(0, 0)`. `Update` multiplies delta by speed scale, feeds `filter.Filter(raw, dt)` with `dt` clamped `[0.001, 0.050]` (non-positive uses last valid dt or 0.008), and emits rounded filtered coordinates only when `deadband == 0` or distance from `Target` ≥ deadband; otherwise `Target` stays unchanged.

**Tests/assertions:** `Update_AccumulatesRawDeltasWithSpeedScale`; `Update_QuantizesAbsoluteTargetWithoutDrift` (5000 small deltas sum to expected endpoint ±1); `Deadband_HoldsStillButLeaksSlowIntentionalMotion`; `DeadbandZero_PassesEveryChange`; `Resync_AlignsToActualCursorAndClearsLag`; `InvalidTimestamps_AreClampedAndFinite` (duplicate, backward, 60 s gap, huge values); `LargeStep_NoOvershootBeyondFilteredInput`.

### Task 4: Click gate state machine

**Files:**
- Create: `src/Myosteady.Core/ClickGate.cs`
- Test: `tests/Myosteady.Core.Tests/ClickGateTests.cs`

**Interfaces:**
- `enum MouseButton { Left, Right, Middle }`, `enum ClickGateState { Idle, Pending, Held }`, `enum ClickGateAction { PassThrough, Suppress, InjectDown }`.
- `sealed class ClickGate`: `void Configure(bool left, bool right, bool middle, int holdMs)`, `ClickGateAction OnDown(MouseButton button, long nowMs)`, `ClickGateAction OnUp(MouseButton button, long nowMs)`, `ClickGateAction OnTick(MouseButton button, long nowMs)`, `ClickGateState GetState(MouseButton button)`, `void CancelPending()`, `void Reset()`. Hold time clamps `[40, 1000]`.

**Tests/assertions:** `GatedDown_IsSuppressedThenInjectsAtHold`; `ReleaseBeforeHold_IsSuppressedAndNeverInjects` (decisions: Down Suppress, Up Suppress, Tick after release PassThrough, state Idle); `ReleaseAfterHold_PassesPhysicalUpThrough` (Down Suppress → Tick InjectDown → Up PassThrough, state Idle); `UngatedButton_PassesThrough`; `RepeatedDownWhilePending_DoesNotRestartTimer`; `DoubleClickAtMinAndMaxHold_ProducesTwoCleanPairs` (150 ms system double-click window modeled; two down/up cycles produce two InjectDown + two PassThrough ups); `CancelPending_ThenPhysicalUpPasses`; `Reset_ClearsHeldAndPending`.

### Task 5: Settings, JSON, validation, and exclusions

**Files:**
- Create: `src/Myosteady.Core/Settings/AppSettings.cs`, `Settings/AppSettingsJson.cs`, `Settings/SettingsValidator.cs`, `Settings/AppExclusionMatcher.cs`
- Test: `tests/Myosteady.Core.Tests/SettingsTests.cs`

**Interfaces:**
- `sealed class AppSettings` with exact properties/defaults from spec §7.2 (`Enabled=false`, `Preset=Balanced`, `Algorithm=OneEuro`, `Strength=5`, `PointerSpeedPercent=100`, `DeadbandPx=1.0`, `ClickGuardEnabled=true`, `GuardLeft=true`, `GuardRight=false`, `GuardMiddle=false`, `ClickHoldMs=150`, `List<string> ExcludedApps`, `StartWithWindows=false`, `CheckForUpdates=true`), `Clone()`.
- `AppSettingsJson.Options`, `Serialize(AppSettings)`, `Deserialize(string) -> AppSettings?` (null on JSON errors, supports kebab-case enum strings `"one-euro"`, `"low-pass"`, `"moving-average"`, `"feather"`, `"balanced"`, `"strong"`, `"custom"`).
- `SettingsValidator.Normalize(AppSettings) -> AppSettings` clamps strength 1–10, pointer speed 50–100, deadband 0–4, hold 80–400, valid enums/fallback, non-null list; `AppExclusionMatcher.NormalizeProcessName` trims, strips directory and `.exe`, lowercases; `IsExcluded(processName, excluded)`.
- UI helper `AppSettings.WithPreset(TuningPreset)` not needed; UI sets `Preset`, `Algorithm=OneEuro`, `Strength=StrengthFor(preset)`.

**Tests/assertions:** `Defaults_MatchSpec`; `RoundTrip_PreservesAllProperties`; `KebabCaseEnums_AreReadAndWritten`; `InvalidJson_ReturnsNull`; `Normalize_ClampsOutOfRangeValues`; `Normalize_DedupesAndCleansExclusions`; `ExclusionMatch_IsCaseInsensitiveAndIgnoresExeSuffixAndPath`; `NullExclusionList_BecomesEmpty`.

### Task 6: Calibration analyzer

**Files:**
- Create: `src/Myosteady.Core/Calibration/TremorCalibrator.cs`, `Calibration/CalibrationResult.cs`
- Test: `tests/Myosteady.Core.Tests/CalibrationTests.cs`

**Interfaces:**
- `readonly record struct MotionSample(long TimeMs, double Dx, double Dy)`.
- `enum CalibrationStatus { Ok, InsufficientData, NoTremorDetected }`.
- `sealed record CalibrationResult(CalibrationStatus Status, double? FrequencyHz, double? JitterRmsPx, double? Confidence, int? SuggestedStrength, string Message)`.
- `sealed class TremorCalibrator`: `const double DurationSeconds = 5.0`; `void Add(MotionSample sample)`; `void Reset()`; `CalibrationResult Analyze()`. Analyze: cumulative positions, uniform 125 Hz interpolation, require span ≥ 1.5 s, detrend each axis, Hann window, DFT at 0.25 Hz steps over 3–12 Hz, band RMS via sinusoid projection with Hann energy correction, peak bin + confidence = peak power / total band power; `< 0.5 px` RMS or span insufficient → `NoTremorDetected`/`InsufficientData` with no suggested strength; otherwise frequency, jitter, strength from spec bands (`<1.5→2`, `<4→5`, `<8→8`, else `9`) and message.

**Tests/assertions:** `SixHzFivePxSine_FindsFrequencyAndBalancedOrStrong` (frequency within 0.35 Hz, RMS in 2.5–4.5, SuggestedStrength 5); `SmallSine_RecommendsFeather` (0.8 px amplitude); `LargeSine_RecommendsNine` (12 px amplitude); `StationaryInput_IsNoTremorDetected`; `EmptyAndShortInput_AreInsufficientData`; `SingleAxisSine_StillFindsFrequency`; `NonFiniteDelta_IsIgnoredOrHandledWithoutNaN`; `Reset_ClearsSamples`.

### Task 7: Synthetic simulation and benchmark CLI

**Files:**
- Create: `src/Myosteady.Core/Simulation/TremorSynthetic.cs`, `Simulation/BenchmarkRunner.cs`; `tools/Myosteady.Sim/Program.cs`
- Test: `tests/Myosteady.Core.Tests/SimulationTests.cs`

**Interfaces:**
- `TremorSynthetic.HoldStill(int seconds, double freqHz, double amplitudePx, int rateHz, int seed=1) -> IReadOnlyList<MotionSample>` (integer-quantized relative deltas from sine + noise; non-finite-free).
- `TremorSynthetic.Pointing(int seconds, double freqHz, double amplitudePx, int rateHz, int seed=1) -> IReadOnlyList<MotionSample>` plus clean path accessor `CleanPointingPath(...)`.
- `BenchmarkRunner.RunAll() -> IReadOnlyList<BenchmarkRow>`; `BenchmarkRow` has Algorithm, Strength, ResidualRmsPx, TremorAttenuationDb, TrackingRmsePx, Step50Ms, Step90Ms, OvershootPercent; `ToMarkdown()`.
- CLI: no args prints markdown table; `--out path` writes it.

**Tests/assertions:** `PointingPath_EndsAtTargetAndStartsAtOrigin`; `HoldStillTremor_NoisyPowerIsPresent`; `Benchmark_ContainsAllAlgorithmsAndStrengthsAndFiniteMetrics`; `StrongerLowPass_ReducesHoldStillResidual`; `BypassBaseline_HasZeroAttenuation` (benchmark includes an Unfiltered baseline row or compute explicitly).

### Task 8: WPF shell, tray, settings window, persistence, single instance

**Files:**
- Create: `src/Myosteady.App/Program.cs`, `App.xaml`, `App.xaml.cs`, `Services/SettingsStore.cs`, `Services/StartupService.cs`, `Services/AppState.cs`, `Views/SettingsWindow.xaml(.cs)`, `Resources/app.ico`, `Resources/app-off.ico`, `app.manifest`
- Test: build/compile check plus Windows smoke after Task 9; keep logic-light view models where possible.

**Interfaces:**
- `SettingsStore`: `Load()` (fallback defaults + `.corrupt-<timestamp>` rename), `Save(AppSettings)` atomic, path `Environment.SpecialFolder.ApplicationData/Myosteady/settings.json`.
- `StartupService`: registry `HKCU\...\Run` value `Myosteady`, `IsEnabled/SetEnabled(bool)`, no-op when `STORE_BUILD`.
- `AppState`: observable state (`Settings`, `IsEnabled`, `PauseReason`, `Calibration`, `UpdateStatus`, `HookHealthy`) and events for tray/settings.
- `App.xaml.cs`: single-instance mutex + named `EventWaitHandle`; `--tray` hidden; first run shows settings; closing hides; real exit from tray; DispatcherUnhandledException logs and fails open.

**UI requirements (exact from design §7.3):** large primary toggle; presets/algorithm/strength ±/speed/deadband; click guard controls; calibration panel; exclusions text box; startup/update controls (hidden under `STORE_BUILD`); About/Support button; live save with Reset defaults and Close to tray; accessible names/labels/tab order, DynamicResource system brushes, dark/high-contrast-safe foregrounds, no color-only status.

**Verification:** Linux `dotnet build` passes; icon generated deterministically (PNG/ICO) and valid; Windows launch shows window; screenshot captured via PowerShell; settings file created under `%APPDATA%\Myosteady`.

### Task 9: Windows input pipeline (hook, injection, gate adapter, hotkeys, watchdog, overlay)

**Files:**
- Create: `src/Myosteady.App/Windows/NativeMethods.cs`, `MouseHookService.cs`, `InputPipeline.cs`, `IInputInjector.cs`, `SendInputInjector.cs`, `HotkeyService.cs`, `ForegroundAppSampler.cs`, `Views/ClickIndicatorWindow.xaml(.cs)`, `Services/Log.cs`
- Test: `tests/Myosteady.Core.Tests/InputMathTests.cs` for pure coordinate normalization/warp decisions; runtime checks on Windows host; manual checklist in docs.

**Interfaces:**
- Pure helpers in Core `InputMath.cs`: `NormalizeAbsolute(int x, int y, VirtualScreen vs) -> (int nx, int ny)`, `ShouldResync(int dx, int dy, int thresholdPx=250)`, `record struct VirtualScreen(int X, int Y, int Width, int Height)`, `VirtualScreen.Normalize(x, y)`.
- `IInputInjector`: `bool MoveAbsolute(int x, int y)`, `bool ButtonDown(MouseButton button)`, `void MoveRelative(int dx, int dy)` (watchdog probe).
- `InputPipeline`: `long ProcessMove(long x, long y, bool injected, long nowMs) -> MoveResult` (PassThrough or Suppress + injected target); `ClickGateAction ProcessButtonDown(MouseButton, long nowMs)`; `ClickGateAction ProcessButtonUp(MouseButton, long nowMs)`; `ClickGateAction ProcessButtonTick(MouseButton, long nowMs)`; `void SetConfiguration(...)`; `void SetCalibrating(bool)`; `void SetBypassed(...)`; events for indicator/state. All under one lock; all non-injected move paths update `lastActual`; warp >250 px resyncs; deadband hold still suppresses; injection failure resyncs and passes through.
- `MouseHookService`: dedicated thread, `SetWindowsHookExW(WH_MOUSE_LL)`, message pump, no logging/process lookups in callback, heartbeat, re-install support.
- `HotkeyService`: RegisterHotKey on hidden settings window handle for Ctrl+Alt+P (toggle) and Ctrl+Alt+Esc (emergency disable), unregister on exit.
- `ForegroundAppSampler`: background 250 ms timer, updates cached excluded flag / RDP flag, cancels pending gate on transition, never called from hook callback.
- Watchdog: background 5 s zero-delta `SendInput` probe; live hook callback updates heartbeat; missing heartbeat re-installs hook, resyncs, logs.
- `ClickIndicatorWindow`: non-activating click-through topmost ring near cursor (amber pending, green committed, hide on release), failure tolerated.
- `App` wiring: tray menu/icon state, hotkey actions, calibration start/stop (5 s, bypass both filter and guard, feed `TremorCalibrator`, apply suggestion), exclusions, startup, support link (`https://github.com/eutychus/myosteady#support`).

**Verification:** Windows-host smoke via WSL interop: app launches, hook installs (log/heartbeat), settings screenshot, toggle hotkey via SendInput changes state, emergency hotkey disables, tray process stays alive, no crash after calibration start/cancel, restart loads settings. Unit tests for `InputMath`: normalization edges, negative/multi-monitor origins, zero-size screen, warp thresholds.

### Task 10: Velopack updates, local scripts, CI and release workflows

**Files:**
- Create: `.github/workflows/ci.yml`, `.github/workflows/release.yml`, `scripts/check.sh`, `scripts/check.ps1`, `scripts/build-local.sh`, `scripts/build-local.ps1`, `scripts/package-local.ps1`, `docs/releases/v0.1.0.md`
- Modify: `src/Myosteady.App/Program.cs` (`VelopackApp.Build().Run()` first), `App.xaml.cs`/update service integration.

**Interfaces:**
- `UpdateService` (direct build only, excluded by `STORE_BUILD`): check/download/apply via Velopack `UpdateManager`; errors non-fatal, surfaced to `AppState.UpdateStatus`.
- Local scripts: `scripts/check.sh` sources `~/.dotnet` if present, restores, builds solution Release, runs tests, runs Sim to `docs/benchmarks.md.tmp`/stdout; `scripts/build-local.*` publish self-contained win-x64; `scripts/package-local.ps1` builds unsigned Velopack package on Windows.
- `ci.yml`: on `pull_request` to `main`; read-only; ubuntu-latest; setup-dotnet 10.0.x; run `bash scripts/check.sh`.
- `release.yml`: on `push` to `main` only; windows-2025; verify; skip only if published release `v<version>` exists; delete same-tag draft; dotnet publish; install pinned `vpk`; `vpk pack`; draft release (`gh release create --draft`); upload all pack assets (verify feed JSON + Setup.exe + nupkg) and SHA256SUMS; verify assets via `gh release view --json assets`; publish draft; no signing secrets in v0.1.0.

**Verification:** YAML syntax reviewed; local check passes; first push release run checked; if packaging fails, fix and push follow-up commit; only report actual outcome.

### Task 11: Documentation, Store/signing scaffolding, community files

**Files:**
- Create: `README.md`, `LICENSE`, `PRIVACY.md`, `SECURITY.md`, `CONTRIBUTING.md`, `.github/FUNDING.yml`, `.github/ISSUE_TEMPLATE/bug_report.yml`, `.github/ISSUE_TEMPLATE/feature_request.yml`, `.github/PULL_REQUEST_TEMPLATE.md`, `.github/dependabot.yml`, `docs/architecture.md`, `docs/testing.md`, `docs/signing.md`, `docs/store-submission.md`, `docs/ml-roadmap.md`, `docs/support.md` (if useful), `packaging/msix/AppxManifest.xml`, `docs/benchmarks.md` (generated from Sim), `docs/releases/v0.1.0.md`; move/copy research report into `reports/` (already there).
- Content requirements: honest limitations (elevated/UAC/lock/raw-input/RDP), unsigned alpha warning, simple install steps, optional support section with no paywall, privacy/telemetry statements, accessibility status, synthetic benchmark labels, Store listing draft with optional tip disclosure, signing options comparison and future workflow hook, contribution/test instructions, ML dataset findings and roadmap, license MIT.
- Verification: links/paths resolve; README no broken local file references; docs do not claim unverified Windows runtime or clinical results.

### Task 12: Whole-project verification, review, GitHub publication

**Files:** any fixes; `docs/testing.md` updated with actual results.

- [ ] Run `bash scripts/check.sh` on Linux — all tests pass, Sim table finite.
- [ ] Build WPF app on Linux Release and publish win-x64 self-contained.
- [ ] Copy/publish to Windows host and run smoke: launch, screenshot, tray/hook logs, toggle/emergency hotkeys, calibration start/cancel, restart/settings persistence; record actual results.
- [ ] Dispatch fresh subagent code review of core + Windows pipeline + workflows; fix blockers and re-run tests.
- [ ] `gh repo create eutychus/myosteady --public --source . --remote origin --push` after setting description/topics/homepage; push `main`.
- [ ] Watch release workflow to completion; verify release assets, tag, feed JSON; fix issues and re-push if needed.
- [ ] Configure repo metadata (description, topics, features); confirm `.github/FUNDING.yml` recognized if visible.
- [ ] Final report to user with repo URL, release URL, what works, what remains manual (physical mouse ergonomics, Narrator/high-contrast, Windows signing, Store submission, Sponsors onboarding, stray repo cleanup).
