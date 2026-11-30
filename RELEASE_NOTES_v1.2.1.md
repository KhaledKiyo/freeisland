# FreeIsland 1.2.1

FreeIsland 1.2.1 adds separate controls for hiding the island around fullscreen and maximized apps, and improves the Clips and Notes layout and internal feature boundaries.

## Highlights

- **Maximized-window auto-hide:** enable or disable mini-notch behavior for maximized foreground apps independently from fullscreen apps. Detection is limited to the monitor hosting FreeIsland. Both options are on by default.
- **Clips and Notes layout fix:** each feature's content now renders below its toolbar instead of sharing the toolbar row.
- **Settings layout and privacy copy:** behavior controls fit narrow window widths, and clipboard capture text reflects its current state.
- **Architecture improvements:** typed tab IDs, centralized presentation transitions, extracted Clips/Notes controls and models, injectable service contracts, and platform-independent Core rules.
- **Build checks:** Windows CI builds the app and runs the architecture and service checks.

## Upgrade

Download `FreeIsland-v1.2.1-windows-x64.zip` from the GitHub Releases page, extract it, and run `FreeIsland.exe`.
