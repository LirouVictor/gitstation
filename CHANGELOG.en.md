# GitStation release history

## 0.3.13 - 2026-12-25

### New

- Coffee theme, light and dark, for the app and the code editor. Each one is chosen separately.

### Improved

- Commit history shows the first commits sooner and no longer freezes the window when several projects open side by side.
- The diff opens much faster when a changed line sits next to a large block of new lines, and it keeps the exact highlight of the changed characters.
- Closing a file with a slow comparison no longer delays the next file.
- Group status in the sidebar updates as projects are read, without waiting for the last one.
- Cherry-pick requires Git 2.45 or newer. With an older version, the app shows a notice at startup and refuses to cherry-pick before changing the queue or the repository.

### Fixed

- With the language set to English, the cherry-pick queue, file history, reflog, editor theme names, and other parts of the app still showed text in Portuguese.

## 0.3.12 - 2026-12-21

### Improved

- In the collapsed sidebar, a green dot indicates when automatic fetch or checkout rules are enabled.
- Compare branches is available from the Branch menu on the action bar.
- Commit history loads new pages without rereading earlier ones, filters without freezing the window, and draws the graph faster when many branches run in parallel.
- The cherry-pick window reads up to two histories at a time and prioritizes the open tab.
- The diff opens each file with fewer Git processes and no longer freezes the window when ignoring whitespace, editing, or undoing in large files.
- The project grid shows each project as soon as it is read and looks for worktrees without freezing the window.
- The Output panel keeps up with long operations without freezing the window.

## 0.3.11 - 2026-12-19

### New

- Creating a branch can overwrite a local branch with confirmation and a temporary local backup that is kept on failure.
- Creating a branch from another branch or tag applies checkout rules to related repositories.
- Resize the commit and file lists in commit history, and search commits in file history.
- Search changed files in the diff sidebar and see added and removed line counts per file.

### Improved

- Text diffs and the conflict resolver use the same line comparison engine as TortoiseGitMerge.
- Git operation notifications appear in compact cards that follow the theme, with an icon identifying the outcome.
- Minimize interactive rebase and conflict resolution windows to browse other commit histories.
- The diff and conflict resolver explain controls and colors, with clearer highlighting when navigating changes. The resolver has separate arrows for changes and conflicts.

### Fixed

- Rebase accepts bases such as `origin/release`, and checkout finds the local branch even after the remote-tracking reference is removed.
- The suggested worktree folder field aligns with the other fields in Git settings.
- The conflict resolver toolbar buttons wrap when space is limited, preventing overlap.

## 0.3.10 - 2026-12-17

### New

- Open Compare branches from the project menu, toolbar, Ctrl+K or Local branches. Search local and remote branches, swap sides, fetch and open diffs for unique commits.

### Improved

- Commit and Amend include only checked files. Discard applies to the highlighted row.
- GitStation Light returns to its original white background with blue-tinted buttons and selections. The new GitStation Solarized family offers a light theme with a cream background, sand-colored buttons and peach selections, and a dark theme in deep teal.

### Fixed

- Monaco editors no longer cover dialogs. Branch and tag deletion details wrap onto multiple lines.

## 0.3.9 - 2026-12-17

### Improved

- In the Commit window, select New branch to create a branch from the current HEAD of each repository with files to commit, even when a branch is already checked out.

- The Monochrome family offers light and dark themes with colors for changes and statuses. The GitStation light theme uses a warm background in the app and default editor.

### Fixed

- The diff window reopens with the size, position and maximized state it had when closed.

## 0.3.7 - 2026-12-16

### Improved

- The Commit window has an Amend last commit box. With one repository checked, it loads the last commit message and includes the working folder files for the chosen scope, without staging them first. With no files, it only changes the message. If the commit is already on the remote, the window warns and turns off push afterwards. Amend… in the repository menu opens this same window.
- Windows (history, diff, conflicts, settings and the other resizable ones, plus the main window) reopen with the size, position and maximized state they had when closed. If their monitor is gone, they open centered on the primary one.
- The changed, attention or waiting badge now sits right after the project name in the grid instead of floating near the actions button. Long names are truncated with an ellipsis and the badge stays visible.

### Fixed

- In the diff with checked files, clicking another file did not switch the diff: it stayed on the first one.

## 0.3.6 - 2026-12-16

### New

- Processes shows pending Git operations and conflicts across projects, including those outside the search results. The grid highlights conflicts. The button shows a color-coded indicator and a summary on hover.
- The WebView2 prompt can be dismissed permanently and stays hidden while the configured external tool is available. You can also install WebView2 from Settings > Git.

### Improved

- The diff selector now offers GitStation (built-in) and External tool. GitStation recognizes WinMerge and TortoiseGit by executable name and accepts optional arguments for other tools.
- Renamed Amend last commit to Amend.

### Fixed

- Stash apply and pop open the resolver on conflicts and keep the stash. The diff lets you discard conflicted files after confirmation.

## 0.3.4 - 2026-12-16

### New

- In Apply patch, paste text or open a .patch or .diff file. Review changes by file and choose where to apply them. If the patch does not apply directly, the preview shows when a three-way merge is possible.
- When git am stops at a conflict, GitStation identifies the operation and offers the corresponding git am commands.

