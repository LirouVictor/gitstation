# Contributing to GitStation

Send changes to the [official GitStation repository](https://github.com/LirouVictor/gitstation) as pull requests. The maintainer reviews each PR and handles the merge.

For a bug report, include the GitStation version, steps to reproduce, and what you expected to happen. For a larger change, consider opening a [GitHub issue](https://github.com/LirouVictor/gitstation/issues) first so the maintainer can give feedback on the approach.

## Prepare your change

1. Fork [LirouVictor/gitstation](https://github.com/LirouVictor/gitstation) on GitHub and clone your fork.
2. Sync your fork with the official `main` branch and create a branch for your change, for example `git switch -c fix/batch-fetch-summary`.
3. Keep the PR focused on one change. Follow the [project guidelines](AGENTS.md) and add tests for features and bug fixes. Use disposable repositories for tests that run Git commands.

## Build and test

Build and test on Windows with the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and Git for Windows. See [Requirements](README.md#requirements) for WebView2. The compiled Monaco (`src/GitStation.App/Monaco/dist`) is versioned, so Node is not required; with Node on the PATH, the build recompiles the editor when a source file in `Monaco/` changes.

```powershell
dotnet build GitStation.sln -c Release
```

```powershell
dotnet test GitStation.sln -c Release
```

`GitStation.Tests` runs Git commands in disposable repositories under `%TEMP%`. `GitStation.App.Tests` exercises the WPF interface and Monaco through WebView2. Warnings break the build (`TreatWarningsAsErrors`). The Windows CI runs on pull requests and on `main`.

To run the compiled app: `src\GitStation.App\bin\Release\net10.0-windows\GitStation.exe`. To test without touching your data, use `--dados <folder>`; `--galeria` opens the component catalog with sample data.

## Structure

```
src/
  GitStation.Core/      rules and Git (no WPF): batch operations, history, diff, projects, settings
  GitStation.App/       WPF interface: windows per module in Modulos/, theme, controls and Monaco (Monaco/)
  GitStation.TestKit/   disposable repositories and fakes for the tests
tests/
  GitStation.Tests/     Core tests (real Git under %TEMP%)
  GitStation.App.Tests/ interface tests (WPF and Monaco in an off-screen WebView2)
docs/                   map, architecture, constraints, logo and README images
```

The code and the developer documentation are in Portuguese. Where each screen and operation lives: [`docs/MAPA.md`](docs/MAPA.md). Contracts and how to create an operation: [`docs/ARQUITETURA.md`](docs/ARQUITETURA.md). Known pitfalls: [`docs/RESTRICOES.md`](docs/RESTRICOES.md). Texts, languages and translation: [`docs/TRADUCAO.md`](docs/TRADUCAO.md). Rules for contributors (people and agents): [`AGENTS.md`](AGENTS.md).

## Open your pull request

1. Commit your changes and push the branch to your fork.
2. Open a pull request on GitHub. Set the **base repository** to `LirouVictor/gitstation`, the **base branch** to `main`, and the **head repository** and **compare branch** to your fork and the branch you pushed.
3. Explain what changed, why it matters, and how you tested it. Link the issue if there is one. For interface changes, attach a screenshot or short recording with sample data. If the work is still in progress, open a draft PR.
4. Check the Windows CI result and respond to review feedback in the PR. Push follow-up commits to the same branch so they appear in the existing PR.

Submit code you have permission to contribute under the [MIT License](LICENSE). Keep any applicable third-party license and copyright notices with the code you submit.

## Releases

`./publicar.ps1 -Versao X.Y.Z` builds the packages in `artifacts/releases`. A `vX.Y.Z` tag triggers `.github/workflows/release.yml`, which builds, tests and publishes the installer and the update feed in the releases of this repository.

Before creating the tag, add a `## X.Y.Z - YYYY-MM-DD` section with the same date to both [CHANGELOG.en.md](CHANGELOG.en.md) and `CHANGELOG.md` (Portuguese, used by the Portuguese interface). The workflow refuses the tag if either one is missing.
