using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using PadinaKit;

namespace AgentsMessager.App;

internal static class Cleanup
{
    internal const string ClaudeWorker = "--cleanup-claude";
    private const string CodexPart = "the Codex entry";

    private static Setup InstallSetup(string exe)
    {
        var market = Path.Combine(Path.GetDirectoryName(Home.Resolved(exe))!, "claude-marketplace");
        return new Setup(binary: Path.Combine(market, "plugin", "bin", "agents-messager.exe"), marketplace: market);
    }

    internal static int Run(string exe, string title)
    {
        var part = CodexPart;
        try
        {
            // Setup has already waited for the app to quit. Codex can be locked: handle it first.
            var setup = InstallSetup(exe);
            void Removed() => AutoSetup.NoteUninstall();
            if (!setup.UninstallCodex(ownCopyOnly: true, removed: Removed).Ok) return Stopped(part);
            part = "the PATH entry";
            if (!setup.RemoveFromPath(Removed).Ok) return Stopped(part);
            part = "invite links";
            LinkHandler.Unregister(exe);
            part = "start at sign-in";
            var signIn = new SignInStart(title, exe, StartOptions.Background);
            if (signIn.State != SignInState.Off) signIn.TurnOff();
            RemoveClaude(exe);
            return 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or AMError)
        {
            return Stopped(part, e);
        }
    }

    // The uninstaller shows this file to the user.
    private static int Stopped(string part, Exception? error = null)
    {
        var help = part == CodexPart ? "Close Codex and any editor that has its config.toml open, then try again." : "Close other programs, then try again.";
        try { File.WriteAllText(Home.Current.File("uninstall-problem.txt"), $"Agents Messager could not remove {part}.\n{help}\n"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or AMError)
        {
            Trace.TraceWarning($"No note about the failed uninstall: {e.GetType().Name}");
        }
        return Failed(part, error);
    }

    private static int Failed(string part, Exception? error = null)
    {
        Trace.TraceError($"Uninstall could not remove {part}" + (error is null ? "." : $": {error.GetType().Name}"));
        return 1;
    }

    internal static int RunClaude(string exe)
    {
        try { return InstallSetup(exe).UninstallClaude(ownCopyOnly: true).Ok ? 0 : Failed("Claude Code setup"); }
        catch (Exception e) { return Failed("Claude Code setup", e); }
    }

    // Setup calls claude.exe more than once. Bound the whole operation and its child processes.
    // Best effort: a claude.exe that fails or hangs would otherwise block every uninstall. The README has the commands to do it by hand.
    private static void RemoveClaude(string exe)
    {
        var problem = "it did not start";
        try
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add(ClaudeWorker);
            using var worker = Process.Start(start);
            if (worker is not null)
            {
                if (worker.WaitForExit(TimeSpan.FromSeconds(39)))
                {
                    if (worker.ExitCode == 0) return;
                    problem = "it failed";
                }
                else
                {
                    problem = "it took too long";
                    worker.Kill(entireProcessTree: true);
                }
            }
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException or AggregateException)
        {
            problem = e.GetType().Name;
        }
        Trace.TraceWarning($"Uninstall left the Claude Code setup behind: {problem}.");
    }
}
