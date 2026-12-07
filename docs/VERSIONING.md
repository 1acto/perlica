# Versioning

Perlica follows [Semantic Versioning](https://semver.org): `MAJOR.MINOR.PATCH`.

## Where the version lives

The version is set in one place: `<Version>` (and optional `<VersionCodename>`, e.g. `Surtr`) in [`Directory.Build.props`](../Directory.Build.props).
Every project inherits `<Version>`. The app reads it, pre-release label included, for:

- the title-bar badge (`v0.1.0-preview`)
- the "Version 0.1.0-preview" line on Home and the version in Settings

`<VersionCodename>` is used in GitHub Release titles (`Perlica 0.1.0-preview — Surtr`) and on the website hero badge, while git tags, installers, and Velopack stay strictly SemVer.

Never hard-code the version anywhere else.

## Which number to bump

Perlica is a preview, so it stays on `0.x` for now.

| Change | Bump | Example |
| --- | --- | --- |
| New feature, or behaviour users will notice (UI flow, settings, manifest format) | MINOR | 0.1.0 → 0.2.0 |
| Bug fixes only | PATCH | 0.2.0 → 0.2.1 |
| Preview or test build | pre-release label | 0.1.0-preview, 0.2.0-beta.1 |

The label shows everywhere the version does (`v0.2.0-beta.1`), and a release with a label is marked pre-release on GitHub.

**1.0.0** comes once the preview gaps are closed: games in protected folders work without running
Perlica as administrator, there is an installer with auto-update, and releases are built by CI.
After 1.0.0, a breaking change (one that can't read existing manifests or settings) bumps MAJOR.

## Perlica's version is not OptiScaler's

OptiScaler versions (Stable, Nightly, their tags) are data Perlica downloads from GitHub. They never
affect Perlica's own version number, and a new OptiScaler release never needs a Perlica release.

## Data formats

Two files outlive any single Perlica version, so they carry their own format number:

- **`<game>\.perlica\manifest.json`**: `SchemaVersion` in `InstallManifest` (now `1`). It sits in
  users' game folders and is what makes rollback and uninstall possible, so:
  - Adding an optional field with a safe default doesn't change `SchemaVersion`.
  - Renaming, removing or changing the meaning of a field bumps `SchemaVersion`. Perlica must still
    read every older schema, at least well enough to uninstall.
  - A change to `SchemaVersion` is a MINOR bump for the app (MAJOR after 1.0.0).
- **`settings.json` and the library file**: they follow the same rule for adding fields, and unknown
  or missing fields fall back to defaults.

Today `SchemaVersion` is written but not yet checked on read. Add that check with the first
schema change.

## Releasing a version

1. Bump `<Version>` (and `<VersionCodename>` if desired) in `Directory.Build.props`.
2. Add a section to the **top** of [`src/Perlica.App/CHANGELOG.md`](../src/Perlica.App/CHANGELOG.md):

   ```markdown
   # Perlica 0.2.0

   One short line: this becomes the "New" pill on Home.

   - What changed, in words a player understands.
   ```

   Home reads only the first `# ` heading and the line under it, so the newest version must stay
   on top and that line must not start with `-` or `#`.
3. Commit with the message `chore(release): v0.2.0`. All commits follow
   [Conventional Commits](https://www.conventionalcommits.org): `feat:`, `fix:`, `refactor:`, `docs:`,
   `ci:`, `build:`, `test:`, `chore:`, with `!` after the type for a breaking change.
4. Build and check, without publishing anything:

   ```powershell
   .\scripts\release.ps1 -Tag
   ```

   It checks that the version, the CHANGELOG heading and the tag agree and that the tree is clean,
   runs the tests, publishes a self-contained win-x64 build and packs it with
   [Velopack](https://velopack.io). Everything to upload lands in `artifacts\release\`:

   | File | What it is |
   | --- | --- |
   | `Perlica-0.2.0-win-x64-Setup.exe` | Installer: per-user, no admin prompt, Start menu and desktop shortcuts, an Installed apps entry |
   | `Perlica-0.2.0-win-x64-Portable.zip` | Unzip and run, nothing installed |
   | `PerlicaApp-0.2.0-full.nupkg`, `releases.win.json`, `RELEASES` | Update feed, so a later version can update itself from GitHub Releases |

   The release notes with SHA-256 hashes go to `artifacts\Perlica-0.2.0-win-x64-notes.md`.
   `-Tag` creates the `v0.2.0` tag on HEAD if it doesn't exist yet.
5. Check the build: run `Perlica.exe` from `artifacts\Perlica-0.2.0-win-x64\`, or install with the
   Setup.exe and uninstall it again from Installed apps.
6. Publish:

   ```powershell
   .\scripts\release.ps1 -Publish
   ```

   This builds once more, then pushes the branch and the tag. The tag starts
   [`.github/workflows/release.yml`](../.github/workflows/release.yml), which runs the same script on
   GitHub and creates the release with every file from `artifacts\release\` attached (marked
   pre-release while the version has a label or is 0.x). The released files are always GitHub's build,
   never one from a PC.

   Pushing a tag by hand (`git push origin v0.2.0`) does the same. If the tag doesn't match
   `<Version>` and the CHANGELOG, the workflow fails and no release is made.

If a release run fails, fix the cause, delete the tag on both sides
(`git push origin :refs/tags/v0.2.0`, `git tag -d v0.2.0`), commit the fix, and start again from step 4.

## Installer

- The installer id is `PerlicaApp`, so it installs to `%LOCALAPPDATA%\PerlicaApp`. It must never be
  `Perlica`: Velopack deletes its install folder on uninstall, and `%LOCALAPPDATA%\Perlica` holds the
  user's library, settings and downloaded versions. Changing the id later also breaks updates for
  everyone who installed the old one.
- `src/Perlica.App/Program.cs` runs Velopack's hooks before WinUI starts; keep that first in `Main`.
- `vpk` is pinned in `dotnet-tools.json`. Update it together with the `Velopack` package in
  `Perlica.App.csproj`; the two versions must match.
- The installer and app aren't code-signed yet, so SmartScreen warns on first run.
