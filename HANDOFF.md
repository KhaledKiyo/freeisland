# FreeIsland — Agent Handoff & Architecture Guide

**FreeIsland** is a lightweight, minimal `#202020` Dynamic Island / Notch utility for Windows 10/11 built with **C# (.NET 8)** and **WPF** (plus `System.Windows.Forms.NotifyIcon` for the system tray), with **zero external NuGet packages**.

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
- **Run Tests:**
  ```powershell
  dotnet run --project FreeIsland.Tests
  ```
- **Rebuild while already running:** `FreeIsland.exe` locks on disk while running, so stop it first:
  ```powershell
  Stop-Process -Name FreeIsland -ErrorAction SilentlyContinue; dotnet build; dotnet run --no-build
  ```

> **Important `.csproj` detail:** Both `<UseWPF>true</UseWPF>` and `<UseWindowsForms>true</UseWindowsForms>` are enabled (WinForms is only used for the tray icon, `Screen.AllScreens`, and `SystemInformation.PowerStatus`). `FreeIsland.csproj` explicitly removes `System.Windows.Forms` and `System.Drawing` from global `ImplicitUsings` to prevent `CS0104` ambiguities with WPF types, and excludes `FreeIsland.Tests/**` from default item globbing.

---

## 2. Project Structure

| File | Responsibility |
| :--- | :--- |
| `FreeIsland.csproj` | `.NET 8` Windows 10+ SDK project config; removes WinForms/Drawing implicit usings; excludes `FreeIsland.Tests/**`. |
| `App.xaml` / `App.xaml.cs` | `ShutdownMode="OnExplicitShutdown"`, global minimal dark styles (`MinimalIconButton`, `PrimaryActionButton`, `SubtlePillButton`, `MinimalTabButton`, `MinimalSlider`), and tray lifecycle. |
| `MainWindow.xaml` / `MainWindow.xaml.cs` | Fixed-bounds (`376 × 172`) transparent window hosting `IslandBorder` (`Width`/`Height` animated at 120 fps), 6 tabs (`Media`, `Shelf`, `Clips`, `Notes`, `System`, `Settings`), multi-monitor positioning, and dynamic color theming. |
| `MainWindow.Media.cs` | Live SMTC media controller, sine-wave progress rendering, click-to-seek, and 3-bar equalizer. |
| `MainWindow.Shelf.cs` | File Drop Shelf drag-in/drag-out, double-click open, and item removal. |
| `MainWindow.Clips.cs` | Persistent & pinned clipboard history (`ClipStorageService`), one-click copy, and 15-item cap (pinned items preserved). |
| `MainWindow.Notes.cs` | Auto-saved Quick Notes scratchpad (`NotesService`) with temporary `WS_EX_NOACTIVATE` toggle while editing. |
| `MainWindow.Osd.cs` | System controls, focus timer presets (`5m`/`15m`/`25m`/`45m`), live compact OSD with vector icons + progress bar, and fullscreen mini-notch transitions. |
| `ColorPickerWindow.cs` | Full-virtual-screen eyedropper overlay (`GetDC` / `GetPixel` + `GetCursorPos`) with a live floating `#RRGGBB` preview pill. |
| `Services/MediaService.cs` | WinRT `GlobalSystemMediaTransportControlsSessionManager` wrapper: metadata, album art (`BitmapImage`), dominant color extraction (`ExtractDominantColor`), timeline position/duration, and `SeekAsync`. |
| `Services/AudioService.cs` | Win32 Core Audio COM interop (`MMDeviceEnumerator`, `IAudioEndpointVolume`, `IAudioEndpointVolumeCallback`) for bidirectional master volume and mute state. |
| `Services/BrightnessService.cs` | Screen brightness control: WMI (`WbemScripting.SWbemLocator` via `Type.InvokeMember` -> `root\wmi` `WmiMonitorBrightness` / `WmiMonitorBrightnessMethods`, plus 450 ms external change polling) with `dxva2.dll` DDC/CI fallback for external monitors. |
| `Services/ClipboardService.cs` | Win32 `AddClipboardFormatListener` (`WM_CLIPBOARDUPDATE = 0x031D`) hook via `HwndSource` to capture copied text without polling. |
| `Services/ClipStorageService.cs` | Persists clipboard history and pinned state to `%LocalAppData%\FreeIsland\clips.json`. |
| `Services/NotesService.cs` | Persists Quick Notes text to `%LocalAppData%\FreeIsland\notes.txt`. |
| `Services/FullscreenService.cs` | Polls `GetForegroundWindow` + `GetWindowRect` vs `MonitorFromWindow` (`GetMonitorInfo`) every 450 ms to detect fullscreen apps on the host monitor. |
| `Services/LockKeyService.cs` | Polls `GetKeyState` for `VK_CAPITAL` (Caps Lock) and `VK_NUMLOCK` (Num Lock) every 150 ms without a global keyboard hook. |
| `Services/HotkeyService.cs` | Registers global `Alt+I` (`RegisterHotKey` / `WM_HOTKEY`) via `HwndSource` to toggle expand/collapse from anywhere. |
| `Services/StartupService.cs` | Manages `HKCU\Software\Microsoft\Windows\CurrentVersion\Run\FreeIsland` for launch-at-startup. |
| `Services/SettingsService.cs` | Loads/saves `AppSettings` JSON to `%LocalAppData%\FreeIsland\settings.json`. |
| `Services/WindowHelper.cs` | Sets `WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE`, toggles `WS_EX_NOACTIVATE` via `SetNoActivate` for Notes editing, and enforces `HWND_TOPMOST`. |
| `Services/TrayService.cs` | System tray `NotifyIcon` (Show/Hide, Center at Top, Exit) with a `#202020` icon. |
| `FreeIsland.Tests/` | Zero-NuGet console test suite covering `SettingsService`, `ClipStorageService`, `NotesService`, `FullscreenService`, and `LockKeyService`. |

