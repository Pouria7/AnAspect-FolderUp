<div align="center">
  <img src="docs/assets/icon.png" alt="AnAspect FolderUp Icon" width="96" height="96" />
  <h1>AnAspect FolderUp</h1>
  <p><strong>Lightweight Windows 11 dynamic desktop folder popups — clean, native-friendly, and fast.</strong></p>

  <p>
    <img src="https://img.shields.io/badge/.NET-9.0-512BD4?logo=dotnet&logoColor=white" alt=".NET 9" />
    <img src="https://img.shields.io/badge/UI-Avalonia%2012-8B44AC" alt="Avalonia UI" />
    <img src="https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0078D4?logo=windows&logoColor=white" alt="Windows" />
    <img src="https://img.shields.io/badge/Arch-x64%20%7C%20arm64%20%7C%20x86-2EA44F" alt="Architectures" />
  </p>

  <br />
  <img src="docs/assets/overview.jpg" alt="How AnAspect FolderUp Works — Scattered Shortcuts to Instant Popup" width="100%" />
</div>

---

## What is FolderUp?

**AnAspect FolderUp** turns cluttered desktop folders into sleek, **Windows 11 Start Menu–style dynamic folder popups** — *without* hooking into `explorer.exe` or injecting overlays onto your desktop.

Instead, it uses a safe, native-friendly architecture:
1. Hides the selected folder using `Hidden | System` attributes (preserving all your files safely on disk).
2. Creates a native Windows `.lnk` shortcut with a dynamically generated **adaptive folder icon** previewing the items inside.
3. Double-clicking the shortcut triggers an **instant animated Acrylic popup** via a lightweight System Tray host communicating over **Named Pipes (IPC)**.
4. Dropping files onto the shortcut (or into an open popup) moves them straight into the folder and refreshes the icon automatically.

---

## Features

- **Adaptive Folder Icons (0 to 4+ Items):**
  - `0 items` — frosted empty folder container glyph
  - `1 item` — single centered large icon
  - `2 items` — side-by-side icons
  - `3 items` — triangle layout (1 top, 2 bottom)
  - `4+ items` — crisp 2×2 grid preview
  - Content-hashed `.ico` cache busting (`256`, `64`, `48`, `32`) + targeted `SHChangeNotify` so only that single desktop icon refreshes without flickering.
- **Instant Acrylic Popup Window:**
  - Native Windows 11 `AcrylicBlur` backdrop with DWM rounded window corners.
  - Smooth open, close, hover, and press animations.
  - Cursor-anchored positioning with multi-monitor DPI scaling and working-area clamping.
  - Click-outside, `Esc`, and focus-loss dismissal.
  - Header **Refresh** button and **Show more · Open in Explorer** overflow footer.
- **Full Drag & Drop:**
  - Live **in-popup reordering** with a floating ghost tile and automatic gap shifting (persisted and synced with the 2×2 desktop icon).
  - **Drag items out** of the popup directly onto the Desktop or File Explorer.
  - **Drop files in** onto the desktop `.lnk` shortcut or directly onto an open popup.
- **Safe Folder Management & Recovery:**
  - Tracks managed folders in `%LocalAppData%\AnAspectFolderUp\config.json` (atomic writes).
  - Watches for deleted desktop shortcuts and flags them as **Orphaned** without ever deleting your hidden data, offering **Recreate Shortcut** or **Unhide Folder**.
  - One-click **Restore / Unhide All** safety action in Settings.
- **Windows 11 Fluent Settings App:**
  - Mica backdrop with synchronized **Dark / Light / System** themes across both the Settings App and Popup.
  - Configurable popup icon size (`Small` / `Medium` / `Large`) and max visible items (`4–36`).
  - **Start with Windows** toggle via per-user `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (`--minimized`, no Administrator required).
  - Soft **Reset Icon Cache** button (`ie4uinit.exe -show` + `SHChangeNotify`) without restarting `explorer.exe`.
- **Taskbar Groups (Built-in Plugin):**
  - Create virtual app groups directly from the **Taskbar** sidebar tab — no Desktop folder required.
  - Add apps from a searchable **Installed Apps & Games** picker (Start Menu shortcuts + Windows 10/11 `shell:AppsFolder` Store/UWP apps) or **Browse** any `.exe`, file, or folder (non-destructive shortcuts).
  - One-click **Pin to Taskbar** helper window with per-group `AppUserModelID` and adaptive `.ico` so clicking the pinned Taskbar icon opens the exact same Acrylic popup.
  - Enabled by default and toggleable in **Settings → Plugins**.
- **Plugin-Ready Architecture:**
  - Clean `FolderUp.Abstractions` contracts (`INavigationPlugin`, `IIconLayoutRenderer`, `IPopupItemAction`, `IPopupThemeProvider`) with a collectible `AssemblyLoadContext` loader scanning `%LocalAppData%\AnAspectFolderUp\plugins`.

---

## Download & Quick Start

Pre-built **Self-Contained ReadyToRun** packages (no .NET installation required) are available on the [Releases](https://github.com/Pouria7/AnAspect-FolderUp/releases) page:

| Architecture | Package |
| --- | --- |
| Windows x64 (most PCs) | `AnAspect-FolderUp-v*-win-x64.zip` |
| Windows ARM64 | `AnAspect-FolderUp-v*-win-arm64.zip` |
| Windows x86 (32-bit) | `AnAspect-FolderUp-v*-win-x86.zip` |

1. Download and extract the `.zip` archive for your Windows architecture.
2. Run **`FolderUp.exe`**.
3. Click **Scan Desktop** (or **Convert Folder...**) to turn any folder into a dynamic popup shortcut.
4. Double-click the shortcut to open the popup — or drag files onto it to move them inside!

> **Before uninstalling:** Open **Settings → Restore / Unhide All** to restore all hidden folders back to normal visibility.

---

## Solution Architecture

```text
FolderUp.slnx
├── src/
│   ├── FolderUp.Abstractions    # Plugin contracts (navigation, icons, popup actions, themes)
│   ├── FolderUp.Core            # Models, atomic ConfigStore, IPC, SkiaSharp icons, watchers
│   ├── FolderUp.Plugins.Taskbar # Built-in Taskbar Groups plugin (virtual groups & taskbar pinning)
│   ├── FolderUp.Win32           # Isolated Win32 P/Invoke & COM (IShellLinkW, IPropertyStore, IShellItemImageFactory, DWM, Registry)
│   └── FolderUp.App             # Avalonia 12 Fluent UI, System Tray host, Acrylic popup & Settings app
└── tests/
    └── FolderUp.Tests           # xUnit unit & integration tests
```

## Build from Source

```bash
git clone https://github.com/Pouria7/AnAspect-FolderUp.git
cd AnAspect-FolderUp
dotnet build FolderUp.slnx --configuration Release
dotnet test FolderUp.slnx --configuration Release --no-build
```

Requires the **.NET 9 SDK** on Windows.

---

## Support / Donate

If **AnAspect FolderUp** is useful to you and you would like to support its development:

| Asset | Network | Address |
| --- | --- | --- |
| **Bitcoin (`BTC`)** | Native SegWit | `bc1qv82vc5tyrxtkqu6qyrfc9743u3wzxngk9f7nk9` |
| **Ethereum (`ETH`)** | ERC-20 | `0x165b5F7016a19079dc3DE36956157082A8D5284A` |
| **Tether / BNB (`USDT`)** | BEP-20 (BSC) · ERC-20 | `0x165b5F7016a19079dc3DE36956157082A8D5284A` |
