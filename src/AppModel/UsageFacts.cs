namespace AgentsMessager.App;

internal static class UsageFacts
{
    internal static IReadOnlyDictionary<string, string> Settings(Counts? counts, AppSettings settings, bool approvals,
        bool launchAtLogin, bool autoUpdateChecks) => new Dictionary<string, string>
    {
        ["connections"] = Bucket(counts?.Connections ?? 0),
        ["sessions"] = Bucket(counts?.OpenChats ?? 0),
        ["excludedFolders"] = Bucket(settings.Folders.Count),
        ["popupSeconds"] = settings.Popup == 15 ? "default" : "custom",
        ["agentApprovals"] = Flag(approvals),
        ["sendFiles"] = Flag(settings.SendFiles != false),
        ["takeFiles"] = Flag(settings.TakeFiles != false),
        ["filesFolder"] = settings.FilesFolder is null ? "default" : "custom",
        ["launchAtLogin"] = Flag(launchAtLogin),
        ["autoUpdateChecks"] = Flag(autoUpdateChecks),
    };

    internal static IReadOnlyList<string> Diagnostics(Counts? counts) =>
        [$"Connections: {Bucket(counts?.Connections ?? 0)}", $"Sessions: {Bucket(counts?.OpenChats ?? 0)}"];

    private static string Flag(bool value) => value ? "true" : "false";

    private static string Bucket(int value) => value switch
    {
        0 => "0",
        <= 2 => "1-2",
        <= 5 => "3-5",
        <= 10 => "6-10",
        _ => "11+",
    };
}
