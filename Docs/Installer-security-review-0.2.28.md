# SummerLink installer security review — 0.2.28 candidate

Date: 2026-11-30
Status: in local build and testing; **not published as a release**

## Why this revision exists

The user supplied a fresh VirusTotal report for `SummerLink-Setup-0.2.27.exe`: 2/67 detections (Bkav Pro `W32.Malware.2F60A1AE` and SecureAge `Malicious`). Arctic Wolf and Symantec no longer detected 0.2.27. The 0.2.27 SHA-256 matched the local build. These detections remain unclassified until the vendors review the exact sample.

## Additional component investigation

The 0.2.27 installer embedded the official WreckMP 0.2.15 archive. Its six exact entries and SHA-256 values were inventoried:

- `0Harmony.dll`: `e271d22a7c32bfca105d0e471c04eee14eec6142d37a30cd73cb7d32c7d1dd0f`
- `WreckMP`: `61768ccf07e8f0bbce85bb8cea49367fdc03383adb6914997437878bd8ba0bd3`
- `WreckMP.Preloader.dll`: `833a1e1493ac70237bb0727ca61dbb43bb5694e23fe029ee3ab13f8a5133247e`
- `discord_game_sdk.dll`: `527768710ddb0953fce5eb1700c2566b6451135d76f1d0610b63907cd5ba94c5`
- `opus.dll`: `984a29026f0db9dc0ab7d05d649a3bd6cebfe94460bc8ba1720903bf0edb75a7`
- `winhttp.dll`: `cf9dd372ca0ddbe01153502c49f8f756197bb260001792fe766f6c0242dc7fc0`

The exact Discord Game SDK hash appears in public analysis of other game distributions. Public Triage analyses gave that component low scores (1/10 in the retrieved sample). This supports that the DLL is a reused third-party component, not a SummerLink-created binary; it is not a clean bill of health for the entire installer.

The exact `winhttp.dll` hash appears in a public mod-loader archive and is identified there as UnityDoorstop 3.4.0. The installer source independently confirms that this WreckMP-supplied Doorstop 3.x proxy is never installed: it explicitly skips it and retains the Doorstop 4.x installed by MSCLoader. The installer therefore does not need this entry in its embedded archive. The Doorstop 4.x file extracted from the pinned MSCLoader 1.4.2 package has SHA-256 `8c6cdbc38836dee87e3368f5de1994d7c0ccebf29e4ce7aba3c0981f9375412c`; the legacy WreckMP Doorstop 3.4.0 file has SHA-256 `cf9dd372ca0ddbe01153502c49f8f756197bb260001792fe766f6c0242dc7fc0`.

## Changes in the 0.2.28 candidate

- The embedded WreckMP archive is curated to exactly five entries: `0Harmony.dll`, `WreckMP`, `WreckMP.Preloader.dll`, `discord_game_sdk.dll`, and `opus.dll`.
- The unused legacy `winhttp.dll` / Doorstop 3.x proxy is excluded from the installer resource.
- The official source archive remains SHA-256 pinned (`a318bc056feaa0772fb4710608e99fb5564d4d08f71858d6d73119e52d272a6b`) before curation.
- The curated archive is reproducibly generated and pinned in the installer (`a36d4b1ab736cfda67183fc6ea1099097ae725cec5e85d075b759e3d5fb4791e`).
- The installer validator accepts five entries only for the pinned embedded package. The remote custom WreckMP package path continues to require and validate all six original entries, including `winhttp.dll`; it is still skipped during installation.
- The `InstallRuntimePackage` method now requires the five files actually deployed and treats `winhttp.dll` as optional. This preserves compatibility with the official six-entry remote package and the five-entry embedded package.

## Build and verification

- Production file: `Build/Release/SummerLink-Setup-0.2.28.exe`
- File version: `0.2.28.0`
- Size: 34,372,096 bytes (18,432 bytes smaller than 0.2.27)
- SHA-256: `7478ce29295ba7880d1c9a8f33a3304c695aa25bca2b7c6f24289c3f5b22447e`
- Windows metadata checks: PASS (`SummerLink Setup`, `SummerLink Project`, product `SummerLink`, version `0.2.28`).
- Deterministic archive-preparation helper: PASS; both official source archives and curated archive hashes verified.
- Minimal MSCLoader resource: PASS (four required entries; no nested `MSCLInstaller.exe`).
- Minimal WreckMP resource: PASS (five required entries; no legacy `winhttp.dll`).
- Strict remote package validation: PASS against the original official six-entry WreckMP archive.
- End-to-end sandbox installation: PASS; all five WreckMP runtime files installed.
- Doorstop verification: PASS; MSCLoader Doorstop 4.x hash preserved, WreckMP Doorstop 3.4.0 hash excluded.
- Network-policy harness: PASS (HTTPS, explicit host/port allowlist, redirects disabled).
- Full project smoke tests: PASS (135 protocol checks + 11 launcher IPC checks).
- Self-test confirms no network request, MachineGuid access or save-file changes.
- Authenticode: `NotSigned`.

## Remaining limitations

- Authenticode remains `NotSigned`. File metadata identifies the project but does not cryptographically authenticate the publisher.
- The installer still requires administrator privileges to modify the game directory.
- On machines requiring a per-machine WreckMP package, the existing consent prompt, HTTPS host/port allowlist, bounded download and structural validation remain in force. The downloaded package still includes six files, as required by the upstream runtime distribution.
- Removing unused embedded content is a reduction in attack surface and package contents, not proof that Bkav or SecureAge will clear the detection.
- Do not publish 0.2.28 until its own VirusTotal scan and vendor review are considered. The 0.2.27 result does not apply to the new binary.

## VirusTotal result for 0.2.28 — 2026-11-30

The user supplied a new VirusTotal analysis for the exact local 0.2.28 SHA-256 above. Result: **2/67 detections**. Bkav Pro reports `W32.Malware.17EC0A93`; SecureAge reports `Malicious`; the other 65 engines report no detection or could not process/timeout. The previous 0.2.27 analysis also showed 2/67 (Bkav `W32.Malware.2F60A1AE` and SecureAge `Malicious`). The Bkav label changed, but the number of detecting vendors did not. This does not establish whether the finding is a false positive or identify a root cause.

Vendor follow-up channels:

- SecureAge's official false-positive form is limited to 30 MB. The 0.2.28 executable is 34,372,096 bytes, so the official support channel `catchpulse@secureage.com` should be asked for an alternate secure submission method. The false-positive form is available at `https://uav.secureage.com/falsepositive/index.php`.
- Bkav's official website lists `bkav@bkav.com` as its contact email. Its public instructions for uploading samples through the Bkav Pro submission page are for licensed customers, so the general contact should be asked for an appropriate review route if the sender does not have a Bkav Pro license.

## Code-signing eligibility review

SignPath Foundation advertises free code signing for qualifying open-source projects, but its current policy requires an OSI-approved license for all components and excludes proprietary code. The repository's current `LICENSE` is a custom restrictive freeware license and explicitly says that SummerLink is not open source under OSI-approved terms. The project therefore does **not** currently qualify under those published conditions. Relicensing is a maintainer decision with legal and third-party-license implications; do not change the repository license solely to pursue signing without a deliberate review of ownership and all bundled dependencies.
