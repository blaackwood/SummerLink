# SummerLink automatic updates

The launcher checks https://api.github.com/repos/blaackwood/SummerLink/releases/latest when it opens.
A release must include an asset named SummerLink-update.zip and a tag parseable as a numeric version (for example v0.2.17).

The ZIP allowlist is deliberately narrow:
- Mods/MscCoop.dll
- Mods/References/MscCoop.Protocol.dll
- Launcher/MSC-Coop-Launcher.exe
- manifest.sha256

The manifest contains SHA-256 hashes for the three binaries. The updater rejects missing, unexpected, unsafe, or hash-mismatched files. It extracts to a temporary staging directory, makes backups, then replaces only those three files. It requires elevation because the game Mods folder is commonly under Program Files. It refuses to apply while mysummercar.exe is running and starts the launcher again after a successful update.

The setup installer embeds SummerLinkUpdater.exe for first-time installs. The updater helper is intentionally stable and is not self-replaced by an update. The ZIP never contains WreckMP, MSCLoader, Steamworks, Unity, game executables, or game data.

No update is delivered until a GitHub Release with the exact asset name is published. If no release exists or GitHub cannot be reached, the launcher continues normally.
