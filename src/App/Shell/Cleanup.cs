using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using PadinaKit;

namespace AgentsMessager.App;

internal static class Cleanup
{
    internal const string ClaudeWorker = "--cleanup-claude";

    private static Setup InstallSetup(string exe)
    {
        var market = Path.Combine(Path.GetDirectoryName(Home.Resolved(exe))!, "claude-marketplace");
        return new Setup(binary: Path.Combine(market, "plugin", "bin", "agents-messager.exe"), marketplace: market);
    }

    internal static int Run(string exe, string title)
    {
        var part = "the Codex entry";
        try
        {
            // Setup has already waited for the app to quit. Codex can be locked: handle it first.
            var setup = InstallSetup(exe);
            if (!setup.UninstallCodex(ownCopyOnly: true).Ok) return Failed(part);
            part = "the PATH entry";
            if (!setup.Uninstall([Setup.Part.Cli]).Ok) return Failed(part);
            part = "invite links";
            LinkHandler.Unregister(exe);
            part = "start at sign-in";
            var signIn = new SignInStart(title, exe, StartOptions.Background);
            if (signIn.State != SignInState.Off) signIn.TurnOff();
            return RemoveClaude(exe);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or AMError)
        {
            return Failed(part, e);
        }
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
    private static int RemoveClaude(string exe)
    {
        try
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add(ClaudeWorker);
            using var worker = Process.Start(start);
            if (worker is not null)
            {
                if (worker.WaitForExit(TimeSpan.FromSeconds(39)))
                    return worker.ExitCode == 0 ? 0 : Failed("Claude Code setup");
                worker.Kill(entireProcessTree: true);
            }
            return Failed("Claude Code setup");
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            return Failed("Claude Code setup", e);
        }
    }
}
