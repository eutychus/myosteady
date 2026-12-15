# Security Policy

Myosteady installs a global low-level mouse hook and injects synthetic mouse input. That is powerful, security-sensitive behavior, so reports are taken seriously.

## Reporting a vulnerability

- **Do not open a public issue for a vulnerability.**
- Use GitHub's private vulnerability reporting: go to the repository's **Security** tab → **Report a vulnerability**. If that is unavailable, open a minimal public issue asking for a private contact channel without including exploit details.
- Include: affected version, Windows version, reproduction steps, impact, and any suggested fix. Do not attach private cursor recordings or personal screenshots.

We aim to acknowledge reports within a few days. This is a volunteer project, so please allow reasonable time for a fix and coordinated disclosure.

## Scope

In scope:

- Hook/injection bugs that could stuck a button, move the cursor unexpectedly, bypass exclusions/pause, or fail unsafely.
- Elevation or integrity-level issues beyond the documented limits (Myosteady is `asInvoker`, medium integrity, and intentionally does not affect elevated apps or the secure desktop).
- Update/installer supply-chain issues, or release assets that do not match published hashes.
- Privacy issues such as logging cursor coordinates, keyboard input, or foreground app names without consent.

Out of scope / documented behavior:

- Apps running as administrator, UAC/lock/sign-in screens, and Raw Input games not being filtered. See the README limits.
- SmartScreen warnings on unsigned v0.1.0 builds. Signed releases are planned; never disable SmartScreen based on advice from this project.
- Antivirus false positives on the unsigned alpha (report them to Microsoft as “incorrectly detected as PUA” if you encounter them, and let us know).

## Supported versions

Only the latest release receives security fixes during the alpha.

## Release integrity

- Direct-download releases publish `SHA256SUMS.txt`. Verify downloads before running them.
- v0.1.0 is unsigned. Later releases will sign every shipped executable and updater artifact; see [docs/signing.md](docs/signing.md).
- Workflows use least-privilege `GITHUB_TOKEN` permissions and accept no signing or cloud secrets until a signing identity is configured.
