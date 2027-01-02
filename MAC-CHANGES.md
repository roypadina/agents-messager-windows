# Changes in the Mac app, and what happens with them here

One line for each change in the [Mac app](https://github.com/roypadina/agents-messager) since the first Windows version, and for each known gap.
The maintainer decides which changes come to Windows. The Twin workflow lists the changes that have no answer, and is red when the
pin `external/agents-messager` has passed one. States: `to do`, `done` and the commit here, `not for Windows:` and the reason, `no answer yet`.

| What | Mac | Date | State |
|---|---|---|---|
| Pairing shows its full sheet at once; Windows shows a card with Review first | – | 2026-12-28 | not for Windows: the card needs only one more click |
| Numbers beside the icon; Windows shows them in the tooltip | – | 2026-12-28 | not for Windows: the tooltip shows them |
| Quick Look for files; Windows has its own preview | – | 2026-12-28 | not for Windows: the app has its own preview |
| The built-in wake adapter for Ghostex | – | 2026-12-28 | not for Windows: there is no Ghostex on Windows |
| Waking an idle Codex that was installed with npm | – | 2026-12-28 | done `c655eb8` |
| A history that cannot be read stops the start | `367f1be` | 2026-12-29 | done `5020dde` |
| Version numbers and release texts of 0.6.1 | `f0cf36c` | 2026-12-29 | not for Windows: only the Mac app's version, texts and pictures |
| A typed report (bug or feature request) is back after a quit, an update or a crash | `6abca9e` | 2026-12-29 | done `2349ce9` |
| The generated Windows text for Codex agents says that the app wakes them | `47ff0e9` | 2026-12-30 | done `c655eb8` |
| Setup waits at most 10 seconds for the rest of Claude Code's output | `91ba419` | 2026-12-30 | done `50dbcc6` |
| The first-run window includes the switch for sharing anonymous usage data | `93de212` | 2026-12-30 | done `df8ab9e` |
| Version numbers and release texts of 0.6.2 | `e61f473` | 2026-12-30 | not for Windows: only the Mac app's version, texts and pictures |
| Settings say when the pop-up about a new version comes (when it is out, once a week, never); a found version always shows in the menu and Settings, with the changes of every missed version; pop-ups can be moved and snoozed | `bfed9a6`, `0c35702`, `ef162dc`, `b8c8f46` | 2026-12-31 | done `1f45f92` |
| Version number, release texts and an older changelog cleaned up for 0.7.0 | `1bfeee4`, `9cf0d46` | 2026-12-31 | not for Windows: the Mac app's own |
| Notification History: a window with every pop-up and card and what happened to it; nothing can be allowed, sent, saved or paired from it, Review brings back the normal card; days to keep; clearing a session clears its notifications. The second step "every agent" closes when a warning comes up for the same request | `04a2651` | 2027-01-02 | done `d2c82f9` |
| What you allow counts only for the agent session that asked and for what its card showed: after `/clear` the open question ends and is asked again, and a yes is refused when a warning came up since. The Mac's notification history also leaves out the folder of an unnamed agent, as Windows already did | `a0280d0` | 2027-01-02 | done `018bc59` |
| An approval the agent has not used yet counts after a broken connection only when the same session is back within a minute; threads that share one session name ask for themselves; a double click on Save does not reach Save Anyway | `8c452d9` | 2027-01-02 | done `aa9f78c` |
