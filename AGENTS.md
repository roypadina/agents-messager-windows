# For coding agents

Agents Messager for Windows is the C# and WPF twin of the Mac menu-bar app.
See [CONTRIBUTING.md](CONTRIBUTING.md) for setup and layout.

On Windows 11 x64 with the .NET 10 SDK and the submodules checked out, run:

```powershell
dotnet build AgentsMessager.slnx
tests/Core/bin/Debug/net10.0/AgentsMessager.Core.Tests.exe --no-progress
tests/App/bin/Debug/net10.0/AgentsMessager.App.Tests.exe --no-progress
tests/Windows/bin/Debug/net10.0-windows10.0.19041.0/AgentsMessager.Windows.Tests.exe --no-progress
```

On a Windows CI runner, `tests/Agents/agents.ps1` checks npm agent setup and CLI calls from four shells. It refuses to run anywhere else. Never run a copy or a part of it elsewhere: by name it finds the real app. `tests/Agents/refusal.ps1` checks the refusal and is safe on every system.

Installation and updates use the shared [Windows kit](external/PadinaDesignSystem/windows/KIT.md).
Keep the installed app folder and the CLI path in it stable. The running app may close
during an update. The MCP server, hook waiter and CLI waiter must survive and reconnect,
including after rollback. See [Contributing](CONTRIBUTING.md#build-and-test-setup).

The [Mac repo's compatibility rule](https://github.com/roypadina/agents-messager/blob/main/AGENTS.md#compatibility-permanent-rule)
applies here too. Keep old and new versions working in both directions across peer
messages, relays, local APIs and stored data. Make additive changes, ignore unknown
fields and kinds, and use new behavior only when the peer supports it.

Keep the app generic. Use settings for personal setups and keep personal paths,
account names and project folders out of code, defaults and docs.

This is a public repo. Keep credentials, private data and personal paths out of the
repo, including tests and vectors. Use made-up data.

A change to what the app decides, stores or says is done when both repos have it. The Mac repo is the source of the shared files (`shared.txt`): change them there, never inside the submodule. Order: 1. Mac commit. 2. Here: move the pin (`external/agents-messager`), change the C# code, run the tests, push. A fix that starts here: push it, bring it to the Mac repo, then set `twin-seen` there. Every Mac change gets a line in [MAC-CHANGES.md](MAC-CHANGES.md) before the pin passes it: `to do`, `done` or `not for Windows`. The maintainer decides; ask, never answer for them. A change here that the Mac does not need: move `twin-seen` there and say why in the commit.

The `Twin` workflow is red when shared files have moved on or the pin has passed a change without an answer. Its run summary lists
the Mac changes that have no answer, and it opens one issue labelled `twin` when a change has waited for a day. When Windows cannot follow at once,
note the gap in [Differences from the Mac app](README.md#differences-from-the-mac-app).

`vectors/csharp/wire.json` is the one shared file written here. Run the C# tests
with `AM_WRITE_VECTORS=1`, commit the file in the Mac repo, then move the pin.

`src/Core/AgentInstructions.cs` is made by the Mac repo's `Scripts/gen-agent-instructions.sh`.
Run `external/agents-messager/Scripts/gen-agent-instructions.sh <temp folder> .` after the
pin moved. Never edit it by hand.
