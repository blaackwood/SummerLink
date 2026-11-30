<p align="center">
  <img src="assets/banner.svg" alt="SummerLink - community multiplayer for My Summer Car" width="100%">
</p>

<p align="center">
  <b>English</b> · <a href="README.pt-BR.md">Português (BR)</a>
</p>

<p align="center">
  <img alt="Status: beta" src="https://img.shields.io/badge/STATUS-BETA-F28C28?style=for-the-badge&labelColor=14110E">
  <img alt="Platform: Windows" src="https://img.shields.io/badge/PLATFORM-WINDOWS-F2EBDD?style=for-the-badge&labelColor=14110E">
  <img alt=".NET Framework" src="https://img.shields.io/badge/.NET-FRAMEWORK-B5532A?style=for-the-badge&labelColor=14110E">
  <img alt="Language: C#" src="https://img.shields.io/badge/LANGUAGE-C%23-8E3B22?style=for-the-badge&labelColor=14110E">
</p>

<p align="center">
  A community multiplayer integration for <i>My Summer Car</i>.
</p>

<p align="center">
  <a href="#-overview">Overview</a> ·
  <a href="#-components">Components</a> ·
  <a href="#-building-from-source">Build</a> ·
  <a href="#-releases--automatic-updates">Updates</a> ·
  <a href="#-documentation">Docs</a> ·
  <a href="#-third-party-components">Third-party</a> ·
  <a href="#-license">License</a>
</p>

---

> [!WARNING]
> **Beta / experimental.** SummerLink is under active development. Multiplayer behavior, synchronization and performance are still being tested, so don't assume every feature is stable.

**Requirements:** Windows and a legitimate copy of *My Summer Car* (Steam). MSCLoader is installed by the full installer. SummerLink is a free mod and does not include the game.

## 🚗 Overview

**SummerLink** is an in-development multiplayer project for *My Summer Car*.

This repository holds the C# source for the in-game plugin, the launcher, the shared network protocol, the installer and the smoke tests.

## 🔧 Components

| Folder | What it is |
| :-- | :-- |
| [`Plugin/`](Plugin) | In-game integration and synchronization bridges |
| [`Launcher/`](Launcher) | Windows launcher source |
| [`Shared/Protocol/`](Shared/Protocol) | Shared network message and state codecs |
| [`Installer/`](Installer) | Windows setup source |
| [`Tests/`](Tests) | Protocol and launcher-bridge smoke tests |
| [`Build/`](Build) | Windows batch build and test entry points |
| [`Docs/`](Docs) | Selected architecture and protocol notes |

## 🛠 Building from source

SummerLink targets Windows / .NET Framework and the assemblies that ship with a legitimate installation of *My Summer Car* and MSCLoader. The game and loader binaries are intentionally **not** included in this repository.

On a Windows development machine with the game and MSCLoader installed at their expected paths:

```bat
:: 1. Compile the shared protocol and run the smoke tests
Build\BuildAndTest.bat

:: 2. Compile the plugin
Build\BuildPlugin.bat

:: 3. Compile the launcher
Build\BuildLauncher.bat
```

> [!NOTE]
> The plugin build expects the game in the default Steam library path and MSCLoader 1.4.2 at `Dependencies\MSCLoader-1.4.2-Extracted\Managed`. Adjust those local paths if your installation differs.
>
> To build the unified setup, place the official MSCLoader 1.4.2 archive at `Dependencies\MSCLoader-1.4.2.zip` and the WreckMP 0.2.15 archive at `Dependencies\WreckMP-Public-0.2.15.zip`, then run `Build\BuildUnifiedInstallerEmbedded.bat`. The build prepares and SHA-256 pins a minimal four-file MSCLoader payload (without the unused `MSCLInstaller.exe`) and a minimal five-file WreckMP runtime payload (without its legacy Doorstop 3.x `winhttp.dll`, which the installer already skips). Custom packages downloaded from the WreckMP service are still required to pass the full six-file validation. See [the installer security review](Docs/Installer-security-review-0.2.28.md).

## 📦 Releases & automatic updates

GitHub Releases are used for versioned public builds. The launcher checks the latest release and offers an update when a newer version is available.

- **Small, focused packages.** The update ZIP contains only `MscCoop.dll`, `MscCoop.Protocol.dll` and the launcher, plus a SHA-256 manifest. WreckMP, MSCLoader, Steam and game files are never included.
- **Safe apply step.** A separate elevated helper verifies the manifest, waits for the launcher to exit, refuses to update while *My Summer Car* is running, and backs up the three target files for rollback before applying the update.
- **Installer included.** New installations receive the helper through the setup installer.
- **Release notes in the launcher.** The launcher reads the latest release notes from GitHub. Notes can include `[EN]` and `[PT-BR]` sections, and the launcher remembers your language (English by default, Brazilian Portuguese optional).

> [!NOTE]
> The first public update is published as a beta release. Treat the feature as beta until it has been exercised on multiple PCs.

## 📚 Documentation

More detail lives in [Docs](Docs):

- [Automatic updates](Docs/Automatic-updates.md)
- [Protocol v1](Docs/Protocol-v1.md) · [Protocol v2](Docs/Protocol-v2.md)
- [World sync architecture](Docs/World-Sync-Architecture.md)
- [Game component map](Docs/Game-Component-Map.md)
- [Steam integration](Docs/Steam-integration.md)
- [Launcher UX (0.2.19)](Docs/Launcher-UX-0.2.19.md)
- Release notes: [v0.2.19](Docs/Release-notes-v0.2.19.md) · [v0.2.20](Docs/Release-notes-v0.2.20.md) · [v0.2.21](Docs/Release-notes-v0.2.21.md)

## 🤝 Third-party components

SummerLink is its own project and branding, but its current compatibility layer still interoperates with the third-party **WreckMP** runtime and uses runtime type names and API identifiers exposed by that component. Those identifiers are kept where required for compatibility.

WreckMP, MSCLoader, Unity, PlayMaker, Steamworks and *My Summer Car* remain third-party products. Their names, binaries, trademarks and licenses belong to their respective owners.

No third-party game or runtime binaries are vendored in this repository, and it does not claim ownership of them. Obtain and use those components only through their legitimate distribution channels and in accordance with their licenses. See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).

## 📄 License

**SummerLink is free to download and use for personal, non-commercial purposes.**
No payment or subscription is required.

The source code and official releases are protected by copyright and are covered
by the custom restrictive SummerLink Freeware License in LICENSE.
You may use the official unmodified version for personal use, but you may not
modify, redistribute, re-upload, sell, rebrand, or publish unofficial builds
without prior written permission from the maintainers. Third-party components
remain subject to their own licenses.

This is freeware, **not open-source software** under OSI-approved licenses.
Please do not upload altered copies or claim unofficial builds as official
SummerLink releases.

---

<p align="center">
  <img src="assets/icon.svg" alt="SummerLink icon" width="64"><br>
  <sub>SummerLink is an unofficial community project and is not affiliated with the developers of <i>My Summer Car</i>.</sub>
</p>
