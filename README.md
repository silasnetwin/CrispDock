<p align="center">
  <img src="assets/icon/logo.png" width="128" height="128" alt="CrispDock logo">
</p>

<h1 align="center">CrispDock</h1>

<p align="center">
  <strong>A lightweight, ultra-fast floating drag-and-drop shelf for Windows 11.</strong>
</p>

<p align="center">
  <a href="https://dotnet.microsoft.com/"><img src="https://img.shields.io/badge/.NET-10.0-512BD4?logo=dotnet&logoColor=white" alt=".NET 10"></a>
  <a href="https://www.microsoft.com/windows"><img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4?logo=windows11&logoColor=white" alt="Windows 10/11"></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-2ea44f" alt="MIT License"></a>
  <img src="https://img.shields.io/badge/RAM-~17%20MB%20idle-0B7285" alt="~17 MB RAM idle">
  <img src="https://img.shields.io/badge/App-Tray--first-111827" alt="Tray first">
</p>

<p align="center">
  CrispDock is a native Windows shelf utility built with C# and WinForms.<br>
  It stays in the system tray, appears instantly when you need it, and lets you collect files, images, and links in one floating place before dragging them out together.
</p>

---

## Why CrispDock?

CrispDock is built for the small but constant friction of moving files between folders and apps:

- **Collect first, drop later** - gather files from different locations into one temporary shelf
- **Always ready** - lives quietly in the tray with near-zero idle overhead
- **Fast by design** - native WinForms app with a tiny idle footprint (~17 MB private RAM)
- **Made for real drag-and-drop workflows** - drop into Discord, Outlook, a browser upload, or any folder
- **Stays up to date** - built-in auto-updater checks GitHub releases and installs new versions with one click

## Features

### Shake-to-Open
- **Low-level mouse hook (`WH_MOUSE_LL`)** detects a quick left-right shake **while dragging a file** (left mouse button held during a real drag operation)
- Opens the shelf instantly near the cursor
- Ignores plain mouse shakes/click-drags that are not a file drag
- **Sensitivity slider** in settings (tune how easy it is to trigger)
- Can be disabled entirely if you prefer hotkey-only mode

### Floating Multi-File Shelf
- Compact, modern **Windows 11 dark UI** (borderless, topmost, rounded corners, smooth fade-in)
- **Movable window** - grab the header to place the shelf where you want it
- **Drag in files and folders** (`FileDrop`)
- **Drag in images** (bitmap/browser image drops are saved as temporary PNGs)
- **Drag in text or URLs** (saved as `.url` or `.txt` items)
- Clean item cards with **real Windows file icons/thumbnails**, filename, size/type, and one-click remove
- **Rename or anonymize names** (right-click item: rename, hash/anonymize, reset)
- **Double-click preview** for text files (and quick open for other files/folders)

### Drag Out & One-Click ZIP
- **"Drag all"** handle to drop every collected item at once into another app or folder
- Drag out **single items** directly from the shelf
- **One-click ZIP** packs the current shelf contents into a `.zip` file ready to drag out
- **Clear** button and auto-close-after-drag-out option

### Tray, Hotkey & Settings
- **System tray** app with quick menu (*Open shelf*, *Settings*, *Check for updates*, *Exit*)
- **Global hotkey** (default: `Ctrl + Shift + D`, configurable)
- **Light/Dark mode** (Apple-inspired light theme, switchable in settings)
- **Auto-close after drag-out** (optional)
- **Run at startup** (optional, `HKCU\...\Run`)
- **Auto-update** (optional, checks GitHub releases and installs with one click)
- **Uninstall from tray** (optionally removes local settings/data)
- Settings saved locally in `%AppData%\CrispDock\settings.json`

### CrispSuite Plugins

CrispDock includes a zero-idle, JSON-driven plugin host. It watches
`%AppData%\CrispSuite\active-plugins.json` with a debounced `FileSystemWatcher`
and loads entries where:

- `targetApp` is `"CrispDock"`
- `enabled` is `true`
- `entryType` is `"workflow"` or `"action"`

Active plugins appear as quick-action buttons at the bottom of the shelf once
files have been collected, and as extra entries in an item's right-click menu.
Every shelf file path is passed to the plugin as `{files}`.

Plugin scripts and tools live in:

```text
%AppData%\CrispSuite\plugins\<id>\
```

Supported `scriptOrPayload` actions:

```json
{ "action": "powershell", "scriptFile": "upload.ps1" }
{ "action": "process", "file": "ffmpeg.exe", "args": "-i {file} output.mp4" }
{ "action": "openUrl", "url": "https://example.com/?path={file:uri}" }
{ "action": "copyText", "text": "{files}" }
```

- `powershell` runs the `.ps1` hidden from the plugin folder and appends all
  shelf paths as arguments (or replaces `{files}` inside `args`).
- `process` starts an external CLI tool or executable with `{files}` arguments.
- `openUrl` and `copyText` are standard quick actions.

Example `active-plugins.json` entry:

```json
{
  "id": "crispdock-upload",
  "name": "Upload to Server",
  "targetApp": "CrispDock",
  "entryType": "action",
  "enabled": true,
  "scriptOrPayload": "{\"action\":\"powershell\",\"scriptFile\":\"upload.ps1\"}"
}
```

## Workflow

1. Start dragging files (or press the global hotkey).
2. While dragging a file, shake the mouse left-right - CrispDock appears near your cursor.
3. Drop files, folders, images, or links into the shelf.
4. Drag everything out at once with **Drag all**, or create a **ZIP** first.
5. CrispDock closes and cleans up its temporary files.

## Keyboard & Mouse

| Action | Input |
|---|---|
| Open shelf (hotkey) | `Ctrl + Shift + D` (default, configurable) |
| Open shelf (shake) | While dragging a file, shake the mouse left-right |
| Move shelf window | Drag the header |
| Open shelf (tray) | Tray icon menu -> *Shelf öffnen* / double-click tray icon |
| Add items | Drop files, folders, images, text, or URLs onto the shelf |
| Paste items | `Ctrl + V` |
| Drag out all items | Press and drag the **Alle ziehen** handle |
| Drag out one item | Press and drag an item card |
| Remove one item | Click the `✕` on an item card |
| Pack as ZIP | Click **Als ZIP packen** |
| Clear shelf | Click **Leeren** |
| Close shelf | `Esc` or click the top-right `✕` |

## Install

### Option 1 - Download (recommended)

1. Download the latest `CrispDock.exe` from the [Releases](https://github.com/silasnetwin/CrispDock/releases/latest) page.
2. Place it somewhere permanent (for example `C:\Tools\CrispDock\CrispDock.exe`).
3. Launch it - CrispDock will appear in the system tray.

> Requires the [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0) (Windows x64).

### Option 2 - One-line install (PowerShell)

Installs the latest release to `%LOCALAPPDATA%\Programs\CrispDock` and starts CrispDock:

```powershell
irm https://raw.githubusercontent.com/silasnetwin/CrispDock/main/tools/install.ps1 | iex
```

### Option 3 - Build from source

**Requirements**
- Windows 10/11
- [.NET 10 SDK](https://dotnet.microsoft.com/download)

```powershell
git clone https://github.com/silasnetwin/CrispDock.git
cd CrispDock
dotnet build -c Release
```

Run locally:

```powershell
dotnet run -c Release
```

Publish a framework-dependent single-file executable:

```powershell
dotnet publish -c Release -o .\publish /p:SelfContained=false /p:PublishSingleFile=true
```

The published executable will be at `.\publish\CrispDock.exe`.

## Settings

CrispDock stores settings in:

```text
%AppData%\CrispDock\settings.json
```

Available options include:
- Shake-to-Open on/off
- Shake sensitivity
- Global hotkey (modifier + key)
- Auto-close after drag-out
- Run at startup
- Auto-update check on startup

## Project Structure

```text
CrispDock/
├─ assets/icon/            # App icon source (SVG/PNG/ICO)
├─ Core/                   # Mouse hook, hotkey, icons, temp files, shelf item model
├─ Forms/                  # Shelf UI and settings window
├─ Settings/               # Settings model and JSON persistence
├─ tools/                  # Icon generation helper
├─ DynamicPluginService.cs # JSON-driven CrispSuite plugin host
├─ PluginRuntime.cs        # Built-in shelf actions (convert, compress, hash)
├─ CrispDockContext.cs     # Tray app context / wiring
└─ Program.cs              # App entry point
```

## Notes

- CrispDock creates temporary files only for dropped images/text/URL items and ZIP packing; it cleans them up when items are removed or the shelf closes.
- The shake gesture is intentionally gated to **left-button-held** drag movement to avoid accidental triggers during normal mouse use.

## License

[MIT](LICENSE)
