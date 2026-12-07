<p align="center">
  <img src="docs/logo/logo_readme.png" alt="GitStation logo" width="128">
</p>

<h1 align="center">GitStation</h1>

<p align="center">A Git client for Windows made for people who work with many repositories and projects at the same time.</p>

<p align="center"><a href="README.md">Português</a> · <strong>English</strong></p>

GitStation brings every repository you follow into a single dashboard: it shows the branch and status of each one, runs Fetch, Pull, Checkout, Commit and Push in batch on the selected projects, and opens the history, diff, conflict editor and explorer of any of them without leaving the app. It uses Git for Windows; the interface is WPF and the engine is .NET 10.

<p align="center">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="docs/imagens/en/principal-escuro.png">
    <img src="docs/imagens/en/principal-claro.png" alt="Main screen with the projects, groups in the sidebar, action bar and Output pane" width="860">
  </picture>
</p>

The images follow the GitHub theme (light or dark). Both versions of each screen are in [`docs/imagens/en`](docs/imagens/en).

## Main features

- **Groups and projects.** Register folders, clone or initialize repositories and organize them into groups in the sidebar. A click on a group selects its projects; the grid shows the branch, changes, ahead/behind the remote and the version (read from `pom.xml`, `package.json` or another file).
- **Batch operations.** Fetch, Pull, Pull with rebase, Pull with stash, Checkout, Commit, Push and tags on the selected projects, with a preview, confirmation and the result of each one in the **Output** pane. **Pull with stash** saves the local changes before the pull and tries to restore them afterwards. In **Commit**, **Push afterwards** publishes a new branch only if **Publish the new branch to origin** is also checked. Otherwise the commit is kept locally and the Output explains why the push was skipped.
- **Branches.** List of local branches with upstream and status; checkout, merge, rename and delete from the right-click menu. Bulk deletion of branches and tags, with suggestions as you type.
- **History with graph.** Commits of the current branch or of all references, with the graph in the logo colors, filters by text, author, period and branch, the branches that contain each commit and the comparison between two commits.
- **Diff and conflicts in Monaco** (the VS Code editor). Side-by-side or single-column diff, editing and staging by hunk, and conflict resolution in 3 panes: your side and the incoming one on top, the editable result below.
- **Cherry-pick.** Pick commits from any branch. In **Apply now**, leave the destination empty to use the current branch of each project. If you use **Add to queue**, set the destination in the queue itself. The queue survives closing the app and shows the state and the counts. If there is a conflict, **Restart this commit** asks for confirmation before discarding the resolution in progress. Direct application and the stash of the selected commits keep the result in the footer.
- **Repository Explorer.** Browse the files of any branch, tag or commit without a checkout, search files by name or by parts of the path (Ctrl+P), and see the file history (following renames) and the blame.
- **Branch protection** and a commit message convention, so you do not push straight to the wrong branch.
- **Checkout rules.** After a checkout, aligns the dependencies of other projects by the version recorded in the commit (for example, the `framework.version` of `pom.xml`).
- **SSH.** OpenSSH or Plink/Pageant with a `.ppk` key, with an access test.
- **Light and dark themes**, color families and an accent color. The code editor has its own theme (GitStation, Dracula, Catppuccin, One Dark, GitHub, Solarized, Monokai), monospaced font, size and ligatures.
- **Configurable shortcuts** and a command palette (Ctrl+K), which opens in the search bar centered at the top of the workspace.
- **Updates:** turn on automatic checking in Settings → Updates to be notified when there is a new version. Installation starts when you click Update.
- **Portuguese and English** interface, chosen in Settings → Appearance and interface.

## Screens

