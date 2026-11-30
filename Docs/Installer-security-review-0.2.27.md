# SummerLink installer security review — 0.2.27 candidate

Date: 2026-11-30
Status: built and locally tested; **not published as a release**

## Scope

The user supplied a VirusTotal report for `SummerLink-Setup-0.2.26.exe` showing 4/67 detections (Arctic Wolf, Bkav Pro, SecureAge and Symantec). The local 0.2.26 executable SHA-256 matched the supplied hash exactly. The report does not identify which behavior or embedded component caused the detections, so no root cause is claimed.

## Findings from 0.2.26

- Authenticode status: `NotSigned`.
- Windows file metadata had no product, company/project or description values.
- The setup manifest requests administrator privileges because it writes into the game's installation folder.
- On PCs without the matching embedded WreckMP package, the installer reads the Windows MachineGuid and, after a consent prompt, sends it over HTTPS to the WreckMP service to obtain a machine-specific package. The raw identifier is not written to the SummerLink setup log.
- Source review found registry reads (Steam install locations and MachineGuid), file extraction/copy/backup operations and shortcut creation. No `Process.Start`, service creation, scheduled task, startup Run key or registry write was found in `Installer/Setup.cs`.
- Microsoft Defender was unavailable on the development PC: WinDefend was stopped/disabled and the status query returned a general error. No local Defender scan can be claimed.

## Changes in 0.2.27 candidate

- Added descriptive Windows metadata: `SummerLink Setup`, `SummerLink Project`, product `SummerLink`, description and file/informational version.
- Replaced the full MSCLoader 1.4.2 archive resource with a curated package containing only `core64.pack`, `main_ref.pack`, `main_msc.pack` and `License.txt` — the four entries used by the current installer code.
- Excluded the unused nested `MSCLInstaller.exe` and other unused archive entries. The original official archive is SHA-256 pinned by `Build/PrepareMSCLoaderSubset.ps1` before the curated package is made.
- The curated package is SHA-256 pinned in `Installer/Setup.cs`.

## Build and verification

- Production file: `Build/Release/SummerLink-Setup-0.2.27.exe`
- File version: `0.2.27.0`
- Size: 34,390,528 bytes (2,258,432 bytes smaller than 0.2.26)
- SHA-256: `d61b8d0e5b351c886de3414d950dd1fe79abe11afcb5c465aad19672b0cd5f19`
- Windows file metadata checks: PASS.
- Curated MSCLoader resource inventory: PASS (exactly four expected entries; no nested installer executable).
- Network policy harness: PASS (HTTPS, explicit host/port allowlist, redirects disabled).
- Installer self-test in a temporary sandbox: PASS.
- Test log: `INSTALL_VERIFICATION=PASS`, `SELFTEST_NETWORK=NOT_USED`, `SELFTEST_MACHINE_IDENTIFIER=NOT_READ`, `SELFTEST_SAVE_FILES=NOT_TOUCHED`.
- Authenticode: still `NotSigned`.

## Remaining risks and release rule

- The installer remains unsigned. A project name in file metadata is descriptive provenance, not a cryptographic publisher identity.
- Administrator elevation and the optional third-party WreckMP network request remain because they are part of the current installation flow.
- The WreckMP custom download is structurally validated and transported over HTTPS, but the upstream service does not currently provide a vendor-signed manifest or a trusted per-download hash that SummerLink can independently verify.
- The 0.2.27 hash is new and has not been submitted to VirusTotal or the detecting vendors. Results for 0.2.24 or 0.2.26 do not apply to this binary.
- Do not publish 0.2.27 or update the website download manifest until its own scan is reviewed. If detections remain, submit the exact new sample to each detecting vendor for review. A 0/xx result is evidence, not a guarantee.
