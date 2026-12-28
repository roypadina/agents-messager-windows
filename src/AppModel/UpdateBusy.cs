namespace AgentsMessager.App;

internal static class UpdateBusy
{
    internal static string? Reason(bool settingUp, bool filesMoving,
        IReadOnlyList<PairingInfo> pairings, bool approval, bool fileQuestion)
    {
        if (settingUp) return "your agents are being set up";
        if (filesMoving) return "a file is being sent or saved";
        if (pairings.Any(p => p.NeedsCode)) return "a pairing code is waiting for you";
        if (approval) return "an agent is waiting for your approval";
        if (fileQuestion) return "a file question is waiting for you";
        return null;
    }
}
