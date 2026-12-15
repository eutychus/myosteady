# Myosteady — Design

_Date: 2026-12-15 · Status: draft for approval_

## 1. Intent and why

Myosteady is a free, open-source Windows application that makes the mouse pointer steadier and prevents shaky-hand misclicks for people with hand tremor (essential tremor, Parkinsonian tremor, intention tremor, MS-related tremor, and other causes). It is a user-mode alternative to SteadyMouse and similar paid tools.

The research report (`reports/Tremor assistive mouse software.md`) found that:

- SteadyMouse is mature but closed, Windows-only, $43–$127, manually tuned, and has no per-app profiles or guided calibration.
- New paid entrants exist, but no mature open-source Windows tool combines smoothing with a click/drag guard, calibration, and per-app exclusions.
- The strongest clinical evidence is for **click/drag assistance and cursor stabilization together**, not for a single magic filter.
- One Euro adaptive smoothing is the best-supported default; a fixed low-pass and moving average are useful alternatives; WFLC and ML are later research tracks.
- No public dataset of high-rate relative mouse input from clinically diagnosed tremor patients exists. Synthetic tremor injected into clean pointing traces is the realistic v1 evaluation method.
- A standard-user `WH_MOUSE_LL` hook + `SendInput` is the simplest installable architecture. It cannot cover elevated windows, UAC/lock screens, or raw-input games; the app must state that plainly.
- C#/.NET 10 LTS + WPF + P/Invoke is the lowest-risk stack for a solo maintainer; Velopack gives a per-user installer and delta updates from GitHub Releases; Store MSIX can come later with Microsoft re-signing.
- Optional tipping should be a passive link, identical for everyone, with no paywall.

## 2. Goals

1. A Windows 10/11 x64 tray app that noticeably steadies the pointer in ordinary desktop apps without requiring a driver, administrator rights at runtime, or a separate runtime install.
2. At least three selectable stabilization algorithms: **One Euro** (default, speed-adaptive), **fixed low-pass** (predictable heavy smoothing), and **moving average** (classic FIR-style smoothing).
3. A per-button **hold-to-click guard** (left/right/middle) that suppresses accidental quick presses while preserving intentional clicks, double-clicks, and click-and-drag.
4. Fast recovery: tray toggle, `Ctrl+Alt+P` enable/pause, and `Ctrl+Alt+Esc` emergency disable. Filtering is off on first run and never runs without a visible tray indicator and status text. “Start with Windows” starts hidden in the tray, resumes the last enabled state, and shows a one-time balloon (“Myosteady is steadying your pointer”) so login behavior is never silent.
5. Simple tuning: Feather / Balanced / Strong presets, a 1–10 strength scale, pointer speed 50–100%, a leaky hold-still zone, and a short **Measure my tremor** calibration that suggests a preset using only on-device data.
6. Per-app skip list (foreground process names) plus automatic pause in Remote Desktop sessions. Pass input through unchanged whenever filtering is off, bypassed, excluded, calibrating, failing, or backed up.
7. Local-only storage and no telemetry, no keyboard hook, no screen capture, and no raw-input logs by default.
8. Reproducible local and CI checks on the pure core; Windows-only integration testing documented and clearly separated.
9. A public GitHub repository at `github.com/eutychus/myosteady` with README, MIT license, privacy policy, contribution/security docs, funding link, issue templates, and research/design docs.
10. Distribution scaffolding: per-user Velopack installer + updater for direct downloads, release workflow on `main`, unsigned v0.1.0 release, and prepared (not submitted) MSIX/Store and code-signing plans.

## 3. Non-goals for v0.1.0

- Kernel driver, Windows service, UIAccess, elevation, or any attempt to filter elevated apps, UAC, lock/sign-in screens, or raw-input games.
- Changing Windows pointer settings or requiring system-wide configuration changes.
- WFLC/FLC adaptive cancellation, fixed notch filters, Kalman, or a shipped neural network.
- Dwell clicking, switch access, icon/target snapping, scroll filtering, per-device profiles, localization.
- Paid features, trials, ads, accounts, analytics, or an in-app card/payment flow.
- A signed v0.1.0 executable or an actual Microsoft Store submission. Signing and Store packaging are prepared for later.

## 4. Anti-goals / failure conditions

