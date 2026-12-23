# GitStation user guide

For setup and your first batch operation, see the [README](../README.md#installation).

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
- **Light and dark themes**, color families and an accent color. The code editor has its own theme (GitStation, Coffee, Dracula, Catppuccin, One Dark, GitHub, Solarized, Monokai), monospaced font, size and ligatures. The repository grid shows the folder under each name and a Last commit column, and one search at the top filters repositories and lists commands. Layout options include a floating action bar, a grid grouped by group and a collapsed Output.
- **Configurable shortcuts** and commands from the search at the top (Ctrl+K).
- **English and Portuguese** interface, chosen in Settings → Appearance and interface.
- **Updates** from inside the app, with the release history available offline.

## Screens

| | |
|---|---|
| **Commit history**<br><picture><source media="(prefers-color-scheme: dark)" srcset="imagens/historico-escuro.png"><img src="imagens/historico-claro.png" alt="Commit history with graph, details and the files of the commit" width="420"></picture> | **Diff**<br><picture><source media="(prefers-color-scheme: dark)" srcset="imagens/diff-escuro.png"><img src="imagens/diff-claro.png" alt="Side-by-side diff in Monaco" width="420"></picture> |
| **Conflict in 3 panes**<br><picture><source media="(prefers-color-scheme: dark)" srcset="imagens/conflito-escuro.png"><img src="imagens/conflito-claro.png" alt="Conflict resolution with both sides on top and the result below" width="420"></picture> | **Repository Explorer**<br><picture><source media="(prefers-color-scheme: dark)" srcset="imagens/explorador-escuro.png"><img src="imagens/explorador-claro.png" alt="Explorer with the file tree and the preview with syntax highlighting" width="420"></picture> |
| **Blame**<br><picture><source media="(prefers-color-scheme: dark)" srcset="imagens/blame-escuro.png"><img src="imagens/blame-claro.png" alt="Blame with the commit column and the code with syntax highlighting" width="420"></picture> | **File history**<br><picture><source media="(prefers-color-scheme: dark)" srcset="imagens/historico-do-arquivo-escuro.png"><img src="imagens/historico-do-arquivo-claro.png" alt="Commits of a file and the diff of the chosen commit" width="420"></picture> |
| **Settings**<br><picture><source media="(prefers-color-scheme: dark)" srcset="imagens/configuracoes-escuro.png"><img src="imagens/configuracoes-claro.png" alt="Settings in the Appearance and interface section" width="420"></picture> | |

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

### Worktrees and forgotten items

Click the worktree count next to a project to collapse or expand its worktrees. In **Settings → Paths**, choose the editor executable and use `{pasta}` in its arguments for the worktree folder. Leave the executable blank to use VS Code. Click **Forgotten** in the sidebar to switch between the list and a summary. GitStation remembers both collapse settings.

### Applying a patch

Select a project and choose **Apply patch**. Paste the patch with Ctrl+V or drag a `.patch` or `.diff` file into the window. Select a file to review its changes. Choose **Working folder** to leave staging untouched or **Folder and staging** to stage the changes too. Check the preview for conflicts before applying.

### Choosing files for a commit

All files in the selected scope start checked. Uncheck files to leave them out of the commit or amend. Staged changes in excluded files stay staged. **File actions → Discard** only affects the highlighted row and requires confirmation.

### Committing on a new branch

In **Commit**, select **New branch** and enter a name. Each repository with files in the selected scope creates and switches to that branch from its own HEAD before committing. If the branch already exists locally, that repository reports an error and skips the commit. With the box unchecked, repositories on detached HEAD are skipped. The option is unavailable during Amend. Publishing the branch to origin is a separate choice.

### Commit history

**View commit history**, in the **⋯** menu or the right-click menu of a repository, opens the history of the current branch. Clear the HEAD scope (or use **All references**) to see every branch. **More → History of the selected projects** opens one history per repository, in tabs or side by side, and **Search in all projects** applies the search, branch, author and dates to every tab.

Drag the divider above the changed files up or down to give more room to the file list or the commit list.

- History starts with the most recent commits and loads older ones as you scroll. Text, author and date filters search the full Git scope.
- Drag column headers to reorder them and drag the dividers to resize them. Right-click a header to show or hide columns or restore the default layout. The message stays visible. The app remembers the choices across history and cherry-pick windows. Branches and references still collapse automatically in narrow panes.
- The **Graph** column links each commit to its parents. The larger dot marks a merge, and the dotted line a parent outside the view.
- Use **Show containing branches** on a commit to load **Branches that contain**. **References at the tip** shows the branches and tags pointing to each commit.
- **View commit diff** opens every file of the commit; a double click opens only one file.
- Select two commits with Ctrl+click. **Compare states** shows the difference between the two revisions, even on divergent branches. **Compare inclusive range** shows the net result from the first parent of the older commit to the newer one.
- Right-click a commit for **Edit message…**, **Squash into previous…**, **Drop commit…** or **Interactive rebase from here…**. Select consecutive commits and use **Squash commits…** to combine them, with the message and the resulting diff to review first.
- Resetting to a commit offers soft, mixed, and hard. A successful reset refreshes open commit history. A hard reset also keeps the previous tip in a backup branch.

**Search file or content…** looks for a file name (even without the extension), a path or a text in the added or removed lines, in every repository open in the history. The default is **Current branch** and **Last 90 days**; **Whole history**, **Custom range** and **Branches by name** change the scope. Results arrive as each repository finishes, and **View file diff** highlights the text in the changed lines, with arrows to step through the matches.

### Interactive rebase

Open **Interactive rebase…** from the repository menu or the Ctrl+K palette, or start from a commit in the history. The plan lists each commit with its action in a colored tag (Keep, Reword, Edit, Squash, Fixup, Drop, Exec and Break), changed with the buttons, the right-click menu or the letter (P, R, E, S, F, D, X, B).

Minimize the rebase window to check another branch in **History** while keeping your plan or paused rebase open. Restore the window from the taskbar or open **Interactive rebase…** again for the same repository.

- Reorder by dragging, with **Move up** and **Move down** or with Alt+arrows, also with several commits selected. Ctrl+Z and Ctrl+Y undo and redo everything.
- Next to the plan are the message (editable for Reword and Squash), the files and the diff of the selected commit, and the **Result** column with the final commits. **Enlarge diff** gives the diff the whole width.
- **Insert commit…** adds a commit from another branch or tag, applied like a cherry-pick.
- The **Plan text** tab edits the rebase file by hand. Going back to the list checks the text and points to the line of any error.
- `fixup!` and `squash!` commits are arranged automatically, and the app warns when the commits are already on origin and the push will need force.

The rebase runs step by step. On **Edit** it stops with the commit's changes in the editor; on a conflict the resolver opens on top. If the app closes midway, opening the rebase again resumes where it stopped. Before starting, the app creates a local backup branch (optional).

### Diff and conflicts

Open **Help → Color legend** to see swatches from the active editor theme and the app's file badges, or **Help → Buttons and shortcuts** for the actions available in the diff or conflict resolver.

In the diff sidebar, use **Search files** to filter changed files by name or by part of the path. Clear the search to see every file again.

Changed-file lists show lines added (+) and removed (−) for each file. The local diff follows the selected scope, and the commit form switches to the staged counts when you select **Staging only**. Conflict counts compare the working file, including any conflict markers, with HEAD. A dash indicates that line counts are unavailable.

The built-in diff uses Monaco. Images (PNG, JPEG, BMP) appear side by side; binaries and files over 32 MB show the reason. If WebView2 is missing at startup, choose **Install WebView2** to download and run the Microsoft installer, **Configure external tool** to open Git settings, or **Continue without installing** for this session. Select **Do not show again** before continuing to remember that choice on this computer. Saving a working external tool also suppresses the prompt while the tool remains available. If WebView2 is missing, **Settings → Git → Install WebView2** lets you install it later. Installation requires internet access. If the app starts minimized, the prompt waits until you restore the window.

Use the up and down arrows to step through changes in the diff. The resolver has separate **Changes** arrows for the comparison panes and **Conflicts** arrows for the conflicts. The **Changes** arrows are disabled when the comparison panes are hidden or **Conflicts only** is on. An outline and a mark next to the line number identify the current destination.

In **Settings → Git**, choose **GitStation (built-in)** or **External tool**. Select the executable and save. GitStation recognizes `WinMergeU.exe`, `WinMerge.exe` and `TortoiseGitProc.exe` by name and sets up comparisons and conflict resolution automatically. Existing WinMerge and TortoiseGit settings are retained.

For another tool that takes two files, leave the arguments blank. Git opens one changed file at a time. For other tools, enter comparison arguments such as `--wait --diff {left} {right}` if supported. Use double quotes around arguments containing spaces and keep each placeholder separate. The program should wait until comparison finishes because Git cleans up temporary files when it exits.

To resolve conflicts with another external tool, specify the arguments in the order required by your tool. Use `{local}` for your side, `{remote}` for incoming changes, optional `{base}` for the common ancestor and `{merged}` for the file to save. Leave this field empty for the built-in resolver. Some previews, including untracked files and root commits, still use the internal editor. Custom executables and arguments are local to the computer and are excluded from settings exports.

- **F7**/**Shift+F7** (or Alt+arrows) move between changes and **Ctrl+Page Down**/**Ctrl+Page Up** between files. **View** collapses unchanged regions, ignores whitespace, switches to a single column and wraps lines.
- In the working tree the right side is editable: **Ctrl+S** saves keeping the encoding and the BOM. **Stage**, **Unstage** and **Discard hunk** act on the selected lines or the current change.
- **More → Diff selected projects** reviews the local changes of several repositories, one tab each.
- **Ctrl+F** searches in any Monaco screen. **Ctrl+Plus**, **Ctrl+Minus** and **Ctrl+0** adjust the font.

Hover over **Processes** to see active work and pending projects. A red count shows projects with conflicts. If there are no conflicts, an orange count shows other projects that need attention, including status errors. A blue dot indicates ongoing work when there are no pending items. It pulses unless reduced motion is enabled.

Choose **Processes** next to Refresh to check pending Git operations and conflicts across projects, including those hidden by search. You can also right-click a project and choose **Resolve conflicts**. Stash apply and pop open the resolver automatically on conflict, keep the stash and stop applying further entries for that project.

To discard a conflicted file, select it in the local diff and confirm **Discard**. This restores HEAD in both the index and the working tree, deleting the file if HEAD does not contain it. This resolves that file without aborting the operation.

In **Resolve conflicts**, your code is at the top left, the incoming one (merged branch, rebase, cherry-pick or stash) at the top right and the editable result below. The result opens from the working-tree file, including saved partial resolutions. The internal resolver compares the base and both sides with Apache Subversion's diff3 engine. It uses the result to narrow or resolve the Git conflict blocks still present in the working file, and writes the resolution when you save. The buttons above each conflict and on the bar (**Alt+1**, **Alt+2**, **Both**) choose the side, and each top pane has **Blame** and **File history** for its side. **Save and mark resolved** (Ctrl+S) checks the file and the repository before writing and running `git add`. **View → Conflicts only** hides everything but the pending conflicts.

Scroll any of the three conflict panes to follow the corresponding lines in the others. Right-click a file in the conflict list and choose **Export conflicted file…** to save a copy of the working-tree file, including conflict markers and saved edits.

Minimize the internal conflict editor or the cherry-pick window to use the dashboard. Open **History** for the same repository, then select a branch in the history filters without checking it out. Each history opens in its own window. Restore the editor or the cherry-pick window from the Windows taskbar to pick up where you left off.

For a cherry-pick text conflict, **Commit changes** opens a read-only comparison of the cherry-pick base and the incoming commit for that file. Additions and removals are marked there, while unchanged lines provide context. You can keep the comparison open while editing the resolution.

**View → Show comparison panes** controls whether the two read-only panes are visible. Turn it off to use the whole editor for the result. **View → Line provenance** is a separate option. Hover over a line in a comparison pane to see its commit, author and subject, or over a conflict block in the result to see the available commits for both sides of that block.

**View → Show base** adds the Git base between the two read-only panes. The panes align corresponding lines, scroll together and can hide unchanged regions. The output remains full width below. The three comparison panes scroll horizontally for long lines. In a cherry-pick, **Line provenance** labels adjacent lines **From cherry-pick** or **Already in base** in the incoming pane, with or without the base visible. Original lines replaced or removed by the commit are labeled in the base pane. Hover over a line for details.

Drag either divider, or focus it and use **Left** or **Right**, to resize the adjacent panes. With line provenance enabled, the margin uses the addition and removal colors for the corresponding lines. Lines already in the base have a neutral label.

When a merge, rebase, cherry-pick or revert stops halfway, the repository menu shows **Resolve conflicts**, **Continue**, **Skip this commit** and **Abort** at the top.

### Cherry-pick

Pick commits from the history of any branch, or by name. With an empty destination, **Apply now** uses each repository's current HEAD, including detached HEAD. To keep commits made in detached HEAD when switching revisions or to publish them, create a branch from the new HEAD.

**Add to queue** sets the destination in the queue itself. The queue survives closing the app and shows the state and the counts of each repository. If there is a conflict, **Restart this commit** asks before discarding the resolution in progress. The queue's backup branch is deleted on its own in each repository where every commit was applied or skipped; otherwise it stays and the summary says why.

### Repository Explorer, file history and blame

Use **Explore repository** in the repository menu or **Explore commit** in the history. Choose a branch, tag or hash: the files change without a checkout. **Search file** (Ctrl+P) suggests files by name or by parts of the path.

- **File history** lists the commits that touched the file, following renames, with the diff of the chosen commit below. Search the loaded commits by hash, message, author name or email. Select **Load older commits** to extend the search.
- With a short file history the commit list starts smaller to leave more space for the diff. Drag the divider to adjust it.
- **View history of the selected lines**, in the context menu of the code, follows a piece of text through the commits.
- **Blame** shows the code with syntax highlighting and one block per commit hunk, colored by age. Click a block to open the diff of that commit.
- **Reflog** shows the recent movements of HEAD, with search and filters, and creates a branch from any entry.

### Branches, tags, stashes and remotes

Right-click a project and choose **Compare branches**. With one project checked, you can also choose **Branch → Compare branches** on the toolbar or search for **Compare branches** in Ctrl+K. The current branch starts on the left. The right side starts empty unless you open the comparison from a selected branch in **Local branches…**.

Type part of a local or remote branch name in either selector and pick a match. Each list shows commits unique to that side. **Swap sides** exchanges the selections. Double-click a commit or press Enter to open its diff. F5 refreshes the local view. **Fetch** updates the project's remote references and refreshes both lists without switching branches.

**Local branches…** lists the branches with upstream, status and last commit, with checkout, merge, rename, delete and history in the right-click menu. Branches and tags can be deleted in bulk; the backup of a deleted branch stays on this computer unless you check **Also push the backup to origin**.

In **New branch**, check **Overwrite existing local branch (force)** to move an existing local branch to the selected base. Confirm the change for each affected repository. The app removes its local `backup/branch-…` after a successful overwrite and optional push. If either step fails, the backup keeps the previous commit. Branch protection applies to the target. **Publish to origin** uses a regular push.

In batch **Rebase**, select `origin/release` to rebase directly onto the remote-tracking branch. In **Checkout**, selecting `origin/release` switches to an existing local `release` if available, or creates a local branch that tracks `origin/release`.

When a tag moved to another commit on origin, Fetch ends with a warning that shows both commits. **Update diverging tags** lists them and moves only the ones you check, keeping the old tag in a local backup.

**Stash → View stashes** lists the stashes newest first, with search, the files of the selected one and diffs on demand. Apply the selected entry or check several. **Amend last commit**, **Manage remotes** and **Revert commit** (with the choice of parent for merges) are in the repository menu and the palette.

In the Push preview, each repository shows the local branch, the destination and the reason when it is skipped. Check **Publish new branches to origin** to include branches that do not exist on the remote yet; **Force with --force-with-lease** rewrites the branch after confirmation.

### Appearance, layout, shortcuts and SSH

In **Settings → Appearance and interface** (Ctrl+,) choose the theme, color family, accent, density and the code editor (theme, font, size and ligatures). The **Language** takes effect after a restart, and the pane offers **Restart now**.

**Light sidebar** matches the sidebar to the project area's colors. A thin divider separates the two areas with the sidebar expanded or collapsed.

The Monochrome family uses grayscale for the in-app logo, header strip, action icons and group markers in both light and dark modes. Changes and statuses keep their colors. Its default GitStation editor keeps syntax highlighting. Independently selected editor themes keep their own palettes. The GitStation light theme uses a warm background in the app and the default editor.

Appearance, shortcut and icon changes are saved as you edit. The footer confirms the write or reports an error. **Undo customization** restores the appearance and shortcuts from when you opened Settings. Options such as whether Output starts collapsed are marked as requiring **Save**. The footer shows when manual changes are pending.

**Repository screen layout** has options that start off: **Floating action bar**, **Group repositories** (one collapsible block per group), **Collapsed output strip** and **Other groups in the row**. The rest is always on: rows show the folder under the name and a Last commit column, the bottom panel has the Activity view, and the search at the top filters the repositories and lists the matching commands (Ctrl+K and Ctrl+F go to it). **Shortcuts** and **Icons** are in the following sections.

For HTTPS remotes on GitHub, use the Git Credential Manager of Git for Windows. In **Settings → SSH**, choose **Git configuration**, **OpenSSH** or **Plink (PuTTY / Pageant)** with a `.ppk` key, and use **Test SSH access** with the URL of a repository.

### Checkout rules

In the collapsed sidebar, a green dot marks each enabled shortcut for automatic fetch or checkout rules. Hover over automatic fetch to see when it will run next.

In **Settings → Checkout rules**, turn on **Align dependencies after checkout** and choose the sources and a group or repository as the destination. The rule reads the XML property in the commit of each source (for example `pom.xml` and `properties/framework.version`) and checks out, in detached HEAD, the tag with that version in the destination. Divergent versions, a missing tag or local changes prevent the alignment.

Creating a branch from an explicitly selected branch or tag also applies the rule. Confirm the alignment to switch the destination repositories.

### Import and export settings

**Settings → Import and export** saves the checked sections to a JSON file (repositories, groups, version sources, Git, checkout rules, protections, appearance, shortcuts, themes and panes). On import, the app shows what will be replaced and keeps a copy of the previous settings in `%LOCALAPPDATA%\GitStation\backups`. Credentials, SSH keys, tool paths, local icons and the cherry-pick queue stay on the source computer.
