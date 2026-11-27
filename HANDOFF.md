# FreeIsland — Agent Handoff & Architecture Guide

**FreeIsland** is a lightweight, minimal `#202020` Dynamic Island / Notch utility for Windows 10/11 built with **C# (.NET 8)** and **WPF** (plus `System.Windows.Forms.NotifyIcon` for the system tray), with **zero external NuGet packages**.

Current version: **v1.1.0**

---

## 1. Build, Run & Test

- **Target Framework:** `net8.0-windows10.0.19041.0`
- **Build:**
  ```powershell
  dotnet build
  ```
- **Run:**
  ```powershell
  dotnet run
  ```
- **Run Tests (20 tests, 0 NuGet dependencies):**
  ```powershell
  dotnet run --project FreeIsland.Tests
  ```
- **Rebuild while already running** — `FreeIsland.exe` locks on disk while running, so stop it first:
  ```powershell
  Stop-Process -Name FreeIsland -ErrorAction SilentlyContinue
  Start-Sleep -Milliseconds 500
  dotnet build FreeIsland.csproj --no-restore
  if ($LASTEXITCODE -eq 0) { dotnet run --project FreeIsland.Tests/FreeIsland.Tests.csproj --no-restore }
  Start-Process -FilePath "bin\Debug\net8.0-windows10.0.19041.0\FreeIsland.exe" -WorkingDirectory (Get-Location)
  ```

> **Important `.csproj` detail:** Both `<UseWPF>true</UseWPF>` and `<UseWindowsForms>true</UseWindowsForms>` are enabled (WinForms is only used for the tray icon, `Screen.AllScreens`, and `SystemInformation.PowerStatus`). `FreeIsland.csproj` explicitly removes `System.Windows.Forms` and `System.Drawing` from global `ImplicitUsings` to prevent `CS0104` ambiguities with WPF types, and excludes `FreeIsland.Tests/**` from default item globbing.

---

## 2. Project Structure

