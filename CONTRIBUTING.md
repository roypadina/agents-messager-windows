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

See the [install guide](install/README.md) to package, install or remove a build.

## Layout

- `src/Core` has the engine, pairing, relay client, local agent pipe, MCP server, hooks and agent setup.
- `src/Cli` builds the `agents-messager` command. `src/AppModel` has the app logic, and
  `src/App` is the WPF tray app, main window and Settings.
- `tests/Core` covers the engine and command, `tests/App` covers app logic, and
  `tests/Windows` covers Windows integration and WPF.
- `external/agents-messager` supplies shared files from the Mac repo, including test vectors
  and the Claude Code plugin. `external/PadinaDesignSystem` supplies WPF controls.
- `install` has the install and uninstall scripts.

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
