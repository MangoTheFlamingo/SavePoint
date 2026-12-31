<h1 align="center">SAVEPOINT</h1>

<p align="center">
  A pixel-art Git client for Windows. Save your work, switch versions, and bring back a single file.
</p>

<p align="center">
  <strong><a href="https://github.com/MangoTheFlamingo/SavePoint/releases/latest/download/SAVEPOINT-Setup-Windows-x64.exe">Windows x64 installer</a></strong> ·
  <a href="https://github.com/MangoTheFlamingo/SavePoint/releases/latest/download/SAVEPOINT-Windows-x64.exe">Portable app</a> ·
  <a href="https://github.com/MangoTheFlamingo/SavePoint/releases/latest">Release notes</a> ·
  <a href="#screenshots">Screenshots</a> ·
  <a href="docs/guide.md">User guide</a> ·
  <a href="docs/guide.md#artwork">Art credits</a>
</p>

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/night.png">
  <img width="1200" alt="SAVEPOINT showing 11 changes across the Yagi practice project and its linked projects" src="docs/day.png">
</picture>

SAVEPOINT works with ordinary Git repositories. **Save** commits your selected files locally. **Share** pushes them to GitHub or another connected remote. If you work with submodules, SAVEPOINT saves each linked project first and records its version in the parent.

## Screenshots

| Choose files | Backpack |
| :--- | :--- |
| [![Two files selected across two projects](docs/choose-files.png)](docs/choose-files.png) | [![A named set of unfinished changes in Backpack](docs/backpack.png)](docs/backpack.png) |
| Preview changes and pick exactly what goes into a save. | Put unfinished work aside across projects and take it back later. |

| File time machine | Edit by hand |
| :--- | :--- |
| [![A file timeline highlighting added and removed lines](docs/time-machine.png)](docs/time-machine.png) | [![Two versions of a file above an editable result](docs/edit-merge.png)](docs/edit-merge.png) |
| Follow a file through earlier saves and restore the version you want. | Resolve a conflict by choosing either side or combining both in the editor. |

[Day view](docs/day.png) · [Night view](docs/night.png) · [Linked projects](docs/linked-projects.png) · [Save history](docs/history.png)

## Quick start

1. Install [Git for Windows](https://git-scm.com/downloads/win) if you don’t already have it. SAVEPOINT also uses the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/).
2. Run the [Windows x64 installer](https://github.com/MangoTheFlamingo/SavePoint/releases/latest/download/SAVEPOINT-Setup-Windows-x64.exe). Choose whether to add a desktop shortcut and click **Install**. You can also [run the portable app](https://github.com/MangoTheFlamingo/SavePoint/releases/latest/download/SAVEPOINT-Windows-x64.exe) directly.
3. Open **SAVEPOINT** from the Start menu. Both downloads include .NET and the same app.

Both downloads are unsigned. Windows may show an unknown publisher warning. [Check the download and see how to update or uninstall](docs/guide.md#install-and-update).

**Try your first save.** The app opens a local practice project with 11 sample changes and two submodules. Pick a file in **Choose files**, write a description, and press **Enter**. Open **Save history** to see what changed. Even **Share** stays on your computer in this practice project.

Press **Ctrl+O** to open your own repository. To browse GitHub projects, click the status light and choose **Sign in with GitHub**. Both Windows downloads include GitHub CLI and can use an existing sign-in.

## More

- [Run from source, build the standalone app, and test it](docs/guide.md#build-and-verify)
- [Amend a save, ignore a file, or update linked projects](docs/guide.md#saving-and-sharing)
- [Restore a file or undo a save](docs/guide.md#save-history)
- [Follow the Git commands in the console](docs/guide.md#console)

Artwork by [Sevarihk](https://opengameart.org/content/mountain-goat-sprites), [FabinhoSC](https://opengameart.org/content/background-clouds-and-mountains-parallax), [Kenney](https://kenney.nl/assets/pixel-platformer) and [DiceBear](https://www.dicebear.com/styles/pixel-art/). See [art credits and licenses](docs/guide.md#artwork).