| File | Responsibility |
| :--- | :--- |
| `FreeIsland.csproj` | `.NET 8` Windows 10+ SDK project; removes WinForms/Drawing implicit usings; excludes `FreeIsland.Tests/**`. |
| `App.xaml / App.xaml.cs` | `ShutdownMode="OnExplicitShutdown"`, global dark styles (`MinimalIconButton`, `PrimaryActionButton`, `SubtlePillButton`, `MinimalTabButton`, `MinimalSlider`, `DarkContextMenuStyle`, `DarkMenuItemStyle`, `DarkMenuSeparatorStyle`, dark `ToolTip` override, 4px dark `ScrollBar`), and tray lifecycle. |
| `MainWindow.xaml / MainWindow.xaml.cs` | Transparent window hosting `IslandBorder` (Width/Height animated at 120 fps), 7 tabs (Media, Shelf, Clips, Notes, Apps, System, Speed/Settings), multi-monitor positioning, `ShelfFileItem` record with `TooltipText` computed property, and dynamic color theming. |
| `MainWindow.Media.cs` | Live SMTC media controller, sine-wave progress rendering, click-to-seek, 3-bar equalizer, and rounded album art (`RectangleGeometry` clip). |
| `MainWindow.Shelf.cs` | File Drop Shelf: drag-in/drag-out, persistence, shell icon extraction, image thumbnails, `RemoveMissingShelfItems_Click`, dark rich tooltips. |
| `MainWindow.Clips.cs` | Persistent & pinned clipboard history (`ClipStorageService`), live `CollectionViewSource` search/filter, one-click copy, context menu (Copy, Pin/Unpin, Remove, Clear All incl. pinned), 15-item cap. |
| `MainWindow.Notes.cs` | Markdown editor/preview, `Edit`/`Preview` toggle, formatting toolbar (H/B/I/code/bullet/checklist), `Ctrl+B`/`Ctrl+I`/`Ctrl+K` shortcuts, smart Enter, interactive checklist toggling, Copy button, char/line stats, auto-save. |
| `MainWindow.Apps.cs` | Pinned app launcher (shell icons via `SHGetFileInfo`/`ExtractIconEx`), drag `.exe`/`.lnk` onto the island or use `+ Pin`, persist to `apps.json`. |
| `MainWindow.Osd.cs` | System controls, focus timer presets (5m/15m/25m/45m), live compact OSD with vector icons + progress bar, fullscreen mini-notch transitions. |
| `MainWindow.Speed.cs` | Speed test UI, delegates to `SpeedTestService`, uses `SpeedTestService.FormatPingMs` / `FormatSpeedMbps` helpers. |
| `ColorPickerWindow.cs` | Full-virtual-screen eyedropper overlay (`GetDC` / `GetPixel` + `GetCursorPos`) with a live floating `#RRGGBB` preview pill. |
| `Services/MarkdownService.cs` | Zero-dependency markdown block+inline parser. Blocks: headings (H1–H3), fenced code blocks (with language tag), blockquotes, horizontal rules, checklists (`- [ ]` / `- [x]`), bullet lists, numbered lists, paragraphs. Inlines: bold, italic, strikethrough, inline code, links (auto-detected URLs too). Also provides `ToggleChecklistLine(markdown, lineIndex)` and `TryHandleSmartEnter(text, caretIndex)` for smart list continuation. All compiled via `[GeneratedRegex]`. |
| `Services/MarkdownRenderer.cs` | Converts `MarkdownService` block/inline trees into a WPF `FlowDocument` for `FlowDocumentScrollViewer`. Styled: headings (3 sizes, SemiBold, white), code blocks (`#131313` bg, monospace, `#D8D8D8`), inline code (yellow `#F0C674`, monospace, `#2A2A2A` bg), blockquotes (left `#4E4E4E` border, italic), bullet/numbered/checklist items, clickable `Hyperlink`s, interactive `CheckBox` controls. All brushes are frozen. |
| `Services/MediaService.cs` | WinRT `GlobalSystemMediaTransportControlsSessionManager` wrapper: metadata, album art, dominant color extraction, timeline position/duration, `SeekAsync`. |
| `Services/AudioService.cs` | Win32 Core Audio COM interop (`MMDeviceEnumerator`, `IAudioEndpointVolume`, `IAudioEndpointVolumeCallback`) for bidirectional master volume and mute. |
| `Services/BrightnessService.cs` | WMI (`root\wmi`) for internal displays; `dxva2.dll` DDC/CI for external monitors; 450 ms polling for external changes. Use `Type.InvokeMember` not C# `dynamic` (see constraints below). |
| `Services/ClipboardService.cs` | Win32 `AddClipboardFormatListener` (`WM_CLIPBOARDUPDATE = 0x031D`) hook via `HwndSource` — no polling. |
| `Services/ClipStorageService.cs` | Persists clipboard history + pinned state to `%LocalAppData%\FreeIsland\clips.json`. |
| `Services/NotesService.cs` | Persists Quick Notes markdown to `%LocalAppData%\FreeIsland\notes.txt`. |
| `Services/ShelfStorageService.cs` | Persists shelf items (`ShelfStoredItem`) to `%LocalAppData%\FreeIsland\shelf.json`; saves clipboard images to `%LocalAppData%\FreeIsland\ShelfDrops\`; `CleanupManagedFile`; `FormatBytes`. |
| `Services/AppShortcutService.cs` | Persists pinned apps to `%LocalAppData%\FreeIsland\apps.json`. |
| `Services/SettingsService.cs` | Loads/saves `AppSettings` to `%LocalAppData%\FreeIsland\settings.json`. |
| `Services/SpeedTestService.cs` | Cloudflare speed test (`speed.cloudflare.com`): ping (4-sample median), download (2 parallel streams, 5.5 s time-box), upload (2 parallel streams, 5 s time-box). Static helpers: `BytesToMbps`, `FormatPingMs`, `FormatSpeedMbps`. |
| `Services/FullscreenService.cs` | Polls `GetForegroundWindow` + `GetWindowRect` vs `MonitorFromWindow` / `GetMonitorInfo` every 450 ms. |
| `Services/LockKeyService.cs` | Polls `GetKeyState` for `VK_CAPITAL` and `VK_NUMLOCK` every 150 ms. |
| `Services/HotkeyService.cs` | Registers global `Alt+I` via `RegisterHotKey` / `WM_HOTKEY` via `HwndSource`. |
| `Services/StartupService.cs` | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\FreeIsland` toggle. |
| `Services/WindowHelper.cs` | Sets `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`, toggles `WS_EX_NOACTIVATE` via `SetNoActivate` for text-box editing (Notes, Clips search), enforces `HWND_TOPMOST`. |
| `Services/TrayService.cs` | System tray `NotifyIcon` (Show/Hide, Center at Top, Exit). |
| `FreeIsland.Tests/Program.cs` | 20-test zero-NuGet console suite covering `SettingsService`, `ClipStorageService`, `NotesService`, `AppShortcutService`, `ShelfStorageService` (round-trip, corrupt JSON, `FormatBytes`), `FullscreenService`, `LockKeyService`, `SpeedTestService` (`BytesToMbps`, `FormatPingMs`, `FormatSpeedMbps`), `MainWindow.CountNoteStats`, and `MarkdownService` (block parsing, inline parsing, checklist toggle, smart Enter exit/continue). |

