# AnAspect FolderUp

A lightweight Windows desktop utility built with **C# / .NET 9** and **Avalonia UI** that hides selected desktop folders and replaces them with native `.lnk` shortcuts featuring dynamically generated Windows 11-style adaptive folder icons and instant animated popups.

## Solution Architecture

- `src/DesktopFolders.Abstractions` — Plugin-ready extension contracts (`IFolderUpPlugin`, `IIconLayoutRenderer`, `IPopupItemAction`, `IPopupThemeProvider`).
- `src/DesktopFolders.Core` — Domain models, atomic JSON configuration storage (`ConfigStore`), CLI argument parser, Named Pipe IPC server/client, and `AssemblyLoadContext`-based `PluginLoader`.
- `src/DesktopFolders.Win32` — Isolated Win32 P/Invoke and COM interop services.
- `src/DesktopFolders.App` — Avalonia UI desktop host living in the System Tray with single-instance Mutex enforcement.
- `tests/DesktopFolders.Tests` — Unit and IPC integration tests.

## Current Status: Phase 5

### Phase 1
- [x] Solution & project scaffolding (`Abstractions`, `Core`, `Win32`, `App`, `Tests`)
- [x] Abstractions, core models, config store, IPC, and plugin loader
- [x] Win32 cursor interop & Avalonia System Tray host
- [x] Unit & integration tests

### Phase 2
- [x] Platform interfaces (`DesktopFolders.Core/Services/Platform/`)
- [x] Win32 interop (`IShellLinkW`, `IPersistFile`, `Hidden | System`, `IShellItemImageFactory`, `GetDIBits`, `SHChangeNotify`)
- [x] SkiaSharp adaptive icon layout renderer (0 / 1 / 2 / 3-triangle / 4+ 2×2 grid) & multi-resolution `.ico` encoder
- [x] Content-hashed icon cache-busting, `DynamicIconService`, `ManagedFolderService`, and live `Restore All Folders` tray action
- [x] Phase 2 unit & integration tests

### Phase 3
- [x] `FolderContentService`, `PopupPositionCalculator` (cursor-anchored + working-area clamping + multi-monitor DPI), `PopupSizeMetrics`, `DefaultFluentThemeProvider`, `ShellItemLauncher`
- [x] Native Windows 11 `AcrylicBlur` popup window (`DwmSetWindowAttribute` window-level rounded corners) with smooth open/close/hover animations and click-outside/`Esc`/focus-loss dismissal
- [x] `OpenPopup` IPC wiring + popup preview tools
- [x] Phase 3 unit tests

### Phase 4
- [x] Collision-safe `FileDropService` (files & directories, self-drop guard, cross-volume fallback) + `MoveFiles` IPC wiring
- [x] Debounced per-folder `FolderWatcherManager` for automatic dynamic icon refreshes
- [x] `ShortcutWatcherService`, startup orphan reconciliation, and `RecreateShortcutAsync` recovery preserving hidden folders
- [x] Phase 4 unit & integration tests

### Phase 5
- [x] Full Windows 11 Fluent **Main Configuration App** with sidebar navigation (**Managed Folders**, **Orphaned**, **Settings**, **Activity Log**)
- [x] Desktop quick-convert scanner, arbitrary folder picker, inline rename, preview, icon refresh, and single/all restore
- [x] Prominent **Orphaned Folders** banner & recovery view (**Recreate Shortcut** / **Unhide Folder**)
- [x] Live **Dark / Light / System** theming synchronized across Main App & Popup
- [x] Per-user **Start with Windows** toggle via `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (`--minimized`, no Admin required)
- [x] Phase 5 unit & integration tests

## Planned Phases

1. **Phase 1:** Project Setup, Tray Host & IPC (done)
2. **Phase 2:** Win32 Interop & Dynamic Adaptive Icon Engine (done)
3. **Phase 3:** Instant Popup Window & Acrylic Backdrop (done)
4. **Phase 4:** Drag & Drop + FileSystemWatchers (done)
5. **Phase 5:** Main Configuration App & Theming (done)
6. **Phase 6:** Polish, Multi-Monitor DPI & Edge Cases (next)