---

## 3. Implemented Features

1. **Live Media Controller + Wave Progress Bar (`Media` tab)**
   - Detects active Windows SMTC media (Spotify, Chrome/Edge, VLC, etc.), shows album art, animated 3-bar equalizer, sine-wave progress bar with click-to-seek, and `DynamicColor` album theming.
   - **Compact Pill Quick Gestures:** Scroll wheel over the compact pill adjusts master volume (`±4%`); middle-click toggles Play/Pause without expanding.

2. **File Drop Shelf (`Shelf` tab)**
   - Dragging files over the pill auto-expands and switches to `Shelf`; supports drag-out (`DataFormats.FileDrop`), double-click to open, per-item removal, and `Clear`.

3. **Persistent & Pinned Clipboard History (`Clips` tab)**
   - Records the last 15 unique copied text snippets and persists them to `%LocalAppData%\FreeIsland\clips.json`.
   - Pinning keeps items at the top, preserves them across `Clear`, and prevents eviction.

4. **Quick Notes (`Notes` tab)**
   - Auto-saved scratchpad (`%LocalAppData%\FreeIsland\notes.txt`); temporarily clears `WS_EX_NOACTIVATE` while focused and restores it on blur/collapse.

5. **System Controls & Focus Timer (`System` tab)**
   - Master Volume slider + Mute, Screen Brightness slider (WMI + DDC/CI), Battery/Power status, Quick Snip (`ms-screenclip:`), and Focus Timer with `5m`/`15m`/`25m`/`45m` presets + `"Done!"` OSD flash.

6. **Fullscreen Mini-Notch & Live Compact OSD**
   - In fullscreen (`FS: On`), shrinks to a subtle `76 × 14` top-attached mini-notch with an active accent dot when media is playing or the timer is running.
   - Volume, Mute, Brightness, Caps Lock, Num Lock, AC/Battery power changes, and Timer completion flash a 1.5 s OSD with vector icon + 2 px accent progress bar (temporarily popping down from the fullscreen mini-notch if needed).

7. **Screen Color Picker, Global Hotkey & Settings (`⚙` tab)**
   - Eyedropper samples virtual-screen pixels and copies `#RRGGBB`.
   - `Alt+I` toggles expand/collapse globally.
   - Settings persist `CompactWidth`, `Opacity`, `FloatingTop`, `ExpandOnHover`, `DynamicColor`, `AutoHideFullscreen`, `MonitorDeviceName` (multi-monitor picker), `Startup` registry toggle, and `AccentHex`.

---

## 4. Design & Technical Constraints (Read Before Editing)

- **Visual Style:** Keep the minimal `#202020` charcoal palette, crisp vector `Path` icons (no emojis), `Segoe UI Variable Text`, and `Typography.NumeralAlignment="Tabular"` for numbers.
- **No `DropShadowEffect`:** Do not add WPF `DropShadowEffect` to `IslandBorder`—on `AllowsTransparency="True"` windows it creates a muddy/clipped halo.
- **No `SetWindowRgn` / Acrylic Blur on `AllowsTransparency="True"`:** `SetWindowRgn` breaks WPF layered-window rendering, and `DwmEnableBlurBehindWindow` does not blur on Windows 10/11.
- **Window Sizing:** `MainWindow` stays fixed at `376 × 172` with `Background="Transparent"` (click-through outside `IslandBorder`), while `IslandBorder` animates `Width` and `Height` at 120 fps to avoid `UpdateLayeredWindow` resize lag.
- **WMI COM Interop:** Do not use C# `dynamic` with `WbemScripting.SWbemLocator` in .NET 8—its ComInterop CallSite cache throws `0x80004005` on repeated calls. Use `Type.InvokeMember` as in `Services/BrightnessService.cs`.
- **Focus Behavior:** `WS_EX_NOACTIVATE` is set by default so clicks don't steal focus; only `NotesTextBox` temporarily clears it while editing.