### Improved

- Settings > Paths got the editor that opens worktrees: the executable path (with Choose…) and the arguments, with {pasta} standing for the folder. Empty, it is still VS Code; with no editor at all, the folder opens. It applies to Open in editor in the grid and in the Worktrees window, to "After creating" and to the batch. An executable that does not exist is refused on save, and if it disappears later the app warns instead of opening another editor.
- The Forgotten card in the sidebar collapses from its header (remembered) and, collapsed, shows only the summary, like "12 branches · 16 stashes". Expanded, it lists the 5 projects with the oldest stash and "+N more" shows the rest right there.

### Fixed

- Restoring a minimized window no longer makes the horizontal scrollbar flash and the grid rows jump.
- Clicking the worktrees tag in the grid did not collapse the worktree rows. It now collapses and expands them, and the state is remembered per project when the app reopens.

## 0.3.3 - 2026-12-16

### New

- Worktrees: the extra working folders of a repository show right below it in the grid, indented and with the same columns, and do not count as projects. On the main row, a blue tag with the count collapses and expands those rows. A worktree created outside the app shows up on Refresh status; a worktree folder that is registered or found in the root goes under its main repository, and when the main one is not in the app it stays on its own with "worktree of X" and an option to add the main one.
- Worktrees window (project menu, Advanced Git > Worktrees): a list with tags (main, folder not found, changed, locked, operation in progress) and, beside it, the folder, branch, tracking, where the branch was created from, the last commit and the changed files. From there you can open the folder, the editor, the terminal, the diff, the commit and the history, lock with a reason, remove, and clear the record of worktrees whose folder was deleted, with a preview.
- New worktree: new branch, existing branch (the ones open in another folder are disabled and remote ones create a tracking local branch) or commit/tag. The suggested folder follows the pattern in Settings > Git, validation says right away whether the folder works, files ignored by git (like .env) can be copied and the choice is remembered per project. The footer shows the git command that will run, and you can choose what to do after creating it.
- Remove worktree first shows what the folder holds (changed, untracked, unpushed commits, operation in progress). Changes go to a stash by default or are discarded; the branch can go too, with the commits only it had kept in backup/worktree-<name>. When removing, the app checks the folder again and cancels if anything changed.
- In batch: New worktree on the selected projects (same branch in all, base per project) and Remove the selected worktrees (always keeping the changes in a stash).
- Checking out a branch that is already open in another worktree is skipped with a warning, and the app offers to go to that worktree. The Branches window got the Open in column and, on right-click, go to the worktree, remove it along with the branch or create a worktree from the branch. The history shows an icon on branches open in another folder and has "New worktree from here…".
- Fetch on several projects runs once per repository when the main one and its worktrees are selected.

## 0.3.2 - 2026-12-15

### Improved

- The Diff of the selected projects got the same actions as the single-project diff: each tab can mark all and use Discard…, with the marks kept per tab.
- In the project grid, the checkbox and the drag handle share one column, and the project actions button sits to the right of the name; both only show with the mouse over the row. The changes or error icon comes after the name and only takes space when present, and the names line up with the group name.
- In the Activity panel, double-click or Enter on a row opens the Log of that operation (a single click only selects). The Operation column shows the operation icon in the color of its action pill, the result comes in a colored tag (Completed, Warning, Failed, Not run) and the column titles have the grid header background.

### Fixed

- Branches to clean up with hundreds of branches kept the CPU busy and the cleanup never opened. The check for commits that only exist in each branch now runs in a single pass: with 300 branches, the preview opens in under a second.

## 0.3.1 - 2026-12-15

### Improved

- Three Repository screen layout options are now always on and left Personalization: detailed rows (folder under the project name and the Last commit column), the per-repository activity panel and the single search at the top, which filters the projects and lists the matching commands (Ctrl+K and Ctrl+F go to it). If you had any of them off, the screen now shows all three.
- The folder is no longer a column: the Folder item of the grid header menu shows or hides the folder below the project name.
- The project grid shows only what needs attention: Status is empty when the repository is clean, Tracking is empty when it is up to date and the icon at the start of the row only shows for changes, an operation in progress or an error. The Status tooltip still says "clean", and before the first read the cell shows "reading…".
- The handle to drag a project only shows with the mouse over the row, like the actions button.
- The Repository screen no longer has the "Projects" title row. The marked count sits on the actions row when it fits there without dropping the action names (or when they are already icon-only). The Repository header option left Personalization.
- The Activity card left the sidebar: operations are in the Activity panel below the grid.
- While Activity has no operations, the bottom panel opens collapsed and the grid gets the space. The first operation opens the panel; opening or collapsing it yourself still sticks.
- New Left behind card in the sidebar, shown only when something was left behind. The Branches to clean up row counts local branches whose upstream was deleted on the remote and app backups 30 days old or more; clicking opens the cleanup with just those, and the ones with commits found in no other branch, tag or remote start unchecked with a warning. Below it, each project with saved stashes shows how many and the age of the oldest, oldest first; clicking opens that project's stashes. The data comes from the .git folder, with the status refresh, with no extra git command.
- In Local changes, the Delete new and Discard changes buttons became one, Discard…, which acts on the checked files: a changed file goes back to the last commit and a new file goes to the Recycle Bin. The confirmation shows the two lists apart. The Actions on selected menu of the commit form changed the same way.

