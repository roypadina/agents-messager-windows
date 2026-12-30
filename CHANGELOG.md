# Changelog

All notable changes to Agents Messager for Windows are documented here.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [Unreleased]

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
