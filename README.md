# FreeIsland

FreeIsland is a minimal Dynamic Island-style utility for Windows 10 and Windows 11.

![FreeIsland](https://img.shields.io/badge/FreeIsland-v1.1.0-202020)
![Platform](https://img.shields.io/badge/platform-Windows-0078D4)
![Framework](https://img.shields.io/badge/.NET-8-512BD4)

## Download

Download the latest Windows x64 executable from the [Releases](../../releases) page.

No installer is required:

1. Download `FreeIsland-v1.1.0-windows-x64.zip`.
2. Extract the ZIP file.
3. Run `FreeIsland.exe`.

Windows 10 19041 or newer is recommended.

## Features

- Live media controls with album art and seekable progress
- Clipboard history with pinned items
- Drag-and-drop file shelf
- Auto-saved quick notes
- Volume, brightness, battery, and lock-key controls
- System focus timer
- Fullscreen mini-notch mode
- Screen color picker
- Global `Alt+I` shortcut
- Multi-monitor support and persistent settings

## Controls

- `Alt+I` opens or closes the island.
- Scroll over the compact pill to adjust volume.
- Middle-click the compact pill to play or pause media.
- Double-click a shelf item to open it.
- Right-click the system-tray icon to show, hide, reposition, or exit FreeIsland.

## Settings

Settings are stored in:

```text
%LocalAppData%\FreeIsland\settings.json
```

Clipboard history and notes are stored under the same `FreeIsland` directory in `clips.json` and `notes.txt`.

## Requirements

- Windows 10 22H2 or Windows 11
- x64 processor
- .NET runtime is included when using the published standalone release

## Build from source

```powershell
dotnet restore
dotnet build -c Release
```

Run the app:

```powershell
dotnet run
```

Run the console test suite:

```powershell
dotnet run --project FreeIsland.Tests
```

## Publish a standalone Windows build

```powershell
dotnet publish FreeIsland.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o release-v1.1.0
```

## License

License information has not been added yet.