### Fixed

- The project grid fits the window from about 1280 px wide, with whole column headers. Before, below about 1400 px, it overflowed, the horizontal scroll bar covered the last row and Last commit was cut off.

## 0.3.0 - 2026-12-14

### New

- The Activity view in the bottom panel has a button to clear the list. It asks for confirmation and also clears the saved history. Operations that still have projects to retry stay unless you check the option to remove them too.

### Improved

- Fetch, Pull and Push of the marked projects run up to 4 projects at the same time. With 12 repositories and 1 s of latency per connection, Fetch went from 17 s to 4.5 s, Pull from 15.5 s to 4.2 s and Push from 22 s to 9.4 s (average of two runs). Pull with rebase, checkout, commit and the other operations still run one project at a time.
- In a parallel batch, the status bar shows how many projects finished and how many are in progress. Every Output line says which project it belongs to, the output of one command is not mixed with another's and, in the Log, each project's lines stay together. The summary follows the project order.
- Password or credential prompts never open two at a time: the first project of each server runs alone and, once it succeeds, the other projects of that server go together.
- During an operation, the status bar hides the git version, SSH and the projects folder to make room for the progress and the buttons. A very long folder is shown cut, with the full path in the tooltip.
- When a large window closes, such as the history of a repository with tens of thousands of commits, GitStation gives the memory back to Windows within a few seconds instead of keeping it while the app is idle.

### Fixed

- Cancel now stops the git of every project in progress and no longer hangs when a git child process takes long to finish.

### Removed

- Removed the Density option (Comfortable/Compact) from Appearance and interface. In the main window it barely changed anything, and in the other windows it misaligned the pills with the fields and buttons. The interface always uses the Comfortable measurements.

## 0.2.52 - 2026-12-14

### Improved

- The bottom panel has a fixed view selector (Live output, Activity and Log). The selector and the collapse button stay in the same place in all three views, and the buttons have the same size.
- The Output and Log consoles have rounded corners, like the rest of the interface.
- The history scope selector uses the same frame as the other selectors.

### Fixed

- The focus outline only appears when navigating with the keyboard. Buttons, chips, Detailed log and group headers no longer stay highlighted after a mouse click.

## 0.2.51 - 2026-12-13

### Improved

- Tables use neutral headers in light and dark mode. The commit history header menu can now hide columns.
- Settings confirms when customization was saved and shows when changes need the Save button.
- Short file histories leave more room for the diff.

## 0.2.50 - 2026-12-13

### Added

- The GPU in the browser process option, in Settings > Git, cuts 34 to 75 MB of memory with diffs open, with the same smoothness. It is off by default and applies after restarting GitStation.

### Fixed

- When the diff or conflict editor stops, the "The editor stopped" notice is shown instead of being hidden behind the empty area.
- Saving after the editor crashes, or while it does not respond, ends with a notice that nothing was saved, instead of waiting forever. Pressing Ctrl+S and the button together saves only once.
- Minimizing or restoring a diff window after the editor crashes no longer shows an error.
## 0.2.49 - 2026-12-12

### Improved

- The conflict editor can show the current branch, base, and incoming commit side by side, with synchronized scrolling, draggable dividers, and the editable result below.
- In cherry-picks, Line provenance labels changes from the incoming commit, lines already in the base, and removed lines. Hover over a line to see its commit, author, and subject.
- Commit changes opens a read-only comparison between the cherry-pick base and the incoming commit for the conflicted file.
- Clear selection uses a subtle button in the sidebar’s group header.

## 0.2.48 - 2026-12-11

### Improved

- Apply now in cherry-pick accepts an empty destination in detached HEAD and applies commits directly to the current HEAD.
- Find a commit across projects shows results in a table and warns when a failed remote update leaves the search using locally available references.
- The activity panel shows recent results together and can filter them by project and status.
- Conflict, activity, and output actions use GitStation’s pill buttons and theme colors.

## 0.2.47 - 2026-12-11

### Added

- The optional per-repository activity panel shows batch results, filters, and project actions. Open log shows the selected batch log, which remains available with its summary after restarting.
- The dashboard shows the open pull request, checks, and review status for tracked GitHub branches when GitHub CLI is signed in.
- The batch commit confirmation shows the number of projects and files in scope and which projects will be skipped.

## 0.2.46 - 2026-12-10

### Improved

- Large commit histories use less memory during loading and search indexing.
- Diff tabs for marked projects restore each file's scroll position.
- Read-only change lists skip discard fingerprints.
- Sending diff text to Monaco avoids large intermediate copies.

### Fixed

- An instance launched with an explicit data directory uses a separate WebView2 profile.

## 0.2.45 - 2026-12-10

### Added

- The conflict list can export a copy of the working-tree file with Git's conflict markers and saved edits.

