using PadinaKit;

namespace AgentsMessager.App;

internal enum HistoryAction { OpenSession, CopyId, AgentPrompt, ReviewApproval, ReviewFiles, ReviewPairing }

internal readonly record struct HistoryAvailability(
    HistoryAvailability.SessionState Session = HistoryAvailability.SessionState.Gone,
    HistoryAvailability.RequestState Request = HistoryAvailability.RequestState.Gone, bool Showing = false)
{
    internal enum SessionState { Open, Closed, Gone }
    internal enum RequestState { Waiting, Queued, OtherPopup, Working, Changed, Gone }
    internal sealed record Answer(IReadOnlyList<HistoryAction> Actions, string? Why = null, bool Showing = false);

    internal Answer Live(NoticeEntry entry)
    {
        var chat = entry.Refs.ContainsKey("chat");
        if (entry.Kind == "session")
        {
            if (!chat) return new([], "The session is gone.");
            return Session switch
            {
                SessionState.Open => new([HistoryAction.OpenSession, HistoryAction.CopyId, HistoryAction.AgentPrompt], Showing: Showing),
                SessionState.Closed => new([HistoryAction.OpenSession, HistoryAction.CopyId], "The session ended.", Showing),
                _ => new([HistoryAction.CopyId], "The session is gone.")
            };
        }
        var review = entry.Kind switch
        {
            "approval" => HistoryAction.ReviewApproval,
            "files" => HistoryAction.ReviewFiles,
            "pairing" => HistoryAction.ReviewPairing,
            _ => (HistoryAction?)null
        };
        if (review is null) return new([]);
        HistoryAction[] open = chat && Session != SessionState.Gone ? [HistoryAction.OpenSession] : [];
        return Request switch
        {
            RequestState.Waiting => new([review.Value], Showing: Showing),
            RequestState.Queued => new([], "Another request is answered first."),
            RequestState.OtherPopup => new([], "Another pop-up is open."),
            RequestState.Working => new([], entry.Kind switch
            {
                "pairing" => "The pairing is in progress.",
                "files" => "The files are being worked on.",
                _ => "Another request is answered first."
            }),
            RequestState.Changed => new(open, "The question has changed."),
            _ => new(open, Ended(entry))
        };
    }

    private string Ended(NoticeEntry entry)
    {
        var reason = entry.Steps.LastOrDefault(s => s.What == NoticeWhat.Resolved ||
            s.What == NoticeWhat.Acted && s.Code is "allowed" or "denied" or "sent" or "notSent" or "saved" or "refused" or "connected");
        return reason?.Code switch
        {
            "left" => "The agent left.",
            "moved" => "The agent went on with a new session.",
            "off" => "Approvals were switched off.",
            "takenBack" => "The files were taken back.",
            "expired" => "The files expired.",
            "connected" => "You connected.",
            "answered" or "allowed" or "denied" or "sent" or "notSent" or "saved" or "refused" => "This was answered.",
            _ when entry.Kind == "pairing" => "The pairing ended.",
            _ when entry.Refs.ContainsKey("chat") && Session == SessionState.Gone => "The session is gone.",
            _ => "This request is no longer waiting."
        };
    }

    internal static bool Matches(ApprovalRequest request, NoticeEntry entry) =>
        request.Id == entry.Refs.GetValueOrDefault("request") && request.ChatId == entry.Refs.GetValueOrDefault("chat");

    internal static bool Matches(FileQuestion question, NoticeEntry entry) =>
        question.Id == entry.Refs.GetValueOrDefault("question") && question.Chat == entry.Refs.GetValueOrDefault("chat") &&
        !question.Items.IsEmpty && entry.Refs.GetValueOrDefault("items") is { } items &&
        Notices.ItemKeys(question).SetEquals(items.Split(',', StringSplitOptions.RemoveEmptyEntries));

    internal static bool Waits(PairingInfo pairing, DateTimeOffset now) =>
        pairing.Expires > now && pairing.State is "revealed" or "confirmedByPeer" or "needsContinue";
}

/// <summary>The only operations History can dispatch. Requests are handed back to the app's normal review UI.</summary>
internal sealed class HistoryNavigation(AppModel model, Action<string> openSession, Func<NoticeEntry, Task> review)
{
    internal async Task Perform(HistoryAction action, NoticeEntry entry)
    {
        var chat = entry.Refs.GetValueOrDefault("chat");
        try
        {
            switch (action)
            {
                case HistoryAction.OpenSession:
                    if (chat is null || !(await model.Engine.Chats()).Any(c => c.Info.Id == chat)) return;
                    openSession(chat);
                    if (entry.Kind == "session") model.Notices?.Step(entry.Id, NoticeWhat.Acted, NoticeWho.You, "opened");
                    break;
                case HistoryAction.CopyId when entry.Kind == "session" && chat is not null:
                    model.Copy(chat);
                    model.Notices?.Step(entry.Id, NoticeWhat.Acted, NoticeWho.You, "copied");
                    break;
                case HistoryAction.AgentPrompt when entry.Kind == "session" && chat is not null:
                    model.Copy(await model.Engine.JoinPrompt(chat));
                    model.Notices?.Step(entry.Id, NoticeWhat.Acted, NoticeWho.You, "agentPrompt");
                    break;
                case HistoryAction.ReviewApproval when entry.Kind == "approval":
                case HistoryAction.ReviewFiles when entry.Kind == "files":
                case HistoryAction.ReviewPairing when entry.Kind == "pairing":
                    await review(entry);
                    break;
            }
        }
        catch (Exception) { } // The chat or question can disappear, or the clipboard can be busy.
    }
}
