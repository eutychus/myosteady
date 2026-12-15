# Testing and verification

Myosteady splits verification into three layers: cross-platform core tests, CI checks on pull requests and `main`, and Windows-host smoke/manual checks. The Windows-only behavior cannot be fully proven by the Linux suite, so this page records exactly what was and was not verified.

## Automated checks

Run:

```bash
bash scripts/check.sh      # Linux/macOS
pwsh ./scripts/check.ps1   # Windows
```

Both run:

1. `dotnet restore Myosteady.sln` and `dotnet build -c Release -warnaserror`.
2. xUnit tests in `tests/Myosteady.Core.Tests` (126 tests at v0.1.0).
3. `tools/Myosteady.Sim` benchmark smoke (must produce a finite markdown table).
4. `dotnet build src/Myosteady.App -c Release -p:StoreBuild=true` to verify the Store flavor still compiles.

### What the 126 core tests cover

| Area | Coverage highlights |
|---|---|
| Filters (`FilterTests`) | One Euro first-sample/pass-through, 6 Hz attenuation, speed-adaptive ramp tracking vs fixed low-pass, reset, invalid `dt`/NaN safety; low-pass attenuation, DC tracking and −3 dB at cutoff; moving-average window/pruning and irregular time intervals. |
| Presets (`PresetTests`) | Every strength-table value from the design, clamping, preset strength mapping, preset matching for algorithms. |
| Engine (`TremorEngineTests`) | Virtual raw position with speed scale, integer target without drift, deadband hold + leak, zero deadband, resync clears lag, duplicate/backward/huge timestamps stay finite, no overshoot, filter factory types. |
| Click gate (`ClickGateTests`) | Hold/inject, early release suppress, physical up pass-through after held, ungated buttons, repeat down while pending, double-click timing at default hold, clean pairs at hold extremes, cancel pending, reset, hold clamp. |
| Settings (`SettingsTests`) | Defaults match design, round-trip, kebab-case enums, invalid JSON returns null, clamping, NaN deadband, exclusion normalization/dedupe/matching, preset consistency. |
| Calibration (`CalibrationTests`) | 6 Hz/5 px sine frequency + RMS + Balanced, small sine → Feather, large → 9, stationary → NoTremorDetected, empty/short → InsufficientData, single-axis, irregular sampling, non-finite skip, reset; white noise, random walk, sub-band (0.5/1.5 Hz) and above-band (20 Hz) sines, sparse samples (8/64/99) and broadband in-band signals are rejected with no suggestion. |
| Simulation (`SimulationTests`) | Clean path shape, hold-still power, all algorithms/strengths + baseline + finite non-negative metrics, stronger low-pass lowers residual, baseline zero attenuation, markdown shape. |
| Input math (`InputMathTests`) | Absolute normalization corners/center, negative multi-monitor origins, clamping, degenerate screens, warp threshold boundaries and int extremes. |
| Input pipeline (`InputPipelineTests`) | Inactive pass-through, first-move sync, deadband hold + leak, bypass/resync, warp resync, `RequestResync`, external injected move resync, injection failure fail-open, calibration suspends filter+guard and collects samples, guard routing, repeated down does not restart pending, inject failure fault + matching up suppression, guard disabled, pending cancellation by bypass/remote/exclusion/calibration/guard-off/guard-change suppresses the matching orphan up, disabling while held passes up, RDP/exclusion/calibration bypass, filter change rebuild/resync. |

Not covered by those tests: actual WPF rendering/automation, the real `WH_MOUSE_LL` callback, real `SendInput` behavior on physical hardware, antivirus/SmartScreen, Velopack install/update, multi-monitor mixed-DPI behavior, and physical-mouse ergonomics.

## Windows host smoke record — 15 December 2026

Environment: Windows 11 (build 10.0.26300), interactive session, physical display 5120×2160 at 150% scaling; app published on Linux with `dotnet publish -c Release -r win-x64 --self-contained true` and copied to the Windows host; launched through WSL interop. First-run settings were reset between runs. UI Automation drove controls; screenshots were captured with a DPI-aware capture at physical pixels.

