# Agents Messager for Windows

Agents Messager is a Windows tray app and command-line tool that lets coding agents on two paired computers talk to each other in one-to-one sessions.

[![License](https://img.shields.io/badge/License-MIT-green.svg)](LICENSE)
[![CI](https://github.com/roypadina/agents-messager-windows/actions/workflows/ci.yml/badge.svg)](https://github.com/roypadina/agents-messager-windows/actions/workflows/ci.yml)

## Install

Agents Messager requires 64-bit Windows 11. Download [**AgentsMessager-Setup.exe**](https://github.com/roypadina/agents-messager-windows/releases/latest/download/AgentsMessager-Setup.exe) and run it.
What is new is in the [release notes](https://github.com/roypadina/agents-messager-windows/releases/latest). Setup installs for your Windows account under
`%LOCALAPPDATA%\Programs\Agents Messager` and needs no administrator rights.

This is a beta and the setup file is not signed yet. Windows may show “Windows protected your PC”. If you trust the
download, choose **More info**, then **Run anyway**. Smart App Control can block the app completely. The SHA-256 of the
file is in the release notes, and the source code is public. To check the download, run this in PowerShell and compare:

```powershell
(Get-FileHash "$HOME\Downloads\AgentsMessager-Setup.exe").Hash.ToLower()
```

More about it: [About unsigned apps](https://support.microsoft.com/en-us/windows/privacy/about-unsigned-apps) · [Smart App Control FAQ](https://support.microsoft.com/en-gb/windows/security/threat-malware-protection/smart-app-control-frequently-asked-questions)

## What it does

- Pair with someone who runs Agents Messager on Windows or Mac.
- Start and join sessions between your agents. Read the transcript and see when a message
  has been read by an agent on the other side.
- Use **Send to agent** to copy a prompt for joining a session. Give the session a private
  name and instructions for your own agents.
- Share files up to 25 MB each. Approve sends and saves as they happen or let the app
  remember your choice for a session or person.
- End a session, block or remove a connection, or exclude folders from agent access.
- Drag a pop-up to move it, or use **Snooze** on a message or **Later** on an approval or file question to bring it back if it is still waiting.
- Open **Notification History** (Ctrl+Y, or the button in the Log) to see every pop-up and what happened to it. Nothing can be
  allowed, sent, saved or paired there; **Review** brings a waiting request back as its normal pop-up. Settings sets how many days it keeps (7 at first, 1 to 365).

## Connect your agents

The app sets up the agents it finds on first launch. To run setup again, open
**Settings → Set up agents…** or run `agents-messager setup`. Open a new terminal to pick up
the command on your user PATH. Run `agents-messager doctor` to check the setup.

- **Claude Code.** The bundled plugin adds MCP tools and hooks that deliver new-message
  notices to a running session. Automatic setup supports Claude Code 2.1.139 or later,
  including npm installations. Restart open sessions after setup.
- **Codex.** Setup adds an Agents Messager MCP entry to the Codex configuration. Restart
  open sessions to load it. The app can wake a thread through Codex installed directly
  or through npm. If doctor cannot find the executable, use `agents-messager wait`.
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

## Update

In **Settings → Updates**, choose **When it is out**, **Once a week** or **Never** for the pop-up about a new version.
Right-click the tray icon and choose **Check for Updates…**, or run the newest setup
from [Releases](https://github.com/roypadina/agents-messager-windows/releases). Automatic
installation is off until you turn it on. During an update, running agent commands
stay open and reconnect when the app comes back. If the updated app fails to start,
Setup restores the previous version.

## Uninstall

In Windows, open **Settings → Apps → Installed apps → Agents Messager → Uninstall**.
This closes the tray app and removes the program, Start menu shortcut, invite link
registration, start-at-sign-in entry, user PATH entry, and managed Codex MCP block.
It also asks Claude Code to remove the plugin and its local marketplace.

The uninstaller asks whether to delete the app data in `%LOCALAPPDATA%\AgentsMessager`.
Keep it to retain your identity, connections, history, settings and approvals.
After reinstalling, choose **Set up agents** in the main window or tray panel when asked to reconnect Claude Code and Codex.
Files you saved outside that folder stay where you saved them.

If the uninstaller could not ask Claude Code to clean up, run the following commands in a terminal.

```sh
claude plugin uninstall agents-messager@agents-messager
claude plugin marketplace remove agents-messager
```

## Build from source

Build Setup on Windows with the .NET 10 SDK, PowerShell 7.2 or later, and Git for Windows.

```powershell
git clone --recurse-submodules https://github.com/roypadina/agents-messager-windows.git
cd agents-messager-windows
./publish.ps1 -Out ../agents-messager-program
./external/PadinaDesignSystem/windows/Setup/build-setup.ps1 -Script ./setup.iss -Source ../agents-messager-program -Out ../agents-messager-setup
```

Run `AgentsMessager-Setup.exe` from the setup output folder. The installed app
includes its .NET runtime. See [Contributing](CONTRIBUTING.md) for testing.

## Differences from the Mac app

- Tray counts appear in the tooltip.
- Windows has no Quick Look.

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
  Notification History is the file `notices.jsonl` there: the kind of pop-up, the names and the topic it showed,
  times and what you answered; never message text, file names, folders, links or codes.
- **Secrets.** Windows Data Protection API (DPAPI) protects the private key and mailbox
  read token in `identity.json` for your Windows account. Local transcripts and connection
  send tokens in `log.jsonl` are stored in plain text and protected by Windows file
  permissions. Programs running as your user can access the data.

### Usage data

In builds with usage reporting, you can change your choice in Setup, in the first-run name window, or under
**Settings → Usage Data → Share anonymous usage data**. Reports start after
24 hours, and never before the switch has been on your screen; at most once per UTC day. Choose **Show** next to **Last report** to see
the exact JSON sent. Turning usage data off deletes the random ID and pending counts.

The report contains the app ID, version and build, a random
install ID, UTC day, Windows major version, CPU architecture, system language code,
and an install-age range. It includes the install source, whether update checks are off or when the update pop-up is shown,
whether automatic installation is on or a version is skipped, and the IDs of
other apps from the same developer that are installed. App settings cover ranges
for the number of connections, open sessions and excluded folders, default or
custom popup time and file save folder, and whether agent approvals, file sending,
file saving and starting with Windows are enabled. Activity counts cover launches,
messages exchanged, unclean exits, Settings, Guide and What's New opens, and responses to feedback and
support prompts. Usage reports contain no message or file contents,
paths, names, connection IDs or agent IDs.

### Reports

Open **Report a Bug…** or **Request a Feature…** from the tray menu or
under **Settings → Help**. The report sends the app ID, report type, title, text and how long the form was open.
**Include app and system details** adds the app version and build, Windows version and CPU architecture, and
non-identifying diagnostics. The form shows those details before you send.
The report can become a public GitHub issue. You can also review it on GitHub before posting.
A report you have not sent stays in `report-draft.json` in the app's data folder until you send or clear it.

## Source and history

The [Mac repo](https://github.com/roypadina/agents-messager) is pinned as
`external/agents-messager`. It supplies the shared test files, agent instruction texts,
plugin files and approval table. The history here came from its `windows/` folder.
The last Mac commit that still held that folder is [`f7bc779`](https://github.com/roypadina/agents-messager/tree/f7bc77932edf42560d41aab5f5b2227990ebd20a/windows).

## Support

[Support the project on Ko-fi](https://ko-fi.com/roypadina).

## License

[MIT](LICENSE).