- A stuck, drifting, or flying cursor; a blocked deliberate click, drag, or double-click; or a hook that silently stops working.
- Blocking input with no visible state and no fast escape.
- Removing slow intentional corrections with a per-event deadband or by freezing the cursor for an entire drag.
- Logging or transmitting pointer coordinates.
- Claiming clinical benefit, diagnosis, or “tremor removal %” from synthetic benchmarks.
- Making the user install a runtime, buy a certificate, or use a terminal before trying the app.

## 5. Constraints

- Windows 10 1809+ / Windows 11, x64 for v0.1.0. ARM64 and Windows on Arm are future work.
- .NET 10 LTS (supported through November 2028), MIT-licensed libraries only in shipped code.
- Local development environment is WSL2 Linux with access to the Windows 11 host through WSL interop (`powershell.exe`, Windows `dotnet`, interactive session 1). Core tests and simulation run on Linux; the app can be published and smoke-tested on the Windows host (launch, settings UI, tray, hook installation, hotkeys, screenshots) before pushing. Real physical-mouse ergonomics and Narrator/high-contrast testing still require a person and remain documented manual checks. Do not claim verification that has not happened.
- Windows signing and Store credentials do not exist yet; v0.1.0 direct builds are unsigned.
- GitHub account `eutychus`; `gh` is authenticated with `repo` and `workflow` scopes. No Sponsors profile is active yet; the funding link is still included as requested.
- Builds/releases on GitHub happen only from `push` to `main` (no tags, schedules, or manual release triggers). PR checks may test/compile but must not package or release.

## 6. Approaches considered

1. **C#/.NET 10 + WPF + Win32 P/Invoke + Velopack + MSIX later — chosen.** One language for tray, settings, hook, tests; mature UI Automation/keyboard/high-contrast support; self-contained install; straightforward Windows CI. Cost: larger download than Rust; real UI/hook tests require Windows.
2. **Rust + native Win32/egui.** Small binary and local Linux builds, but weaker accessibility certainty, more unsafe UI code, immature tray/installer ergonomics. Rejected for v0.1.
3. **Rust + Tauri/WebView2.** Web UI flexibility, but two languages, WebView2 dependency, and accessibility must be verified. Rejected.
4. **Kernel driver / Interception.** Only path to elevated/raw-input coverage, but WHQL/attestation signing, MSIX/Store incompatibility, and major security/anti-cheat burden. Rejected.

The user chose approach 1.

## 7. Design

### 7.1 Repository layout

```text
myosteady/
  Myosteady.sln
  Directory.Build.props            # version, common settings
  src/
    Myosteady.Core/                # net10.0, no Windows dependencies
      Filters/                     # OneEuroFilter2D, ExponentialLowPass, MovingAverageFilter2D
      TremorEngine.cs              # virtual raw position -> filter -> quantized absolute target
      FilterPresets.cs             # strength/algorithm -> filter parameters
      ClickGate.cs                 # deterministic per-button state machine
      Calibration/                 # TremorCalibrator + spectral analysis + recommendation
      Settings/                    # AppSettings + validation + exclusions matcher
      Simulation/                  # synthetic tremor, trajectories, metrics
    Myosteady.App/                 # net10.0-windows WPF + WinForms NotifyIcon
      Program.cs / App.xaml
      Windows/                     # MouseHookService, InputPipeline, NativeMethods, HotkeyService, StartupService, UpdateService
      Views/                       # SettingsWindow, ClickIndicatorWindow
      Services/                    # TrayIconService, SettingsStore, AppController
      Resources/                   # app.ico, app-off.ico
  tests/Myosteady.Core.Tests/      # xUnit tests (cross-platform)
  tools/Myosteady.Sim/             # benchmark CLI used locally/CI
  scripts/                         # bootstrap/check/build-local/package-local (bash + PowerShell)
  packaging/msix/                  # Store manifest template and notes
  .github/workflows/               # ci.yml (PR), release.yml (push main)
  docs/                            # design, architecture, signing, store, ML roadmap, testing, releases
  reports/ + research_notes/       # research outputs
```

### 7.2 Core pipeline (`Myosteady.Core`)

**Engine contract.** `TremorEngine` is pure and deterministic. It is constructed from filter parameters and a speed scale. On each **raw relative delta** it accumulates a virtual raw position, filters that position, applies a leaky deadband, and returns the absolute integer cursor target.

