# Contributing to Myosteady

Thanks for helping make pointing steadier and safer. Myosteady is an assistive tool used by people who may rely on it every day, so reliability, privacy, and accessibility matter as much as new features.

## Good first contributions

- Reproduce and report Windows compatibility issues (DPI, multiple monitors, vendor mouse software, sleep/resume, Remote Desktop, touchpads).
- Improve documentation, calibration wording, accessibility labels, and the manual test matrix.
- Add pure-core tests for edge cases in filters, the click gate, calibration, settings, or the benchmark.
- Propose algorithm improvements with synthetic evidence and a note on which tests would prove the benefit.

## Development setup

Requirements: .NET 10 SDK. Optional: Python 3 with Pillow to regenerate icons (`scripts/generate_icons.py`, `python3 scripts/generate_icons.py`).

```bash
# Linux/macOS
bash scripts/bootstrap.sh   # optional: install .NET 10 into .tools/dotnet if missing
bash scripts/check.sh       # restore, build, 126 core tests, benchmark smoke, Store compile check
bash scripts/build-local.sh # self-contained win-x64 publish into artifacts/publish

# Windows
pwsh ./scripts/bootstrap.ps1
pwsh ./scripts/check.ps1
pwsh ./scripts/package-local.ps1   # unsigned local Velopack installer
```

The Windows host smoke tests can be run by copying `artifacts/publish` to Windows and launching `Myosteady.exe`; see [docs/testing.md](docs/testing.md) for what to check.

## Project layout

- `src/Myosteady.Core` — platform-neutral filters, engine, click gate, calibration, settings, simulation, and the `InputPipeline` state machine. **All new behavior here needs tests.**
- `src/Myosteady.App` — WPF/WinForms tray shell, Win32 hook/injector, hotkeys, foreground sampler, Velopack update service, settings window, overlay.
- `tests/Myosteady.Core.Tests` — xUnit tests runnable on Linux and Windows.
- `tools/Myosteady.Sim` — synthetic benchmark CLI.
- `docs/` — design, architecture, testing, signing, Store, ML roadmap, release notes.
- `research_notes/` and `reports/` — research that informed the design.

## Coding expectations

- TDD for core logic: write the failing test first, watch it fail, implement, watch the suite pass.
- Keep the core deterministic and free of Windows dependencies. Time comes from explicit timestamps; no wall-clock calls inside filters/engine.
- Fail open. Never block or lose input, strand a mouse button down, or leave filtering active after an injection error.
- Never log or transmit cursor coordinates, raw traces, keyboard input, or foreground app names. Local lifecycle/error logs only.
- No new runtime dependency without discussing it first. Prefer MIT-compatible dependencies; no analytics/telemetry SDKs, no drivers, no elevation, no kernel code.
- UI work must remain keyboard-operable, expose Automation names, avoid color-only status, and work with system contrast themes and 200%+ text scaling.
- Keep code style consistent with `.editorconfig`; warnings are errors in Release builds.

## Pull requests

1. Open a focused PR against `main` with a short description and verification notes.
2. `CI` must pass on Linux and Windows. CI never packages or publishes releases.
3. For UI/hook changes, list the Windows checks you ran and the ones still unverified. Do not claim physical-mouse or screen-reader verification you did not perform.
4. By contributing, you agree your contribution is licensed under the MIT License.

## Release process (maintainers)

1. Update `Version` in `Directory.Build.props` and add `docs/releases/v<version>.md`.
2. Merge the PR to `main`. The `Release` workflow verifies, builds, packages with Velopack, creates a draft release, verifies assets, and publishes it.
3. If the version was already published, the workflow skips packaging. Leftover drafts are replaced on the next push.
4. Never attach signing or cloud credentials to a PR workflow. Store and signing steps are documented in [docs/signing.md](docs/signing.md) and [docs/store-submission.md](docs/store-submission.md).