| | |
|---|---|
| **Commit history**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/en/historico-escuro.png"><img src="docs/imagens/en/historico-claro.png" alt="Commit history with graph, details and the files of the commit" width="420"></picture> | **Diff**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/en/diff-escuro.png"><img src="docs/imagens/en/diff-claro.png" alt="Side-by-side diff in Monaco" width="420"></picture> |
| **Conflict in 3 panes**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/en/conflito-escuro.png"><img src="docs/imagens/en/conflito-claro.png" alt="Conflict resolution with both sides on top and the result below" width="420"></picture> | **Repository Explorer**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/en/explorador-escuro.png"><img src="docs/imagens/en/explorador-claro.png" alt="Explorer with the file tree and the preview with syntax highlighting" width="420"></picture> |
| **Blame**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/en/blame-escuro.png"><img src="docs/imagens/en/blame-claro.png" alt="Blame with the commit column and the code with syntax highlighting" width="420"></picture> | **File history**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/en/historico-do-arquivo-escuro.png"><img src="docs/imagens/en/historico-do-arquivo-claro.png" alt="Commits of a file and the diff of the chosen commit" width="420"></picture> |
| **Settings**<br><picture><source media="(prefers-color-scheme: dark)" srcset="docs/imagens/en/configuracoes-escuro.png"><img src="docs/imagens/en/configuracoes-claro.png" alt="Settings in the Appearance and interface section" width="420"></picture> | |

## Installation