- Filtering the position (not integer increments) avoids rounding loss; double-precision state preserves fractional motion.
- Speed scale multiplies raw deltas before accumulation (50–100%). This is an in-app pointer-speed control, not a Windows setting change.
- Time is passed explicitly (`long` timestamp in ms, converted to seconds) so filters are testable. `dt` is clamped to `[0.001, 0.050]` s; events with `dt <= 0` reuse the last valid interval.
- Resync sets raw/filter positions to the actual cursor position; used at startup, after injection failure, after large warps, session changes, or when re-enabled.
- Deadband (0–4 px, default 1 px) is applied **after** filtering against the last emitted integer target: hold the previous target until the filtered position is at least the deadband away. Because filtered position keeps integrating, slow intentional motion still leaks through. Deadband 0 disables it.
- No prediction/overshoot; output is clamped to the virtual desktop by the Windows adapter.

**Filters.**

1. `OneEuroFilter2D` — speed-adaptive first-order low-pass. Per-axis low-pass on position; derivative low-pass at `derivativeCutoff = 1 Hz`; speed magnitude `|v|` from the filtered derivative vector drives one shared cutoff `f_c = minCutoff + beta * speed`. Equations from Casiez et al. 2012. This shared-speed variant keeps diagonal responsiveness consistent; document it as a deliberate variant.
2. `ExponentialLowPassFilter2D` — fixed first-order low-pass at `cutoffHz` per axis (`alpha = 1 - exp(-2π f_c dt)`), predictable heavy smoothing.
3. `MovingAverageFilter2D` — time-windowed average of position samples over `windowMs` (default 40–200 ms range), not a fixed sample count, so irregular event rates behave sensibly.

**Strength and presets.** Strength 1–10 is the single tuning scale. Feather = 2, Balanced = 5, Strong = 8; moving a slider to another value switches the preset label to Custom.

| Strength | One Euro `minCutoff` (Hz) | One Euro `beta` | Low-pass cutoff (Hz) | Moving-average window (ms) |
|---|---|---|---|---|
| 1 | 2.20 | 0.0030 | 3.00 | 40 |
| 2 (Feather) | 1.70 | 0.0040 | 2.70 | 58 |
| 5 (Balanced) | 1.00 | 0.0070 | 1.75 | 111 |
| 8 (Strong) | 0.60 | 0.0120 | 0.90 | 164 |
| 10 | 0.42 | 0.0150 | 0.50 | 200 |

Intermediate values are interpolated smoothly in log space and rounded for display. `beta` assumes screen pixels/second. Presets are starting points; no clinical claim is attached.

**Click gate.** `ClickGate` is a pure per-button state machine, independent of Windows timers.

- States per button: `Idle → Pending → Held → Idle`. The gate only acts while the master switch is on and the pipeline is not bypassed/excluded/calibrating/in Remote Desktop; when filtering is off, all buttons (including guard-enabled ones) pass through untouched.
- Gated button down: enter `Pending`, suppress the original event. After `holdMs` (80–400 ms, default 150 ms) the adapter asks the gate to `Tick`; if still pending and enabled, it becomes `Held` and the adapter injects button-down. If that injection fails, the gate returns to `Idle`, the pipeline fails open (disables filtering/guard and reports an error), and the orphan physical up is harmless.
- Release while `Pending`: cancel, suppress; no click is sent.
- Release while `Held`: **pass the physical up through unchanged** (no injected up is needed and there is no second injection that can fail). The target has seen an injected down followed by a normal up.
- Because down is injected once and stays down until the physical release, click-and-drag works naturally; successive gated clicks remain ordinary down/up pairs and therefore can form double-clicks. Tests cover double-clicks at minimum and maximum hold times against the default system double-click interval.
- One lock in the pipeline serializes physical down/up, timer ticks, injection, and state changes. Disabling the guard or filtering cancels pending timers; if a button is `Held`, its physical up passes through (never strand a button down). `Reset()` is used on session disconnect.
- Unsupported: X buttons, wheel as button, dwell, double-click bounce normalization. Wheel and non-gated buttons always pass through.

