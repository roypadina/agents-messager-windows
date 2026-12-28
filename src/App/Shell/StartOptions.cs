using PadinaKit;

namespace AgentsMessager.App;

internal sealed record StartOptions(bool Quiet = false, bool Quit = false, bool Cleanup = false, bool Install = false,
    string? Link = null, UpdateOutcome? Outcome = null, bool BySetup = false)
{
    internal const string Background = "--background";
    internal const string QuitFlag = "--quit";
    private const string CleanupFlag = "--cleanup";
    private const string InstallFlag = "--install-update";
    private const string UpdatedFlag = "--updated-from";
    private const string FailedFlag = "--update-failed";

    internal bool Open => !Quiet && !Quit && !Cleanup && !Install && Link is null && Outcome is null;

    // A link keeps its original handoff for older copies. Commands use literal space-separated words.
    internal string Line
    {
        get
        {
            var order = Quit ? QuitFlag : Cleanup ? CleanupFlag : Install ? InstallFlag : Link ??
                (Outcome is { } update ? $"{(update.Failed ? FailedFlag : UpdatedFlag)} {update.Version}" : "");
            return Quiet ? order.Length == 0 ? Background : order + " " + Background : order;
        }
    }

    /// <summary>
    /// The program's own start. Whatever does not parse still opens the app: over a damaged copy the setup says "--updated-from none",
    /// and an error here would make it bring the damaged copy back.
    /// </summary>
    internal static StartOptions Start(IReadOnlyList<string> args) => (Parse(args) ?? new(Quiet: args.Contains(Background, StringComparer.Ordinal)))
        with { BySetup = args.Any(arg => arg is UpdatedFlag or FailedFlag) };

    internal static StartOptions? FromLine(string line)
    {
        if (line.Length == 0) return new();
        if (LinkHandler.Parse([line]) is { } link) return new(Link: link);
        return Parse(line.Split(' '));
    }

    internal static StartOptions? Parse(IReadOnlyList<string> args)
    {
        if (args.Count > 3 || args.Any(arg => arg.Length > LinkHandler.MaxLinkBytes || arg.Any(char.IsControl))) return null;
        var quiet = args.Contains(Background, StringComparer.Ordinal);
        var command = args.Where(arg => arg != Background).ToArray();
        if (args.Count - command.Length > 1) return null;
        return command switch
        {
            [] => new(Quiet: quiet),
            [QuitFlag] => new(Quiet: quiet, Quit: true),
            [CleanupFlag] => new(Quiet: quiet, Cleanup: true),
            [InstallFlag] => new(Quiet: quiet, Install: true),
            [UpdatedFlag or FailedFlag, { Length: <= 43 }] when UpdateOutcome.From(command) is { } outcome =>
                new(Quiet: quiet, Outcome: outcome),
            _ when !quiet && LinkHandler.Parse(command) is { } link => new(Link: link),
            _ => null,
        };
    }
}
