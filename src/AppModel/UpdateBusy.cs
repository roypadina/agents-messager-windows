namespace AgentsMessager.App;

internal static class UpdateBusy
{
    internal static string? Reason(bool settingUp, IReadOnlyList<FileUpload> uploads,
        IReadOnlyDictionary<string, FileProgress> progress, IReadOnlyList<Chat> chats,
        IReadOnlyList<PairingInfo> pairings, bool approval, bool fileQuestion)
    {
        if (settingUp) return "your agents are being set up";
        // FileUploads contains approved sends. Paused sessions and sends waiting to retry aren't moving.
        if (uploads.Any(u => u.Progress.Why is null && chats.Any(c => c.Info.Id == u.Chat && c.State != ChatState.Paused)) ||
            progress.Any(p => p.Value.Why is null && !uploads.Any(u => u.Id == p.Key)))
            return "a file is being sent or saved";
        if (pairings.Any(p => p.NeedsCode)) return "a pairing code is waiting for you";
        if (approval) return "an agent is waiting for your approval";
        if (fileQuestion) return "a file question is waiting for you";
        return null;
    }
}
