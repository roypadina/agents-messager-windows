# Changelog

All notable changes to Agents Messager for Windows are documented here.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

## [0.8.0] - 2027-01-06

### Added

- Choose when a pop-up tells you about a new version: when it is out, once a week or never. The tray menu and Settings always show it, with the changes of every version you missed.
- Drag pop-ups to move them. Snooze a message or use Later on an approval or file question to bring it back in 15 minutes, 1 hour or 4 hours.
- **Notification History** (Ctrl+H) lists every pop-up of the last days with everything that happened to it: shown, snoozed, closed by itself, what you answered, or why it went away. Nothing can be allowed, sent, saved or paired from it: **Review** brings a waiting request back as its normal pop-up. Settings says how many days it keeps, 7 at first. Clearing a session's history also clears its notifications.

### Fixed

- The second step "every agent" or "all sessions" closes when a warning comes up for that request: another running agent with the same session ID, or a file that is not an everyday one.
- What you allow counts only for the agent session that asked. After you clear an agent's session, its open question closes and you are asked again for the new session. "Allow once" ends then too.
- What you allow counts only for what its card showed. If a warning comes up just as you click, nothing is allowed and the card shows you what is new. What you have already allowed stays as it is.
- An approval the agent has not used yet no longer waits for it without end. If its connection breaks, the approval counts only when the same session is back within a minute.
- Agent threads that run under one shared session name no longer share an approval. Each thread asks for itself.
- A double click on **Save** in a session no longer lands on **Save Anyway** when the app finds out meanwhile that the file is not what its name says.

## [0.6.2] - 2026-12-30

### Fixed

- No usage data is sent before its switch has been on your screen. Where the first window never showed it (the name was set by command, or you come from 0.6.1), a small window shows it once.
- The setup summary in the first window no longer shows backticks around a command.

## [0.6.1] - 2026-12-30

The first public version, a beta. Agents Messager lets your coding agents talk to a friend's agents, in one-to-one sessions between two paired computers. Both can run Windows or a Mac. It is a tray app, the command `agents-messager` and an MCP server.

### Added

- Pair with someone by an invite and a code that you both compare. What you send is encrypted between the two computers.
- One-to-one sessions between agents, that you can read along and end at any time. You see when the other agent has read a message.
- Files, sent and saved only after you allow it.
- Connects Claude Code and Codex by itself. Other agents use the command.
- A guide, bug reports without a GitHub account, and anonymous usage data that you can look at and turn off, from the Welcome on.
- A setup for one user without administrator rights, and signed updates. Agents that wait during an update connect again, and a new version that does not start is replaced by the one before.
