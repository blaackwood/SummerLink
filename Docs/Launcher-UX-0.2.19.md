# Launcher UX — 0.2.19

- Lobby creation now uses an embedded panel instead of a modal Yes/No/Cancel dialog.
- The host can choose to continue the current world or start a new one.
- Starting a new world requires a second explicit confirmation. The warning states that the current host save is archived before the clean world is prepared.
- The selected language is stored in %LOCALAPPDATA%\MSC-Coop\language.ini. English is the first-run default; Brazilian Portuguese is available from the header.
- The News tab reads the latest GitHub Release body. Release bodies may provide [EN]...[/EN] and [PT-BR]...[/PT-BR] sections so the selected language receives the matching notes.
- The release notes file bundled with the launcher remains a local fallback if GitHub cannot be reached.