# AI development guide

The guide for AI assistants (and new developers) is **[CLAUDE.md](CLAUDE.md)**.
Claude Code reads it automatically at the start of every session, so it's kept
in one place to stay up to date.

It covers:

- the golden rules (don't break existing features, settings keys that must never
  change, no SwiftUI macros, no secrets, **hardware safety** for the Performance
  Center, readable glass, hiding the sticker never hides the island),
- the commands (`scripts/test.sh`, `scripts/build.sh`, `scripts/render-previews.sh`…),
- a map of every file by feature area,
- the checklist for adding a feature, and how to release.

See also [DEVELOPING.md](DEVELOPING.md), [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md)
and [docs/RELEASING.md](docs/RELEASING.md).
