# Myosteady

**Free, open-source tremor stabilization for your mouse.**  
Steadier pointing, fewer accidental clicks, no account, no telemetry, no paywall.

Myosteady is a Windows tray app for people whose hands shake (essential tremor, Parkinsonian tremor, intention tremor, MS-related tremor, or other causes). It is a user-mode alternative to paid tools such as SteadyMouse, built in the open so its filters, click guard, and measurements can be inspected, tested, and improved.

> [!IMPORTANT]
> Myosteady is an assistive convenience tool, **not a medical device**. It does not diagnose, treat, or cure tremor, and its synthetic benchmarks are not clinical outcomes.

![Myosteady settings window](docs/screenshots/settings.png)

## Install

- **Direct download (available now):** open [Releases](https://github.com/eutychus/myosteady/releases/latest) and run `Setup.exe`. It installs for the current user only, needs no administrator rights, and updates itself from GitHub Releases. A self-contained build means you do not need to install .NET separately.
- **Microsoft Store:** not yet submitted. The listing draft and certification notes are in [docs/store-submission.md](docs/store-submission.md). Until a Store listing exists, there is no Store link to share.
- **Signed builds and Store:** planned, not available yet; see [docs/signing.md](docs/signing.md) and [docs/store-submission.md](docs/store-submission.md). The current release is an **unsigned alpha**, so Windows SmartScreen may warn on first launch. You can verify the download with the `SHA256SUMS.txt` asset on the release.

Requirements: Windows 10 (1809+) or Windows 11, 64-bit. A mouse, trackpad, trackball, or pointing stick.

## What it does

- **Three stabilization algorithms you can compare**
  - **Speed-adaptive (One Euro)** — the default. Smooth when you are still, more responsive as you move.
  - **Gentle low-pass** — fixed smoothing below the shake band. Predictable, but heavier settings add noticeable drag.
  - **Classic moving average** — a time-window average. Its response varies by frequency and can feel laggy on fast moves.
- **Feather / Balanced / Strong presets** plus a 1–10 strength scale, pointer speed 50–100%, and a leaky hold-still zone. Changes apply immediately.
- **Accidental-click guard** (left/right/middle, optional) — quick taps are ignored; once a short hold time (80–400 ms) passes, button-down is sent and stays down until you release. Dragging and double-clicking still work. A small ring near the cursor shows when a press is pending and when it commits.
- **Measure my tremor** — a 5-second hold-still measurement that estimates shake frequency and jitter and suggests a starting preset. It runs locally and is a tuning aid, not a diagnosis.
- **Apps to skip** — one process name per line. Myosteady passes the mouse through while an excluded app is in front. Remote Desktop sessions pause automatically.
- **Fast, visible recovery** — tray icon and menu, `Ctrl+Alt+P` to start/pause, `Ctrl+Alt+Esc` to turn everything off immediately. Filtering is off on first run; “Start with Windows” launches in the tray and resumes with a visible tray state and notification.
- **Private by design** — no telemetry, no keyboard hook, no screen capture, no raw pointer logs, and pointer data is processed only in memory.

## Known limits (read this before installing)

- Myosteady uses the documented user-mode `WH_MOUSE_LL` hook and `SendInput`. It **cannot** filter apps running as administrator, UAC or lock/sign-in screens, or games/apps that read Raw Input directly. Add games you play to **Apps to skip**.
- Holding a click is deliberately delayed on gated buttons. Shorter hold times preserve fast double-clicks; a 400 ms hold can make a normal double-click harder at the default Windows double-click speed.
- Stronger smoothing adds lag. Start with **Balanced** and the weakest strength that still helps.
- Remote Desktop sessions are not filtered; install Myosteady on the local PC instead.
- The first direct-download release is unsigned. SmartScreen may warn; publishing a SHA-256 file and consistent signed releases later will build reputation.
- ARM64, dwell clicking, switch access, icon targeting, WFLC/notch filters, and machine-learning stabilization are not included in v0.1.0. See [docs/ml-roadmap.md](docs/ml-roadmap.md) for the data/ML plan.

## Using it

1. Run `Setup.exe`, then click **Start filtering**.
2. Try **Feather**, **Balanced**, and **Strong**. If you want to experiment, choose an algorithm and move the strength slider with the −/+ buttons or arrow keys.
3. Try **Use the click guard**. Put a finger on the mouse button: a quick tap should do nothing; hold for the configured time, then release. Try a double-click and a drag to make sure they still feel right.
4. To measure, rest your hand on the mouse and click **Measure my tremor (5 s)**. Keep still; click **Cancel measurement** if you change your mind. You can apply or dismiss the suggestion.
5. Add process names such as `game` or `blender` under **Apps to skip**.
6. Close the window to keep Myosteady in the tray. Use the tray menu, `Ctrl+Alt+P`, or `Ctrl+Alt+Esc` to pause or stop.

If the pointer ever feels wrong or stuck, press **`Ctrl+Alt+Esc`** or use the tray icon to pause. Myosteady fails open: if a synthetic move or click cannot be injected, it pauses itself and lets the original input through.

## Support

Myosteady is free, and every feature is available to everyone. There is no trial, paid tier, or “pro” build.

If you would like to say thanks and support maintenance, you can use the **Sponsor** button or [GitHub Sponsors](https://github.com/sponsors/eutychus). Sponsorship is completely optional and unlocks nothing. See the support section on GitHub for current details.

If GitHub Sponsors is not available in your region, starring the repository, reporting bugs, improving docs, or sharing it with someone who needs it all help.

## Privacy and security

- Pointer deltas are processed in memory. No telemetry, analytics, crash-reporting SDK, ads, or accounts.
- No keyboard hook, no screen capture, and no default logging of cursor coordinates or raw motion.
- Settings and lifecycle/error logs are stored locally under `%APPDATA%\Myosteady`. Direct builds contact GitHub only to check/download updates when enabled (or when you click **Check for updates now**), and when you open a link. The planned Store build removes GitHub update calls entirely.
- Read [PRIVACY.md](PRIVACY.md), [SECURITY.md](SECURITY.md), and the architecture notes in [docs/architecture.md](docs/architecture.md).

## Build and test locally

You need the .NET 10 SDK. `scripts/bootstrap.sh` / `scripts/bootstrap.ps1` can install it locally if it is missing.

```bash
# Linux/macOS: restore, build, run all tests, smoke the benchmark, compile-check the Store flavor
bash scripts/check.sh

# Publish an unsigned self-contained win-x64 build into artifacts/publish
bash scripts/build-local.sh
```

On Windows:

```powershell
pwsh ./scripts/check.ps1          # build, tests, benchmark smoke, Store flavor compile
pwsh ./scripts/build-local.ps1    # publish win-x64 into artifacts\publish
pwsh ./scripts/package-local.ps1  # unsigned Velopack Setup.exe + packages in artifacts\releases
```

GitHub Actions:

- `CI` runs `scripts/check.sh` and `scripts/check.ps1` on **pull requests** to `main` (tests/compile only, no packages or releases).
- `Release` runs on **push to `main`** only. It verifies, publishes a self-contained build, packages it with Velopack, creates a draft GitHub Release, verifies the required assets, and publishes the draft. If the version in `Directory.Build.props` was already released, it skips. To cut a release, bump the version in a PR, merge it, and let the workflow create the release.

See [CONTRIBUTING.md](CONTRIBUTING.md) and [docs/testing.md](docs/testing.md) for the test strategy and the Windows manual checklist.

## Project docs and research

- [Research report](reports/Tremor%20assistive%20mouse%20software.md) and [research notes](research_notes/Tremor%20assistive%20mouse%20software/) — SteadyMouse and peers, clinical evidence, algorithms, datasets/ML, Windows packaging/signing/Store.
- [Design](docs/superpowers/specs/2026-12-15-myosteady-design.md) and [implementation plan](docs/superpowers/plans/2026-12-15-myosteady-v0.1.0.md)
- [Architecture](docs/architecture.md)
- [Synthetic benchmarks](docs/benchmarks.md) — generated by `tools/Myosteady.Sim`; not clinical results.
- [ML and datasets roadmap](docs/ml-roadmap.md)
- [Signing plan](docs/signing.md) and [Microsoft Store submission pack](docs/store-submission.md)
- [Testing and verification record](docs/testing.md)
- [Release notes v0.1.0](docs/releases/v0.1.0.md)

## License

MIT © 2026 Brad Murray and Myosteady contributors. See [LICENSE](LICENSE). “SteadyMouse” is mentioned only to describe prior art; Myosteady is not affiliated with or endorsed by Steady Mouse LLC.
