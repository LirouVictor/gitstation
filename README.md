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
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-blue" alt="MIT license"></a>
</p>

<p align="center">
  <strong><a href="https://github.com/LirouVictor/gitstation/releases/latest">Download for Windows 10/11 (64-bit)</a></strong>
  · <a href="#installation">Installation and requirements</a>
  · <a href="#quick-start">Quick start</a>
</p>

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/imagens/principal-escuro.png">
    <img src="docs/imagens/principal-claro.png" alt="Main screen with the repositories, groups in the sidebar, action bar and Output pane" width="860">
  </picture>
</p>

The images follow the GitHub theme (light or dark). Both versions of each screen are in [`docs/imagens`](docs/imagens).

## Quick start

1. On the empty dashboard, choose **Add folder** and add two or more local Git repositories.
2. Select the repositories you want to update, choose **Fetch**, review the preview, and confirm.
3. Check the result for each repository in **Output**. If any failed or were skipped, use **Select failed and skipped repositories** to select them for another attempt.

## Main features

- **Groups and repositories.** Register folders, clone or initialize repositories, or pick a root folder and let GitStation find the repositories inside it. Organize them into groups in the sidebar, reorder groups and repositories by dragging, and see the health of each group at a glance. The grid shows the branch, changes, ahead/behind the remote and, when configured, the version (read from `pom.xml`, `package.json` or another file). Columns can be hidden, moved and resized.
- **Batch operations.** Fetch, Pull, Pull with rebase, Pull with stash, Checkout, Commit, Push and tags on the selected repositories, with a preview, a confirmation and the result of each one in the **Output** pane. **Cancel now** stops the current repository and does not start the next ones.
- **Interactive rebase** in a single window: actions per commit with colored tags, drag to reorder, undo and redo, the message, files and diff of each commit, a preview of the resulting commits, a plain-text plan, commits inserted from other branches and a step-by-step run with conflicts resolved in place. The option to create a local backup branch before starting is enabled by default.
- **History with graph.** Commits of the current branch or of all references, filters by text, author, period and branch, search by file or by changed text across repositories, comparison between two commits, and quick actions to edit a message, squash or drop a commit.
- **Diff and conflicts in Monaco.** Side-by-side or single-column diff, editing and staging by hunk, and conflict resolution in 3 panes: your side and the incoming one on top, the editable result below, with blame and file history for each side. Conflicts from a batch operation are decided one row per repository.
- **Cherry-pick.** Pick commits from any branch, apply them now or add them to a queue that survives closing the app. The queue's backup branch is removed on its own when everything was applied.
- **Repository Explorer.** Browse the files of any branch, tag or commit without a checkout, search files by name or path (Ctrl+P), and see the file history (following renames), the history of selected lines and the blame.
- **Branches, tags and stashes.** Local branch management, bulk deletion of branches and tags, an update for tags that moved on origin, and a searchable stash list that applies one or several entries.
- **Safety.** Destructive operations check the repository state again before running and keep a local backup branch. Backups only go to origin when you check the option to send them. Protected branches and a commit message convention keep you from pushing to the wrong place.
- **Checkout rules.** After a checkout, align the dependencies of other repositories by the version recorded in the commit (for example, the `framework.version` property of `pom.xml`).
- **Light and dark themes**, color families and an accent color. The code editor has its own theme (GitStation, Dracula, Catppuccin, One Dark, GitHub, Solarized, Monokai), monospaced font, size and ligatures. Layout options include a floating action bar, a grid grouped by group, detailed rows, a collapsed Output and a single search at the top.
- **Configurable shortcuts** and a command palette (Ctrl+K).
- **English and Portuguese** interface, chosen in Settings → Appearance and interface.
- **Updates** from inside the app, with the release history available offline.

## Screens

| | |
|---|---|
| **Commit history**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/historico-escuro.png"><img src="docs/imagens/historico-claro.png" alt="Commit history with graph, details and the files of the commit" width="420"></picture> | **Diff**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/diff-escuro.png"><img src="docs/imagens/diff-claro.png" alt="Side-by-side diff in Monaco" width="420"></picture> |
| **Conflict in 3 panes**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/conflito-escuro.png"><img src="docs/imagens/conflito-claro.png" alt="Conflict resolution with both sides on top and the result below" width="420"></picture> | **Repository Explorer**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/explorador-escuro.png"><img src="docs/imagens/explorador-claro.png" alt="Explorer with the file tree and the preview with syntax highlighting" width="420"></picture> |
| **Blame**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/blame-escuro.png"><img src="docs/imagens/blame-claro.png" alt="Blame with the commit column and the code with syntax highlighting" width="420"></picture> | **File history**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/historico-do-arquivo-escuro.png"><img src="docs/imagens/historico-do-arquivo-claro.png" alt="Commits of a file and the diff of the chosen commit" width="420"></picture> |
| **Settings**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/configuracoes-escuro.png"><img src="docs/imagens/configuracoes-claro.png" alt="Settings in the Appearance and interface section" width="420"></picture> | |