**Calibration.** `TremorCalibrator` accepts raw relative samples `(tMs, dx, dy)` collected while filtering is temporarily bypassed for 5 s.

- Build a uniform 125 Hz position series by cumulative sum and linear interpolation; subtract a linear trend per axis; apply a Hann window; compute power spectra 3–12 Hz for x and y (0.25 Hz grid or FFT). Peak frequency is the strongest bin; tremor-band RMS displacement and peak-to-band power ratio give a simple confidence measure.
- If fewer than ~1.5 s of samples or almost no movement, return `InsufficientData` (“No shake detected yet”).
- Recommendation by band RMS: under 1.5 px → Feather/1; 1.5–4 px → Balanced/5; 4–8 px → Strong/8; above 8 px → custom strength 9. Bounds: strength 1–10. It is explicitly an aid, not a diagnosis; the UI shows measured frequency, jitter, suggested preset, and lets the user apply or dismiss.
- Calibration suspends **both** motion filtering and the click guard for its duration; all events pass through unchanged, and collection stops automatically at timeout or cancel.

**Settings and exclusions.** JSON-serializable `AppSettings` with defaults:

```json
{
  "enabled": false,
  "preset": "balanced",
  "algorithm": "one-euro",
  "strength": 5,
  "pointerSpeedPercent": 100,
  "deadbandPx": 1.0,
  "clickGuardEnabled": true,
  "guardLeft": true,
  "guardRight": false,
  "guardMiddle": false,
  "clickHoldMs": 150,
  "excludedApps": [],
  "startWithWindows": false,
  "checkForUpdates": true
}
```

The first-run default is filtering **off**; when the user turns it on, Balanced + hold guard on left is the starting experience. `SettingsValidator` clamps all numeric fields and normalizes exclusions (trim, lowercase, strip `.exe`, drop empties, dedupe). `AppExclusionMatcher.IsExcluded(processName, excluded)` is case-insensitive.

**Simulation/metrics.** `Simulation` provides synthetic trajectories (hold-still, straight/curved pointing, step) and tremor (sum of 1–3 oscillators in 3–12 Hz with slow amplitude/frequency drift plus noise) at 125 Hz default, optional irregular intervals and integer quantization. Metrics: hold-still residual RMS, tremor-band attenuation, tracking RMSE versus clean path, step response time to 50/90%, and overshoot. `tools/Myosteady.Sim` prints a comparison table across algorithms/presets and can write markdown.

### 7.3 Windows app (`Myosteady.App`)

**Startup and lifecycle.** STA WPF app; single-instance mutex. First launch (no settings file) opens Settings with filtering off and a plain-language safety note. Later launches start in tray; launching again signals the running instance to show Settings. Closing Settings hides to tray; “Exit” from tray actually exits and removes the hook. Launch with `--tray` starts hidden (used by Start with Windows) and resumes the saved enabled state with a visible tray icon and login balloon, as described in Goal 4. The executable manifest declares `asInvoker` (no admin), `PerMonitorV2` DPI awareness, and long-path awareness.

**Hook and injection.**

