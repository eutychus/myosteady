## Summary

-

## Verification

- [ ] `bash scripts/check.sh` (Linux) or `pwsh ./scripts/check.ps1` (Windows) passes
- [ ] New behavior has tests (core logic) or a documented manual check (Windows-only UI/hook)
- [ ] No cursor coordinates, raw motion traces, or keyboard input are logged or transmitted
- [ ] Accessibility impact considered (keyboard, screen reader, contrast, text scaling)
- [ ] Docs updated if user-visible behavior, distribution, or privacy changed

## Notes for reviewers

Mention any physical-mouse, multi-monitor, DPI, elevated-app, or UAC/lock-screen checks you ran, and what remains untested.
