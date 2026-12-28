using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using PadinaKit;

namespace AgentsMessager.App;

internal static class Cleanup
{
    internal const string ClaudeWorker = "--cleanup-claude";

    internal static int Run(string exe, string title)
    {
        var elapsed = Stopwatch.StartNew();
        // The process that the uninstaller watches must own the cleanup and report its result.
        while (elapsed.Elapsed < TimeSpan.FromSeconds(8))
        {
            using var instance = SingleInstance.Claim(title, StartOptions.QuitFlag, _ => { });
            if (instance is not null)
            {
                instance.StopTaking();
                return Remove(exe, title);
            }
            Thread.Sleep(100);
        }
        return 1;
    }

    private static int Remove(string exe, string title)
    {
        var failed = false;
        void Attempt(string part, Action action)
        {
            try { action(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or SecurityException or AMError)
            {
                Trace.TraceError($"Uninstall could not remove {part}: {e.GetType().Name}");
                failed = true;
            }
        }

        Attempt("start at sign-in", () =>
        {
            var signIn = new SignInStart(title, exe, StartOptions.Background);
            if (signIn.State != SignInState.Off) signIn.TurnOff();
        });
        Attempt("invite links", () => LinkHandler.Unregister(exe));
        var binary = Path.Combine(Path.GetDirectoryName(Home.Resolved(exe))!, "claude-marketplace", "plugin", "bin", "agents-messager.exe");
        void RemoveSetup(Setup.Part part)
        {
            if (!new Setup(binary: binary).Uninstall([part]).Ok)
            {
                Trace.TraceError($"Uninstall could not remove the {part} setup.");
                failed = true;
            }
        }
        Attempt("the PATH entry", () => RemoveSetup(Setup.Part.Cli));
        Attempt("the Codex entry", () => RemoveSetup(Setup.Part.Codex));
        RemoveClaude(exe);
        return failed ? 1 : 0;
    }

    internal static int RunClaude()
    {
        try { new Setup().Uninstall([Setup.Part.Claude]); }
        catch (Exception e) { Trace.TraceWarning("Claude Code cleanup: " + e.GetType().Name); }
        return 0;
    }

    // Setup calls claude.exe more than once. Bound the whole operation and its child processes.
    private static void RemoveClaude(string exe)
    {
        try
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true };
            start.ArgumentList.Add(ClaudeWorker);
            using var worker = Process.Start(start);
            if (worker is not null && !worker.WaitForExit(TimeSpan.FromSeconds(39))) worker.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Claude Code cleanup: " + e.GetType().Name);
        }
    }
}
