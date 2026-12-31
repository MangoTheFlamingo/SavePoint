# SAVEPOINT user guide

[Back to SAVEPOINT](../README.md) · [Saving and sharing](#saving-and-sharing) · [Backpack](#backpack) · [History](#save-history) · [Conflicts](#resolving-conflicts) · [Build and test](#build-and-verify)

## Install and update

Run the [Windows x64 installer](https://github.com/MangoTheFlamingo/SavePoint/releases/latest/download/SAVEPOINT-Setup-Windows-x64.exe) and click **Install**. It installs SAVEPOINT for your Windows account under `%LOCALAPPDATA%\Programs\SAVEPOINT`, adds a Start menu shortcut and offers a desktop shortcut. No administrator access is required for SAVEPOINT itself.

![SAVEPOINT setup wizard showing the optional desktop shortcut](installer.png)

You can also [download the portable app](https://github.com/MangoTheFlamingo/SavePoint/releases/latest/download/SAVEPOINT-Windows-x64.exe) and run it directly. Both Windows downloads bundle .NET and GitHub CLI. You need [Git for Windows](https://git-scm.com/downloads/win) on your PATH and the [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).

**Verify the download.** Both downloads are unsigned. In PowerShell, run `Get-FileHash .\SAVEPOINT-Setup-Windows-x64.exe -Algorithm SHA256` and compare the result with the installer’s `.sha256` file on the [same release](https://github.com/MangoTheFlamingo/SavePoint/releases). For the portable app, use its filename and `SHA256SUMS.txt`.

**Update.** Close SAVEPOINT and run the newer installer. For the portable app, replace the executable.

**Uninstall.** Open **Settings → Apps → Installed apps** in Windows, find SAVEPOINT and select **Uninstall**. For the portable app, delete the downloaded executable. Your projects stay in their own folders. Both versions use the same practice data, recent projects and WebView2 profile under `%LOCALAPPDATA%\Savepoint`. These remain available if you reinstall.

## Practice project

On first launch, SAVEPOINT creates a separate Yagi practice project under `%LOCALAPPDATA%\Savepoint\Practice` with two real submodules and three local bare remotes. All 11 changes are sample files. Nothing in this practice workspace goes to GitHub. Enter a description and press Enter to save. Try Share, Save history, Versions, and Get updates. These changes persist between sessions.

The top project button opens the project picker. Use Ctrl+O to open a trusted local repository. The settings gear opens the current folder and the credits. Press F5 to refresh. SAVEPOINT also refreshes while focused. Recent folder paths are stored in `%LOCALAPPDATA%\Savepoint\recent.json`.

Turn on **Dark mode** in Settings for a moonlit mountain scene and a dark workspace. This choice is remembered on this computer across projects and restarts.

## Backpack

Open **Backpack**, give your work a name and choose **Put changes away**. This includes all edits in the project and loaded linked projects, even unchecked and new files. Ignored files stay on disk. Each affected project needs at least one save. Save changes to links, .gitmodules and files you stopped tracking before packing.

Select an entry and choose **Take changes back** to restore it on the current versions. First save or pack any other edits in the affected projects. Git tries to restore the original staging. Successfully restored entries leave the Backpack. If files disagree, choose what to keep or edit by hand. The conflicting copy stays in Backpack until you remove it. Check the remaining projects after a partial restore. If one project has edits, you can restore a clean linked project separately.

Backpack uses named local Git stashes. It shows only SAVEPOINT entries from the currently loaded projects. Switching to a version without a linked project can hide its entries until you load it again. Operations across projects run one at a time. If interrupted, review the changes and the entries still in Backpack. Removing an entry permanently drops its stored copies.

## Your profile

Select the name or portrait at the bottom left, or open Settings and choose Edit profile. Pick from 72 offline portraits, roll a random one, or choose the original sprite. Save profile applies the selection across projects. Leave the name blank to use each project's Git author name. The override and portrait are stored locally in WebView2 site storage. They never change Git author settings or your GitHub account.

## GitHub

Click the status light or choose **Download from GitHub**. SAVEPOINT uses your active github.com account in GitHub CLI. If needed, choose **Sign in with GitHub** and follow the prompts in the GitHub window and browser. SAVEPOINT refreshes the project list when sign-in finishes. Pick a repository or enter owner/project. Choose its destination folder to clone it with submodules. Only open and download projects you trust. Local hooks and Git configuration apply.

For a local Git project without an origin, choose Share and enter the name of an existing GitHub repository. Use an empty GitHub repository for a new upload. Connecting adds a local remote. Choose Share again to review and push. The client does not create GitHub repositories. SSH remotes require a working local SSH setup. SAVEPOINT passes the GitHub CLI credential helper to Git over HTTPS per command. It does not store account tokens.

## Saving and sharing

- Choose files lets you check whole projects or individual files. Click a file name for a text preview. Use Clear to start with nothing selected, then Done to apply. Closing the picker cancels the selection edits.
- Save includes the current contents of checked files, including new files and deletions. Unchecked changes and their existing staging stay in place. Partial staging on a checked file is replaced. Review sensitive files and your ignore rules first. Your Git name and email need to be configured for real projects.
- **Add to last save** appears beside the description when the main project has an unpublished save and there are changes. Leave the description blank to keep the original message. This replaces the latest main save with a new ID. Selected linked edits get separate new saves and the main save records their versions. SAVEPOINT checks locally known remote branches, so refresh remote information before rewriting work shared from another computer.
- Right-click a file in **Choose files** or open its preview for **Ignore file**. This appends an exact path to that project's .gitignore. For a tracked file, confirm **Stop tracking and ignore** to keep the local copy and stage its removal. Save the removal and .gitignore together. Sharing the removal can delete teammates' copies on update. Past saves still contain the file.
- Linked projects are saved deepest first. The parent records the new linked versions. This spans multiple Git commits. A failure may leave earlier commits and staged files in place. Check history and review before retrying.
- Share pushes unpublished linked saves first, then the main project to the same branch name on origin. No force push. Unfinished pushes can be retried. Keep linked origins consistent with the URLs in .gitmodules.
- Get updates fetches origin, fast-forwards the current branch when possible and checks out the linked versions recorded by the parent. Save changes before getting updates. If both sides have new saves, the recommended Replay my saves action rebases your local saves on top of incoming work. This changes their IDs. Choose Keep both histories for a merge if the local saves are already shared. No automatic force pushes.
- Versions creates and switches local branches. The chain button beside **Project** opens **Linked projects**. Review which links need sharing, prepare a pinned project for edits or load the recorded versions recursively. Preparing creates a local branch at the existing save. SAVEPOINT also offers this automatically when saving pinned edits. Share checks the linked origin's live branch tips before sharing the parent. You need write access to publish linked saves.

## Save history

Pick a project and a save. Select a changed file to see the lines that were added and removed. History shows 40 saves at a time and compares a merge to its first parent. A linked project entry shows the version change and opens the linked project's own history.

Use **Edit description** on the main project's latest local save to change just its message, even if other edits are waiting to be saved.

Open **File time machine** in Save history to search for any saved file in that project. Pick a file to see only its changes, including earlier names when Git can follow a rename. Restore uses the path shown for that save. You can also open the timeline from a file preview or by right-clicking a changed file. For deleted files, start from the save that removed them.

- Restore file returns one earlier copy to your working folder. Recover file uses the copy just before deletion. Both leave the result for you to review and save. The app protects unsaved work on that path. Text previews stop at 128 KiB. Restoring a binary file uses the original Git content.
- Undo save on the latest local save moves the current version back by one. Keep changes leaves the files in place, including later edits. Discard saved changes requires a clean project and a second confirmation. Keep the files when removing the first save of a project that contains submodules.
- For older saves, and saves visible on a known remote branch, Undo save creates a new local save that reverses the selected changes. This requires a clean project. If later work conflicts, choose what to keep or cancel the undo. The app checks locally recorded remote branches. Nothing is pushed by Undo.
- History actions apply to the selected repository. Undoing a parent save changes its linked version, preserving the child's independent history. After changing a linked project, review the parent link before saving it.

## Resolving conflicts

Choose Resolve, then select a file. Keep mine or Keep incoming replaces the working file after confirmation. Keep deletion removes it when one side deleted it. Use Edit by hand to combine individual sections while keeping automatically combined changes. Pick Mine, Both or Incoming as a starting point, type your changes, then review the full editable file before applying. You can still edit on disk, reopen the comparison and choose Use my edited file. Side previews are limited to 64 KiB and the built-in editor handles UTF-8 files up to 512 KiB. For binary files, choose a whole version.

During a rebase, My version is the local save being replayed and Incoming version includes updates and any earlier replayed saves. Continue rebase after resolving each set of files. It can pause again on later saves. Cancel rebase restores your original local saves and discards resolution work and tracked edits made during the rebase.

For a merge, Finish combining makes a local merge commit using the full staged merge, including automatically combined files. You can leave the screen and return later. Changes inside a linked project may require a subsequent parent save. For a conflict between two linked saves, choose which version to check out in the clean, initialized submodule. Cherry-pick conflicts, special files and deleted or unavailable submodules require external resolution.

## Console

Click Console in the sidebar or use Ctrl + backtick. The read-only panel shows commands as they start, the project folder, completion status and elapsed time. Turn on Show checks to include routine project scans. Clear removes the session history. It holds up to 450 commands in memory. Command output, save descriptions, file contents and credential-helper arguments are omitted. Folder names, project names and file paths can be visible.

## Build and verify

For development, install the [.NET 10 SDK (x64)](https://dotnet.microsoft.com/download/dotnet/10.0) along with Git and WebView2. Source builds use a locally installed [GitHub CLI](https://cli.github.com/) for GitHub features. The publish script verifies the official Windows x64 CLI archive against its pinned SHA-256 checksum and bundles the executable and license. In PowerShell, clone the repository and start the app.

~~~powershell
git clone https://github.com/MangoTheFlamingo/SavePoint.git
cd SavePoint
dotnet run --project Savepoint.csproj -c Release
~~~

Run the following from the repository root. The publish script produces the standalone executable and `SHA256SUMS.txt` under `dist/v<version>`. It includes the runtime and WebView2 SDK notices in **Settings → Artwork and credits**.

~~~powershell
.\tools\Publish.ps1
dotnet run --project tests\Tests.csproj -c Release
dotnet run --project tests\Tests.csproj -c Release -- --github
~~~

The local tests use disposable directories under the Windows temp folder. GitHub tests read the account and repository list and clone octocat/Hello-World. They never push to GitHub. To check the desktop layout, run the executable with `--preview` from a scratch folder. It creates isolated practice data and writes screenshots into that folder.

To make the installer after publishing the standalone app, use [Inno Setup 7](https://jrsoftware.org/isinfo.php) and run `.\tools\Build-Installer.ps1` with `ISCC.exe` on your PATH, or pass `-Compiler 'C:\path\to\ISCC.exe'`. The script checks the app version and checksum, then writes the installer and its SHA-256 file alongside the standalone app.

## Artwork

- [Pixel Art by DiceBear](https://www.dicebear.com/styles/pixel-art/) under [CC0](https://creativecommons.org/publicdomain/zero/1.0/). The 72 SVG portraits are bundled in ui/assets/portraits/. To rebuild the bank, run npm ci --ignore-scripts and npm run build from tools/avatars/ with Node.js 18 or later. Normal app builds use the existing portraits.

- [Mountain Goat Sprites by Sevarihk](https://opengameart.org/content/mountain-goat-sprites) under [CC BY 4.0](https://creativecommons.org/licenses/by/4.0/). Frames are selected, cropped, recolored, scaled and played in the banner.
- [Background Clouds and Mountains Parallax by FabinhoSC](https://opengameart.org/content/background-clouds-and-mountains-parallax) under [CC0](https://creativecommons.org/publicdomain/zero/1.0/). The mountain layers also provide the recolored textures for the grassy slope and rock outcrops.
- [Pixel Platformer by Kenney](https://kenney.nl/assets/pixel-platformer) under [CC0](https://creativecommons.org/publicdomain/zero/1.0/). The meadow plants, animated checkpoint flag, avatar and app icon use tiles from the pack.

The UI and animation logic are in ui/. Editable sprite sheets are in ui/assets/. Original asset sources are in art/. No generated mockup artwork is bundled.
