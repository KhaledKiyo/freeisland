# FreeIsland

A minimal Dynamic Island-style utility for Windows — lives in a pill on your top bar and gives you media, files, clipboard, notes, apps, and system controls without cluttering your desktop.

![FreeIsland](https://img.shields.io/badge/FreeIsland-v1.1.0-202020?style=flat-square)
![Platform](https://img.shields.io/badge/platform-Windows%2010%2F11-0078D4?style=flat-square)
![Framework](https://img.shields.io/badge/.NET-8-512BD4?style=flat-square)
![Tests](https://img.shields.io/badge/tests-20%20passed-2ea043?style=flat-square)

---

## Download

Grab the latest standalone build from the [Releases](../../releases) page — no installer needed.

1. Download `FreeIsland-v1.1.0-windows-x64.zip`
2. Extract anywhere
3. Run `FreeIsland.exe`

> Requires Windows 10 19041 (20H1) or newer · x64 only

---

## What it does

FreeIsland sits at the top-center of your screen as a compact `#202020` pill. Hover or press `Alt+I` to expand it into a full control panel with seven tabs.

### Media
- **Live playback controls** for any SMTC-compatible app (Spotify, Chrome, Edge, VLC, Foobar2000 …)
- Rounded **album art** with high-quality scaling
- Animated **3-bar equalizer** while music plays
- Seekable **sine-wave progress bar** — click anywhere to jump
- **Scroll wheel over the compact pill** → adjusts master volume ±4%
- **Middle-click** the compact pill → play / pause without expanding
- **Dynamic color** mode extracts the album's dominant accent and applies it to the progress bar, play button, and mini-notch dot

### Shelf
- **Drop files or folders** onto the island to stage them
- **Persist across restarts** — shelf items are saved to `shelf.json`
- **Thumbnails** for images; shell icons for executables and documents; directory icons for folders
- **Drag all** staged items into any app in one gesture
- **Paste** from clipboard — stages copied files or screenshots directly
- **Double-click** to open · **right-click** for Open, Show in Explorer, Copy File, Copy Path, Remove Missing, Remove
- **Rich dark tooltip** on hover shows filename, size/type, and full path
- Drag-over **blue highlight overlay** with descriptive hint text
- Status bar shows item count and total file size

### Clips
- Tracks the **last 15 unique text snippets** copied anywhere on the system
- **Live search / filter** bar — type to narrow clips instantly
- **Pin** clips to keep them at the top and prevent eviction
- **Click** any clip to copy it back · right-click for Copy, Pin/Unpin, Remove, Clear All (incl. pinned)
- Persisted to `clips.json` and restored on launch

### Notes
- **Markdown editor + preview** — switch between Edit and Preview with one click
- **Formatting toolbar**: H (heading), **B** (bold), *I* (italic), `</>` (inline code), • (bullet list), ☑ (checklist)
- **Keyboard shortcuts**: `Ctrl+B` bold · `Ctrl+I` italic · `Ctrl+K` inline code
- **Smart Enter** — automatically continues list / checklist items; pressing Enter on an empty item exits the list
- **Interactive checklists** — click a checkbox in Preview to toggle it; state is saved immediately
- Renders headings, bold/italic/strikethrough, inline code, fenced code blocks, blockquotes, bullet lists, numbered lists, checklists, and clickable hyperlinks
- **Copy** button copies the raw markdown · live **char / line count** in the footer
- Auto-saved to `notes.txt` on every keystroke

### Apps
- **Pinned app launcher** — drag `.exe` / `.lnk` shortcuts onto the island or use the `+ Pin` button
- Shows each app's extracted shell icon
- Reorder or remove pinned apps; persisted to `apps.json`

### System
- **Master Volume** slider + mute toggle
- **Screen Brightness** (WMI for internal displays; DDC/CI for external monitors)
- **Battery / Power** status indicator
- **Quick Snip** shortcut (opens Windows snipping tool)
- **Focus Timer** with 5 m / 15 m / 25 m / 45 m presets; completion OSD flash
- **Caps Lock** and **Num Lock** state badges

### Speed
- **Network speed test** via Cloudflare edge — ping, download, and upload
- Live Mbps readout while the test runs with a progress bar
- Stop mid-test at any time

### Settings (⚙)
- **Compact pill width** — slider from narrow to wide
- **Opacity** control
- **Position** — Floating (centered, slightly inset) or Flush (top edge)
- **Open on** — Hover or Click
- **Collapse delay** — Fast / Normal / Slow
- **Dynamic color** — accent extracted from album art
- **Scroll Volume** toggle
- **OSD Popups** (volume / brightness / lock-key / battery overlay) toggle
- **Fullscreen** — Auto-Hide (mini-notch) or Stay
- **Multi-monitor** picker — cycle through connected displays
- **Compact badges** — show time, volume, brightness, or battery level on the pill
- **12h / 24h** clock format
- **Launch at startup** registry toggle
- **Accent color** picker
- **Screen Color Picker** — eyedropper samples any pixel and copies its `#RRGGBB` hex

---

## Keyboard & mouse controls

| Action | Shortcut |
|--------|----------|
| Toggle expand / collapse | `Alt+I` |
| Adjust volume | Scroll over compact pill |
| Play / Pause | Middle-click compact pill |
| Copy clip | Click clip row |
| Bold in Notes | `Ctrl+B` |
| Italic in Notes | `Ctrl+I` |
| Inline code in Notes | `Ctrl+K` |
| Continue list item | `Enter` inside a list / checklist |
| Exit empty list item | `Enter` on a blank list line |
| Paste to Shelf | `Ctrl+V` while Shelf is active |
| Open shelf item | Double-click |

---

## Data stored locally

All data is saved under `%LocalAppData%\FreeIsland\`:

| File | Contents |
|------|----------|
| `settings.json` | All app settings |
| `clips.json` | Clipboard history + pinned state |
| `notes.txt` | Quick notes markdown |
| `apps.json` | Pinned app launcher shortcuts |
| `shelf.json` | Persisted shelf items |
| `ShelfDrops\` | Temporary screenshots / clipboard images staged on the shelf |

---

## Build from source

```powershell
# Restore & build
dotnet restore
dotnet build

# Run directly
dotnet run

# Run the test suite (20 tests, zero NuGet dependencies)
dotnet run --project FreeIsland.Tests

# Stop running instance, rebuild, relaunch
Stop-Process -Name FreeIsland -ErrorAction SilentlyContinue
dotnet build
.\bin\Debug\net8.0-windows10.0.19041.0\FreeIsland.exe
```

### Publish a standalone single-file executable

```powershell
dotnet publish FreeIsland.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o release-v1.1.0
```

---

## Requirements

- Windows 10 20H1 (build 19041) or Windows 11
- x64 processor
- .NET 8 runtime (bundled in the standalone release)

---

## Project structure

```
FreeIsland/
├── App.xaml / App.xaml.cs          Global dark styles, tray lifecycle
├── MainWindow.xaml / .xaml.cs      Island window, tab switching, layout
├── MainWindow.Media.cs             SMTC media controller, wave progress
├── MainWindow.Shelf.cs             File shelf drag/drop, persistence
├── MainWindow.Clips.cs             Clipboard history, search, pinning
├── MainWindow.Notes.cs             Markdown editor/preview, formatting
├── MainWindow.Apps.cs              Pinned app launcher, shell icons
├── MainWindow.Osd.cs               System controls, focus timer, OSD
├── MainWindow.Speed.cs             Network speed test UI
├── ColorPickerWindow.cs            Virtual-screen eyedropper
├── SettingsWindow.xaml / .cs       Settings panel
└── Services/
    ├── MarkdownService.cs          Block + inline markdown parser, smart Enter, checklist toggle
    ├── MarkdownRenderer.cs         FlowDocument renderer for WPF RichTextBox
    ├── MediaService.cs             WinRT SMTC wrapper, album art, seek
    ├── AudioService.cs             Core Audio COM (volume, mute)
    ├── BrightnessService.cs        WMI + DDC/CI brightness control
    ├── ClipboardService.cs         WM_CLIPBOARDUPDATE hook
    ├── ClipStorageService.cs       clips.json persistence
    ├── NotesService.cs             notes.txt persistence
    ├── ShelfStorageService.cs      shelf.json persistence, FormatBytes
    ├── AppShortcutService.cs       apps.json persistence
    ├── SettingsService.cs          settings.json persistence
    ├── FullscreenService.cs        Fullscreen detection (GetWindowRect)
    ├── LockKeyService.cs           Caps/Num lock polling (GetKeyState)
    ├── HotkeyService.cs            Global Alt+I (RegisterHotKey)
    ├── StartupService.cs           HKCU Run registry toggle
    ├── TrayService.cs              System tray NotifyIcon
    ├── SpeedTestService.cs         Cloudflare speed test, Mbps helpers
    └── WindowHelper.cs             WS_EX_NOACTIVATE, HWND_TOPMOST
FreeIsland.Tests/
└── Program.cs                      20 unit tests, zero NuGet dependencies
```

---

## License

License information has not been added yet.