1. Download `GitStationApp-win-Setup.exe` from the [releases](https://github.com/LirouVictor/gitstation/releases) page and run it.
2. Turn on **Check for updates automatically** in **Settings → Updates** to get the notice on the main screen. You can also use **Check for updates** on that same screen. Click **Update** to install.

The **Release history**, on the same screen, shows the changes of each version and can be read offline, in the interface language. The notes are also in [CHANGELOG.en.md](CHANGELOG.en.md) (English) and [CHANGELOG.md](CHANGELOG.md) (Portuguese).

The app data (projects, groups, preferences) is kept in `%LOCALAPPDATA%\GitStation`, apart from the installation.

### Requirements

- Windows 10 or 11, 64-bit.
- [Git for Windows](https://git-scm.com/download/win) on the PATH.
- Microsoft Edge WebView2 Runtime for the diff, the conflict editor and the blame (it ships with Windows 10 and 11). Without it, the app warns you and the diff can open in TortoiseGit or WinMerge.
- The installer is self-contained: there is no need to install .NET.

## How to use

### Projects and groups

In **Settings → Projects**, use **Add folder** to register a repository or to look for repositories in the subfolders. **Clone** downloads a repository into an empty folder and **Initialize** creates a repository in a local folder.

**Root folder…** picks a folder whose repositories join the dashboard on their own: those in its subfolders and one level below (`root\project` and `root\client\project`). The app shows the list of what it found, all checked; unchecked ones stay hidden. A new repository in that folder shows up without any step. **Hidden…** reopens the list to show or hide them again, and **Remove project** on a repository from the root folder puts it among the hidden ones. The root folder does not create groups: the groups are only the ones you make.

In the projects grid and in the history, drag the headers to change the column order and the dividers to adjust the width. Each screen remembers its layout. In the header menu, choose **Restore default columns** to undo these adjustments.

To change the order of the projects, drag the handle next to the name to the desired position. The highlight line shows where to drop it. The **Position in the list** menu also offers move commands. To get the original order back, choose **Restore project order** in the header menu.

The start screen also offers **Add folder** and **Clone repository** when the dashboard is empty. Searching projects keeps the batch selection. After a batch with failures or projects that did not run, **Select failed and not run** prepares the selection for a new attempt. The **Tracking** column shows the divergence and its tooltip identifies the upstream. The action bar warns when there are selected projects outside the search, and the counter tooltip lists the targets.

On the same screen, select one or more repositories with Ctrl or Shift, type or choose a group in **Group** and click **Add to group**. In **Settings → Groups** you create, rename and edit the members of each group; deleting a group keeps the repositories.

In the sidebar, custom groups have colored dots following the theme palette. The **No group** dot is neutral. The **Output** uses the accent color for commands and status colors for successes, warnings and errors.

In the **Output**, drag to select part of the log and copy it with **Ctrl+C**. The **Copy the whole Output** button copies the complete log.

To show the **Version** column, select the projects in **Settings → Projects** and open **Version source**: `pom.xml` with `version` or `properties/framework.version`, `package.json` with `version`, or `VERSION` with the property left blank to use the first line.

### Commit history

The history shows up to 300 commits while it loads the rest. The footer tells you when the query is still partial. When it finishes, the history reapplies the current filter to all the commits in scope.

In the **⋯** menu or the right-click menu of each project, **View commit history** opens the history of the current branch with merges. Clear the HEAD scope (or use **All references**) to see all branches. **More → History of the selected projects** opens one history per project, in tabs or side by side.

Check **Search in all projects** to apply the search text to every tab, respecting the scope and the other filters of each project. When you uncheck it, each tab gets its previous search text back.

**Search file or content…** queries the projects open in the history. Use the file name (even without the extension), the path from the repository root or a text in the added or removed lines. Both filters can be combined, for example `PedidoService.java` and `CalculaVerba`. The field suggests the paths of the current revisions of the projects as you start typing. Old files can be entered by hand.

The default is **Current branch** and **Last 90 days**. **Whole history** removes the date limit and keeps the chosen scope. In **Custom range**, **From** and **To** include the given days and either end can be left blank. **Branches by name** looks for a piece of text such as `VENDAS` in the local and remote branches already known, ignoring case. GitStation queries the history reachable from those branches.

Results appear as each project finishes. Each project shows up to 100 commits or 500 file matches. If it reaches the limit, refine the query. **View file diff** loads only the chosen result and highlights the text in the changed lines when the diff uses Monaco. The arrows next to **Match** step through the matches on both sides of the diff, even when the text appears more than once on the same line.

The search diff opens in two columns so the removed text is highlighted too. If you switch to one column, the arrows still take you to the part that contains the removal.

- **Branches that contain** lists the local and remote branches that reach the commit; **References at the tip** shows the branches and tags that point to it. **Filter by branch** shows the history of the chosen reference.
- The **Graph** column links each commit to its parents. The larger dot marks a merge, and the dotted line indicates a parent outside the view.
- **View commit diff** opens all the files of the commit; a double click on a file opens only that one.
- Select two commits with Ctrl+click. **Compare states** shows the difference between the files in the two revisions, even on divergent branches. **Compare inclusive range** shows the net result between the first parent of the initial commit and the final commit. The range requires the first to be an ancestor of the second and the local history to contain the base.
- Select two or more consecutive commits of the current branch and click **Squash commits…**. Review the message and the diffs of the files of the resulting commit. The app warns about known remote references and later commits that will get new hashes. The operation requires a clean working tree and a linear history from the first selected commit up to HEAD, with the parent of that first commit available. Before rewriting, it creates a branch under `backup/combinar-*`.
- Resetting to a commit offers soft, mixed and hard; hard asks for confirmation and keeps the previous commit in a backup branch.

### Diff and conflicts

The built-in diff uses Monaco. Images (PNG, JPEG, BMP) appear side by side. Binaries and files over 32 MB show the reason. In **Settings → Git** you can choose **TortoiseGit** or **WinMerge** for single diffs and conflicts.

On any screen that shows text in Monaco, use **Ctrl+F**, even with the focus on the file or commit list. In comparisons with several panes, the search opens in the last text pane used. With the focus on the code, **Ctrl+A** selects the text of the current editor.

Select the projects in the grid and use **More → Diff selected projects** to review the local changes with the tool chosen in **Settings → Git**. The built-in diff shows one read-only tab per project and remembers the selected file in each tab. With TortoiseGit or WinMerge, GitStation opens the tool for each selected project.

- **F7**/**Shift+F7** (or Alt+arrows) move between changes and **Ctrl+Page Down**/**Ctrl+Page Up** between files. In **View**: collapse unchanged regions, ignore whitespace, single column and wrap lines.
- In the working tree the right side is editable: **Ctrl+S** saves keeping the encoding and the BOM. In **Staging only** or **Working tree only**, **Stage**, **Unstage** and **Discard hunk** act on the selected lines or on the current change.
- The local diff switches between **All changes**, **Staging only** and **Working tree only**. Right-clicking a file discards its changes; a new file goes to the Recycle Bin.
- When the branch has a ticket key, the commit form fills in the message with the key followed by a space, as in `VENDAS-123 Adjust the screen`. Choose **Staging only** to commit only what was already staged, including parts of a file. **All tracked** also stages your local changes. **Include new files** also includes untracked files. The preview list follows the choice.
- The commit preview shows the file names above the folders and groups the list when there are files from several projects. Select a row to **View diff**. Use the check boxes to pick the files for **Actions on the checked**.
- In **Resolve conflicts**, your code is at the top left, the incoming one (merged branch, cherry-pick or stash) at the right and the editable result below. The buttons above each conflict and on the bar (**Alt+1**, **Alt+2**, **Both**) choose the side. **Save and mark resolved** (Ctrl+S) checks the state of the file and of the repository before writing and running `git add`. If there are external changes, reload the conflict before saving.
- Drag the **Result** divider to change the height of the conflict panes. With the divider focused, the up and down arrows also adjust the height. The upper panes compare the two versions of the file. The **Result** pane shows what will be written.
- In the conflict panes, the red strip in the margin marks a pending conflict. Yellow marks replacements, orange marks deletions and green marks additions. Use **View → Conflicts only** to show only the pending conflicts and the context lines.

### Repository Explorer, file history and blame

Use **Browse repository** in the project menu or **Browse commit** in the history. Choose the branch, tag or hash in **Revision to browse**: the files change without a checkout. **Search file** (Ctrl+P) suggests files by name or by parts of the path (e.g. `cherry/janela`). Each suggestion shows the name above the folder. Hover to see the full path.

The text preview uses Monaco in read-only mode, with the same search as the diff. Use **Ctrl+F** to search the content, **Enter** for the next match and **Shift+Enter** for the previous one.

In the Monaco screens, **Ctrl+Plus** and **Ctrl+Minus** adjust the font, even with the focus on the file or commit list. **Ctrl+mouse wheel** also adjusts the font over the editor. **Ctrl+0** goes back to the size set in Personalization.

The editors keep the reading position when they are resized. In the diff, this also applies when you toggle **Wrap lines**.

- **File history** opens the commits that touched the file, following renames, with hash, date, author, message and added and removed lines. When you choose a commit, the diff of the file in that commit appears below. The screen shows up to 500 commits at a time. **Load older** extends the list. From there you open the file at that revision, the blame at that revision or the whole commit.
- **View history of the selected lines** is in the context menu of the text in the Explorer, in revision diffs and on the last commit side of the local diff. Select a piece of text and use the action to follow those lines from the revision shown on the selected side. Click a result to open the diff at the change of that piece. It works with text files in any language.
- **Blame** shows the code with syntax highlighting, in the editor theme and font, and a column with one block per commit hunk: hash, author, relative date and a color by age (warmer is newer). Use **Ctrl+F** to search the code. Hover to see the full message. Click to open the diff of the file in that commit (Ctrl+click opens the whole commit).
- **View file diff** compares the file with another revision, chosen in the field next to it.
- **Reflog** shows the recent movements of HEAD with date and time. Use the search and the operation and date filters to find the entry and, from it, view the diff or create a branch.

### Operations in progress, branches and stash

- In the project menu or the Ctrl+K palette, **Amend last commit** opens the previous message and includes the staged changes. If the commit appears in a remote branch known locally, the preview warns about the rewrite. The amend stays on your computer until you decide to publish it.
- **Manage remotes** adds a remote, renames an existing one or changes the first fetch URL. Additional URLs and the explicit push URL are preserved.
- **Revert commit** asks which parent to keep as the base when the commit is a merge. The preview shows the chosen parent before creating the revert commit.

When a merge, rebase, cherry-pick or revert stops halfway, the project menu shows **Resolve conflicts**, **Continue**, **Skip this commit** and **Abort** at the top (the same commands are in the Ctrl+K palette). **Resolve later** leaves a pull with rebase paused so you can continue from the menu.

**Local branches…** lists the branches with upstream, status and last commit; the right-click menu does checkout, merge, rename, delete, view the history or copy the name. **Stash → View stashes / apply and keep** shows the files of the selected stash and opens diffs on demand. The list opens newest first. Use the selector to reverse the order and the search field to filter by message, project, reference or hash. Apply the selected entry or check the boxes to apply several at once. The footer tells you how many checked stashes are outside the search. The mode in which the list was opened defines whether the applied stash is kept or dropped.

The push, delete and cleanup previews identify the confirmed references. If the tip changes, open the preview again. When an operation stashes pending changes automatically, the restore tries to recover the staging area along with the local changes.

In the Push preview, each project shows the local branch, the destination on origin and the push status. The reasons for skipping a project appear in the list itself. Check **Publish new branches to origin** to include branches that do not exist on the remote yet. The **Force with --force-with-lease** option allows rewriting the branch after confirmation. A regular push uses the tip seen in the preview as a lock and requires it to be an ancestor of the pushed commit.

**Advanced Git** brings together three tools. In **interactive rebase**, choose actions per commit, adjust the order and review the plan. You can also start from **Rebase from this commit…** in the history of the current branch. The **bisect** pane follows the commit under test and lets you record the result while it stays open. In **Worktrees**, select a folder to open, lock, unlock or remove it depending on its state.

### Appearance, shortcuts and SSH

In **Settings → Appearance and interface** (Ctrl+,) choose the theme, color family, accent, density and the code editor (theme, font, size and ligatures). The editor preview moves below the options in narrow windows. Open windows change right away. The **Language** (Portuguese or English) takes effect after a restart: the pane tells you so and offers **Restart now**. **Shortcuts** and **Icons** are in the following sections.

In **Projects header**, choose **Default** or **On one line**. The **On one line** mode brings together the title, the selection, the actions and the search when there is room. If the window gets narrow, the actions move below the title and the search.

For HTTPS remotes on GitHub, use the Git Credential Manager of Git for Windows. In **Settings → SSH**, **Git configuration** uses the client and keys that Git itself would choose. **OpenSSH** and **Plink (PuTTY / Pageant)** explicitly choose the client for GitStation. The choice applies to all projects. Use **Test SSH access** with the URL of a repository.

### Checkout rules

In **Settings → Checkout rules**, turn on **Align dependencies after checkout** and choose the sources and a group or project in the **Destination** field. The rule reads the XML property in the commit of each source (e.g. `pom.xml` and `properties/framework.version`) and checks out, in detached HEAD, the tag with that version in the chosen destination. Divergent versions, a missing tag or local changes prevent the alignment.

### Import and export settings

**Settings → Import and export** saves the checked sections to a JSON file (projects, groups, version sources, Git, checkout rules, protections, appearance, shortcuts, themes and panes). On import, the app shows what will be replaced and keeps a copy of the previous settings in `%LOCALAPPDATA%\GitStation\backups`. If a save has to replace a malformed JSON file, a copy stays next to the file, with the suffix `.corrompido-<identifier>`. Credentials, SSH keys, tool paths, local icons and the cherry-pick queue stay on the source computer.

## Build and test

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and Git for Windows. The compiled Monaco (`src/GitStation.App/Monaco/dist`) is versioned, so Node is not required; with Node on the PATH, the build recompiles the editor when a source file in `Monaco/` changes.

```powershell
dotnet build GitStation.sln -c Release
```

```powershell
dotnet test GitStation.sln -c Release
```

`GitStation.Tests` (Core) takes a few minutes because it runs real Git in disposable repositories under `%TEMP%`; `GitStation.App.Tests` takes seconds. Warnings break the build (`TreatWarningsAsErrors`).

The Windows CI runs on pull requests and on `main`. It recompiles and compares the files in `Monaco/dist` before building and testing the solution.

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

## Releases

`./publicar.ps1 -Versao X.Y.Z` builds the packages in `artifacts/releases`. A `vX.Y.Z` tag triggers the `.github/workflows/release.yml` workflow, which builds, tests and publishes the installer and the update feed in the releases of this repository, with the workflow's own `GITHUB_TOKEN`.

Before creating the tag, add a `## X.Y.Z - YYYY-MM-DD` section to both [CHANGELOG.md](CHANGELOG.md) (Portuguese) and [CHANGELOG.en.md](CHANGELOG.en.md) (English), with the same date. Use `###` subheadings such as **Added**, **Improved** and **Fixed** (**Adicionado**, **Melhorado** and **Corrigido** in Portuguese), with items starting with `- `. The workflow refuses the tag if either one is missing, and puts both languages in the GitHub notes and in the package; GitStation shows the release history in the interface language.