Verified in the final smoke build:

- App launches, creates its window, remains responsive, and logs `Click indicator ready`, `Global hotkeys registered`, `Mouse hook installed`, and `Started v0.1.0` in `%APPDATA%\Myosteady\logs\app.log`. The overlay handle/styles are created via `EnsureHandle()` on the UI thread at startup so the first gated click can show it immediately.
- First run opens the settings window with filtering off; status text says “Filtering is paused”.
- **Toggle button** (UI Automation invoke): settings `enabled` becomes `true`, status headline becomes “Filtering is on”, reason text says pointer stabilization is active, and the saved JSON updates.
- **Strength +/−** changes strength 5→6 (preset becomes `custom`) and 6→5 (preset returns to `balanced`).
- **Pointer speed slider** set to 80 updates the label to `80%` and JSON `pointerSpeedPercent` to 80.
- **Click guard checkbox** toggles `clickGuardEnabled` false→true; this is why the XAML uses `Checked`/`Unchecked` events rather than only `Click` (UI Automation TogglePattern initially exposed a miss).
- **Right guard checkbox** updates `guardRight`; **hold slider** set to 200 updates label `200 ms` and `clickHoldMs` 200.
- **Calibration start** enters “Measuring tremor - filtering is paused” and shows the paused-filtering explanation; **Calibration cancel** returns to “Filtering is on” and restores the default calibration text; letting it complete with no physical movement produces “Not enough motion data was recorded. Rest your hand on the mouse and try again.” and the Apply suggestion button stays absent (expected: injected automation input is ignored by design, and no suggestion is offered without data).
- **Hidden `--tray` launch** after an enabled run starts with `MainWindowHandle=0`, `first run: False`, and resumes enabled filtering; launching a second instance (single-instance check) shows the existing window and leaves only one process.
- **Window fit**: on the 150% scaled host the window is centered inside the monitor work area and fits (1380×1260 physical px within 5120×2088 work area); `FitToWorkArea` clamps to the monitor work area.
- **Watchdog**: after replacing the zero-delta probe (which produced no hook callbacks on Windows 11) with the 30-second no-callback refresh, idle runs show no repeated reinstall warnings or errors. `MouseHookService.HookChanged` now asks the pipeline to resync and refreshes tray/UI state after any install/reinstall attempt; `SystemEvents.DisplaySettingsChanged` asks for the same resync (logic covered by `RequestResync_NextPhysicalMovePassesThroughThenFiltersAgain`).
- HD screenshot captured from the host is stored at [docs/screenshots/settings.png](screenshots/settings.png).

Not directly verified in the smoke (requires a person with physical mouse hardware):

- End-to-end physical-mouse filtering and cursor feel for each algorithm/preset at different Windows pointer speeds and Enhance Pointer Precision settings.
- Real physical click guard timing: gated accidental tap, held click, double-click, drag-and-drop, and the amber/green click indicator (logic is unit-tested; `SendInput` down injection and timer scheduling are implemented but not exercised with a physical mouse).
- Foreground-app exclusion transition with a real second app, Remote Desktop pause, cursor warp, mixed-DPI multi-monitor, sleep/resume, touchpad/trackball.
- Narrator, Magnifier, high contrast themes, Windows text scaling 200–225%, keyboard-only traversal with a screen reader, and user testing with people with tremor.
- Velopack `Setup.exe` silent install, update download/apply from an older installed version, uninstall, and Start with Windows registry behavior. The release workflow itself built and published the installer and feed assets (see below), but the install/update/uninstall flow has not been exercised on a machine yet.
- Antivirus/SmartScreen behavior. v0.1.0 is unsigned.

## GitHub Actions release record — 15 December 2026

Repository: <https://github.com/eutychus/myosteady> (public, `main`). Two workflow runs were needed:

1. **Run [49629242103](https://github.com/eutychus/myosteady/actions/runs/49629242103) — failed in the final verify step.** `verify` and every build/pack/draft-upload step succeeded; creating the draft produced `Myosteady-stable-Setup.exe`, `Myosteady-0.1.0-stable-full.nupkg`, portable zip, `releases.stable.json`, `assets.stable.json`, `RELEASES-stable`, and `SHA256SUMS.txt`. The verify step failed on a PowerShell parse error (`$tag:` needs `${tag}:`) before it read any asset; the workflow left the unpublished draft in place.
2. **Run [49629756270](https://github.com/eutychus/myosteady/actions/runs/49629756270) — succeeded.** `verify` passed in 1m01s; `release` passed in 1m27s. It detected and deleted the leftover draft, rebuilt, recreated the draft, verified the assets, and published [v0.1.0](https://github.com/eutychus/myosteady/releases/tag/v0.1.0) at 2026-12-15 19:41:24 UTC.

Published release assets (v0.1.0):

- `Myosteady-stable-Setup.exe` — 80,278,006 bytes (per-user Velopack installer)
- `Myosteady-0.1.0-stable-full.nupkg` — 72,697,334 bytes
- `Myosteady-stable-Portable.zip` — 72,627,701 bytes
- `releases.stable.json`, `assets.stable.json`, `RELEASES-stable` — Velopack feed metadata
- `SHA256SUMS.txt` — 549 bytes

This confirms GitHub-side verifying, building, packaging, draft replacement, asset verification, and publishing on `push` to `main`. It does **not** replace installing the published `Setup.exe` on a clean Windows account and testing an update, which remain manual steps. The Node.js 20 deprecation warnings for `actions/checkout@v4` and `actions/setup-dotnet@v4` are non-failing runner annotations; pinning/upgrading those actions can be handled with Dependabot.

## Manual Windows checklist (before a stable/signed release)

Use a disposable Windows 10/11 VM or test account. Keep a keyboard and `Ctrl+Alt+Esc` within reach.

1. Install from the release `Setup.exe` as a standard user; confirm no UAC prompt, Start Menu entry, and tray icon. Uninstall removes the app.
2. First run: settings window appears, filtering off, focus on the primary button; Narrator reads headings, labels, toggle state, sliders, and the support button sensibly. Check 200% text/DPI and a high-contrast theme.
3. Enable filtering at Balanced. Move slowly, fast, diagonally, and in small corrections; confirm the cursor tracks and the tray tooltip says filtering is on.
4. Compare Feather, Balanced, Strong; compare One Euro, low-pass, and moving average. Confirm strength ± and sliders update immediately and persist after restart.
5. Click guard: with left gated, quick tap does nothing; holding past the hold time clicks; drag works; a normal double-click works at default hold; right/middle gating behaves as configured. Confirm the indicator appears near the cursor and is click-through.
6. Pause/resume using tray and `Ctrl+Alt+P`; press `Ctrl+Alt+Esc` while active and confirm filtering and guard turn off and the tray text reflects it.
7. Calibration: start, hold still with physical shake, confirm a frequency/jitter result and suggested preset; Apply updates settings; Cancel leaves settings unchanged.
8. Apps to skip: add `notepad`, switch to Notepad, confirm tray says excluded app and input passes; switch back and confirm filtering resumes without a cursor jump. Check Remote Desktop if available.
9. Elevated app (Task Manager), UAC prompt, lock/unlock, Ctrl+Alt+Del screen: confirm the documented limits (no filtering), no crash, and normal behavior after returning.
10. Pointer speed 1 and 20, Enhance Pointer Precision on/off, multiple monitors with different scaling, monitor hot-plug/unplug, sleep/resume, Logitech/other vendor mouse drivers, touchpad/trackball: cursor must never fly, drift, or stay stuck.
11. Update: with an installed older build, use **Check for updates now** and an auto check; download and restart to apply. Confirm settings survive. Confirm Store build has no GitHub update controls.
12. Keyboard/mouse emergency: kill the hook process from Task Manager? (simulated failure) — ensure next launch recovers, logs the error, and filtering starts in the expected off/default state.

Record the Windows build, app version, pass/fail, and anything untested in the PR or release notes.