### Fixed

- Open commit history refreshes the affected repository after a successful soft, mixed, or hard reset.
- Scrolling in the conflict editor keeps all three panes aligned, including when scrolling the result.
- The built-in conflict editor opens the working-tree file, preserving the blocks Git marked and any saved partial resolutions.

## 0.2.44 - 2026-12-08

### Fixed

- Closing a history or cherry-pick window lets its commit list and indexes be reclaimed from memory.
- Closing the cherry-pick queue releases its model and window controls.
- Closing history explicitly closes its diffs, releasing theme references and preserving the unsaved-edit prompt.
- After Settings closes, its Appearance panel stops receiving preference changes.
- The icon cache releases images that are no longer configured.

### Changed

- History loads recent commits first and loads older commits as you scroll. Filters search the entire scope, and the branch map is built on demand.
- Revision diffs check file sizes before reading their contents.
- The project grid reuses the latest commit and version when HEAD and the relevant source are unchanged.
- Windows redraw completely once they finish opening. The history window could appear with missing parts that only showed up on mouse hover.

## 0.2.42 - 2026-12-08

### Added

- The project grid header menu hides and shows columns. In detailed rows, the Folder option puts the folder below the project name.
- Sidebar groups can be reordered by dragging (a line shows where they go) or with "Move up" and "Move down" in the right-click menu. The grouped grid and Settings > Groups follow the same order; "No group" and "All projects" stay fixed.

### Changed

- The Version column only appears when a version source is configured; when empty, it squeezed the Status column.
- Grid headers reach the edge, over the scroll bar, in a single tone.
- With the single search, "Refresh status" sits next to the search, icon only. With the floating bar, the title row goes away and the Output no longer runs under the status bar.
- The ⋯ button on a project row is centered and only shows while the mouse is over the row.
- In the batch conflict window, decisions are one per row with the same width, and the abort button comes last and apart. The hint says closing the window or pressing Esc does the same as aborting.
- Dangerous action buttons (such as Delete and Abort) have white text throughout the app.
- Find commit, cherry-pick from history or by name, add to queue and the diverged tags list read many commits in a single git process instead of one per commit: with 30 commits, from about 2.3 s to 0.13 s.
- "Show branches containing" in history answers instantly, using the branches the grid already read.

### Fixed

- The branches window no longer shows the previous project's list after switching projects, and cherry-pick target suggestions no longer repeat on every reload.

## 0.2.41 - 2026-12-08

### Added

- The interactive rebase plan accepts commits from another branch or tag: "Insert commit…" (in the toolbar and on right-click) suggests recent commits the branch does not have, and the plan text takes "pick" with the hash, branch or tag. The commit is applied like a cherry-pick, shows where it came from and leaves the plan with Delete. Merge commits and commits already on the branch are refused with the reason.
- "Cancel now" in the status bar during an operation: stops the git of the current project (like Ctrl+C in a terminal) and does not start the next ones. If the interrupted git leaves index.lock behind, the app removes it. "Stop after the current project" is still there when another project comes next.

### Changed

- Batch dialogs (such as Commit), Personalization icons and About now have a single scroll: the list fills the remaining space, with no scroll bar inside another.
- Window titles are aligned with the content.

### Fixed

- With the floating action bar on, the grid left an empty strip between the last project and the Output even with no project checked. The bar's space is now reserved only while it shows.
- In the interactive rebase, switching between commits that change the same file did not switch the diff, which kept showing the previous commit.
- In the history of the marked repositories, "Search all repositories" applied the branch only to the current tab's repository. Now the branch, search, author and dates apply to every repository, and a repository without that branch shows "Branch not found" and names the missing branch.
- The icon of "Explore commit", "Open in Explorer", "Open file at this revision" and "Explore repository" looked crooked. It is now a page with a magnifier.

## 0.2.40 - 2026-12-08

### Changed

- In the interactive rebase, the first-commit dialog says that the plan includes the chosen commit and every commit after it, up to HEAD.
- In the interactive rebase window, the toolbar buttons are spaced further apart and have an icon in the action's color, and in the "Result" column a commit that changes gets a border in its tag's color. The diff bar (View, More and navigation) has a margin inside the panel.
- "Enlarge diff" button in the interactive rebase: collapses the plan list and the "Result" column so the diff takes the window's width, and "Show the plan" restores it.

### Fixed

- Updating from the app did not install and said "a window is still open", even with only the main window and Settings open: the screen showing the download itself blocked closing. It now closes too, and if another window does not close (a diff or conflict with edits, for example), the message names it and offers "Install anyway".

## 0.2.39 - 2026-12-07

### Added

