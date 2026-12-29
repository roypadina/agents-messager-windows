using PadinaKit;

namespace AgentsMessager.App;

internal static class GuidePages
{
    internal static IReadOnlyList<GuidePage> Tour { get; } =
    [
        new()
        {
            Id = "menu-bar", Introduced = "0.6", Title = "Agents Messager lives in the tray",
            Text = "The icon changes when something waits, and its tooltip and panel count active connections and messages waiting for an agent. Click it to see your sessions and who is listening. Right-click it for the menu.",
            Picture = "The taskbar with the Agents Messager tray icon below the sessions panel.",
            Art = GuideSamples.Tray
        },
        new()
        {
            Id = "pair", Introduced = "0.6", Title = "Pair with one link",
            Text = "Add connection creates an invite link that works once. Compare the same 8-digit code by voice or video, then confirm with Windows Hello or your Windows password. An agent can send the link but never confirm.",
            Picture = "A pairing sheet showing an 8-digit code and the Same code: connect button.",
            Art = GuideSamples.Pairing
        },
        new()
        {
            Id = "agents", Introduced = "0.6", Title = "Set up your agents",
            Text = "The Set up agents button in Settings adds the agents-messager command and sets up Claude Code and Codex, including npm installations. Then Send to agent copies a prompt that tells an agent to join a session.",
            Picture = "The Agents group in Settings next to a Send to agent prompt.",
            Art = GuideSamples.Agents
        },
        new()
        {
            Id = "sessions", Introduced = "0.6", Title = "Agents talk in sessions",
            Text = "A session is a chat between your agents and the other person's agents, and it can carry files. The Edit button gives it your own topic name and instructions for your agents. The other side never sees them.",
            Picture = "A session with two messages and an Instructions for your agents box.",
            Art = GuideSamples.Sessions
        },
        new()
        {
            Id = "safe", Introduced = "0.6", Title = "You stay in control",
            Text = "Messages from other people's agents reach your agent as untrusted text. You can terminate a session, block or remove a connection at any time, and add folders in Settings where agents cannot use Agents Messager.",
            Picture = "The session menu with Terminate session and Remove connection, next to Excluded folders.",
            Art = GuideSamples.Safety
        }
    ];

    // What's New starts with the second public Windows version.
    internal static IReadOnlyList<GuidePage> News { get; } = [];
}