## Installation

1. Download `GitStationApp-win-Setup.exe` from the [latest release](https://github.com/LirouVictor/gitstation/releases/latest) and run it.
2. Turn on **Check for updates automatically** in **Settings → Updates** to be notified on the main screen, or use **Check for updates** on that same screen. Click **Update** to install. If a window with unsaved edits is still open, the app names it and lets you go back to it or install anyway.

The **Release history**, on the same screen, shows the changes of each version in the interface language and works offline. The notes are also in [CHANGELOG.en.md](CHANGELOG.en.md).

The app data (repositories, groups, preferences) is kept in `%LOCALAPPDATA%\GitStation`, apart from the installation.

### Requirements

- Windows 10 or 11, 64-bit.
- [Git for Windows](https://git-scm.com/download/win) on the PATH.
- Microsoft Edge WebView2 Runtime for the diff, the conflict editor, the rebase and the blame (it ships with Windows 10 and 11). Without it, the app warns you and the diff can open in TortoiseGit or WinMerge.
- The installer is self-contained: there is no need to install .NET.

GitStation uses Git for Windows, WPF on .NET 10 for its interface, and Monaco for its code editor.

## How to use

### Repositories and groups

In **Settings → Repositories**, use **Add folder** to register a repository or to look for repositories in its subfolders. **Clone** downloads a repository into an empty folder and **Initialize** creates a repository in a local folder. The start screen also offers **Add folder** and **Clone repository** while the dashboard is empty.

**Root folder…** picks a folder whose repositories join the dashboard on their own: those in its subfolders and one level below (`root\project` and `root\client\project`). The app lists what it found, all checked; unchecked ones stay hidden, and a new repository in that folder shows up without any step. **Hidden…** reopens the list, and **Remove project** on a repository from the root folder hides it. The root folder does not create groups: groups are always the ones you make.

To group repositories, select one or more with Ctrl or Shift, type or choose a group in **Group** and click **Add to group**. In **Settings → Groups** you create, rename and edit the members of each group; deleting a group keeps the repositories. In the sidebar, drag a group (or use **Move up** and **Move down** in its right-click menu) to change the order; the grouped grid and Settings follow it. Each group shows how many of its repositories are clean, changed or need attention.

In the grid:

- Drag the handle next to the name to reorder repositories. **Restore project order**, in the header menu, brings back the original order.
- Drag the headers to move columns and the dividers to resize them. The header menu hides and shows columns, and **Restore default columns** undoes the adjustments.
- The **Version** column appears once a version source is configured. Select the repositories in **Settings → Repositories** and open **Version source**: `pom.xml` with `version` or `properties/framework.version`, `package.json` with `version`, or `VERSION` with the property left blank to use the first line.
- The **Tracking** column shows the divergence from the upstream, named in its tooltip.

Searching keeps the batch selection, and the action bar warns when selected repositories are hidden by the search. After a batch with failures, **Select failed and skipped repositories** prepares the selection for a new attempt. While an operation runs, **Cancel now** in the status bar stops the git of the current repository (like Ctrl+C in a terminal) and **Stop after the current repository** lets it finish first.

In the **Output**, drag to select part of the log and copy it with **Ctrl+C**, or copy the whole log with its button.

### Commit history

**View commit history**, in the **⋯** menu or the right-click menu of a repository, opens the history of the current branch. Clear the HEAD scope (or use **All references**) to see every branch. **More → History of the selected projects** opens one history per repository, in tabs or side by side, and **Search in all projects** applies the search, branch, author and dates to every tab.

- History starts with the most recent commits and loads older ones as you scroll. Text, author and date filters search the full Git scope.
- The **Graph** column links each commit to its parents. The larger dot marks a merge, and the dotted line a parent outside the view.
- Use **Show containing branches** on a commit to load **Branches that contain**. **References at the tip** shows the branches and tags pointing to each commit.
- **View commit diff** opens every file of the commit; a double click opens only one file.
- Select two commits with Ctrl+click. **Compare states** shows the difference between the two revisions, even on divergent branches. **Compare inclusive range** shows the net result from the first parent of the older commit to the newer one.
- Right-click a commit for **Edit message…**, **Squash into previous…**, **Drop commit…** or **Interactive rebase from here…**. Select consecutive commits and use **Squash commits…** to combine them, with the message and the resulting diff to review first.
- Resetting to a commit offers soft, mixed, and hard. A successful reset refreshes open commit history. A hard reset also keeps the previous tip in a backup branch.

**Search file or content…** looks for a file name (even without the extension), a path or a text in the added or removed lines, in every repository open in the history. The default is **Current branch** and **Last 90 days**; **Whole history**, **Custom range** and **Branches by name** change the scope. Results arrive as each repository finishes, and **View file diff** highlights the text in the changed lines, with arrows to step through the matches.

### Interactive rebase

Open **Interactive rebase…** from the repository menu or the Ctrl+K palette, or start from a commit in the history. The plan lists each commit with its action in a colored tag (Keep, Reword, Edit, Squash, Fixup, Drop, Exec and Break), changed with the buttons, the right-click menu or the letter (P, R, E, S, F, D, X, B).

- Reorder by dragging, with **Move up** and **Move down** or with Alt+arrows, also with several commits selected. Ctrl+Z and Ctrl+Y undo and redo everything.
- Next to the plan are the message (editable for Reword and Squash), the files and the diff of the selected commit, and the **Result** column with the final commits. **Enlarge diff** gives the diff the whole width.
- **Insert commit…** adds a commit from another branch or tag, applied like a cherry-pick.
- The **Plan text** tab edits the rebase file by hand. Going back to the list checks the text and points to the line of any error.
- `fixup!` and `squash!` commits are arranged automatically, and the app warns when the commits are already on origin and the push will need force.

The rebase runs step by step. On **Edit** it stops with the commit's changes in the editor; on a conflict the resolver opens on top. If the app closes midway, opening the rebase again resumes where it stopped. Before starting, the app creates a local backup branch (optional).

### Diff and conflicts

The built-in diff uses Monaco. Images (PNG, JPEG, BMP) appear side by side; binaries and files over 32 MB show the reason. In **Settings → Git** you can choose **TortoiseGit** or **WinMerge** for every diff and conflict instead.

- **F7**/**Shift+F7** (or Alt+arrows) move between changes and **Ctrl+Page Down**/**Ctrl+Page Up** between files. **View** collapses unchanged regions, ignores whitespace, switches to a single column and wraps lines.
- In the working tree the right side is editable: **Ctrl+S** saves keeping the encoding and the BOM. **Stage**, **Unstage** and **Discard hunk** act on the selected lines or the current change.
- **More → Diff selected projects** reviews the local changes of several repositories, one tab each.
- **Ctrl+F** searches in any Monaco screen. **Ctrl+Plus**, **Ctrl+Minus** and **Ctrl+0** adjust the font.

In **Resolve conflicts**, your code is at the top left, the incoming one (merged branch, rebase, cherry-pick or stash) at the top right and the editable result below. The result opens from the working-tree file, including Git's conflict blocks and any saved partial resolutions. The buttons above each conflict and on the bar (**Alt+1**, **Alt+2**, **Both**) choose the side, and each top pane has **Blame** and **File history** for its side. **Save and mark resolved** (Ctrl+S) checks the file and the repository before writing and running `git add`. **View → Conflicts only** hides everything but the pending conflicts.

Scroll any of the three conflict panes to follow the corresponding lines in the others. Right-click a file in the conflict list and choose **Export conflicted file…** to save a copy of the working-tree file, including conflict markers and saved edits.

When a merge, rebase, cherry-pick or revert stops halfway, the repository menu shows **Resolve conflicts**, **Continue**, **Skip this commit** and **Abort** at the top.

### Cherry-pick

Pick commits from the history of any branch, or by name. **Apply now** uses the current branch of each repository when the destination is empty; **Add to queue** sets the destination in the queue itself. The queue survives closing the app and shows the state and the counts of each repository. If there is a conflict, **Restart this commit** asks before discarding the resolution in progress. The queue's backup branch is deleted on its own in each repository where every commit was applied or skipped; otherwise it stays and the summary says why.

### Repository Explorer, file history and blame

Use **Explore repository** in the repository menu or **Explore commit** in the history. Choose a branch, tag or hash: the files change without a checkout. **Search file** (Ctrl+P) suggests files by name or by parts of the path.

- **File history** lists the commits that touched the file, following renames, with the diff of the chosen commit below.
- **View history of the selected lines**, in the context menu of the code, follows a piece of text through the commits.
- **Blame** shows the code with syntax highlighting and one block per commit hunk, colored by age. Click a block to open the diff of that commit.
- **Reflog** shows the recent movements of HEAD, with search and filters, and creates a branch from any entry.

### Branches, tags, stashes and remotes

**Local branches…** lists the branches with upstream, status and last commit, with checkout, merge, rename, delete and history in the right-click menu. Branches and tags can be deleted in bulk; the backup of a deleted branch stays on this computer unless you check **Also push the backup to origin**.

When a tag moved to another commit on origin, Fetch ends with a warning that shows both commits. **Update diverging tags** lists them and moves only the ones you check, keeping the old tag in a local backup.

**Stash → View stashes** lists the stashes newest first, with search, the files of the selected one and diffs on demand. Apply the selected entry or check several. **Amend last commit**, **Manage remotes** and **Revert commit** (with the choice of parent for merges) are in the repository menu and the palette.

In the Push preview, each repository shows the local branch, the destination and the reason when it is skipped. Check **Publish new branches to origin** to include branches that do not exist on the remote yet; **Force with --force-with-lease** rewrites the branch after confirmation.

### Appearance, layout, shortcuts and SSH

In **Settings → Appearance and interface** (Ctrl+,) choose the theme, color family, accent, density and the code editor (theme, font, size and ligatures). The **Language** takes effect after a restart, and the pane offers **Restart now**.

**Repository screen layout** has options that start off: **Floating action bar**, **Group repositories** (one collapsible block per group), **Detailed rows** (folder under the name and a Last commit column), **Collapsed output strip**, **Other groups in the row** and **Single search at the top**, which combines the command palette and the repository search in one field. **Shortcuts** and **Icons** are in the following sections.

For HTTPS remotes on GitHub, use the Git Credential Manager of Git for Windows. In **Settings → SSH**, choose **Git configuration**, **OpenSSH** or **Plink (PuTTY / Pageant)** with a `.ppk` key, and use **Test SSH access** with the URL of a repository.

### Checkout rules

In **Settings → Checkout rules**, turn on **Align dependencies after checkout** and choose the sources and a group or repository as the destination. The rule reads the XML property in the commit of each source (for example `pom.xml` and `properties/framework.version`) and checks out, in detached HEAD, the tag with that version in the destination. Divergent versions, a missing tag or local changes prevent the alignment.

### Import and export settings

**Settings → Import and export** saves the checked sections to a JSON file (repositories, groups, version sources, Git, checkout rules, protections, appearance, shortcuts, themes and panes). On import, the app shows what will be replaced and keeps a copy of the previous settings in `%LOCALAPPDATA%\GitStation\backups`. Credentials, SSH keys, tool paths, local icons and the cherry-pick queue stay on the source computer.

## Build and test

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and Git for Windows. The compiled Monaco (`src/GitStation.App/Monaco/dist`) is versioned, so Node is not required; with Node on the PATH, the build recompiles the editor when a source file in `Monaco/` changes.

```powershell
dotnet build GitStation.sln -c Release
```

```powershell
dotnet test GitStation.sln -c Release
```

`GitStation.Tests` (Core) takes a few minutes because it runs real Git in disposable repositories under `%TEMP%`; `GitStation.App.Tests` takes seconds. Warnings break the build (`TreatWarningsAsErrors`). The Windows CI runs on pull requests and on `main`.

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

## Contributing

See [Contributing to GitStation](CONTRIBUTING.md) for how to build, test, and submit a pull request to the official repository.

## License

See [LICENSE](LICENSE) for the MIT terms for GitStation's own code. Third-party components retain their own licenses and notices.

## Releases

`./publicar.ps1 -Versao X.Y.Z` builds the packages in `artifacts/releases`. A `vX.Y.Z` tag triggers `.github/workflows/release.yml`, which builds, tests and publishes the installer and the update feed in the releases of this repository.

Before creating the tag, add a `## X.Y.Z - YYYY-MM-DD` section with the same date to both [CHANGELOG.en.md](CHANGELOG.en.md) and `CHANGELOG.md` (Portuguese, used by the Portuguese interface). The workflow refuses the tag if either one is missing.