- New interactive rebase, in a single window. The plan lists each commit with its action in a colored tag (Keep, Reword, Edit, Squash, Fixup, Drop, Exec and Break), changed with the buttons, with right-click or with the letter (P, R, E, S, F, D, X, B). The order changes by dragging, with Move up and Move down or with Alt+arrows, with several commits selected at once, and Undo and Redo (Ctrl+Z and Ctrl+Y) work for everything. Beside it are the commit message (editable for Reword and Squash), the files and the diff in the editor, and the "Result" column shows the final commits with the message already assembled.
- "Plan text" tab: the rebase file to edit by hand. Going back to the list checks the text, and an error points to the line, with a "Go to line" button.
- The rebase runs step by step ("Step 3 of 7"). On Edit it stops and shows the commit's changes in the editor, where they can be changed and saved; then it is "Save to the commit and continue", "Continue without changes" or "Abort". On a conflict the resolver opens on top, with Blame on both sides. Break and a failing command also stop with an explanation. If the app closes midway, opening the rebase again resumes at the stop.
- Before starting, the app creates a local backup of the branch (can be unchecked), which only goes to origin with the option checked. "fixup! …" and "squash! …" commits come already arranged (autosquash, can be unchecked), and a warning shows when the commits are already on origin and pushing will need a force push.
- In the history, right-clicking a commit offers "Edit message…", "Squash into previous…" and "Drop commit…", which rewrite only that commit through a short form, with a backup, and "Interactive rebase from here…". The "Review in the full rebase" option opens the assembled plan in the full window.

### Improved

- Typing in the project search and in the single search is lighter. The grid filters on a pause in typing (150 ms) instead of on every key, and only removes or restores the rows that change instead of rebuilding the whole grid. The single search command list still responds right away, and Enter applies the search right away. With 50 projects, each key took 34 to 98 ms (peaks of up to 900 ms) and now takes 2 to 22 ms.

### Fixed

- A tag that moved to another commit on origin no longer stays behind silently. Git never moves a local tag that already exists ("would clobber existing tag"): Fetch with tags now ends with a warning instead of an error, showing the tag, the local commit and origin's (hash, date and subject), and the branches come normally. The new Update diverging tags action (Tools, project menu and palette) lists the diverging tags, with one checkbox per tag, and moves only the selected ones to origin's commit, one at a time. The old local tag goes to backup/tag-*, only on this computer (unless you choose to send the backup), and if the tag changed again since the preview nothing is changed. On a checkout or alignment by tag, if the local tag diverges from origin, the app asks whether to use origin's (with backup) or keep the local one.
- Closing the app while the projects are being read stops the git process that was reading them. Before, it kept running for a few moments with the project folder in use, and during that time Windows would not let you delete or rename the folder.

## 0.2.38 - 2026-12-07

### Added

- Blame and File history in the conflict editor, on each top pane: the left one shows the current side (HEAD) and the right one the incoming commit (in merge, rebase and cherry-pick). The windows open on top of the editor, without leaving the conflict. When the file does not exist on one side, that side's buttons are disabled and the tooltip says why.

### Improved

- The commit checkboxes in the history and cherry-pick use the theme's look, like the main screen grid, instead of the white Windows box, and toggle with a single click. Before, on a row that was not selected, the first click only selected the row.
- The conflict window lists the files with their path and a label for the kind of conflict (changed on both sides, created on both sides, etc.), instead of the git status output. Files no longer in conflict come last, as "no conflict".
- Portuguese interface uses "merge" consistently.
- New Single search at the top option, in Settings, Appearance, Repository screen layout (off by default). When on, one field at the top of the screen, with some spacing, combines the command palette and the project search: typing filters the grid and lists the matching commands below; Ctrl+K and Ctrl+F go to it, Enter runs the chosen command and Esc clears it. Refresh status becomes an icon only, next to the Projects title.
- The cherry-pick queue deletes its backup branch (backup/cherry-*) by itself when it finishes, in each project where every commit was applied or skipped. If the queue is aborted, something fails or the branch moved to another commit, the backup stays and the summary says why. Before, the backup was kept forever.
- Switching files in the conflict editor is much faster. Each switch used to run about 20 git commands one after another and took 1 to 2 s on large classes; now it runs 6 commands in two rounds, and the file is fully shown in about half a second, even with 10,000 lines.

### Fixed

- On the main screen grid, the clicked row (or the one opened from the right-click menu) had the same blue background as checked rows, even with its box unchecked. The current row now has no background: blue is only for checked rows, the highlight shows only under the mouse and, with the keyboard, the current row gets the focus outline. Clicking another row's box also makes it the current row.
- Deleting and cleaning up branches pushed the backup branch to origin when they deleted the branch there. The backup now stays on this computer only, also when the branch existed only on origin (the copy comes from the remote commit). To push it, check "Also push the backup to origin". The other backups (reset, squash, cherry-pick queue) were already local only.
- Installing an update first closes the diff, the conflict resolver and Settings the normal way, so they ask about unsaved changes. Before, the app closed right away and the edits were lost.
- The Version column on the main screen was nearly black in the dark theme. It now uses the theme's secondary text color, also with projects grouped.

## 0.2.37 - 2026-12-07

### Added

- Root folder in Settings > Repositories: the app lists the repositories it found in its subfolders and one level below, all checked. Unchecked ones stay hidden, and a new repository in the folder shows up on its own. Hidden… reopens the list.
- README in English, with screenshots of the English interface.

### Improved

- Confirmations that delete, discard or abandon something show the Confirm button in red.
- The release history follows the interface language, and the release notes come in Portuguese and English.
- The protected branches check queries the projects in parallel.
- Git runs with messages in English, so conflicts and errors are recognized the same way on any installation.

