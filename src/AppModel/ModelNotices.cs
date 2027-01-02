using PadinaKit;
using RequestState = AgentsMessager.App.HistoryAvailability.RequestState;
using HistorySession = AgentsMessager.App.HistoryAvailability.SessionState;

namespace AgentsMessager.App;

public sealed partial class AppModel
{
    internal Notices? Notices { get; set; }
    internal string? HistoryClearProblem { get; set => Set(ref field, value); }
    private readonly HashSet<string> noticedPairings = new(StringComparer.Ordinal);
    private readonly HashSet<string> checkingPairings = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (string Chat, string? Message, DateTimeOffset At)> noticedFiles = new(StringComparer.Ordinal);

    internal void StopNotices() => Notices = null;

    internal void PresentPairing(PairingInfo pairing)
    {
        if (Notices is not { } notices || pairing.State == "ended") return;
        noticedPairings.Add(pairing.Id);
        notices.Present(App.Notices.Pairing(pairing));
    }

    private void EndPairingNotice(string id, string what, string who, string code)
    {
        if (noticedPairings.Remove(id)) Notices?.Step(NoticeHistory.Id(id), what, who, code);
    }

    internal void PresentFiles(FileQuestion question)
    {
        if (Notices is not { } notices) return;
        noticedFiles[question.Id] = (question.Chat, question.Message, question.At);
        notices.PresentFiles(question);
    }

    private void ReconcileNotices()
    {
        if (Notices is null) return;
        var livePairings = Pairings.Where(p => p.State != "ended").Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var id in noticedPairings.Except(livePairings).ToArray())
            if (checkingPairings.Add(id)) _ = ReconcilePairing(id);

        var asking = AskedFiles.Select(q => q.Id).ToHashSet(StringComparer.Ordinal);
        var uploading = FileUploads.Select(q => q.Id).ToHashSet(StringComparer.Ordinal);
        var at = now?.Invoke() ?? DateTimeOffset.UtcNow;
        foreach (var (id, source) in noticedFiles.ToArray())
        {
            if (asking.Contains(id) || uploading.Contains(id)) continue;
            var expired = source.Message is not null && App.Notices.FilesExpired(source.At, at);
            if (!expired && WaitingFilesAreWorking(source.Chat, source.Message)) continue;
            noticedFiles.Remove(id);
            Notices?.FilesGone(id, expired ? "expired" : "elsewhere", at);
        }
    }

    private async Task ReconcilePairing(string id)
    {
        try
        {
            if (new[] { Pairing, Card }.Any(m => m?.Info?.Id == id && m.Rejecting)) return;
            var connected = await Engine.ConnectedAlias(id) is not null;
            if ((await Engine.Pairings()).Any(p => p.Id == id && p.State != "ended") ||
                new[] { Pairing, Card }.Any(m => m?.Info?.Id == id && m.Rejecting)) return;
            EndPairingNotice(id, connected ? NoticeWhat.Acted : NoticeWhat.Resolved, connected ? NoticeWho.You : NoticeWho.Elsewhere,
                connected ? "connected" : "elsewhere");
        }
        catch (Exception) { }
        finally { checkingPairings.Remove(id); }
    }

    private bool WaitingFilesAreWorking(string? chat, string? message) =>
        message is not null && Chat(chat) is { State: ChatState.Open or ChatState.Paused } c && FileSettings.Take &&
        c.Messages.TakeLast(200).FirstOrDefault(m => !m.Mine && m.Id == message) is { } m &&
        (m.Rts ?? m.Ts) > (now?.Invoke() ?? DateTimeOffset.UtcNow).ToUnixTimeMilliseconds() - Engine.FileKeepMs &&
        m.Files?.Any(f => f.State(mine: false) == FileState.Waiting) == true;

    internal HistoryAvailability Availability(NoticeEntry entry, RequestState room, bool showing)
    {
        var chat = entry.Refs.GetValueOrDefault("chat");
        var session = Chat(chat) switch { null => HistorySession.Gone, { State: ChatState.Closed } => HistorySession.Closed, _ => HistorySession.Open };
        var request = RequestState.Gone;
        var at = now?.Invoke() ?? DateTimeOffset.UtcNow;
        switch (entry.Kind)
        {
            case "approval" when Approvals.Any(r => HistoryAvailability.Matches(r, entry)):
                request = room;
                break;
            case "files" when entry.Refs.GetValueOrDefault("question") is { } id:
                if (AnsweringFiles.Contains(id)) request = RequestState.Working;
                else if (AskedFiles.Find(q => q.Id == id && q.Chat == chat) is { } question)
                {
                    if (question.Use == FileUse.Send || !App.Notices.FilesExpired(question.At, at))
                        request = HistoryAvailability.Matches(question, entry) ? room : RequestState.Changed;
                }
                else if (FileUploads.Any(q => q.Id == id && q.Chat == chat) ||
                    id.StartsWith("in|", StringComparison.Ordinal) && WaitingFilesAreWorking(chat, id[3..]))
                    request = RequestState.Working;
                break;
            case "pairing" when Pairings.Find(p => p.Id == entry.Refs.GetValueOrDefault("pairing") && p.State != "ended") is { } pairing && pairing.Expires > at:
                showing |= Pairing is { NoticeShowing: true } sheet && sheet.Info?.Id == pairing.Id;
                request = !HistoryAvailability.Waits(pairing, at) ||
                    new[] { Card, Pairing }.Any(m => m?.Info?.Id == pairing.Id && m.Busy) ? RequestState.Working : room;
                break;
        }
        return new(session, request, showing && request != RequestState.Changed);
    }

    internal void RevealApproval(string id)
    {
        approvalSnoozes.Cancel(id);
        HiddenApprovals = HiddenApprovals.Remove(id);
    }

    internal void RevealFiles(string id)
    {
        fileSnoozes.Cancel(id);
        HiddenFiles = HiddenFiles.Remove(id);
    }

    internal void RevealPairing(PairingInfo pairing)
    {
        if (Card is not null || Pairing is not null) return;
        carded.Add(pairing.Id);
        var model = MakePairingModel();
        model.Show(pairing);
        Card = model;
    }
}
