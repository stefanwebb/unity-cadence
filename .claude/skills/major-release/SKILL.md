---
name: major-release
description: Use when releasing a new major version of the Cadence Sound System Unity packages (breaking changes) to GitHub
---

# Major Release

Releases a new **major** version: increments the first digit of the semver and resets minor and patch to 0 (e.g. `1.4.1` → `2.0.0`).

This repository is the Unity project that develops two packages, released together under **one
version and one tag**:

| Package | Folder |
|---|---|
| `com.stefanwebb.cadence` (Cadence Sound System, the core) | `Packages/com.stefanwebb.cadence/` |
| `com.stefanwebb.cadence.munt` (Cadence MT-32 (Munt) Add-on) | `Packages/com.stefanwebb.cadence.munt/` |

Paths below are from the repository root. `NEW` means the new version, e.g. `2.0.0`.

## Steps

### 1. Determine next version

Read `"version": "X.Y.Z"` from `Packages/com.stefanwebb.cadence/package.json` (the add-on's must be the
same; if it isn't, stop and ask). Next version is `(X+1).0.0`. Find the previous release tag with
`git describe --tags --abbrev=0`.

If there is no tag yet, the current version has never been released. Ask the user whether to release
the current version as is (first release: skip the version bump in step 3) or to bump it.

### 2. Check the packages are ready

Run all of these and fix anything that fails before going on:

```bash
dotnet test  Tools/dotnet/CoreTests            # core unit tests
dotnet build Tools/dotnet/UnityCheck.Editor     # fast compile check against Unity's DLLs
cd docs && npx mint@latest validate && npx mint@latest broken-links && cd ..
```

- **It compiles in Unity:** with the Editor open, `unity recompile --project-path "$PWD"` reports no
  errors or warnings, and `unity command console get --level warn --project-path "$PWD"` is empty.
  With the Editor closed, use `Tools/unity-compile.sh` instead.
- **The demos still run:** the PlayMode smoke tests (8 demo scenes and the music tests) pass. With the
  Editor open: `unity command test run --mode playmode --async-tests true --filter-type Assembly --filter Cadence.Demos.Tests --project-path "$PWD"`,
  then poll `unity command test status --project-path "$PWD"` until it finishes. This enters Play mode in
  the user's Editor, so tell them first. With the Editor closed, run Unity in batch mode with
  `-runTests -testPlatform PlayMode -testFilter Cadence.Demos.Tests` and respect the lock in
  `Tools/unity-compile.sh`.
- **The working tree is clean,** apart from files you are about to commit. Never commit
  `Packages/com.stefanwebb.cadence.munt/Plugins/**` native builds or ROMs; they're git-ignored.
- **Docs are current:** `docs/` (Mintlify), the root README, both package READMEs and `CLAUDE.md`
  describe anything new or changed.

### 3. Update the version

Set `"version": "NEW"` in both:

- `Packages/com.stefanwebb.cadence/package.json`
- `Packages/com.stefanwebb.cadence.munt/package.json`, and its dependency
  `"com.stefanwebb.cadence": "NEW"` too.

Then update the other places the version appears:

- `ProjectSettings/ProjectSettings.asset`: `bundleVersion: NEW`.
- `docs/get-started/installation.mdx`: the pinned git URL (`...#vNEW`) and the
  "Cadence Sound System NEW" line.
- Anything else `git grep -n "X\.Y\.Z" -- ':!*.meta' ':!**/CHANGELOG.md' ':!docs/resources/changelog.mdx'`
  finds that refers to the current release (not historical mentions, such as "added in X.Y.Z").

Don't touch the `"unity"` field (minimum Editor version) unless the release genuinely raises it. Don't
change the `com.stefanwebb.events` dependency in `Packages/manifest.json` unless the release needs a
newer version, and if it does, say so in the changelog.

### 4. Update the changelogs

Summarise the commits since the previous tag (or since the first commit if there is no tag):

```bash
git log vX.Y.Z..HEAD --oneline
```

Write the new entry in both package changelogs, in the existing
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) style. If a changelog has an
`## [Unreleased]` section, turn it into the new version's section and merge in anything missing, rather
than leaving an empty `Unreleased` behind:

