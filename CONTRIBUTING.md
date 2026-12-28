# Contributing to Agents Messager for Windows

Thanks for your interest! Bug reports, feature ideas, docs and code are all welcome.

## Ground rules

- Submit changes to `main` by pull request for the maintainer to review.
- Be respectful. See the [Code of Conduct](CODE_OF_CONDUCT.md).
- Keep changes focused. One logical change per PR, smallest diff that solves it.
- Report security problems privately. See [SECURITY.md](SECURITY.md).
- Old and new versions must keep working together. Read the compatibility rule in
  [AGENTS.md](AGENTS.md) before changing the wire, the relay, the CLI, MCP or stored data.

## Getting started

Use **Windows 11 x64** and the **.NET 10 SDK** for the full build and test suite.
From PowerShell:

```powershell
git clone --recurse-submodules https://github.com/roypadina/agents-messager-windows.git
cd agents-messager-windows
dotnet build AgentsMessager.slnx
tests/Core/bin/Debug/net10.0/AgentsMessager.Core.Tests.exe --no-progress
tests/App/bin/Debug/net10.0/AgentsMessager.App.Tests.exe --no-progress
tests/Windows/bin/Debug/net10.0-windows10.0.19041.0/AgentsMessager.Windows.Tests.exe --no-progress
```

## Build and test Setup

Use PowerShell 7.2 or later and Git for Windows on a Windows 11 x64 PC.

```powershell
./publish.ps1 -Out ../agents-messager-program
./external/PadinaDesignSystem/windows/Setup/build-setup.ps1 -Script ./setup.iss -Source ../agents-messager-program -Out ../agents-messager-setup
```

`publish.ps1` also runs on macOS with PowerShell, Bash and the .NET 10 SDK.
Compile and run Setup on Windows. Use a version such as `1.0.1` with `-Version` to
build the app, command and Claude plugin at the same version. From-source builds
omit the update feed and reporting endpoint by default.

The Windows app workflow builds Setup and tests a signed feed with a throwaway key.
It also runs the agent update test in its own runner. You can run the same commands
on a fresh Windows 11 test machine with an interactive desktop.

```powershell
./tests/Setup/setup-tests.ps1
./tests/Setup/agents-through-update.ps1 -Out ../agents-messager-setup-test
```

The test uses the current Windows account's install folder, PATH, Start menu and
Installed apps. Logs are in the output folder's `logs` directory. The Test build
workflow creates a setup with an optional test feed, public key and feedback endpoint.

## Layout

- `src/Core` has the engine, pairing, relay client, local agent pipe, MCP server, hooks and agent setup.
- `src/Cli` builds the `agents-messager` command. `src/AppModel` has the app logic, and
  `src/App` is the WPF tray app, main window and Settings.
- `tests/Core` covers the engine and command, `tests/App` covers app logic, and
  `tests/Windows` covers Windows integration and WPF.
- `external/agents-messager` supplies shared files from the Mac repo, including test vectors
  and the Claude Code plugin. `external/PadinaDesignSystem` supplies WPF controls and the
  shared kit for setup, updates, guide, reports and usage data.
- `setup.iss` describes the Windows installation. `tests/Setup` exercises migration,
  update, rollback and uninstall with agent commands still running.

## Workflow

1. Fork and branch with `git checkout -b feat/my-thing`.
2. Make your change, run the tests and try it in the Windows app where applicable.
3. Match the surrounding style and keep unrelated changes out.
4. Update the README and the changelog's `[Unreleased]` section for user-visible changes.
5. Open a pull request against `main`. CI must pass and the maintainer must approve.

## Commit messages

Use [Conventional Commits](https://www.conventionalcommits.org), such as
`feat: ...`, `fix: ...` or `docs: ...`.

## Feature requests and bugs

- **Feature requests.** Search the [open requests](https://github.com/roypadina/agents-messager-windows/issues?q=is%3Aissue+is%3Aopen+label%3Aenhancement) and add a reaction if yours is already there. Otherwise, [open a request](https://github.com/roypadina/agents-messager-windows/issues/new?template=feature_request.yml) and say what you are trying to do.
- **Bugs.** Use the [bug report form](https://github.com/roypadina/agents-messager-windows/issues/new?template=bug_report.yml).
- **Ko-fi supporters.** You can add your Ko-fi name to put your request at the front of the queue. Timing and scope still depend on the change.
- **Bigger changes.** Open an issue before the PR so we can agree on the shape. Small, focused PRs can come straight in.
- Replies are best effort.
