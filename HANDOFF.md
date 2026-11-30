# FreeIsland: Developer & Agent Handoff

> Read this before editing. It is the map of the codebase and the list of rules that are easy to break by accident.
> For what the app does from a user's point of view, see [README.md](README.md).

**Current version:** 1.2.0  **Stack:** C# / .NET 8, WPF (WinForms only for tray + screen info), **zero NuGet packages**  **Target:** `net8.0-windows10.0.19041.0`, Windows x64

FreeIsland is a minimal `#202020` Dynamic Island / notch utility. A fixed-size transparent window hosts one animated border (`IslandBorder`) that morphs between a compact pill, an expanded panel with tabs, a fullscreen mini-notch, and a short OSD popup.

---

## 1. Build, run, test

| Task | Command |
| :-- | :-- |
| Build | `dotnet build` |
| Run | `dotnet run` |
| Tests | `dotnet run --project FreeIsland.Tests` |
| Rebuild while running | `Stop-Process -Name FreeIsland -ErrorAction SilentlyContinue; dotnet build; dotnet run --no-build` (the exe is locked while running) |
| Release build | see [Release checklist](#8-release-checklist) |

- WPF **only builds on Windows**. There is no CI in this repo yet.
- **`.csproj` details that matter:**
  - `UseWPF` and `UseWindowsForms` are both `true`. WinForms is used only for `NotifyIcon`, `Screen.AllScreens`, and `SystemInformation.PowerStatus`.
  - `System.Windows.Forms` and `System.Drawing` are **removed from implicit usings** to avoid `CS0104` ambiguities with WPF types. Where you need them, use full names or `using` aliases (see the alias block at the top of `MainWindow.Apps.cs`).
  - `FreeIsland.Tests/**` is excluded from the app project's default globbing (`DefaultItemExcludes`).
  - The version lives in four properties (`Version`, `AssemblyVersion`, `FileVersion`, `InformationalVersion`).

---

## 2. Architecture at a glance

- **One window, many partial classes.** `MainWindow` is split by feature (`MainWindow.Media.cs`, `.Shelf.cs`, `.Clips.cs`, `.Notes.cs`, `.Apps.cs`, `.Speed.cs`, `.Osd.cs`, plus the core `MainWindow.xaml.cs`). All UI for all tabs lives in one very large `MainWindow.xaml` (~94 KB), so search by `x:Name` rather than scrolling.
- **Tabs** are selected by index through `SelectTab(n)`: `0` Media, `1` Shelf, `2` Clips, `3` Notes, `4` Apps, `5` System (tools), `6` Speed. The ⚙ button is not a tab: it opens the separate `SettingsWindow`. Adding or reordering tabs means updating the `SelectTab` indices, the tab buttons, and the panels together.
- **Services are static, stateless helpers** (storage) or small disposable classes owning a Win32/WinRT hook (clipboard, hotkey, audio, media, brightness, fullscreen, lock keys). They don't know about WPF controls, with a few interop exceptions noted below.
- **Storage services take an optional `baseDir`** so tests can point them at a temp folder. Production calls omit it and use `%LocalAppData%\FreeIsland`.
- **Settings flow:** `AppSettings` (in `Services/SettingsService.cs`) → `SettingsWindow` edits it and calls back `ApplySettings` on `MainWindow` → saved to `settings.json`.

---

## 3. File map

| Path | Responsibility |
| :-- | :-- |
| `FreeIsland.csproj` | Project config (see §1). |
| `App.xaml` / `.cs` | `ShutdownMode="OnExplicitShutdown"`, global dark styles (`MinimalIconButton`, `PrimaryActionButton`, `SubtlePillButton`, `MinimalTabButton`, `MinimalSlider`, `DarkMenuItemStyle`, …), tray lifecycle. |
| `MainWindow.xaml` / `.xaml.cs` | Fixed-bounds transparent window; `IslandBorder` animation; tab selection; multi-monitor positioning; dynamic colour theming; hover/collapse timing; settings-window launch; colour-picker launch; defines `ClipItem`. |
| `MainWindow.Media.cs` | SMTC controller UI, shared animated waveform for played/unplayed progress, click-and-drag seeking, and a width-adaptive 12-bar audio-reactive compact visualizer. |
| `MainWindow.Shelf.cs` | Shelf: drag in/out, thumbnails and file details, reveal/open/copy/copy-path, `Ctrl+V` paste (files or image), remove-missing, clear, persistence. |
| `MainWindow.Clips.cs` | Clipboard history list, search filter (`ICollectionView`), pin/unpin, one-click copy, **15-item cap** (`SortAndTrimClips`), *Clear* (keeps pinned) vs *Clear All*. |
| `MainWindow.Notes.cs` | Notes editor + Markdown preview toggle, `Ctrl+B/I/K`, toolbar buttons (wrap/prefix), smart Enter in lists, stats; temporarily clears `WS_EX_NOACTIVATE` while editing. |
| `MainWindow.Apps.cs` | Pinned apps: `.exe`/`.lnk` pin via dialog or drop, icon extraction (incl. resolving `.lnk` targets through `IShellLinkW` COM interop), click-to-launch, drag-to-reorder, unpin. |
| `MainWindow.Speed.cs` | Speed tab UI: run/stop, progress bar, result text. |
| `MainWindow.Osd.cs` | System tab (volume, brightness, battery, Quick Snip, focus timer), compact OSD popups, fullscreen mini-notch transitions. |
| `SettingsWindow.xaml` / `.cs` | Settings UI; all options are button toggles/cyclers that write straight into `AppSettings`. |
| `ColorPickerWindow.cs` | Full-virtual-screen eyedropper overlay (`GetDC`/`GetPixel` + `GetCursorPos`) with a live `#RRGGBB` pill. |
| `Services/MediaService.cs` | WinRT `GlobalSystemMediaTransportControlsSessionManager` wrapper: metadata, album art, dominant colour (`ExtractDominantColor`), timeline, `SeekAsync`. |
| `Services/AudioService.cs` | Core Audio COM interop (`IAudioEndpointVolume` + callback) for master volume/mute, both directions. |
| `Services/BrightnessService.cs` | WMI brightness (`Type.InvokeMember`, 450 ms external-change polling) with `dxva2.dll` DDC/CI fallback. |
| `Services/ClipboardService.cs` | `AddClipboardFormatListener` / `WM_CLIPBOARDUPDATE` via `HwndSource` (no polling). **Text only.** |
| `Services/FullscreenService.cs` | 450 ms poll: foreground window rect vs. monitor rect. |
| `Services/LockKeyService.cs` | 150 ms poll of Caps/Num Lock state (no global keyboard hook). |
| `Services/HotkeyService.cs` | Global `Alt+I` via `RegisterHotKey`. |
| `Services/StartupService.cs` | `HKCU\...\Run\FreeIsland` toggle. |
| `Services/SettingsService.cs` | `AppSettings` model + JSON load/save. |
| `Services/ClipStorageService.cs` | `clips.json`. |
| `Services/NotesService.cs` | `notes.txt`. |
| `Services/ShelfStorageService.cs` | `shelf.json`, `ShelfDrops\` PNGs, `FormatBytes`. |
| `Services/AppShortcutService.cs` | `apps.json`. |
| `Services/MarkdownService.cs` | Pure-logic Markdown block/inline parser, checklist toggling, smart-Enter logic. |
| `Services/MarkdownRenderer.cs` | Turns parsed blocks into a WPF `FlowDocument` for the Notes preview. |
| `Services/SpeedTestService.cs` | Cloudflare ping/download/upload test with progress reporting and cancellation. |
| `Services/TrayService.cs` | `NotifyIcon` + menu (Show/Hide, Center at Top, Exit). |
| `Services/WindowHelper.cs` | `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`, `SetNoActivate`, `HWND_TOPMOST`. |
| `FreeIsland.Tests/Program.cs` | Console test suite (see §6). |

---

## 4. Persistent data

All under `%LocalAppData%\FreeIsland\`:

| File | Owner | Notes |
| :-- | :-- | :-- |
| `settings.json` | `SettingsService` | Falls back to defaults if missing or corrupt. |
| `clips.json` | `ClipStorageService` | Plain text; max 15 entries; pinned entries survive *Clear*. |
| `notes.txt` | `NotesService` | Saved on every text change. |
| `shelf.json` | `ShelfStorageService` | List of `ShelfStoredItem(FullPath, IsManagedTemp)`. |
| `ShelfDrops\` | `ShelfStorageService` | `clip_yyyyMMdd_HHmmss_fff.png` from pasted clipboard images. `IsManagedTemp` items are deleted via `CleanupManagedFile` when removed. |
| `apps.json` | `AppShortcutService` | List of `PinnedAppItem(Name, ExecutablePath)`. |

`AppSettings` fields: `FloatingTop`, `CompactWidth` (216), `Opacity`, `ExpandOnHover`, `DynamicColor`, `AutoHideFullscreen`, `MonitorDeviceName`, `AccentHex`, `BadgeTime`, `BadgeVolume`, `BadgeBrightness`, `BadgeBattery`, `ScrollVolume`, `ShowOsdPopups`, `CollapseDelayMs` (320), `Use24HourClock`. When adding a setting: add the property with a sensible default, wire it in `SettingsWindow` (the UI **and** `ResetSettingsBtn_Click`), apply it in `MainWindow.ApplySettings`, and add a test if it's more than a toggle.

Every storage service swallows I/O and JSON errors (returns defaults / ignores write failures) by design: the app should never crash over a bad file. Don't "fix" this without deciding how errors should surface.

---

## 5. Design & technical constraints (read before editing)

- **Visual style:** minimal `#202020` charcoal, crisp vector `Path` icons (no emoji icons), `Segoe UI Variable Text`, `Typography.NumeralAlignment="Tabular"` for numbers.
- **Compact media layout:** `CompactWidth` ranges from 100 to 280. Keep all 12 audio-reactive visualizer bars visible at every width; scale bar width, spacing, and height to fit. Badge metrics should be omitted as whole items rather than clipped.
- **Wave progress:** show played time as an animated waveform and unplayed time as a steady line, with both clipped at the seek position. Rebuild geometry whenever its cached size differs from `WaveProgressHost.ActualWidth` / `ActualHeight`. SMTC timeline positions are normalized to elapsed time relative to `StartTime`, including when seeking.
- **No `DropShadowEffect`** on `IslandBorder`. On `AllowsTransparency="True"` windows it produces a muddy, clipped halo.
- **No `SetWindowRgn` and no Acrylic/blur-behind.** `SetWindowRgn` breaks WPF layered-window rendering; `DwmEnableBlurBehindWindow` doesn't blur here on Windows 10/11.
- **Window sizing:** `MainWindow` stays fixed at `376 × 172` with `Background="Transparent"` (clicks outside `IslandBorder` pass through). Only `IslandBorder`'s `Width`/`Height` animate (120 fps), to avoid `UpdateLayeredWindow` resize lag. Never resize the window itself to animate.
- **Fullscreen mini-notch transition:** Keep the island's corners symmetric while scaling down to the short notch; apply its square-top/rounded-bottom corner radius only after the size animation completes to avoid a triangular pinch.
- **WMI:** don't use C# `dynamic` with `WbemScripting.SWbemLocator` on .NET 8. Its COM-interop call-site cache throws `0x80004005` on repeated calls. Use `Type.InvokeMember` as in `BrightnessService`.
- **Focus behaviour:** `WS_EX_NOACTIVATE` is on by default so clicking the island never steals focus. Only text inputs (`NotesTextBox`, `ClipsSearchBox`) clear it temporarily via `FocusTextInput` and restore it in `RestoreNoActivateOnLostFocus`. Any new text input must follow the same pattern.
- **Collapse logic:** the island auto-collapses on a timer. Anything that opens a modal (file dialog) or starts a drag must set the corresponding flag (`_isDialogOpen`, `_isDraggingOver`, `_isDraggingApp`, …) and stop `_collapseTimer`, or the island will vanish mid-operation. See `AddAppBtn_Click` and `AppItem_MouseMove` for the pattern.
- **No NuGet packages.** Keep it that way unless there's a strong reason; it keeps the single-file publish small and the supply chain empty.
- **Name clashes:** with WPF + WinForms both on, files that touch drag/drop, dialogs, or `Point`/`Clipboard` types need explicit aliases or fully-qualified names.

---

## 6. Testing

`FreeIsland.Tests` is a plain console app referencing the main project. It uses a tiny `Assert(bool, string name)` helper and prints `[PASS]`/`[FAIL]`, then a summary.

**Covered:** `SettingsService` (defaults, round-trip, corrupt JSON), `NotesService`, `ClipStorageService`, `AppShortcutService`, `ShelfStorageService` (incl. corrupt JSON, `FormatBytes`), `FullscreenService` and `LockKeyService` (construct/dispose), `MarkdownService` (blocks, inlines, checklist toggle, smart Enter).

**Not covered:** all UI/XAML, the animation/state machine in `MainWindow`, `SpeedTestService` (needs network), `MediaService`, `AudioService`, `BrightnessService`, `HotkeyService`, `StartupService`, `MarkdownRenderer`. Manual smoke test before release: expand/collapse, each tab, `Alt+I`, resize the compact pill at narrow and wide settings while media plays, verify badges remain readable, click and drag the media waveform to seek, drag a file in and out, copy text and see it in Clips, type in Notes and toggle preview, pin and launch an app, run a speed test, fullscreen a video and confirm the mini-notch.

When adding logic, prefer putting it in `Services/` as pure functions (like `MarkdownService`) so it can be checked in `Program.cs` without any UI.

---

## 7. Known issues, gaps & ideas

Things a reviewer would notice, so nobody has to rediscover them:

- **Version is repeated by hand** in `.csproj`, the README badge/download name/publish folder, and release notes. A single source of truth would remove drift.
- **Silent failures:** the global hotkey (`RegisterHotKey`) fails silently if `Alt+I` is taken, and all storage `catch` blocks are empty. There is no logging.
- **Clipboard history is text-only and unencrypted**, and `notes.txt` is plain text.
- **Hard-coded values:** 15-clip cap, `Alt+I` hotkey, tab order, Cloudflare speed-test URLs, accent swatches.
- **Single huge XAML file** (`MainWindow.xaml`). Splitting tabs into `UserControl`s would help but touches the focus/collapse logic, so do it carefully.
- **No CI and no installer/auto-update.** Distribution is a manually built single-file zip.
- **Unsigned executable:** users may see a SmartScreen prompt.
- **Housekeeping:** build output (`bin/`, `obj/`) must never be committed. The old `.gitignore` only covered the root, so `FreeIsland.Tests/bin` and `obj` leaked into archives; the new rules (`bin/`, `obj/`) cover nested projects. If those folders are already tracked, run `git rm -r --cached FreeIsland.Tests/bin FreeIsland.Tests/obj`.

---

## 8. Release checklist

1. Bump the version in `FreeIsland.csproj` (all four properties).
2. Update `CHANGELOG.md`, add `RELEASE_NOTES_vX.Y.Z.md`, and update the version badge, download filename, and publish folder in `README.md`.
3. `dotnet run --project FreeIsland.Tests`: everything `[PASS]`.
4. Manual smoke test (see §6).
5. Publish:
   ```powershell
   dotnet publish FreeIsland.csproj -c Release -r win-x64 --self-contained true `
     -p:PublishSingleFile=true `
     -p:IncludeNativeLibrariesForSelfExtract=true `
     -p:EnableCompressionInSingleFile=true `
     -o release-vX.Y.Z
   ```
6. Zip as `FreeIsland-vX.Y.Z-windows-x64.zip`, tag `vX.Y.Z`, create the GitHub release with the matching release notes.
