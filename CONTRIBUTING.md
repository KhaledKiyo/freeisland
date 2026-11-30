# Contributing to FreeIsland

Thanks for helping out. FreeIsland is a small, focused utility, so the best contributions are ones that keep it light, minimal, and fast.

## Before you start

- **Read [HANDOFF.md](HANDOFF.md).** It explains the architecture and lists rules that are easy to break (no `DropShadowEffect`, fixed window size, focus handling, no NuGet packages, and more).
- For anything bigger than a small fix, open an issue first so we can agree on the approach.

## Setup

You need Windows 10/11 and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0). WPF does not build on Linux or macOS.

```powershell
git clone <your-fork-url>
cd freeisland
dotnet build
dotnet run
```

Quit FreeIsland before rebuilding, because the running `.exe` is locked on disk.

## Running the tests

```powershell
dotnet run --project FreeIsland.Tests
```

Every line should print `[PASS]`. If you add logic to `Services/`, add a check for it in `FreeIsland.Tests/Program.cs`. New logic that can be written as pure functions (like `MarkdownService`) is the easiest to test.

## Guidelines

- **Keep the look consistent:** charcoal `#202020`, vector `Path` icons, Segoe UI Variable Text.
- **No new NuGet packages** unless there is a strong reason; explain it in the PR.
- **Match the existing style:** file-scoped namespaces, nullable reference types on, one partial `MainWindow` file per feature.
- **Respect focus and collapse behavior:** new text inputs must use the `FocusTextInput` / `RestoreNoActivateOnLostFocus` pattern, and new dialogs or drags must pause the collapse timer.
- **Don't commit build output** (`bin/`, `obj/`, `release-*/`, zips).
- **One change per pull request**, with a short description of what and why. Include a screenshot or short clip for UI changes.
- **For releases:** keep all four version properties in `FreeIsland.csproj` aligned, update `README.md` and `CHANGELOG.md`, and add version-specific release notes. Preserve older release notes as historical records.

## Manual checklist for pull requests

- [ ] `dotnet build` succeeds with no new warnings
- [ ] `dotnet run --project FreeIsland.Tests` passes
- [ ] Expand/collapse, `Alt+I`, and the tab you touched still work
- [ ] For compact/media UI changes, check narrow and wide pill sizes and verify waveform seeking stays aligned
- [ ] Tested on a fullscreen app if you touched positioning or the mini-notch
- [ ] `CHANGELOG.md` updated under **Unreleased**

## Reporting bugs

Please include your Windows version, whether you use multiple monitors, what you did, and what you expected to happen. A screenshot helps.

## License

By contributing, you agree that your contributions are licensed under the [MIT License](LICENSE).
