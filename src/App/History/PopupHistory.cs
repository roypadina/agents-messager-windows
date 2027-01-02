using System.Windows;
using PadinaKit;
using RequestState = AgentsMessager.App.HistoryAvailability.RequestState;

namespace AgentsMessager.App;

internal sealed partial class PopupQueue
{
    private NoticeEntry? reservedNotice;
    private Guid? visibleNotice;
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<PadinaDesign.PDPopupSpot, object> recorded = new();
    private bool reviewingNotice;
    private Guid? reviewed;  // its card comes from a click in the history

    internal event Action? HistoryChanged;
    internal Func<NoticeEntry, bool> OtherSheet { get; set; } = _ => false;

    internal HistoryAvailability HistoryState(NoticeEntry entry) => app.Availability(entry,
        Room(entry, app.Approvals, app.AskedFiles, app.Card?.Info, app.Pairings), visibleNotice == entry.Id ||
        entry.Kind == "files" && entry.Refs.GetValueOrDefault("question") == app.ReviewingFiles && app.Reviewed is not null);

    private RequestState Room(NoticeEntry entry, IReadOnlyList<ApprovalRequest> approvals, IReadOnlyList<FileQuestion> files, PairingInfo? cardInfo, IReadOnlyList<PairingInfo> pairings)
    {
        if (disposed || reviewingNotice || deciding is not null) return RequestState.Working;
        var same = reservedNotice?.Id == entry.Id;
        if (!same && reservedNotice is { } reserved)
        {
            if (reserved.Kind != "session") return RequestState.Queued;
            if (visibleNotice == reserved.Id) return RequestState.OtherPopup;
        }
        if (OtherSheet(entry)) return RequestState.Queued;

        var request = entry.Refs.GetValueOrDefault("request");
        var question = entry.Refs.GetValueOrDefault("question");
        var pairing = entry.Refs.GetValueOrDefault("pairing");
        if (app.Pairing is { } sheet && (pairing is null || sheet.Info?.Id != pairing)) return RequestState.Queued;
        if (app.Reviewed is { } reviewing && question != reviewing.Id) return RequestState.Queued;
        if (entry.Kind == "pairing" && app.Card is not null && cardInfo?.Id != pairing) return RequestState.Queued;
        if (same || question is not null && app.ReviewingFiles == question || pairing is not null && app.Pairing?.Info?.Id == pairing)
            return RequestState.Waiting;

        var firstApproval = approvals.FirstOrDefault(r => r.Id == request || !app.HiddenApprovals.Contains(r.Id));
        if (firstApproval is not null) return firstApproval.Id == request ? RequestState.Waiting : RequestState.Queued;
        if (cardInfo?.NeedsYou == true) return cardInfo.Id == pairing ? RequestState.Waiting : RequestState.Queued;
        if (pairing is not null && pairings.Any(p => p.Id == pairing && p.Role == "inviter")) return RequestState.Waiting;
        var firstFile = files.FirstOrDefault(q => q.Id == question || !app.HiddenFiles.Contains(q.Id));
        if (firstFile is not null && firstFile.Id != question) return RequestState.Queued;
        return RequestState.Waiting;
    }

    /// <summary>Read the engine, then recheck the window and queue. This only reveals an existing request.</summary>
    internal async Task ReviewFromHistory(NoticeEntry entry, Action<string> bringFiles, Action<PairingInfo> bringPairing)
    {
        if (HistoryState(entry).Request != RequestState.Waiting) return;
        reviewingNotice = true;
        HistoryChanged?.Invoke();
        IReadOnlyList<ApprovalRequest> approvals;
        IReadOnlyList<FileQuestion> files;
        IReadOnlyList<PairingInfo> pairings;
        try
        {
            (approvals, files, pairings) = await app.Engine.On(async () =>
                ((IReadOnlyList<ApprovalRequest>)await app.Engine.ApprovalRequests(),
                 (IReadOnlyList<FileQuestion>)(await app.Engine.FileQuestions()).FindAll(q => q.Use == FileUse.Save || q.Name is not null),
                 (IReadOnlyList<PairingInfo>)await app.Engine.Pairings()));
        }
        finally
        {
            reviewingNotice = false;
            HistoryChanged?.Invoke();
        }

        var at = DateTimeOffset.UtcNow;
        var cardInfo = pairings.FirstOrDefault(p => p.Id == app.Card?.Info?.Id && p.Expires > at);
        if (Room(entry, approvals, files, cardInfo, pairings) != RequestState.Waiting ||
            HistoryState(entry).Request != RequestState.Waiting) return;
        switch (entry.Kind)
        {
            case "approval" when approvals.FirstOrDefault(r => HistoryAvailability.Matches(r, entry)) is { } request:
                reviewed = entry.Id;
                app.RevealApproval(request.Id);
                Schedule();
                break;
            case "files" when files.FirstOrDefault(q => HistoryAvailability.Matches(q, entry) &&
                (q.Use == FileUse.Send || !Notices.FilesExpired(q.At, at))) is { } question:
                if (app.ReviewingFiles == question.Id) bringFiles(question.Chat);
                else
                {
                    reviewed = entry.Id;
                    app.RevealFiles(question.Id);
                    Schedule();
                }
                break;
            case "pairing" when pairings.FirstOrDefault(p => p.Id == entry.Refs.GetValueOrDefault("pairing") &&
                HistoryAvailability.Waits(p, at)) is { } pairing:
                if (pairing.Role != "inviter" || app.Pairing?.Info?.Id == pairing.Id) bringPairing(pairing);
                else
                {
                    reviewed = entry.Id;
                    app.RevealPairing(pairing);
                }
                break;
        }
    }

    private void ObservePresentation(FrameworkElement sign, object token, PadinaDesign.PDPopupSpot spot, NoticeEntry? entry, Action present)
    {
        if (entry is null) return;
        Window? window = null;
        void Seen()
        {
            if (!ReferenceEquals(presentation, token)) return;
            var visible = sign.IsLoaded && window is { IsVisible: true };
            visibleNotice = visible ? entry.Id : null;
            if (visible && !recorded.TryGetValue(spot, out _))
            {
                recorded.Add(spot, new object());
                present();
            }
            HistoryChanged?.Invoke();
        }
        void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e) => Seen();
        sign.Loaded += (_, _) =>
        {
            window = Window.GetWindow(sign);
            if (window is not null) window.IsVisibleChanged += VisibilityChanged;
            if (window is not null && reviewed == entry.Id)
            {
                reviewed = null;
                HistorySheetGuard.Attach(window, focus: false);
            }
            Seen();
        };
        sign.Unloaded += (_, _) =>
        {
            if (window is not null) window.IsVisibleChanged -= VisibilityChanged;
            window = null;
            Seen();
        };
    }
}
