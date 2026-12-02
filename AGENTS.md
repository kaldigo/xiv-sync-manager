# Repository instructions

## Protect master

- All changes targeting `master` must go through a pull request.
- Never push commits directly to `master`, including force pushes.
- Never merge another branch or a pull request into `master`. Leave pull requests open for human review, approval, and merging.
- Continue development on `dev` or a dedicated working branch. Commit and push there when requested or already authorized.
- Installer-feed updates and release-automation changes must follow the same pull-request requirement for `master`.

This records the repository owner's instruction from 2026-10-09 and applies to future agent sessions.

## Maintained testing fork

The fork default branch is `testing`. Master remains protected as above.
Keep the existing plugin identity and command names, upstream ancestry and license.
Testing releases never authorize stable promotion. Use reviewed shared release actions.
Routine upstream merges may advance testing only after exact-commit validation; source,
Honse Farm integration, dependencies, configuration and publishing changes stay manual.
Update kaldigo/DalamudPlugins testing registration and verify the live feed after publication.
