# Changelog

All notable changes to FreeIsland are documented here. The format is based on
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/), and this project follows
[Semantic Versioning](https://semver.org/).

## [Unreleased]

## [1.2.1] - 2026-11-30

### Added
- Independent auto-hide for maximized foreground apps on the island's monitor, with a Settings toggle and a default-on behavior.
- A platform-independent Core project for tab/presentation state, clip-history rules, notes behavior, and media-session selection policy.
- Separate Clips and Notes controls and view models, dependency-injected application services, and Windows CI checks.

### Fixed
- Clips and Notes content now occupies its own grid row instead of overlapping each feature's toolbar.
- Settings behavior controls now wrap within the window, and clipboard privacy text reflects the current capture setting.
- Maximized-window state changes now update the island notch without requiring a fullscreen-sized window.

### Changed
- Updated project and release documentation version metadata to 1.2.1.

## [1.2.0] - 2026-11-30

### Added
- MIT license, contribution guidelines, and the project changelog.
- A width-adaptive 12-bar compact-pill audio visualizer that stays consistent from the narrowest to the widest pill and preserves complete badge items.
- System audio-output switching, clearer brightness availability, battery/network status, and a configurable focus timer.
- Optional clipboard-history capture with retention controls and recovery-safe settings storage.
- Build output and local publish folders are ignored by Git.

### Changed
- Fullscreen auto-hide now keeps the island's corners evenly rounded during the collapse animation and applies the mini-notch shape after resizing, preventing a triangular pinch.
- The media progress bar uses an animated wave for played time and a steady line for unplayed time, keeping the remaining track continuous.
- Compact media seeking supports click-and-drag, with the current position and waveform staying aligned as the panel resizes.
- Wave geometry now rebuilds against the live host size, and media timelines with nonzero start offsets use elapsed duration and seek positions consistently.
- Rewrote `README.md` and `HANDOFF.md` to cover every current tab, the data files, privacy notes, and release process.
- `.gitignore` ignores `bin/` and `obj/` in every project, plus local publish output.
- Speed-test requests now identify the running app version in their User-Agent.

## [1.1.0]

### Added
- Improved file shelf with saved items, previews, file details, and drag-and-drop support.
- Markdown editing and preview for quick notes, including checklists and smart list continuation.
- Searchable clipboard history with pinning and improved copy controls.

### Changed
- Refined speed test display and progress feedback.

## [1.0.0]

Initial release.

### Added
- Dynamic Island-style compact interface for Windows.
- Live media controller with album art and progress.
- Clipboard history and pinned clips.
- File drop shelf.
- Quick notes.
- Volume and brightness controls.
- Focus timer and fullscreen mini-notch.
- System tray controls.
- Multi-monitor positioning.
- Persistent appearance and behavior settings.

[Unreleased]: ../../compare/v1.2.1...HEAD
[1.2.1]: ../../releases/tag/v1.2.1
[1.2.0]: ../../releases/tag/v1.2.0
[1.1.0]: ../../releases/tag/v1.1.0
[1.0.0]: ../../releases/tag/v1.0.0