- Dedicated hook thread pumps messages and installs `WH_MOUSE_LL` (`SetWindowsHookExW`). Callback runs only the small, lock-protected pipeline and returns immediately. It performs no foreground-process lookup, file I/O, logging, or UI work; errors are queued to a background reporter. There is no unbounded queue.
- `MouseHookService` exposes raw hook events to `InputPipeline`; `IInputInjector` wraps `SendInput`.
- All injected events (`LLMHF_INJECTED` / `LLMHF_LOWER_IL_INJECTED`) pass through unchanged and never feed the filter. For every injected move event, the adapter sets `lastActual = pt` (the injected move's resulting position).
- Every **passed-through physical move** (filtering off, bypass, excluded app, calibration, warp, deadband no-op) also sets `lastActual = pt`. `lastActual` therefore always means “where the system cursor is after the previous event.”
- Ordinary move under active filtering: `dx = pt.x - lastActual.x`, `dy = pt.y - lastActual.y`; engine returns an absolute target. If the target equals `lastActual` (deadband hold / slow motion within the band), the physical event is still suppressed and `lastActual` is unchanged. Otherwise inject absolute virtual-desktop movement (`MOUSEEVENTF_MOVE | MOUSEEVENTF_ABSOLUTE | MOUSEEVENTF_VIRTUALDESK`) using the per-monitor-aware virtual-screen rectangle (`GetSystemMetrics(SM_XVIRTUALSCREEN/.../SM_CYVIRTUALSCREEN)`): `nx = round((x - vx) * 65535 / max(1, vw - 1))`, same for y, clamped to 0–65535; then suppress the physical event. Absolute injection avoids re-applying Windows pointer acceleration to already-accelerated `pt` deltas. If `SendInput` fails or returns zero events, resync the engine to the real cursor (`GetCursorPos`), log on the background thread, and let the event pass (fail open).
- Warp guard: a single physical delta larger than 250 px in either axis is treated as a warp/cursor jump; resync and pass through. `SystemEvents.DisplaySettingsChanged` (display/DPI change) also resyncs and reloads the virtual-screen bounds.
- A watchdog guards against Windows silently removing the hook: every 5 seconds the background watchdog injects a zero-delta relative move through `SendInput`; a live hook observes this injected event and updates a heartbeat. If no heartbeat is observed, the watchdog re-installs the hook, resyncs, and logs the recovery (input passes through while no hook is installed). The probe is validated on the Windows host during implementation; if Windows does not deliver zero-delta moves to the hook, an equivalent harmless injected probe is used.
- Button/wheel events go through `ClickGate` when active; gating uses a one-shot `System.Threading.Timer` per pending button. Injected down events pass through on re-entry; physical up events while `Held` pass through unchanged.
- `ForegroundAppSampler` runs on a background thread every 250 ms, updates a volatile cached exclusion boolean, and cancels pending gates when the foreground app becomes excluded. The hook callback only reads the cached value. Remote Desktop detection (`GetSystemMetrics(SM_REMOTESESSION)`) forces bypass with an explanatory state and is rechecked by the sampler.
- Global hotkeys registered via `RegisterHotKey` on the hidden settings window: `Ctrl+Alt+P` toggles enabled; `Ctrl+Alt+Esc` disables immediately. Tray menu duplicates both. Background exception handling fails open, writes a short local error, and surfaces state in the tray.

**Click progress indicator.** A small non-activating, click-through topmost WPF overlay near the cursor appears while a gated button is `Pending` (amber ring) and briefly turns green when the down event is committed, then fades/hides. It is a visual aid only; state is also reflected in tray text and settings. If the overlay cannot be created, the guard still works.

**Tray and state.** `NotifyIcon` with `app.ico` (active) and `app-off.ico` (off/paused/bypassed). Context menu: Enable/Pause filtering (checkable), Measure my tremor…, Pause for 5 minutes, Open settings, Support Myosteady, Exit. Tooltip and menu text show state without relying on color. Balloon tips only for first-run/error states, not routine toggles.

**Settings window.** Large, keyboard-operable WPF controls, visible focus, system high-contrast-friendly brushes, UI Automation names/labels, logical tab order, no color-only status:

1. Header + big status text + primary toggle button (“Start filtering” / “Pause filtering”).
2. Presets (Feather, Balanced, Strong, Custom), algorithm selector, strength slider with −/+ buttons and numeric value, pointer speed slider (50–100%), deadband slider (0–4 px). Changing strength/algorithm reflects Custom when not matching a preset.
3. Click guard: enable checkbox; left/right/middle checkboxes; hold-time slider (80–400 ms) with value.
4. Measure my tremor panel: button, 5-second countdown/progress, result text (frequency, jitter, suggested preset), Apply/Dismiss. Temporarily bypasses filtering.
5. App exclusions: multi-line text box (one process name per line, comments in docs) and helper text.
6. Startup/updates: Start with Windows (direct build; hidden in Store build), Check for updates automatically (direct build), “Check now” button and status; Store build shows no update controls.
7. About/Support: version, “Free and open source · MIT · No telemetry”, repo link, privacy link, optional Support button (opens browser), hotkey reminder.
8. Footer: Save is live (changes apply immediately, persisted with short debounce), Reset to defaults button, Close to tray button.

**Persistence.** `%APPDATA%\Myosteady\settings.json`, atomic write (temp + replace), corrupt-file fallback to defaults with a backup rename. `%APPDATA%` (Roaming) is used deliberately so it does not collide with Velopack’s default `%LOCALAPPDATA%\Myosteady` install root for pack ID `Myosteady`. No pointer data stored. Logs (`%APPDATA%\Myosteady\logs\app.log`) contain lifecycle/error events only, never coordinates or process names unless the user explicitly excludes an app (the list itself is settings).

**Startup registration (direct build only).** `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\Myosteady` = quoted exe path + `--tray` (starts hidden in tray). Store build hides this and leaves startup to the MSIX manifest/task. Uninstaller removes it via Velopack hook if possible or docs/FAQ.

**Updates (direct build only).** `VelopackApp.Build().Run()` is the first statement in `Program.Main`. `UpdateService` uses Velopack `UpdateManager` with a GitHub source for `https://github.com/eutychus/myosteady`, channel `stable`; check on startup after a short delay when enabled and on demand; background download; apply-on-restart prompt/status in Settings and tray. Store build (`STORE_BUILD` compilation constant) excludes Velopack calls and update controls entirely.

**Tipping.** About has one optional “Support Myosteady” button that opens the README `#support` section in the default browser; no app behavior depends on it and there is no nagging. Because GitHub Sponsors is not yet active for `eutychus`, `.github/FUNDING.yml` uses `custom: ["https://github.com/eutychus/myosteady#support"]`; once Sponsors is enabled, switch to `github: [eutychus]` and the README/app link to `https://github.com/sponsors/eutychus`. README and Store draft include the same optional link and state that all features stay free.

### 7.4 Packaging, CI, and release

**Versions.** Single source: `Directory.Build.props` `<Version>0.1.0</Version>`. Every merge to `main` runs release workflow; if `v<version>` release/tag already exists, the release job exits without publishing. To cut a release, the version is bumped in a PR merged to `main`.

**Workflows.**

- `.github/workflows/ci.yml`: `pull_request` → `main` only. `permissions: contents: read`. Ubuntu job: install .NET 10, `bash scripts/check.sh` (restore, build including WPF compile check, tests, simulation smoke). No secrets, no packaging, no artifacts.
- `.github/workflows/release.yml`: `push` → `main` only. `permissions: contents: write` in the release job only; `concurrency` serialized, no cancel. Steps: verify on `windows-2025`; read version; if a **published** release `v<version>` already exists, skip; delete any leftover draft for the same tag and recreate it; `dotnet publish src/Myosteady.App -c Release -r win-x64 --self-contained true -o artifacts/publish`; install pinned `vpk`; `vpk pack` with pack ID `Myosteady`, title `Myosteady`, main exe `Myosteady.exe`, icon, version, channel `stable`; create a **draft** GitHub Release first; upload the Velopack assets including `Setup.exe`, packages, `releases.stable.json`, and SHA-256 sums; verify every required asset exists on the draft through the GitHub API; only then publish the draft. A failed upload therefore leaves a draft and is retried on the next merge instead of being skipped forever. Release notes come from `docs/releases/v<version>.md` with a generated fallback. No signing credentials in v0.1.0; release notes clearly mark unsigned.
- No `workflow_dispatch`, tag, schedule, or `workflow_run` release triggers.
- Before the first push that can auto-release, run a Windows-host smoke of the built app via WSL interop: launch, settings window and screenshot, tray process, hook installation/reinstall, hotkey toggle/emergency off, save/reset settings. Record what was and was not verified in the release notes.

**Local automation.** `scripts/check.sh` and `scripts/check.ps1` run restore, core tests, WPF compile check, and benchmark smoke. `scripts/build-local.sh/.ps1` produce a self-contained win-x64 publish; `scripts/package-local.ps1` builds an unsigned Velopack package on Windows. Core tests run on Linux and Windows. WPF runtime/hook tests are documented as manual Windows checks.

**Signing (later).** `docs/signing.md` documents SignPath Foundation for OSS (free, manual approval) vs Azure Artifact Signing Basic ($9.99/mo, US/Canada individual) vs OV cert; Velopack signing options; signing the installer/updater stubs and verifying every shipped PE with `signtool verify /pa /v`/timestamp check. Release workflow has a documented insertion point but no active signing until credentials exist.

**Store (later).** `packaging/msix/AppxManifest.xml` template (runFullTrust, mediumIL, StartupTask, no network capability), `docs/store-submission.md` with listing copy, certification notes, privacy policy URL, support URL, optional tip disclosure, limitations, test instructions, and steps to package with MakeAppx and submit through Partner Center. The Store build compiles with `STORE_BUILD` and omits GitHub update code and in-app update/startup registry controls.

### 7.5 Testing and verification

- Unit tests: filter math (attenuation at known frequencies, impulse/step, dt clamping), engine (rest stability, step tracking, deadband leak, speed scale, resync, no drift, integer quantization), click gate state transitions/timing, calibration on synthetic sinusoids and empty data, settings validation/exclusion matching, simulation invariants.
- Simulation output saved to `docs/benchmarks.md` after running locally; numbers labeled synthetic.
- Windows manual checklist in `docs/testing.md`: first-run flow, enable/pause via tray and hotkeys, emergency off, click guard (click, double-click, drag, accidental quick press), every preset/algorithm, deadband, calibration, exclusions, cursor warp, multi-monitor mixed DPI, pointer speed/Enhance Pointer Precision combinations, elevated app/UAC/lock/RDP behavior, sleep/resume, uninstall/update, Narrator/high-contrast/200% scaling.
- GitHub Actions will verify build/test/publish/package. Do not report Windows runtime success without evidence.

### 7.6 Privacy, security, accessibility, legal

- **Privacy:** pointer deltas processed in memory only; no keyboard hook; no screen capture; no telemetry; network only for direct-build GitHub update checks (can be disabled) and user-clicked links. `PRIVACY.md` and Store privacy policy URL. Explicit local-only calibration; no raw trace export in v0.1.
- **Security:** no admin manifest, `asInvoker`, no driver/service, fail-open behavior, bounded processing, no obfuscation/packing, dependency updates via Dependabot, `SECURITY.md`, least-privilege workflows, pinned major actions (full-SHA pinning recommended when credentials are added).
- **Accessibility:** large targets, keyboard access to everything, focus visuals, automation names, no color-only state, status text, high contrast/system brushes, 200% scaling check; Store “Accessible” declaration withheld until manually verified with Narrator/high contrast/users.
- **Legal/claims:** not a medical device; no diagnosis/treatment claims; synthetic/proxy benchmark disclosure; MIT license; third-party notices if required; “SteadyMouse” is named only as prior art with no affiliation or trademark misuse.

## 8. Key decisions left to the builder

- Exact WPF layout/theme and control styling, as long as accessibility and large-target requirements hold.
- Internal API names and file organization beyond the repository layout and main contracts.
- Exact calibration estimator implementation and threshold wording, preserving transparent “aid, not diagnosis” framing.
- Velopack CLI invocation details and asset naming, verified against the pinned `vpk` version during implementation.
- Release notes wording, icon art, and README structure.

## 9. Owner actions and calls made in review

1. **Calls made by the builder (minor, reversible):** Start with Windows resumes the last enabled state in the tray and shows a login balloon; the click guard is inactive whenever the master switch is off and calibration suspends both filter and guard; the physical button-up is passed through once a gated down has been injected; settings/logs live under `%APPDATA%\Myosteady`; the Support/FUNDING link goes to the README `#support` section until GitHub Sponsors is active.
2. **Owner action later:** enable GitHub Sponsors at `github.com/sponsors/eutychus` if direct tipping should be collected; then swap the support links. Microsoft Store developer registration and a signing identity are also deferred.
3. **Cleanup:** an empty public repository `eutychus/invalid` was accidentally created during GitHub API probing and cannot be deleted with the current `gh` token scopes (`delete_repo` missing). It is unrelated to Myosteady and should be deleted by the owner or after re-authorizing `gh`.

## 10. Delivery checklist

- [ ] Public GitHub repo, MIT license, README, funding link, issue templates
- [ ] Core library + tests + simulation CLI
- [ ] WPF tray app, hook pipeline, settings UI, calibration flow, exclusions, hotkeys, click overlay
- [ ] Velopack integration + release workflow on `push` to `main`
- [ ] PR check workflow + local scripts
- [ ] Signing/Store/MSIX docs and manifest template, Store listing draft
- [ ] Privacy/security/contributing/testing/ML roadmap docs
- [ ] Research report and notes committed
- [ ] First push to `main`, verify release workflow, report actual verification status and limitations