### Fixed

- Remove project on a repository from the root folder or a search folder now hides it. Before, it came back on the next read.
- A failure in a task started by a button, menu or shortcut shows up on screen instead of staying only in the log.
- English interface: the date in the commit history is no longer cut off, and the conflict notice in the result and the blame summary are translated.

### Removed

- The root folder no longer sorts repositories into web, framework and pda or creates groups: the groups are only the ones you make. An old group that received projects on its own now keeps those projects in its list, and the previous catalog stays in projetos-backup.json.

## 0.2.36 - 2026-12-07

### Added

- Full English interface: screens, menus, notices, operation results and error messages. Choose the language in Settings > Appearance and interface.
- When you change the language, Settings explains that it takes effect after a restart and offers Restart now, with the notice in both languages.

### Improved

- Dates and numbers follow the Windows regional format.
- Counts agree with the quantity in both languages ("1 file", "3 files").

### Fixed

- The More menu of the floating action bar hid its last items when the screen was short on space. Menus now scroll.

## 0.2.35 - 2026-12-06

### Added

- Other groups in the row option in Settings > Appearance: a project that belongs to more than one group gets a tag next to its name with its other groups (for example, "also in Web"). Off by default.

### Improved

- The floating action bar always stays on a single line. Actions that do not fit go to the top of the More menu and return to the bar when the window widens.
- In the sidebar, every group whose projects are all selected appears selected, and the count of a partly selected group is highlighted.

## 0.2.34 - 2026-12-05

### Improved

- Keyboard focus shows a crisp outline on the group header of the grid and on the sidebar items (groups, Activity, cards and the icons of the collapsed sidebar), the same as on the pills.
- Screen readers announce the groups, Activity, Settings and the icons of the collapsed sidebar as named buttons, and can invoke them.
- With the sidebar collapsed, the Automatic fetch tooltip shows how long until the next one.
- With detailed rows, the Project column is wider so the name is not cut off.
- The floating action bar fades the rows that pass underneath it.

## 0.2.33 - 2026-12-05

### Added

- Layout options for the projects screen in Settings > Appearance, all off by default: a floating action bar that appears when projects are selected, a grid grouped by group with headers that collapse and expand, detailed rows with the Last commit column, and the Output collapsed into a strip with the summary of the last operation and the Open log button.
- The sidebar shows the health of each group (clean, changed and needing attention), the session activity (clicking an operation opens the Output at it) and the time until the next automatic fetch.

### Fixed

- Automatic fetch follows the interval in Settings > Git (it used to be always 5 minutes) and restarts the countdown when the interval changes, without restarting the app.

## 0.2.32 - 2026-12-04

### Improved

- Deleting new files and discarding changes in batch is much faster: the status is read once per repository and the Recycle Bin receives all files in a single operation.
- Create branch, checkout, rebase and cherry-pick run a single fetch (branches and tags together) instead of two.
- The commit and push previews query up to six projects at the same time.

### Fixed

- The action buttons of the commit history no longer touch each other when they wrap onto two lines.

## 0.2.31 - 2026-12-04

### Added

- Squash consecutive commits from the history, with message editing, file review and per-file diff.
- Search in the stash list and sorting by date, newest first by default.
- Option to check for updates when enabling it, when GitStation opens and every six hours while it is open.

### Fixed

- The grid header follows the accent color when the theme changes.

### Improved

- The English translation covers more screens, menus, the project status in the grid and the forms of the main Git operations.

## 0.2.30 - 2026-12-04

### Added

- Amend last commit for a project, with the previous message, a preview of the staging area and a warning when the commit appears in known remote references.
- Manage remotes to add, rename and change the fetch URL of a remote.
- Revert merge with an explicit choice of the parent used as the base.
- Language selector in Settings, with Portuguese and a preview of English.

### Fixed

- The local diff clears the preview when the last change is discarded and selects a remaining file when there is one.
- The release history shows old notes without the bold markers.

### Improved

- The main history shows the first commits while it loads the rest of the query.
- The grid refreshes the projects that took part in the operation first and then checks the others.
- The English preview includes the diff and conflict editor controls, as well as the Monaco menus and notices.

## 0.2.28 - 2026-12-03

### Fixed

- Diff selected projects respects the tool chosen in Settings. With TortoiseGit or WinMerge, it opens the diff of each selected project.
- Commit with push only publishes new branches when Publish the new branch to origin is checked. Without that permission, it keeps the commit local and explains why the push was skipped.
- The search for changes with an exact period warns when the Git version is older than 2.37.
- Monaco accepts undo, redo, choose and save messages before the diff is created.

### Improved

- The documentation describes the temporary name and the URL that the `pre-push` hook receives with older Git versions.
- The release runs the same checks as the `main` CI, including the Monaco bundle, the skill copies and the tests. The line history test waits for the editor menu to open.

### Removed

- Removed the Previous installations card from the About / Updates screen and the detection of old installations.

## 0.2.27 - 2026-12-03

### Fixed

