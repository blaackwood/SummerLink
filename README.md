# SummerLink

**SummerLink** is an in-development multiplayer project for *My Summer Car*.

The repository contains the C# source for the in-game plugin, launcher, shared protocol, installer source, and smoke tests.

> **Status: Beta / experimental.** This project is actively developed. Multiplayer behavior, synchronization, and performance are still being tested; do not assume every feature is stable.

## Repository layout

- Plugin/ — in-game integration and synchronization bridges.
- Launcher/ — Windows launcher source.
- Shared/Protocol/ — shared network message and state codecs.
- Installer/ — Windows setup source.
- Tests/ — protocol and launcher bridge smoke tests.
- Build/ — Windows batch build and test entry points.
- Docs/ — selected architecture and protocol notes.

## Build environment

The project targets Windows/.NET Framework and the assemblies shipped with a legitimate installation of My Summer Car and MSCLoader. The game and loader binaries are intentionally not included.

On a Windows development machine with the game and MSCLoader installed at their expected paths:

1. Run Build\BuildAndTest.bat to compile the shared protocol and run smoke tests.
2. Run Build\BuildPlugin.bat to compile the plugin.
3. Run Build\BuildLauncher.bat to compile the launcher.

The build scripts currently expect the game under the default Steam library path and MSCLoader 1.4.2 under Dependencies\MSCLoader-1.4.2-Extracted\Managed. Adjust those local paths if your installation differs.

## Third-party components and attribution

SummerLink is its own project and branding, but its current compatibility layer still interoperates with the third-party WreckMP runtime and uses runtime type names/API identifiers exposed by that component. Those identifiers are retained where required for compatibility. WreckMP, MSCLoader, Unity, PlayMaker, Steamworks and My Summer Car remain third-party products; their names, binaries, trademarks, and licenses remain with their respective owners.

No third-party game or runtime binaries are vendored in this source repository. Obtain and use those components only through their respective legitimate distribution channels and in accordance with their licenses. This repository does not claim ownership of them.

## Releases and automatic updates

GitHub Releases will be used for versioned public builds. Launcher-side update delivery is a separate implementation task and should not be considered active until a release has been published and the updater has been tested end-to-end.

## Contributions and licensing

No open-source license has been granted yet. Unless a license file is added, the source is publicly viewable but reuse, redistribution, and modification are not automatically permitted. Third-party components remain subject to their own licenses.