---

## 3. Implemented Features

### Media tab
- Detects active SMTC session (Spotify, Chrome/Edge/VLC/Foobar2000 …), shows **rounded album art** (`RectangleGeometry` clip `RadiusX="11"`, `HighQuality` scaling on both compact and expanded views), animated 3-bar equalizer, sine-wave seekable progress bar.
- **Compact pill gestures:** scroll wheel → ±4% volume; middle-click → play/pause without expanding.
- **DynamicColor** extracts album dominant accent → applies to progress bar, play button, equalizer bars, cava visualizer, and mini-notch dot.

### Shelf tab
- Drag files/folders onto the island to stage them; drop out to any app.
- Items persisted to `shelf.json` and restored on launch.
- Image thumbnails (decoded at 64 px); shell icons for all other types.
- **Paste** from clipboard (`Ctrl+V`) stages copied files or screenshots (saved as `ShelfDrops/*.png`).
- **Drag All** drags every staged file simultaneously.
- **Remove Missing** cleans up items no longer on disk (context menu).
- **Rich dark tooltip** on each row: filename (white, medium) / size·type (muted) / full path (dim), dark `#1C1C1C` background, `8 px` corner radius.
- Status bar: item count + total size.

### Clips tab
- Last 15 unique copied text snippets, persisted with pinned state.
- **Live search bar** (`CollectionViewSource` filter, `ClipsSearchBox`) with a clear button and "No matching clips" empty state.
- Right-click **context menu**: Copy, Pin/Unpin, Remove, Clear All (incl. pinned).
- Full-text hover **tooltips**.
- Thin dark `Auto` scrollbar.

### Notes tab
- **Markdown parser** (`MarkdownService`): H1–H3, fenced code blocks, blockquotes, horizontal rules, checklists, bullet/numbered lists, inline bold/italic/strikethrough/code/links.
- **Markdown renderer** (`MarkdownRenderer`): `FlowDocument` with styled elements, frozen brushes, `Hyperlink` click-to-open.
- **Edit / Preview** mode toggle (top-right segmented control).
- **Toolbar**: H · B · I · `</>` · • · ☑ buttons; `Ctrl+B`, `Ctrl+I`, `Ctrl+K` keyboard shortcuts.
- **Smart Enter**: auto-continues list/checklist items; Enter on empty item exits list cleanly.
- **Interactive checklists**: clicking a checkbox in Preview toggles state and saves.
- Copy button (flashes "Copied" for 1.2 s) + live char/line stat footer.
- Auto-saved on every keystroke; `NotesTextBox` font is Consolas for monospace editing.

### Apps tab
- Pinned app launcher; shell icons via `SHGetFileInfo` / `ExtractIconEx`.
- Drag `.exe` / `.lnk` onto the island; click `+ Pin` for a file picker.
- Persisted to `apps.json`.

### System tab
- Master Volume (`IAudioEndpointVolume`) + Mute; Screen Brightness (WMI + DDC/CI); Battery/Power status; Quick Snip; Focus Timer (5m/15m/25m/45m) with OSD flash; Caps Lock / Num Lock badges.

### Speed tab
- Cloudflare edge speed test: ping (4-sample median), download + upload (2 parallel streams, time-boxed).
- Live Mbps readout + progress bar; stop mid-test.
- Formatting: `FormatPingMs` (1 dp if < 10 ms, 0 dp otherwise), `FormatSpeedMbps` (1 dp if < 100 Mbps, 0 dp otherwise).

### Settings (⚙)
- Compact pill width, opacity, position (Floating/Flush), open on (Hover/Click), collapse delay, DynamicColor, scroll volume, OSD popups, fullscreen auto-hide, multi-monitor picker, compact badges (time/volume/brightness/battery), 12h/24h clock, launch at startup, accent hex, screen color picker eyedropper.

### Global UX
- **Dark tooltips everywhere**: global `ToolTip` style in `App.xaml` — `#1C1C1C` bg, `#363636` border, `8 px` radius, Placement=Mouse.
- **Thin 4px dark scrollbars** globally via `App.xaml` `ScrollBar` style — appear only when content overflows (`VerticalScrollBarVisibility="Auto"`), replace the default Windows scrollbar on all lists.
- **Dark context menus** (`DarkContextMenuStyle` / `DarkMenuItemStyle` / `DarkMenuSeparatorStyle`) defined globally in `App.xaml` and used on Shelf, Clips, and anywhere else menus appear.

---

## 4. Data stored locally