- With focus in the Monaco code, Ctrl+A selects all the text of the active pane, including in the Repository Explorer.
- Removed the search and font size bar from Monaco. Ctrl+F, Ctrl+Plus, Ctrl+Minus and Ctrl+0 are still available from the keyboard.

## 0.2.26 - 2026-12-03

### Added

- Diff selected projects in the More menu, with one tab per project and the file selection remembered in each tab.
- Text search and font size controls in the shared Monaco bar, including the file history and line history previews.

### Improved

- The Output pane lets you select and copy parts of the log with Ctrl+C.
- Ctrl+Plus, Ctrl+Minus and Ctrl+0 adjust the Monaco font even when the focus is on the file or commit list.

### Fixed

- The commit form suggests the ticket key of the branch followed by a space.

## 0.2.25 - 2026-12-03

### Added

- History of the selected lines on the last commit side of the local diff.

### Fixed

- The context menu of the built-in editor loads the commands in Portuguese.
- Publishing new branches starts unchecked in the Push form.
- Push uses a temporary destination with a single URL when Git cannot clear the remote's list of URLs.

## 0.2.24 - 2026-12-03

### Added

- History of the selected lines in text files in the Explorer and in revision diffs, with the diff positioned at the change when a commit is chosen.

### Improved

- The diff opened from the history search has a counter and arrows to step through the occurrences of the text in the changed lines.

### Fixed

- Closing the diff and the Explorer returns focus to GitStation before the window closes, so another application does not flash for an instant.

## 0.2.23 - 2026-12-03

### Added

- Search by file and by text in the changed lines of the history projects, with period and scope filters, progressive results and highlighting in the built-in diff.
- File path suggestions, custom date range and search in the branches whose name contains a given text.

## 0.2.22 - 2026-12-02

### Improved

- Interactive rebase can start from the history. The plan has controls to reorder commits, choose actions, view diffs and check which commits will be combined.
- Bisect keeps the commit under test, the diff, the answers and the result in a pane that can stay open while you test.
- Worktrees lets you open, lock, unlock and remove the selected folder from the list itself.
- The reflog has search by message, branch or hash, and filters by operation type and date.
- Stashes lets you apply the selected entry or the checked items in batch. Files are queried when a stash is selected, and the diff is loaded on demand.

### Fixed

- The Monaco editors keep the reading position when resized and when line wrapping changes in the diff.
- The Browse this revision button in the Explorer uses the navigation arrow aligned with the text.

## 0.2.21 - 2026-12-02

### Added

- Release history in Settings → Updates, with the changes of each version and offline access.

### Improved

- The notes of each new version are published on GitHub and ship with the update package.

## 0.2.20 - 2026-12-02

### Fixed

- The stable public update now uses GitHub's direct download links, without depending on the releases list or the API quota.

## 0.2.19 - 2026-12-02

### Release

- New release with the features of 0.2.18 and the updater check recorded in the release procedure.

## 0.2.18 - 2026-12-02

### Added

- Option to put the projects header on a single line when there is room.
- GitStation UI/UX guide and skill for Codex and Claude Code.

### Improved

- Cherry-pick separates the destination of an immediate apply from the destination configured in the queue and gives more room to the commit messages.
- The queue highlights conflict resolution and gathers the counters and the progress in a compact strip.

### Fixed

- Restarting a commit in conflict asks for confirmation before discarding the resolution in progress.

## 0.2.17 - 2026-12-02

### Fixed

- Fixed the search in Blame and the syntax colors in the Monaco editors.

## 0.2.16 - 2026-12-01

### Improved

- The Explorer now uses the unified Monaco preview, with more responsive file reading and cancellation of outdated previews.

## 0.2.15 - 2026-12-01

### Added

- Content search and zoom in the editors.
- Reordering projects by dragging in the main grid.

### Improved

- The operation formerly called Sync is now called Pull with stash.

## 0.2.14 - 2026-12-01

### Added

- The grid layout and the project order are saved.

### Improved

- The Commit file preview, the presentation of the Push destinations and the distinction of conflicts in the editor are clearer.

### Fixed

- The state of the diff windows is now preserved correctly.

## 0.2.13 - 2026-12-01

### Added

- Text search in all history tabs, and individual destinations in the checkout rules, which can also be turned off.

### Improved

- Operations show their result in the active window. The graph and the branch map are more compact.

### Fixed

- Suggestions in checkout and in the file search.

## 0.2.12 - 2026-11-30

### Added

- Publishing and updating through the official GitStation repository.
- Repository discovery from the root folder, without requiring fixed project names.

## 0.2.11 - 2026-11-30

### Maintenance

- The editor font selection test now works regardless of the fonts installed on Windows.

## 0.2.10 - 2026-11-30

### Improved

- Adjustments to the context menu and to the columns of the projects grid. The action to open the diff in the external editor was removed from the diff lines.

### Fixed

- Closing windows with the Windows animation, responsive deletion of new files in the diff and preservation of the selected font in the settings.

## 0.2.9 - 2026-11-30

### Improved

- Windows adapt to the work area of the monitor they open on. The command search was centered and the clear selection button was standardized.

