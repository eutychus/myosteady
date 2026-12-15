# Myosteady Privacy Policy

_Last updated: 15 December 2026_

Myosteady is designed to process mouse input locally and keep as little data as possible.

## What Myosteady processes

- **Mouse movement and button events** in memory so it can steady the pointer and apply the optional click guard. This processing happens on your PC. Cursor coordinates and raw motion traces are not written to disk, transmitted, or used for analytics.
- **Foreground app process names** (for example, `game` or `blender`) are read briefly to check your **Apps to skip** list and to show why filtering is paused. They are not logged or transmitted.
- **Remote Desktop status** so filtering can pause in remote sessions.
- **Keyboard shortcuts** `Ctrl+Alt+P` and `Ctrl+Alt+Esc` are registered with Windows. Myosteady does not install a keyboard hook and does not read your typing.

## What is stored on your PC

Myosteady stores settings and a small local log under `%APPDATA%\Myosteady`:

- `settings.json` — your tuning, click guard choices, and app skip list.
- `logs\app.log` — lifecycle and error messages (for example, startup, hook installation, update-check failures). It does not contain cursor coordinates or raw motion. Foreground app names are not logged.

The **Measure my tremor** feature uses the last few seconds of mouse movement in memory. It shows an estimated frequency, jitter, and a suggested preset; the measurement itself is not saved unless you choose to apply the suggestion as settings.

## Network connections

- **Direct-download builds:** if **Check for updates automatically** is on (or you click **Check for updates now**), Myosteady contacts GitHub Releases to check for and download an update. It also checks GitHub when you choose to open a link. You can turn automatic checks off.
- **Microsoft Store build (planned):** updates are managed by the Microsoft Store, and the app makes no GitHub update calls.
- No accounts, advertising, analytics, telemetry, or crash-reporting services are used.

## Data sharing

Myosteady does not sell, rent, share, or transmit personal information. If you open a GitHub link, GitHub's own privacy policy applies. If you choose to sponsor the project, GitHub processes that payment.

## Children's privacy

Myosteady is not directed at children and does not knowingly collect information from anyone.

## Changes

Changes to this policy will be committed to this repository and reflected in the “Last updated” date.

## Contact

Open an issue at <https://github.com/eutychus/myosteady/issues> or use GitHub's private security reporting for sensitive reports (see [SECURITY.md](SECURITY.md)).
