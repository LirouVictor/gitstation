# Contributing to GitStation

Send changes to the [official GitStation repository](https://github.com/LirouVictor/gitstation) as pull requests. The maintainer reviews each PR and handles the merge.

For a bug report, include the GitStation version, steps to reproduce, and what you expected to happen. For a larger change, consider opening a [GitHub issue](https://github.com/LirouVictor/gitstation/issues) first so the maintainer can give feedback on the approach.

## Prepare your change

1. Fork [LirouVictor/gitstation](https://github.com/LirouVictor/gitstation) on GitHub and clone your fork.
2. Sync your fork with the official `main` branch and create a branch for your change, for example `git switch -c fix/batch-fetch-summary`.
3. Keep the PR focused on one change. Follow the [project guidelines](AGENTS.md) and add tests for features and bug fixes. Use disposable repositories for tests that run Git commands.

Build and test on Windows with the .NET 10 SDK and Git for Windows. See [Build and test](README.md#build-and-test) for Monaco and [Requirements](README.md#requirements) for WebView2.

```powershell
dotnet build GitStation.sln -c Release
dotnet test GitStation.sln -c Release
```

## Open your pull request

1. Commit your changes and push the branch to your fork.
2. Open a pull request on GitHub. Set the **base repository** to `LirouVictor/gitstation`, the **base branch** to `main`, and the **head repository** and **compare branch** to your fork and the branch you pushed.
3. Explain what changed, why it matters, and how you tested it. Link the issue if there is one. For interface changes, attach a screenshot or short recording with sample data. If the work is still in progress, open a draft PR.
4. Check the Windows CI result and respond to review feedback in the PR. Push follow-up commits to the same branch so they appear in the existing PR.

Submit code you have permission to contribute under the [MIT License](LICENSE). Keep any applicable third-party license and copyright notices with the code you submit.
