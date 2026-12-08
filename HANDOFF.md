# FreeIsland: Developer & Agent Handoff

> Read this before editing. It is the map of the codebase and the list of rules that are easy to break by accident.
> For what the app does from a user's point of view, see [README.md](README.md).

**Current version:** 1.2.1 (release candidate; 1.2.0 remains the latest published release)  **Stack:** C# / .NET 8, WPF (WinForms for tray + screen info), **zero NuGet packages**  **Target:** `net8.0-windows10.0.19041.0`, Windows x64

FreeIsland is a minimal `#202020` Dynamic Island / notch utility. A fixed-size transparent window hosts one animated border (`IslandBorder`) that morphs between a compact pill, an expanded panel with tabs, a fullscreen/maximized mini-notch, and a short OSD popup.

---

## 1. Build, run, test

| Task | Command |
| :-- | :-- |
| Build | `dotnet build` |
| Run | `dotnet run` |
| Tests | `dotnet run --project FreeIsland.Tests` |
| Rebuild while running | `Stop-Process -Name FreeIsland -ErrorAction SilentlyContinue; dotnet build; dotnet run --no-build` (the exe is locked while running) |
| Release build | see [Release checklist](#8-release-checklist) |

- WPF **only builds on Windows**. GitHub Actions builds the app and runs the console checks on `windows-latest`.
- **`.csproj` details that matter:**
  - `UseWPF` and `UseWindowsForms` are both `true`. WinForms is used only for `NotifyIcon`, `Screen.AllScreens`, and `SystemInformation.PowerStatus`.
  - `System.Windows.Forms` and `System.Drawing` are **removed from implicit usings** to avoid `CS0104` ambiguities with WPF types. Where you need them, use full names or `using` aliases (see the alias block at the top of `MainWindow.Apps.cs`).
  - `FreeIsland.Tests/**` is excluded from the app project's default globbing (`DefaultItemExcludes`).
  - The version lives in four properties (`Version`, `AssemblyVersion`, `FileVersion`, `InformationalVersion`).

---

## 2. Architecture at a glance

- **One island shell, several partial classes.** `MainWindow` owns window placement, tab coordination, media presentation, system UI, OSD, and animation orchestration. Clips and Notes are extracted into `Views/ClipsView` and `Views/NotesView` with small Core view models; Media and several other panels remain coupled to the window.
- **Tabs** use `TabId`: Media, Shelf, Clips, Notes, Apps, System, and Speed. The ⚙ button is not a tab: it opens the separate `SettingsWindow`. Keep the UI maps aligned with the enum and avoid numeric tab checks.
- **Presentation state** lives in immutable `IslandPresentationState`; transitions are routed through `TransitionPresentation`. Animation generations still cancel stale asynchronous completions.
- **Services are composed in `ApplicationServices`** and passed into `MainWindow` through interfaces. Platform adapters own Win32/WinRT/WPF integration; feature rules and persistence boundaries are testable separately.
- **Storage services take an optional `baseDir`** so tests can point them at a temp folder. Production calls omit it and use `%LocalAppData%\FreeIsland`.
- **Settings flow:** `AppSettings` (in `Services/SettingsService.cs`) → `SettingsWindow` edits it and calls back `ApplySettings` on `MainWindow` → saved to `settings.json`.

---

## 3. File map

| Path | Responsibility |
| :-- | :-- |
| `FreeIsland.csproj` | Project config (see §1). |
| `App.xaml` / `.cs` | `ShutdownMode="OnExplicitShutdown"`, global dark styles (`MinimalIconButton`, `PrimaryActionButton`, `SubtlePillButton`, `MinimalTabButton`, `MinimalSlider`, `DarkMenuItemStyle`, …), tray lifecycle. |
| `MainWindow.xaml` / `.xaml.cs` | Fixed-bounds transparent window; `IslandBorder` animation; typed tab selection; multi-monitor positioning; global coordination and feature presentation. |
| `Views/ClipsView.xaml` / `.xaml.cs` | Clips UI and input-event forwarding. |
| `Views/NotesView.xaml` / `.xaml.cs` | Notes UI and input-event forwarding. |
| `FreeIsland.Core/` | Platform-independent tab/presentation state, Clips and Notes models/rules, Markdown parsing, and media-session selection policy. |
| `MainWindow.Media.cs` | SMTC controller UI, shared animated waveform for played/unplayed progress, click-and-drag seeking, and a width-adaptive 12-bar audio-reactive compact visualizer. |
| `Views/ShelfView.xaml` / `.xaml.cs` | Shelf interface and interactions: drag in/out, thumbnails and file details, reveal/open/copy/copy-path, Paste button for files or images, remove-missing, clear, and save feedback. |
| `MainWindow.Shelf.cs` | Window-level file-drop routing and the directory icon provider used by Shelf. |
| `MainWindow.Clips.cs` | Clipboard history coordination: search filter (`ICollectionView`), pin/unpin, one-click copy, a 15-item limit for unpinned clips, *Clear* (keeps pinned), and confirmed *Clear All*. |
| `MainWindow.Notes.cs` | Notes editor + Markdown preview toggle, `Ctrl+B/I/K`, toolbar buttons (wrap/prefix), smart Enter in lists, stats; temporarily clears `WS_EX_NOACTIVATE` while editing. |
| `MainWindow.Apps.cs` | Pinned apps: `.exe`/`.lnk` pin via dialog or drop, icon extraction (incl. resolving `.lnk` targets through `IShellLinkW` COM interop), click-to-launch, drag-to-reorder, unpin. |
| `MainWindow.Speed.cs` | Speed tab UI: run/stop, progress bar, result text. |
| `MainWindow.Osd.cs` | System tab (volume, brightness, battery, Quick Snip, focus timer), compact OSD popups, auto-hide mini-notch transitions. |
| `SettingsWindow.xaml` / `.cs` | Settings UI; all options are button toggles/cyclers that write straight into `AppSettings`. |
| `ColorPickerWindow.cs` | Full-virtual-screen eyedropper overlay (`GetDC`/`GetPixel` + `GetCursorPos`) with a live `#RRGGBB` pill. |
| `Services/MediaService.cs` | WinRT `GlobalSystemMediaTransportControlsSessionManager` wrapper: metadata, album art, dominant colour (`ExtractDominantColor`), timeline, `SeekAsync`. |
| `Services/AudioService.cs` | Core Audio COM interop (`IAudioEndpointVolume` + callback) for master volume/mute, both directions. |
| `Services/BrightnessService.cs` | WMI brightness (`Type.InvokeMember`, 2 s polling only while System is selected) with debounced `dxva2.dll` DDC/CI fallback. |
| `Services/ClipboardService.cs` | `AddClipboardFormatListener` / `WM_CLIPBOARDUPDATE` via `HwndSource` (no polling). **Text only.** |
| `Services/FullscreenService.cs` | 450 ms poll: detects fullscreen bounds and maximized foreground windows on the island's monitor. |
| `Services/ApplicationContracts.cs` / `ApplicationServices.cs` | Service interfaces and the application composition root with local storage adapters. |
| `Services/LockKeyService.cs` | 150 ms poll of Caps/Num Lock state (no global keyboard hook). |
| `Services/HotkeyService.cs` | Configurable global `Alt+I`, `Alt+J`, or `Alt+K` via `RegisterHotKey`; registration errors are surfaced in Settings. |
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

`AppSettings` fields include `AutoHideFullscreen` and `AutoHideMaximized` (both default on). The latter hides the island for a maximized foreground window on the same monitor; both settings are independent. When adding a setting, add a sensible default, sanitize it if needed, wire Settings UI and reset, apply it in `MainWindow`, and test defaults, old-file behavior, and round-trip persistence.

Storage reads distinguish missing files from read/parse failures. Notes, clips, shelf, and apps refuse to overwrite after a failed load; writes use atomic replacement and backups. Failures are logged and surfaced where the UI can recover. Preserve this protection when changing storage behavior.

---

## 5. Design & technical constraints (read before editing)

- **Visual style:** minimal `#202020` charcoal, crisp vector `Path` icons (no emoji icons), `Segoe UI Variable Text`, `Typography.NumeralAlignment="Tabular"` for numbers.
- **Compact media layout:** `CompactWidth` ranges from 100 to 280. Keep all 12 audio-reactive visualizer bars visible at every width; scale bar width, spacing, and height to fit. Badge metrics should be omitted as whole items rather than clipped.
- **Wave progress:** show played time as an animated waveform and unplayed time as a steady line, with both clipped at the seek position. Rebuild geometry whenever its cached size differs from `WaveProgressHost.ActualWidth` / `ActualHeight`. SMTC timeline positions are normalized to elapsed time relative to `StartTime`, including when seeking.
- **No `DropShadowEffect`** on `IslandBorder`. On `AllowsTransparency="True"` windows it produces a muddy, clipped halo.
- **No `SetWindowRgn` and no Acrylic/blur-behind.** `SetWindowRgn` breaks WPF layered-window rendering; `DwmEnableBlurBehindWindow` doesn't blur here on Windows 10/11.
- **Window sizing:** `MainWindow` stays fixed at `468 × 320` with `Background="Transparent"` (clicks outside `IslandBorder` pass through). Only `IslandBorder`'s `Width`/`Height` animate, to avoid `UpdateLayeredWindow` resize lag. Never resize the window itself to animate.
- **Fullscreen mini-notch transition:** Keep the island's corners symmetric while scaling down to the short notch; apply its square-top/rounded-bottom corner radius only after the size animation completes to avoid a triangular pinch.
- **WMI:** don't use C# `dynamic` with `WbemScripting.SWbemLocator` on .NET 8. Its COM-interop call-site cache throws `0x80004005` on repeated calls. Use `Type.InvokeMember` as in `BrightnessService`.
- **Focus behaviour:** `WS_EX_NOACTIVATE` is on by default so clicking the island never steals focus. Only text inputs (`NotesTextBox`, `ClipsSearchBox`) clear it temporarily via `FocusTextInput` and restore it in `RestoreNoActivateOnLostFocus`. Any new text input must follow the same pattern.
- **Collapse logic:** the island auto-collapses on a timer. Anything that opens a modal (file dialog) or starts a drag must set the corresponding flag (`_isDialogOpen`, `_isDraggingOver`, `_isDraggingApp`, …) and stop `_collapseTimer`, or the island will vanish mid-operation. See `AddAppBtn_Click` and `AppItem_MouseMove` for the pattern.
- **No NuGet packages.** Keep it that way unless there's a strong reason; it keeps the single-file publish small and the supply chain empty.
- **Name clashes:** with WPF + WinForms both on, files that touch drag/drop, dialogs, or `Point`/`Clipboard` types need explicit aliases or fully-qualified names.

---

## 6. Testing

`FreeIsland.Tests` is a plain console app referencing the main project. It uses a tiny `Assert(bool, string name)` helper and prints `[PASS]`/`[FAIL]`, then a summary.

**Covered:** settings defaults/round-trip/recovery, storage failure protection, Core clip-history rules, Notes model edits/save state, tab and island state, auto-hide policy, media-session selection policy, Markdown parsing, and selected service lifecycle helpers.

**Not covered:** visual layout/XAML, live native fullscreen/maximized detection, media/COM/WinRT calls, and several system settings flows. Manual smoke test before release: expand/collapse, each tab, `Alt+I`, compact widths, media seek, file drag/drop, Clips search/copy/pin/clear, Notes edit/preview/save, fullscreen and maximized windows on the selected monitor, verify windows on another monitor do not trigger the notch, and settings reset.

When adding logic, prefer putting platform-independent rules in `FreeIsland.Core/` so they can be checked in `FreeIsland.Tests/Program.cs` without Windows UI or media players.

---

## 7. Known issues, gaps & ideas

Known follow-up work:

- **Version is repeated by hand** in `.csproj`, the README badge/download name/publish folder, and release notes. A single source of truth would remove drift.
- **Icon and release polish:** no application icon is configured; published executables are unsigned.
- **Clipboard history is text-only and unencrypted**, and `notes.txt` is plain text.
- **Hard-coded values:** 15-clip cap, `Alt+I` hotkey, tab order, Cloudflare speed-test URLs, accent swatches.
- **MainWindow remains large.** Clips and Notes are extracted; Media, System, and shell animation/presentation still have tight coupling and are candidates for later feature-by-feature extraction.
- **No installer/auto-update.** Distribution is a manually built single-file zip.
- **Unsigned executable:** users may see a SmartScreen prompt.
- **Housekeeping:** build output (`bin/`, `obj/`) must never be committed. The old `.gitignore` only covered the root, so `FreeIsland.Tests/bin` and `obj` leaked into archives; the new rules (`bin/`, `obj/`) cover nested projects. If those folders are already tracked, run `git rm -r --cached FreeIsland.Tests/bin FreeIsland.Tests/obj`.

---

## 8. Release checklist

1. Confirm the four `FreeIsland.csproj` version properties match 1.2.1.
2. Update `CHANGELOG.md`, `RELEASE_NOTES_v1.2.1.md`, and the README version badge, download filename, and publish folder.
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
