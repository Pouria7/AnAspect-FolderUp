# AnAspect FolderUp

A lightweight Windows desktop utility built with **C# / .NET 9** and **Avalonia UI** that hides selected desktop folders and replaces them with native `.lnk` shortcuts featuring dynamically generated Windows 11-style adaptive folder icons and instant animated popups.

## Solution Architecture

- `src/DesktopFolders.Abstractions` — Plugin-ready extension contracts (`IFolderUpPlugin`, `IIconLayoutRenderer`, `IPopupItemAction`, `IPopupThemeProvider`).
- `src/DesktopFolders.Core` — Domain models, atomic JSON configuration storage (`ConfigStore`), CLI argument parser, Named Pipe IPC server/client, and `AssemblyLoadContext`-based `PluginLoader`.
- `src/DesktopFolders.Win32` — Isolated Win32 P/Invoke and COM interop services.
- `src/DesktopFolders.App` — Avalonia UI desktop host living in the System Tray with single-instance Mutex enforcement.
- `tests/DesktopFolders.Tests` — Unit and IPC integration tests.

## Current Status: Phase 1

- [x] Solution & project scaffolding (`Abstractions`, `Core`, `Win32`, `App`, `Tests`)
- [x] Abstractions, core models, config store, IPC, and plugin loader
- [x] Win32 cursor interop & Avalonia System Tray host
- [x] Unit & integration tests

## Planned Phases

1. **Phase 1:** Project Setup, Tray Host & IPC (current)
2. **Phase 2:** Win32 Interop & Dynamic Adaptive Icon Engine
3. **Phase 3:** Instant Popup Window & Overlay Dismissal
4. **Phase 4:** Drag & Drop + FileSystemWatchers
5. **Phase 5:** Main Configuration App & Theming
6. **Phase 6:** Polish, Multi-Monitor DPI & Edge Cases
