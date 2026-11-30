# SummerLink installer security review — 0.2.26

Date: 2026-11-30
Status: locally built and tested; **not published as a release**.

## Why this review exists

The VirusTotal report supplied for SummerLink-Setup-0.2.24.exe showed 5/67 detections (Arctic Wolf, Bkav Pro, Elastic, SecureAge, and Symantec). That result does not establish whether the detections are true positives or false positives. It also does not apply to a different binary.

## Changes in 0.2.26

- The self-test path uses only the embedded WreckMP package. It does not read the Windows MachineGuid and does not initiate network requests.
- A normal installation that needs a per-machine WreckMP package displays a consent prompt before the external package request. The prompt explains that the Windows MachineGuid is sent to the WreckMP service over HTTPS, not to SummerLink.
- The installer records that a transfer was attempted, but never writes the raw MachineGuid to its log.
- Network requests are restricted to HTTPS on the configured WreckMP hosts and ports (maceeiko.dev:2443 and mcos.b-cdn.net:443). Automatic redirects are disabled.
- The version response is bounded to 128 characters. Package downloads are capped at 120 MiB and rejected if empty or truncated.
- The downloaded/embedded WreckMP ZIP must contain exactly six expected entries. Each entry has a size range and total expanded size cap; each DLL must have a valid PE header. The installer fully reads every entry, calculates its SHA-256, and writes those digests to the local setup log.
- The embedded MSCLoader archive and embedded WreckMP archive remain pinned to SHA-256 values in the installer source.

## Important remaining limitations

- The per-machine WreckMP package downloaded from the third-party service does not currently have a vendor-signed manifest or a trusted, per-download SHA-256 value that SummerLink can independently verify. Structural checks and HTTPS reduce risk, but they do not prove the downloaded payload's origin if the upstream service is compromised.
- The installer still requests administrator privileges because it modifies files in the My Summer Car installation directory.
- The installer is not Authenticode-signed. Windows may therefore show an unknown-publisher or SmartScreen warning.
- The five detections on 0.2.24 have not been attributed to a specific embedded component or installer behavior. The 0.2.26 file must be submitted as a separate sample and reviewed by the vendors before we can describe it as clean.
- No local Microsoft Defender scan was completed during this review because the Defender status command returned service error 0x800106ba on the development PC.

## Verification performed

- Production installer compiled as SummerLink-Setup-0.2.26.exe.
- File version: 0.2.26.0.
- Size: 36,648,960 bytes.
- SHA-256: 74c895f2ded4d4eaa0b831c8b949228e3db01e07688ba8afb00563e3147204ea.
- PE icon resource and setup-window icon loaded successfully.
- Network-policy harness passed: allowed HTTPS host/port accepted; HTTP, unapproved hosts, and wrong ports rejected; automatic redirects disabled.
- End-to-end self-test passed in a temporary sandbox. It recorded INSTALL_VERIFICATION=PASS, SELFTEST_NETWORK=NOT_USED, SELFTEST_MACHINE_IDENTIFIER=NOT_READ, and SELFTEST_SAVE_FILES=NOT_TOUCHED.
- Embedded MSCLoader and WreckMP archive hashes matched the pinned source values.

## Release rule

Do not replace the public 0.2.24 release or update the website download link until the 0.2.26 installer has a fresh VirusTotal report and the flagged vendors have been given the opportunity to review the sample. A 0/xx result is useful evidence, not a guarantee.