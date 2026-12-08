# FreeIsland

A minimal, always-on-top **Dynamic Island–style utility for Windows 10 and 11**. A small charcoal pill sits at the top of your screen and expands into media controls, a clipboard history, a file shelf, quick notes, app shortcuts, system controls, and a speed test.

![Version](https://img.shields.io/badge/version-v1.2.1-202020)
![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0078D4)
![.NET](https://img.shields.io/badge/.NET-8-512BD4)
![License](https://img.shields.io/badge/license-MIT-green)

- **Lightweight:** C# / WPF, no third-party NuGet packages.
- **Local-first:** your data stays on your PC (see [Data and privacy](#data-and-privacy)).
- **No installer:** one self-contained `.exe`.

---

## Install

1. Download `FreeIsland-v1.2.1-windows-x64.zip` from the [Releases](../../releases) page.
2. Extract it anywhere.
3. Run `FreeIsland.exe`.

**Requirements:** Windows 10 version 2004 (build 19041) or newer, or Windows 11, on an x64 PC. The published build bundles the .NET runtime, so you don't need to install anything else.

To start FreeIsland with Windows, open **Settings → Startup** and turn it on.

---

## What's inside

Hover the pill (or press the configured global shortcut, `Alt+I` by default) to expand it. The tab bar switches between:

| Tab | What it does |
| :-- | :-- |
| **Media** | Controls whatever Windows reports as playing (Spotify, browsers, VLC, …): album art, play/pause/skip, a shared animated waveform progress bar you can click or drag to seek, and an optional album-colour theme. The compact pill keeps its 12-bar audio visualizer at every width, scaling it to fit. |
| **Shelf** | A temporary file shelf. Drag files onto the pill or use its Paste button, then drag them back out anywhere. Items are saved between sessions and show thumbnails and file details. Open, reveal in Explorer, copy, or copy the path from the item menu. Pasted clipboard images are saved as PNG files. |
| **Clips** | Optional searchable clipboard history for text. Capture is off by default; enable it in Settings to collect new copies. Keeps up to 15 unpinned snippets; pinned clips sit outside that limit and stay at the top. *Clear* keeps pinned clips, while the selected retention period can expire them. Click a clip to copy it again. |
| **Notes** | An auto-saved scratchpad with Markdown editing and preview: headings, bold, italic, inline code, code blocks, quotes, bullet/numbered lists, and clickable checklists. Pressing Enter in a list continues it automatically. |
| **Apps** | Pin `.exe` or `.lnk` shortcuts. Click to launch, drag to reorder, right-click to unpin. You can drag apps straight onto the tab. |
| **System** | Volume and mute, system audio-output switching, screen brightness with availability details, battery and Wi-Fi/Ethernet status, Quick Snip, and a focus timer with 5 / 15 / 25 / 45-minute presets or a custom 1–240-minute duration. |
| **Speed** | A quick internet speed test (ping, download, upload) against Cloudflare's speed-test endpoint, with live progress and a Stop button. |
| **⚙ Settings** | Opens the settings window (see [Settings](#settings)). |

### Extras

- **Live on-screen indicators:** volume, mute, brightness, Caps Lock, Num Lock, AC/battery changes, and timer completion flash a small popup on the pill.
- **Auto-hide mini-notch:** independently choose whether the island shrinks to a tiny notch for fullscreen apps and maximized apps on the same monitor. A dot remains visible while media plays or the timer runs.
- **Multi-monitor:** choose which monitor the island lives on.
- **Screen colour picker:** use the eyedropper icon on the pill to copy a screen colour as `#RRGGBB`.

---

## Controls

| Action | How |
| :-- | :-- |
| Expand / collapse | Configurable global `Alt+I`, `Alt+J`, or `Alt+K` (default `Alt+I`), or hover the pill |
| Change volume | Scroll the mouse wheel over the compact pill |
| Play / pause media | Middle-click the compact pill |
| Open a shelf item | Double-click it |
| Paste into the shelf | Click the Shelf tab’s Paste button |
| Notes formatting | Focus the Notes editor, then press `Ctrl+B` bold, `Ctrl+I` italic, `Ctrl+K` inline code |
| Show / hide, re-centre, quit | Right-click the system-tray icon (double-click toggles visibility) |

Change the global shortcut in **Settings → Behavior**. If the selected shortcut is already claimed by another app, Settings displays a registration warning.

---

## Settings

Open the ⚙ tab to change:

- **Appearance:** pill width, opacity, floating vs. attached to the top edge, dynamic album colour, accent colour.
- **Compact pill info:** show nothing, the time, volume, brightness, or battery on the pill; 12h / 24h clock.
- **Behavior:** open on hover or on click, collapse delay, on-screen popups on/off, scroll-to-change-volume on/off, independent auto-hide toggles for fullscreen and maximized windows, and reduced motion.
- **Privacy:** clipboard text capture is off by default and can be enabled in Settings. Turning it off stops monitoring; saved clips remain until manually cleared or expired by the selected retention period.
- **Keyboard:** choose `Alt+I`, `Alt+J`, or `Alt+K` for the global toggle (default `Alt+I`). `Ctrl+Tab` / `Ctrl+Shift+Tab` changes tabs and `Esc` collapses while the island has keyboard focus.
- **System:** choose the monitor, launch at startup.
- **Reset Defaults** and **Quit FreeIsland** buttons.

---

## Data and privacy

FreeIsland has no account, no telemetry, and no cloud sync.

**Network:** the System tab checks local network-interface status to label Wi-Fi, Ethernet, or offline; it does not collect SSIDs or addresses. The *only* network traffic is the **Speed** tab, and only when you press Run. It talks to `speed.cloudflare.com` to measure ping, download, and upload.

**Stored locally** in `%LocalAppData%\FreeIsland\`:

| File | Contents |
| :-- | :-- |
| `settings.json` | Your settings |
| `settings.json.bak` | Previous settings file, used for recovery if the latest settings become unreadable |
| `clips.json` | Clipboard history, copy timestamps, and pinned state |
| `notes.txt` | Your quick notes |
| `shelf.json` | Shelf item list |
| `ShelfDrops\` | PNGs created when you paste an image into the shelf |
| `apps.json` | Pinned apps |

Heads-up: clipboard history (when enabled) and notes are stored as **plain text**. FreeIsland does not read the clipboard at startup. Capture can be set to expire clips after 1, 7, or 30 days (including pinned clips), or never. If you copy passwords or other secrets, leave capture off or use *Clear All* in the Clips tab. Settings writes keep a `settings.json.bak` recovery copy. If you enable *Startup*, FreeIsland adds a value under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`; turning it off removes it.

To reset everything, quit FreeIsland and delete the `FreeIsland` folder above.

---

## Troubleshooting

- **Brightness slider does nothing:** brightness works through WMI (built-in laptop displays) with a DDC/CI fallback for external monitors. Some monitors don't expose DDC/CI, or have it turned off in their on-screen menu.
- **No media shown:** FreeIsland reads the Windows media session. If your player doesn't register with Windows media controls, it won't appear.
- **Island is on the wrong screen:** pick the monitor in Settings, or use *Center at Top* from the tray menu.
- **Can't rebuild while testing:** `FreeIsland.exe` is locked while running. Quit it first (see below).
- **SmartScreen warning on first run:** only run the executable if you downloaded it from this repository's Releases page.

---

## Build from source

You need the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) on Windows (WPF doesn't build on Linux or macOS).

```powershell
dotnet restore
dotnet build -c Release
dotnet run
```

If the app is already running, stop it before rebuilding:

```powershell
Stop-Process -Name FreeIsland -ErrorAction SilentlyContinue; dotnet build; dotnet run --no-build
```

### Tests

A zero-dependency console test suite covers storage services, settings sanitization, Markdown parsing, clip-history rules, presentation state, media-session selection policy, and service helpers:

```powershell
dotnet run --project FreeIsland.Tests
```

It prints `[PASS]` / `[FAIL]` per check and a summary at the end. GitHub Actions builds the app and runs this suite on Windows for pushes and pull requests.

### Publish a standalone build

```powershell
dotnet publish FreeIsland.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o release-v1.2.1
```

Zip the output as `FreeIsland-v1.2.1-windows-x64.zip` for a release.

---

## Project layout

```text
FreeIsland.csproj        App project (.NET 8, WPF + WinForms for tray only)
App.xaml(.cs)            Global styles and app lifecycle
MainWindow.*             Island shell, window placement, and global coordination
Views/                   Clips and Notes feature controls
FreeIsland.Core/         Platform-independent feature rules and view models
SettingsWindow.*         Settings window
ColorPickerWindow.cs     Screen eyedropper overlay
Services/                Media, audio, brightness, clipboard, storage, hotkey, ...
FreeIsland.Tests/        Console architecture and service checks
HANDOFF.md               Architecture notes and constraints for developers/agents
```

Developing or reviewing the code? Read **[HANDOFF.md](HANDOFF.md)** first. It explains the architecture and lists the design rules that are easy to break by accident.

---

## Contributing

Issues and pull requests are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md).

## Changelog

See [CHANGELOG.md](CHANGELOG.md).

## License

FreeIsland is released under the [MIT License](LICENSE).
