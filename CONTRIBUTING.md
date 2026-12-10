# Contributing to aRGB Sync

Thanks for helping. aRGB Sync is a small project, and every bug report, device report, test on new hardware and pull request makes it work on more PCs.

By taking part, you agree to follow our [Code of Conduct](CODE_OF_CONDUCT.md).

## Ways to help

- **Report a bug** with the [bug report form](https://github.com/kedarlin/aRGB-components-sync-pc/issues/new?template=bug_report.yml). Attach `app.log` (**Settings → Open log folder**).
- **Report a device that isn't listed.** In the app, open **Devices → My device isn't listed**. It gathers the model ids we need (no serial numbers) and opens a prefilled issue.
- **Suggest a feature** with the [feature request form](https://github.com/kedarlin/aRGB-components-sync-pc/issues/new?template=feature_request.yml).
- **Test pull requests on your hardware.** Every pull request has a test build attached (see [Test builds](#test-builds)). Trying one on your PC and commenting with what you saw is very useful.
- **Write code or docs.** Look for issues labelled [`good first issue`](https://github.com/kedarlin/aRGB-components-sync-pc/labels/good%20first%20issue) or [`help wanted`](https://github.com/kedarlin/aRGB-components-sync-pc/labels/help%20wanted). For anything bigger than a small fix, open an issue first so we can agree on the approach before you spend time on it.

Found a security problem? Don't open a public issue: follow [SECURITY.md](SECURITY.md).

## How the branches work

```
your branch ──PR──► develop ──release PR (maintainer)──► main ──► GitHub release
```

- **`develop`** is where work comes together. Open your pull request against `develop` (it's the default branch, so GitHub picks it for you).
- **`main`** always matches the latest release. Only the maintainer merges into `main`, from `develop`, when a release is ready.
- Every merge into `develop` produces one combined build with everything merged so far, so changes are tested together before they're released.

## Getting started

### Prerequisites

- Windows 10 or 11, 64-bit
- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) (`winget install Microsoft.DotNet.SDK.10`)
- Any editor: Visual Studio 2026, Rider, or VS Code with the C# Dev Kit

> **Clone into a folder without an apostrophe** (not `C:\Ken's code\...`). The .NET publish step can't handle `'` in paths and fails with error MSB3094. Building and running work anywhere; only `build/publish.ps1` is affected.

### Run the app and the tests

```powershell
git clone https://github.com/kedarlin/aRGB-components-sync-pc.git
cd aRGB-components-sync-pc

# Optional: bundle OpenRGB (pinned 1.1 portable build, SHA-256 verified).
# Skip it if you already run OpenRGB with its SDK server on port 6742.
powershell -NoProfile -ExecutionPolicy Bypass -File build/fetch-openrgb.ps1

dotnet run --project src/ArgbSync.App
dotnet test --project tests/ArgbSync.Core.Tests
```

`build/publish.ps1` builds the installer. You only need it to make a release; `dotnet run` is enough to try changes.

The app reads these environment variables, which help while developing. It doesn't read `.env` files: set them in your terminal (`$env:OPENRGB_PORT = 6743`).

| Variable | Effect |
| --- | --- |
| `ARGB_SYNC_DATA_DIR` | Use another folder for settings and logs, e.g. to try the first-run experience without touching your own setup. |
| `OPENRGB_PORT` | Talk to (or start) OpenRGB on another port, e.g. `6743` to test the bundled OpenRGB while yours keeps running on 6742. |

The [README](README.md#how-it-fits-together) explains how the parts fit together.

## Making a change

1. **Create a branch from `develop`** with a short descriptive name:
   - `feature/ambience-lighting`
   - `fix/fans-dark-after-sleep`
   - `docs/contributing-guide`
2. **Keep it focused.** One feature or fix per pull request is much easier to review and test. Unrelated clean-ups go in their own PR.
3. **Write commit messages that say what changed and why**, in plain words: `Recover the lights after sleep`, not `fix stuff`.
4. **Add or update tests** for logic in `ArgbSync.Core`. Code that talks to hardware should sit behind an interface (like `II2cBus`) so it can be tested with a fake.
5. **Run the tests** (`dotnet test --project tests/ArgbSync.Core.Tests`) and try the app before opening the PR.
6. **Open the pull request against `develop`** and fill in the template.

### Code style

- Follow the existing code: standard .NET naming, nullable reference types on, file-scoped namespaces, no warnings.
- Comments explain **why**, not what the next line does.
- Text users see is plain, friendly English for people who aren't technical: "Your lights may lag" rather than "Device contention detected".
- Keep the lighting loop cheap. It runs 30 or 60 times a second, so measure anything that adds work there.

### Privacy

The app collects nothing and sends nothing. Please keep it that way:

- **No hardware ids, serial numbers or personal details** in code, tests, logs, screenshots or PR descriptions. Use made-up values in tests (see `GpuTests.cs`).
- Features that read the screen or audio must keep the data in memory and never save or send it.

### Hardware safety

Some features write to hardware directly (the experimental graphics card support talks to the card's lighting chip over I2C). Rules for that code:

- **Identify a device by reading only**, and write only after that check passes.
- Only send commands you have confirmed, ideally from OpenRGB's source or a capture of the vendor's own software.
- Never run two programs that drive the same I2C bus at the same time.

New device support usually belongs in [OpenRGB](https://codeberg.org/OpenRGB/OpenRGB) itself, so every OpenRGB user gets it. aRGB Sync then picks it up with no changes.

## Pull requests

- **Target `develop`.** PRs into `main` are for releases only.
- **Labels and an assignee.** Every PR needs at least one label (`feature`, `fix`, `docs`, `ui`, `performance`, `hardware-support`, `chore` or `breaking`) and an assignee before it can merge. GitHub only lets people with write access set these, so a maintainer adds them when reviewing. Until then the "Labels, assignee and target branch" check shows as failed: that's expected, and you don't need to do anything. If you have write access, add them yourself.
- **A code owner must approve** before merging. Reviews are requested automatically.
- **The Build and test check must pass.**
- **Resolve every review conversation** before merging.
- **Don't change the version number.** The maintainer bumps it in the release PR (see below), so parallel PRs don't conflict.

### Test builds

Every pull request gets a test build: the **Build and test** check publishes the app as a portable folder.

- **Where to find it:** a comment on the PR links to it (for PRs from branches in this repository). You can also open **Checks → Build and test → Summary → Artifacts**.
- **To try it:** download the zip, unzip it and run `aRGBSync.exe`. You need to be signed in to GitHub to download it, and builds are kept for 14 days.

A test build is for trying a change, not for everyday use: it doesn't update itself.

## Versions and releases

aRGB Sync uses [semantic versioning](https://semver.org): `MAJOR.MINOR.PATCH`.

| Change | Bump | Example |
| --- | --- | --- |
| Bug fixes only | Patch | 1.2.0 → 1.2.1 |
| New features, nothing breaks | Minor | 1.2.1 → 1.3.0 |
| Breaks existing setups or settings | Major | 1.3.0 → 2.0.0 |

Releases are made by the maintainer:

1. Open a PR from `develop` into `main`.
2. In that PR, bump `<Version>` in `Directory.Build.props`, and the matching `assemblyIdentity version` in `src/ArgbSync.App/app.manifest` (four parts, e.g. `1.3.0.0`). The **Version bump** check fails until the version is higher than main's and both files agree.
3. Merge it. The **Release** workflow tests and builds the installer, portable zip and update packages, and attaches them to a draft release `v<version>` with notes grouped by PR label.
4. On the [Releases page](https://github.com/kedarlin/aRGB-components-sync-pc/releases), check the draft's notes, then click **Publish release**. Installed copies only see a release once it's published, and they update themselves from there.

If the Release workflow fails, fix the cause and run it again from the Actions tab (Release → Run workflow, on `main`).

## License

aRGB Sync is licensed under the [GNU GPL v3](LICENSE). By contributing, you agree that your contributions are licensed under the same terms.
