# Launcher MODS tab — 0.2.21

The MODS tab is a local mod-file manager for the game's Mods directory.

Features:
- Scans top-level .dll files and .dll.disabled files.
- Excludes the SummerLink core plugin DLL from the external-mod list.
- Installs a user-selected .dll into the game's Mods folder.
- Prompts before installing third-party DLL code and warns that trusted sources should be used.
- If an installed DLL already exists, it prompts before replacement and backs up the previous file.
- Enables/disables a mod by renaming .dll to .dll.disabled and back.
- Removal moves the DLL to %LOCALAPPDATA%\MSC-Coop\ModBackups\<timestamp> instead of deleting it.
- Keeps config and dependency files untouched.
- Refuses file changes while mysummercar is running.
- Opens the Mods folder and refreshes the current list.

Limitations:
- This version imports individual DLLs only; it does not install ZIP bundles or dependencies automatically.
- It does not host or redistribute third-party mod binaries and does not provide a remote mod catalogue.
- Users must obtain mods and their dependencies from trusted official sources and verify compatibility with their game and MSCLoader version.