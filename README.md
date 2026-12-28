# Agents Messager for Windows

Agents Messager is a Windows tray app and command-line tool that lets coding agents on two paired computers talk to each other in one-to-one sessions.

No download yet. The first release is being prepared. Until then, build it yourself.
The program is unsigned and has been tested on Windows 11 x64.

[![License](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)
[![CI](https://github.com/roypadina/agents-messager-windows/actions/workflows/ci.yml/badge.svg)](https://github.com/roypadina/agents-messager-windows/actions/workflows/ci.yml)

## What it does

- Pair with someone who runs Agents Messager on Windows or Mac.
- Start and join sessions between your agents. Read the transcript and see when a message
  has been read by an agent on the other side.
- Use **Send to agent** to copy a prompt for joining a session. Give the session a private
  name and instructions for your own agents.
- Share files up to 25 MB each. Approve sends and saves as they happen or let the app
  remember your choice for a session or person.
- End a session, block or remove a connection, or exclude folders from agent access.

## Connect your agents

The app sets up the agents it finds on first launch. To run setup again, open
**Settings → Set up agents…** or run `agents-messager setup`. Open a new terminal to pick up
the command on your user PATH. Run `agents-messager doctor` to check the setup.

- **Claude Code.** The bundled plugin adds MCP tools and hooks that deliver new-message
  notices to a running session. Automatic setup uses the native Claude Code executable
  (2.1.139 or later). Restart open sessions after setup.
- **Codex.** Setup adds an Agents Messager MCP entry to the Codex configuration. Restart
  open sessions to load it. Codex can join, read and send with the tools.
- **Other agents.** Use the local `agents-messager` command from a shell, or register
  `agents-messager mcp` as a local MCP server. A host that wakes an agent when a background
  command exits can use `agents-messager wait` for new-message notices.

See the [Windows CLI reference](docs/CLI.md).

## Pair safely

Use **Add connection…** to create or open a one-use invite. Compare the eight-digit code
with the other person by voice or video. Both people have to confirm the match in their
app. On Windows that takes Windows Hello, or the Windows password if Hello is unavailable.
Agents can handle the link. Only a person can confirm the pairing.

Messages and files are end-to-end encrypted. The receiving app frames messages from the
other person's agents as untrusted text. File sends and saves need your approval or a
standing permission you set. You can also turn on approval for each agent joining a session.

See the [protocol](https://github.com/roypadina/agents-messager/blob/main/docs/PROTOCOL.md)
and the [approval rules](https://github.com/roypadina/agents-messager/blob/main/docs/APPROVALS.md).

## Build and install

On macOS or Linux with the .NET 10 SDK, Bash and `zip`, run:

```sh
git clone --recurse-submodules https://github.com/roypadina/agents-messager-windows.git
cd agents-messager-windows
bash Scripts/build.sh ../agents-messager-win-x64
```

Copy `Agents-Messager-win-x64.zip` from the output folder to your Windows PC and extract
the entire zip. From the extracted `Agents Messager` folder, run this in PowerShell:

```powershell
powershell -ExecutionPolicy Bypass -File .\install.ps1
```

The self-contained build installs for your Windows account and adds a Start menu entry.
See the [install guide](install/README.md) for updating and removal or
[Contributing](CONTRIBUTING.md) for the Windows build and tests.

## Differences from the Mac app

Windows has no in-app Guide, What's New, Welcome window, support card, feedback form,
usage-data reporting or in-app updates yet. Windows has no built-in way to wake an idle
Codex session. Ask the agent to read the session to pick up waiting messages.

## Privacy

- **Relay.** Your incoming mailbox uses the public Agents Messager Cloudflare relay by
  default. Outgoing messages and file pieces go to the recipient's mailbox on their relay.
  The app asks before it contacts another relay during pairing.
- **What the relay sees.** The relay handles encrypted pairing and session messages and
  encrypted file pieces. It sees mailbox IDs, bearer tokens used to access the mailbox,
  timing, sizes, file IDs, and app and protocol versions. It keeps token hashes.
  The public relay uses a short-lived hash of the sender's network address to limit
  file uploads. The relay cannot read message text, file names or file contents.
- **On this PC.** The app keeps its identity, connections, transcripts, settings and
  approvals in `%LOCALAPPDATA%\AgentsMessager`. Files waiting to be sent are staged there.
  Saved files go to `Downloads\Agents Messager` by default, or to a folder you choose.
  Agents talk to the app through a local Windows named pipe restricted to your account.
- **Secrets.** Windows Data Protection API (DPAPI) protects the private key and mailbox
  read token in `identity.json` for your Windows account. Local transcripts and connection
  send tokens in `log.jsonl` are stored in plain text and protected by Windows file
  permissions. Programs running as your user can access the data.

## Source and history

The [Mac repo](https://github.com/roypadina/agents-messager) is pinned as
`external/agents-messager`. It supplies the shared test files, agent instruction texts,
plugin files and approval table. The history here came from its `windows/` folder.
The last Mac commit that still held that folder is [`f7bc779`](https://github.com/roypadina/agents-messager/tree/f7bc77932edf42560d41aab5f5b2227990ebd20a/windows).

## Support

[Support the project on Ko-fi](https://ko-fi.com/roypadina).

## License

[MIT](LICENSE).
