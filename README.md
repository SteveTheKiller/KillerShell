<p align="center">
  <a href="https://killershell.net"><picture>
    <source media="(prefers-color-scheme: light)" srcset="docs/wordmark-light.png">
    <img src="docs/wordmark.png" height="180" alt="KillerShell: Free Open-Source Windows Shell for Power Users and Admins">
  </picture></a>
</p>

Free and open-source Windows shell for power users and admins. Use KillerShell as a file manager with terminals, a text editor, search, and administration tools in one window, or turn on its taskbar and desktop too.

KillerShell is one portable EXE with no agent, account, telemetry, or separate runtime installer. Run it from anywhere, install it for your account, or install it machine-wide for every user.

Full how-tos live on the [help page](https://killershell.net/help.html); architecture, formats, security decisions, and implementation details are on the [technical page](https://killershell.net/technical.html).

## Features

- Browse folders in list, icon, or details view with tabs, bookmarks, a folder tree, and live filesystem updates
- Drag a tab to a pane's edge to tile the window into halves, quarters, or three over one, with the layout restored at the next start
- Turn on a KillerShell taskbar or floating dock and a KillerShell desktop, with a menu of every app on the PC, live window previews, the system tray, and Alt+Tab as a carousel or a grid
- Search, pin, and paste what you copied from a clipboard history that is encrypted for your account, skips what programs mark as private, and runs only while the KillerShell taskbar is on
- Keep your PCs and servers in one list and open Remote Desktop in its own window or SSH in a tab; passwords are never asked for or saved
- Open the Recycle Bin, network computers, phones, and cameras in a tab, and read PDF, Word, Excel, and text files without opening them
- Search names with wildcards or stream file contents with 2 to 16 workers, with multiple ANY/ALL terms, filters, chained searches, and HTML, CSV, or plain-text export
- Use saved terminal profiles for PowerShell, CMD, WSL, or custom commands, choose a default shell, and track its working folder live; edit the themed PowerShell or Bash prompt, or your PowerShell profile
- Browse installed WSL distributions, pin Linux folders, and open a terminal in the selected Linux directory
- Edit text with syntax highlighting, find, go to line, undo/redo, encoding and line-ending preservation, indentation controls, and a dedicated font setting
- Copy, move, recycle, permanently delete, and drag files to or from Explorer, with pause, undo and redo, renaming of several files at once, and Replace, Skip, or Keep both when a name is taken
- Browse and extract ZIP, TAR, TAR.GZ, TGZ, and GZ archives; edit ZIP contents without changing the original when a rewrite is canceled
- Inspect and manage processes and services, including live CPU and memory sorting, filtering, ownership, restart, and elevation where needed
- Monitor CPU, RAM, disks, networks, and GPUs with live graphs and per-core CPU history
- Use the built-in Event Viewer, Registry Editor, and Storage Analyzer without leaving the tab strip
- Change Windows' settings, Windows Update included, and KillerShell's own in one Settings window with a search
- Keyboard-first operation using familiar Explorer keys plus Ctrl+K tool search, F7 edit, F8 shell, F9 processes, F11 compact mode, Shift+F4 storage, Shift+F11 performance, and F1 for the complete shortcut overlay
- Read-only JSON CLI queries for files, processes, services, event logs, registry keys, drives, and folder sizes; run `KillerShell --cli --help` for commands
- Fourteen themes, including a full 98SE recreation; eight accents on Dark, Light, Black, 98SE, and Trash Polka give 49 looks
- Localized in 28 languages, including Hindi, Indonesian, and Arabic, Hebrew, Persian and Urdu right to left, with live switching and English fallback for incomplete translations
- Runs portable or self-installs per-user without UAC or machine-wide with UAC; `/silent` supports WinGet and managed deployment
- GPLv3, no account, no telemetry. The only connection KillerShell makes on its own is an update check, which can be turned off

## Command line

The CLI is read-only. Data commands print JSON; `--help` and `--version` print plain text. Run it as `KillerShell --cli <verb>`, or `killershell <verb>` from an installed copy.

| Verb | What it does |
| --- | --- |
| `search <folder> --name <pattern> [--content <text>] [--limit 1..500] [--csv <new file>] [--html <new file>]` | Find files by name or content |
| `list <folder> [--limit 1..500]` | List a folder |
| `info <path>` | Size, dates and attributes |
| `read <file> [--max-chars 1..65536]` | Read a text file |
| `processes [--limit 1..500] [--detail] [--filter <text>]` | Running processes; `--detail` adds parent, path, command line and start time |
| `services [--limit 1..500] [--detail] [--filter <text>]` | Services; `--detail` adds start mode, path, account and description |
| `events <Application\|System\|Security> [--limit 1..100] [--filter <text>] [--level Critical\|Error\|Warning\|Information\|Verbose]` | Newest events first |
| `registry <hive\key> [--limit 1..100]` | Subkeys and values |
| `drives` | Drives and free space |
| `hash <file>` | SHA-256 |
| `storage <folder> [--limit 1..500] [--max-seconds 1..3600] [--html <new file>]` | The largest folders and files under a folder; `--max-seconds` stops a long scan and the report says `"truncated":true` |

`--version`, `-v` and `/version` print the version. Files named by `--csv` and `--html` must not exist yet; an existing file is refused with exit code 2 and nothing is written.

Exit codes: `0` succeeded (`--help` included), `1` the command failed, `2` bad or missing arguments.

The app itself also takes these switches: `--new-window` (a window of its own), `--cwd <folder>`, `--shell <kind>`, `--terminal-profile <token>`, `--edit <file>`, and `--processes`, `--eventviewer`, `--performance`, `--storage`, `--registry` to open that tool in a tab.

## Screenshots

<table>
<tr>
<td width="50%"><img src="shell-landing/screenshots/01.png" alt="KillerShell filling the desktop above its own taskbar: three panes holding search results, a folder and a PowerShell terminal"><br><sub>Run it as your desktop, with its own taskbar, and tile panes any way you like.</sub></td>
<td width="50%"><img src="shell-landing/screenshots/03.png" alt="The Settings window open on Appearance, with the desktop background and the colors, over search results"><br><sub>Change your display, sound, network and other Windows settings without leaving KillerShell.</sub></td>
</tr>
</table>

## Requirements

- Windows 10 or 11 (x64)
- .NET Framework 4.8, included with every supported Windows release

## Download

WinGet:

```powershell
winget install killershell
```

Chocolatey:

```powershell
choco install killershell
```

- Prebuilt binary: <https://github.com/SteveTheKiller/KillerShell/releases/latest/download/KillerShell.exe>
- Source (GPL3 corresponding source for each release): <https://github.com/SteveTheKiller/KillerShell/releases/latest>

## Build from source

Open `KillerShell.sln` in Visual Studio 2022 and build, or run:

```powershell
dotnet publish KillerShell.csproj -c Release
```

The app targets .NET Framework 4.8. AvalonEdit is vendored under `third_party/AvalonEdit` and compiled directly into KillerShell, so the published app remains one portable executable. `release.ps1` also produces the versioned GPL3 source archive shipped with each release.

## Translations

UI strings live in `Strings/`, one XAML `ResourceDictionary` per locale. To add or improve a language, see [TRANSLATING.md](TRANSLATING.md). Missing keys fall back to English, so a partial translation is welcome.

## Changelog

See [CHANGELOG.md](CHANGELOG.md).

## License

GPLv3. See [LICENSE](LICENSE). If you fork, modify, or redistribute KillerShell, your version must also be released under GPLv3 with source available.

Bundled components retain their own licenses:

- AvalonEdit - MIT ([license](third_party/AvalonEdit/LICENSE))
- `Fonts/KillerGlyphs.ttf`, a Terminess Nerd Font subset - SIL OFL 1.1 ([notice](Fonts/KillerGlyphs-NOTICE.txt), [license](Fonts/KillerGlyphs-OFL.txt))
- 98SE icons from [Chicago95](https://github.com/grassmunk/Chicago95) - GPL-3.0+/MIT ([attribution](Resources/icons/98/ATTRIBUTION.md))