All data lives under `%LocalAppData%\FreeIsland\`:

| File / Folder | Contents |
| :------------ | :------- |
| `settings.json` | `AppSettings` (all settings) |
| `clips.json` | Clipboard history + pinned state |
| `notes.txt` | Quick Notes markdown |
| `apps.json` | Pinned app shortcuts |
| `shelf.json` | Persisted shelf item paths |
| `ShelfDrops\` | Temp screenshots / clipboard images staged on the shelf |

---

## 5. Test Suite

```
FreeIsland.Tests/Program.cs — 20 tests, 0 NuGet dependencies
```

| # | Test |
|---|------|
| 1–3 | `SettingsService` defaults, round-trip, corrupt JSON fallback |
| 4 | `ClipStorageService` round-trip (pinned + unpinned) |
| 5–6 | `NotesService` missing file + round-trip |
| 7 | `AppShortcutService` round-trip |
| 8–10 | `ShelfStorageService` round-trip, corrupt JSON fallback, `FormatBytes` |
| 11 | `FullscreenService` initial state |
| 12 | `LockKeyService` construct/dispose |
| 13–14 | `SpeedTestService.BytesToMbps`, `FormatPingMs`/`FormatSpeedMbps` |
| 15 | `MainWindow.CountNoteStats` (chars, lines) |
| 16 | `MarkdownService.ParseBlocks` (all 6 block types) |
| 17 | `MarkdownService.ParseInlines` (bold, italic, code, link) |
| 18 | `MarkdownService.ToggleChecklistLine` |
| 19 | `MarkdownService.TryHandleSmartEnter` — continue checklist |
| 20 | `MarkdownService.TryHandleSmartEnter` — exit empty list item |

---

## 6. Design & Technical Constraints (Read Before Editing)

- **Visual Style:** Keep the minimal `#202020` charcoal palette, crisp vector `Path` icons (no emojis), `Segoe UI Variable Text` for UI text, `Consolas` for code/editor areas, and `Typography.NumeralAlignment="Tabular"` for numbers.
- **No `DropShadowEffect`:** Do not add WPF `DropShadowEffect` to `IslandBorder` — on `AllowsTransparency="True"` windows it creates a muddy/clipped halo.
- **No `SetWindowRgn` / Acrylic on `AllowsTransparency="True"`:** Breaks WPF layered-window rendering.
- **Window Sizing:** `MainWindow` stays fixed at `468 × 320` with `Background="Transparent"` while `IslandBorder` animates `Width` and `Height` at 120 fps.
- **Rounded image clips:** Use `Border.Clip` with `RectangleGeometry` (`RadiusX`, `RadiusY`) — not `ClipToBounds="True"` which only clips to the rectangular bounding box. See `CompactArtBorder`, `ExpandedAlbumArt`, and shelf item thumbnails.
- **WMI COM Interop:** Do not use C# `dynamic` with `WbemScripting.SWbemLocator` in .NET 8 — use `Type.InvokeMember` as in `BrightnessService.cs`.
- **Focus Behavior:** `WS_EX_NOACTIVATE` is set by default; only text-box editing (`NotesTextBox`, `ClipsSearchBox`) temporarily clears it via `WindowHelper.SetNoActivate(this, false)` and restores it on `LostFocus`.
- **Button click vs drag on shelf rows:** `ShelfItem_PreviewMouseMove` (tunneling) uses `IsInsideButton` to walk the visual tree and bail early if the mouse is over a child `Button`, preventing accidental drag-start when clicking Copy or Remove.
- **PowerShell shell:** The dev shell is PowerShell 5.1. `&&` does not work — chain dependent steps with `; if ($?) { ... }` or `; if ($LASTEXITCODE -eq 0) { ... }`. `rg` (ripgrep) is not installed; use `Select-String`.
- **`dotnet build` file-lock:** `FreeIsland.exe` locks its own binary while running. Always `Stop-Process -Name FreeIsland -ErrorAction SilentlyContinue` before rebuilding.
- **No external NuGet packages** — the entire app and test suite are self-contained. Markdown parsing and rendering are hand-rolled using `[GeneratedRegex]` compiled patterns and WPF `FlowDocument` APIs.
- **`CollectionViewSource` binding:** `ClipsItemsControl` uses `ClipsItemsControl.ItemsSource` bound to `_clipsView` (a `CollectionViewSource.GetDefaultView` over `_clipHistory`). The `_clipsView.Filter` delegate is set in `LoadSavedClips`; call `_clipsView.Refresh()` after updating the filter predicate.
- **`MarkdownRenderer` brushes:** All `SolidColorBrush` objects are created and immediately `.Freeze()`d (via the private `BrushFrom` helper) so they can safely be shared across UI thread renders without allocation overhead.
