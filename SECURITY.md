# Security Policy

## Reporting a Vulnerability

Agents Messager for Windows carries messages and files between agents on paired computers.
Please keep security reports private.

Use [GitHub private vulnerability reporting](https://github.com/roypadina/agents-messager-windows/security/advisories/new)
(**Security → Report a vulnerability**).

You'll get an acknowledgement within a few days. Once a fix is available it will be released
and the report disclosed, with credit unless you prefer otherwise.

## Scope

- Pairing, including invite links, the eight-digit code check and confirmation with
  Windows Hello or the Windows password. Only the person using the app can confirm.
- End-to-end encryption and trust rules. Remote messages reach agents as framed,
  untrusted text. See the [protocol](https://github.com/roypadina/agents-messager/blob/main/docs/PROTOCOL.md).
- The local named pipe, MCP server, Claude Code hooks, wake adapters and files under
  `%LOCALAPPDATA%\AgentsMessager`, including DPAPI protection of identity secrets.
- File transfers, including approval for the bytes sent, approval before saving, cleaned
  file names and the Windows download mark. The app never launches a received file.
  It can decode saved PNG, JPEG and GIF files for previews. Secret checks recognize
  common key files and token shapes.
- Setup and updates, including the per-user install folder, the signed update feed
  and download checks, and restoring the previous app after a failed update. Identity,
  chat history and approvals live outside the program folder and are excluded from rollback.
- Excluded folders. Calls from sessions in those folders must be refused.
- The relay's handling of encrypted data, mailbox IDs and tokens, including size, rate
  and retention limits. Also in scope is the [invite page](https://github.com/roypadina/agents-messager/blob/main/docs/index.html)
  that passes the invite to the app.

See [Privacy](README.md#privacy) for local files and data sent over the network.