- `Packages/com.stefanwebb.cadence/CHANGELOG.md`: everything about the core package.
- `Packages/com.stefanwebb.cadence.munt/CHANGELOG.md`: changes to the add-on. If nothing changed,
  add a single line such as "Version bump to match Cadence NEW; no changes."

```markdown
## [NEW] - YYYY-MM-DD

### Breaking changes
...

### Added
...

### Changed (if applicable)
...
```

Also update `docs/resources/changelog.mdx`, the docs site's changelog. Turn its `Unreleased`
`<Update>` block into one labelled `vNEW` with a short description and tags, written in that page's
existing style.

Under **Breaking changes**, give each break a migration note (what to rename, re-assign or re-import). Call out anything that affects people using the packages:

- changes to public APIs (`SoundEvent`, `SoundManager`, `SoundBus`, `MidiPlayer`, `SynthesizerSource`,
  `ISynthesizer` / `SynthesizerBase` / `SynthesizerAsset`, the synth classes, `MusicDirector`,
  `InteractiveMusicPlayer`, `LayeredMusicPlayer`, `StemMusicPlayer`, the event structs in
  `StefanWebb.Cadence.Events`, ...);
- renamed or removed serialized fields (saved scenes, prefabs and assets lose those values);
- changed asset GUIDs, renamed menu items, or renamed built-in banks (Cadence GM, Cadence FM 1/2,
  Cadence FM-AdLib GM, Cadence Chip);
- changes to the `CADENCE_EVENTS` define, or to the supported `com.stefanwebb.events` version;
- new dependencies in either `package.json`, or a raised minimum Unity version;
- for the add-on: the pinned libmt32emu version in `Native~/build-libmt32emu.sh` / `.ps1` (users must
  rebuild the native library) and anything in `THIRD-PARTY-NOTICES.md`.

### 5. Update RELEASE.md

Replace the entire contents of `RELEASE.md` (repository root; create it if it doesn't exist) with the
body of the core package's new changelog entry (the sections under the new version heading). If the
add-on changed, follow it with a `### MT-32 (Munt) add-on` section holding the add-on's entry. **No
top-level header**: start directly with `### Breaking changes` or equivalent. This file is the GitHub release
notes.

### 6. Commit, tag, push

```bash
git add Packages/com.stefanwebb.cadence/package.json Packages/com.stefanwebb.cadence/CHANGELOG.md \
        Packages/com.stefanwebb.cadence.munt/package.json Packages/com.stefanwebb.cadence.munt/CHANGELOG.md \
        ProjectSettings/ProjectSettings.asset docs/resources/changelog.mdx docs/get-started/installation.mdx \
        RELEASE.md
git commit -m "Release vNEW: <one-line summary>"
git tag -a vNEW HEAD -m "<same one-line summary>"
git push origin main --follow-tags
```

Add any docs or other files from steps 2 and 3 to the same commit, and end the commit message with the
attribution trailer from `CLAUDE.md`. The tag **must point to HEAD** and must match both
`package.json` versions exactly. Unity Package Manager resolves `#vX.Y.Z` git URLs by tag, and a
mismatch between the tag and `package.json` confuses Package Manager's version display.

### 7. Confirm the GitHub release

Pushing the tag triggers `.github/workflows/release.yml`. It checks that the tag matches both
packages' `version` fields and the add-on's dependency, then creates the GitHub release with
`RELEASE.md` as the notes. The git tag *is* the release for git installs.

```bash
gh run list --workflow release.yml --limit 1
gh release view vNEW
```

If the workflow failed (e.g. tag/version mismatch), fix the cause and re-tag rather than creating the
release by hand.

## What users get

Git installs upgrade with a tagged URL in Package Manager (**+ > Install package from git URL...**):

```
https://github.com/stefanwebb/unity-cadence.git?path=/Packages/com.stefanwebb.cadence#vNEW
https://github.com/stefanwebb/unity-cadence.git?path=/Packages/com.stefanwebb.cadence.munt#vNEW
```

Add-on users who build libmt32emu themselves only need to rebuild it if the release changed the pinned
libmt32emu version.
