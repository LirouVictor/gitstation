<p align="center">
  <img src="docs/logo/logo_readme.png" alt="GitStation logo" width="96">
</p>

<h1 align="center">GitStation</h1>

<p align="center">
  <strong>A Windows Git client for managing multiple repositories in one dashboard.</strong><br>
  Check branch and working tree status, preview batch actions, and see the result for each repository.
</p>

<p align="center">
  <a href="https://github.com/LirouVictor/gitstation/releases/latest"><img src="https://img.shields.io/github/v/release/LirouVictor/gitstation?label=release" alt="Latest GitStation release"></a>
  <a href="https://github.com/LirouVictor/gitstation/actions/workflows/ci.yml"><img src="https://img.shields.io/github/actions/workflow/status/LirouVictor/gitstation/ci.yml?branch=main&amp;event=push&amp;label=Windows%20CI" alt="Windows CI status on main"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue" alt="MIT license"></a>
</p>

<p align="center">
  <strong><a href="https://github.com/LirouVictor/gitstation/releases/latest">Download for Windows 10/11 (64-bit)</a></strong>
  · <a href="#installation">Installation and requirements</a>
  · <a href="#features">Features</a>
  · <a href="docs/USER-GUIDE.md">User guide</a>
  · <a href="CONTRIBUTING.md">Contributing</a>
</p>

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/imagens/principal-escuro.png">
    <img src="docs/imagens/principal-claro.png" alt="Repository dashboard with the expanded sidebar, repository groups, action bar and Activity pane" width="860">
  </picture>
</p>

## Features

- **Repository dashboard.** Group repositories, monitor incoming commits with automatic fetch, and check branch, working tree and upstream status. Use Ctrl+K to find a repository or command.
- **Batch operations.** Preview Fetch, Pull, Checkout, Commit or Push, follow results in Output, and retry failed or skipped repositories. Checkout rules can align related repositories to the dependency versions recorded in a commit.
- **Branches and worktrees.** Compare local and remote branches from the **Branch** menu, fetch updates, and inspect commits exclusive to either side. Create and manage worktrees alongside their parent repositories.
- **History and diff.** Browse the commit graph, search file history, and filter changed files by name. See added and removed line counts, edit changes, and stage individual hunks in Monaco.
- **Conflict resolution.** Compare your changes with incoming changes and their common base, then edit the merged result. GitStation uses the Subversion line comparison engine for text diffs and three-way merges.
- **Rebase and cherry-pick.** Reorder and edit an interactive rebase plan, or queue commits for cherry-pick across sessions.
- **Appearance.** Switch among light and dark themes, customize the action bar, and collapse the sidebar to keep more room for the repository grid.

See the [user guide](docs/USER-GUIDE.md) for more screenshots, settings, and keyboard shortcuts.

## Installation

1. Download `GitStationApp-win-Setup.exe` from the [latest release](https://github.com/LirouVictor/gitstation/releases/latest) and run it.
2. Turn on **Check for updates automatically** in **Settings → Updates** to be notified on the main screen, or use **Check for updates** on that same screen. Click **Update** to install. If a window with unsaved edits is still open, the app names it and lets you go back to it or install anyway.

For a portable setup, extract `GitStationApp-win-Portable.zip`.

The **Release history**, on the same screen, shows the changes of each version in the interface language and works offline. The notes are also in [CHANGELOG.en.md](CHANGELOG.en.md).

The app data (repositories, groups, preferences) is kept in `%LOCALAPPDATA%\GitStation`, apart from the installation.

### Requirements

- Windows 10 or 11, 64-bit.
- [Git for Windows](https://git-scm.com/download/win) 2.45 or newer on the PATH. With an older version, the app shows a notice and cherry-pick is unavailable.
- Microsoft Edge WebView2 Runtime for the built-in diff, conflict editor, rebase and blame. If it is missing, you can install it later in Settings → Git. External tools are selected by executable, with automatic setup for WinMerge and TortoiseGit.
- The installer is self-contained: there is no need to install .NET.

GitStation uses Git for Windows, WPF on .NET 10 for its interface, and Monaco for its code editor.

## Quick start

1. On the empty dashboard, choose **Add folder** and add two or more local Git repositories.
2. Select the repositories you want to update, choose **Fetch**, review the preview, and confirm.
3. Check the result for each repository in **Output**. If any failed or were skipped, use **Select failed and skipped repositories** to select them for another attempt.

## Build and test

See [Contributing to GitStation](CONTRIBUTING.md#build-and-test) for setup, tests, and pull requests.

## License

GitStation is licensed under [MIT](LICENSE). Third-party components retain their own licenses and notices.