## 0.2.8 - 2026-11-30

### Improved

- Cherry-pick and stash show the result in their own windows. The Output, the group colors and the editor sample are easier to read.
- The SSH guide now explains how to set up and test the connection in GitStation.

## 0.2.7 - 2026-11-29

### Improved

- The file history can be expanded on demand. The search, the tracking and resuming batch projects received adjustments.
- Settings transfer preserves the external editor and the local badges.

### Fixed

- Discard revalidates the content and the diff preserves pending edits. Damaged configuration files are preserved.

## 0.2.6 - 2026-11-29

### Maintenance

- Validation of the Monaco bundle is consistent on Windows and the Blame test no longer depends on the time it runs.

## 0.2.5 - 2026-11-29

### Improved

- Adjustments to the Git flows, the history and the interface. CI now checks the build, the tests and the Monaco bundle.

## 0.2.4 - 2026-11-29

### Improved

- The purple of the logo is consistent in the app and in the installer, in the light and dark themes.

### Fixed

- The inclusive comparison of two commits now includes the changes of both the oldest and the newest commit.

## 0.2.3 - 2026-11-28

### Improved

- Blame and file history use Monaco and follow the editor font and theme.
- The history only offers the comparison of two commits when exactly two are selected.
- The blue of the logo was standardized in the app, the icon and the installer.

## 0.2.2 - 2026-11-28

### Added

- File search with suggestions in the Explorer, and customization of the editor font, size and ligatures.

### Improved

- Appearance, shortcuts and icons were brought together in Settings. Standalone windows and buttons received Windows integration adjustments.

## 0.2.1 - 2026-11-28

### Improved

- GitStation icon on the windows and the taskbar, actions as pills and finishing touches to the diff and conflict panes.
- The Monaco theme now highlights methods, constants, JSON and brackets.

## 0.2.0 - 2026-11-28

### Added

- GitStation visual identity with a hexagonal logo, color families, a brand strip and a light sidebar option.
- Theme selection for the diff and conflict editor.

### Improved

- Integrated title bar, contrast adjustments and consistent colors in the buttons, the graph and the settings.

## 0.1.18 - 2026-11-27

### Fixed

- The Output stays visible when the window shrinks. The maximized window fills the screen and the status bar truncates long texts with an ellipsis.

## 0.1.17 - 2026-11-27

### Improved

- Monaco uses less memory with the diff minimized. The old diff view was removed.

### Fixed

- Redo in the conflict editor follows the selection of hunks again.

## 0.1.16 - 2026-11-27

### Added

- Monaco in the diff and in the built-in conflict editor. The external diff and conflict tool can be chosen in Settings.

### Improved

- The conflict editor identifies the sides by branch name.

## 0.1.15 - 2026-11-27

### Added

- Side-by-side or unified diff, line wrapping, adjustable context, keyboard navigation and editing of the working copy.
- Stage, unstage and discard by hunk or line, as well as authorship lookup, history and copying the patch.

### Fixed

- The search includes removed lines and reveals the results in the diff views. Line operations revalidate the branch and HEAD.

## 0.1.14 - 2026-11-27

### Added

- Local branch management and actions to continue or abort Git operations left halfway.
- Selection of all local change files in the diff.

## 0.1.13 - 2026-11-27

### Added

- Several checkout alignment rules, each with its own sources and destination group.

## 0.1.12 - 2026-11-26

### Improved

- Syntax highlighting in the Explorer and in the diff, palette over the search field and a smaller project menu with submenus.
- Update and installation with the GitStation presentation.

### Fixed

- Navigation and scrolling between changes in the diff.

## 0.1.11 - 2026-11-26

### Improved

- More compact grid and history, windows fitted to the work area and dialog buttons with a clearer hierarchy.
- The checkout rule became a switch in the sidebar. Usage profiles were removed.

## 0.1.10 - 2026-11-26

### Improved

- The application is now called GitStation.

### Fixed

- Adjustments to the cherry-pick and clone flows.

## 0.1.9 - 2026-11-26

### Added

- Settings backup, with refinements to the application flows.

## 0.1.8 - 2026-11-26

### Improved

- File review and navigation in the Explorer, history and cherry-pick queue.
- Advanced actions to work with changes and Git operations.

## 0.1.7 - 2026-11-26

### Maintenance

- Interface tests now share the same WPF dispatcher.

## 0.1.6 - 2026-11-26

### Improved

- Broader Git flows, history queries and project organization.

## 0.1.5 - 2026-11-26

### Improved

- Adjustments to the diff, the commit history and the application navigation.

## 0.1.4 - 2026-11-26

### Added

- Alignment of dependencies by tag when switching branches.

### Improved

- Reorganization of the interface controls.

## 0.1.3 - 2026-11-25

### Improved

- Adjustments to the history, the diff, SSH and the update flow.

## 0.1.2 - 2026-11-25

### Added

- Importing repositories from a folder.

### Improved

- Improved history and discard changes flow.

## 0.1.1 - 2026-11-25

### Added

- First version of the Git client for Windows, with a projects dashboard, clone, repository initialization, merge, revert, history and reset.
