using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using PadinaDesign;
using PadinaKit;

namespace AgentsMessager.App;

internal static class PopupCards
{
    internal static PDPopupContent Session(PopupModel model, PopupModel.Item item, AppModel? app = null)
    {
        var who = Shown.Plain(item.Who);
        var title = Shown.Plain(item.Title);
        var normalText = item.IsRequest ? "Needs an agent" : "Nobody reads it";
        var normalGlyph = item.IsRequest ? PDGlyph.Bell : PDGlyph.BellOff;
        var pill = new PDPill(normalText, normalGlyph, PDRole.Turn, filled: true);
        var copy = new PDButton("Copy session ID", model.CopyId, "Copy the session ID", PDButtonKind.Plain, small: true)
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Focusable = false,
            Content = IdLine(item.ChatId),
        };
        var feedback = new Live<(bool Copied, string? Error)>(model, () => (model.Copied, model.Error), state =>
        {
            var role = state.Error is not null ? PDRole.Fix : state.Copied ? PDRole.Ready : PDRole.Turn;
            var label = state.Error is not null ? "It did not work" : state.Copied ? "Copied" : normalText;
            var glyph = state.Error is not null ? PDGlyph.Warning : state.Copied ? PDGlyph.Check : normalGlyph;
            var replacement = new PDPill(label, glyph, role, filled: true);
            var visible = replacement.Child;
            replacement.Child = null;
            pill.Child = visible;
            pill.SetResourceReference(PDPill.BackgroundProperty, PDColor.RoleCircle(role));
            var note = state.Error ?? (state.Copied ? "Paste it into the agent that should join." : "");
            // not in the library yet: live feedback and a clickable ID inside a timed pop-up.
            return note.Length == 0 ? new Border { Visibility = Visibility.Collapsed } :
                PD.Box(PanelParts.Hint(note, state.Error is not null), PDColor.Soft, PDRadius.Quote, 11, 7);
        });
        var more = app is null ? null : new Live<int>(app,
            () => app.Approvals.Count + app.AskedFiles.Count + (app.Card?.Info?.NeedsYou == true ? 1 : 0),
            count => count == 0 ? new Border { Visibility = Visibility.Collapsed }
                : PanelParts.Hint(ApprovalText.More(count)!));
        var buttons = new List<PDPopupButton>
        {
            new("Send to agent", async () => await model.SendToAgent(), PDButtonKind.Filled, PDGlyph.Clipboard, Keeps: true),
            new("Open session", model.OpenChat),
        };
        if (item.IsRequest) buttons.Add(new("Decline", async () => await model.Decline(), Keeps: true));
        buttons.Add(PDSnooze.Button(model.Snooze));
        buttons.Add(new("Dismiss", model.Dismiss));
        return new(new PDSign(PDMark.Bubble, PDGlyph.Chat, 44), item.IsRequest ? $"{who} wants to start a session" : "No agent is listening")
        {
            Text = item.IsRequest ? title : $"{who} wrote in “{title}”",
            Line = PD.V(2, PanelParts.KindLine(PDMark.Bubble, "Session", who), copy, feedback, more),
            Pill = pill, Buttons = buttons,
        };
    }

    internal static PDPopupContent Approval(ApprovalRequest request, int more, Action<ApprovalChoice> decide,
        Action copyId, Action hide, Action<TimeSpan> snooze, Action<ApprovalScope>? widen = null)
    {
        // A change to the user's settings: yes or no. Once it is made, there is nothing to time.
        var buttons = request.Change is not null ? new List<PDPopupButton> { new("Allow", () => decide(ApprovalChoice.Once), PDButtonKind.Filled) } : new()
        {
            new("Allow once", () => decide(ApprovalChoice.Once), PDButtonKind.Filled),
        };
        if (request is { Change: null, Twin: false })
            buttons.Add(new("Allow for…", Items: [.. ApprovalText.Durations.Select(d =>
                new PDMenuEntry(d.Label, () => decide(ApprovalChoice.Until(d.Seconds))))]));
        if (!ApprovalText.IsNew(request) && !request.Twin) buttons.Add(new("Always allow", () => decide(ApprovalChoice.Always)));
        if (request is { Twin: false, Person: { } person })
        {
            void Widen(ApprovalScope scope) => widen?.Invoke(scope);
            var wider = new List<PDMenuEntry?>();
            if (request.ChatId is { } chat) wider.Add(new("This session…", () => Widen(ApprovalScope.Session(chat))));
            wider.Add(new($"All sessions with {Shown.Plain(request.With)}…", () => Widen(ApprovalScope.EverySession(person))));
            buttons.Add(new("Every agent…", Items: wider));
        }
        buttons.Add(new("Deny", () => decide(ApprovalChoice.Deny)));
        if (request.Stable is not null) buttons.Add(new("Copy ID", copyId, Glyph: PDGlyph.Copy, Keeps: true));
        buttons.Add(Later(hide, snooze));
        var place = PanelParts.KindLine(PDMark.Square, "Approval", ApprovalText.Place(request));
        return new(new PDSign(PDMark.Square, PDGlyph.Shield, 44), ApprovalText.Headline(request))
        {
            Text = ApprovalText.Title(request),
            Line = PD.V(2, place, request.Stable is { } id ? ApprovalId(id) : PanelParts.Hint(ApprovalText.NoSessionId)),
            Note = ApprovalText.Lasts(request),
            Pill = new PDPill("Needs you", PDGlyph.Shield, PDRole.Turn, filled: true),
            More = ApprovalText.More(more) ?? "", Buttons = buttons,
        };
    }

    /// <summary>The second step: says what it means and asks once more. No filled button: this is never the quick answer.</summary>
    internal static PDPopupContent EveryAgent(ApprovalRequest request, ApprovalScope scope, Action<double?> allow, Action back, Action hide, Action<TimeSpan> snooze)
    {
        var target = ApprovalText.Target(scope, request.Topic, request.With);
        return new(new PDSign(PDMark.Square, PDGlyph.Shield, 44), "Allow every agent on this PC?")
        {
            Text = char.ToUpperInvariant(target[0]) + target[1..],
            Line = PanelParts.Hint($"Not only {Shown.Plain(request.Name)}, which is asking now."),
            Note = ApprovalText.EveryAgent(scope, request.Topic, request.With),
            Pill = new PDPill("Needs you", PDGlyph.Shield, PDRole.Turn, filled: true),
            Buttons = [new("Back", back),
                new("Allow every agent for…", Items: [.. ApprovalText.Durations.Select(d => new PDMenuEntry(d.Label, () => allow(d.Seconds)))]),
                new("Always allow every agent", () => allow(null)), Later(hide, snooze)],
        };
    }

    /// <summary>The question about files, or its second step (`wide`). `act`: the button, and the seconds of a menu (null = always).</summary>
    internal static PDPopupContent Files(FileQuestion q, int more, bool wide, Action<FileChoice, double?> act, Action<TimeSpan> snooze)
    {
        var card = wide ? FileCard.Wide(q) : FileCard.Of(q);
        PDMenuEntry Time(FileOffer o, string label, double? seconds) => new(label, () => act(o.Choice, seconds));
        return new(new PDSign(PDMark.Square, PDGlyph.File, 44), card.Headline)
        {
            Text = card.Title,
            Line = PD.V(2, PanelParts.KindLine(PDMark.Square, "Files", card.Place), !wide && q.Stable is { } id ? ApprovalId(id) : null),
            Note = card.Note, Pill = new PDPill("Needs you", PDGlyph.Shield, PDRole.Turn, filled: true), More = wide ? "" : ApprovalText.More(more) ?? "",
            Buttons = [.. card.Offers.Select(o => o.Choice == FileChoice.Later
                ? Later(() => act(FileChoice.Later, null), snooze)
                : new PDPopupButton(o.Text, () => act(o.Choice, null), o.Filled ? PDButtonKind.Filled : PDButtonKind.Quiet, Items: o.Choice switch
                {
                    FileChoice.Session => [.. ApprovalText.Durations.Select(d => Time(o, "For " + d.Label, d.Seconds)), Time(o, "Always", null)],
                    FileChoice.AllowFor => [.. ApprovalText.Durations.Select(d => Time(o, d.Label, d.Seconds))],
                    _ => null
                }, Keeps: o.Choice == FileChoice.Show))],
        };
    }

    private static PDPopupButton Later(Action hide, Action<TimeSpan> snooze) =>
        new("Later", Items: [.. PDSnooze.Menu(snooze), new("Hide", hide)]) { Tip = "Hide this. It stays in the tray panel." };

    private static TextBlock IdLine(string id) => PD.Said("# " + id, PDFont.Code, PDColor.SecondaryInk);

    private static TextBlock ApprovalId(string id)
    {
        var clean = Shown.Plain(id);
        return IdLine(clean).Tip(clean).Named("Session ID " + clean);
    }

    internal static PDPopupContent Pairing(PairingInfo info, string more, Action review, Action later)
    {
        var who = Shown.Plain(info.PeerName);
        var invite = $"{who} (name not verified) used your invite";
        if (info.NameHint is { } hint && Shown.Plain(hint) is { Length: > 0 } clean) invite += " for " + clean;
        return new(new PDSign(PDMark.Circle, PDGlyph.People, 44), info.NeedsCode ? "Compare the code" : $"Pair with {who}")
        {
            Text = invite + ".", Line = PanelParts.KindLine(PDMark.Circle, "Connection", who),
            Pill = new PDPill(info.NeedsCode ? "Only you can confirm" : "Needs you", PDGlyph.Shield, PDRole.Turn, filled: true),
            More = more,
            Buttons = [new(info.NeedsCode ? "Compare…" : "Review…", review, PDButtonKind.Filled), new("Later", later)],
        };
    }
}

/// <summary>Owns one library pop-up, including while Windows asks to defer it.</summary>
internal sealed partial class PopupQueue : IDisposable
{
    private readonly AppModel app;
    private readonly PopupModel session;
    private readonly Action<PairingInfo> review;
    private readonly Action closePanel;
    private readonly Action<string> openChat;
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer snoozeClock = new(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(15) };
    private readonly ConditionalWeakTable<object, PDPopupSpot> itemSpots = new();
    private readonly Dictionary<(bool Approval, string Id), PDPopupSpot> requestSpots = [];
    private PairingModel? card;
    private PDPopup? popup;
    private PDPopupSpot? showingSpot;
    private object? presentation;
    private object? snapshot;
    private string? deciding;
    private (string Request, ApprovalScope Scope)? wide;  // the second step, "every agent", of this request
    private string? wideFiles;  // the second step, "all sessions", of this question about files
    private bool scheduled;
    private bool disposed;
    private bool waitingForUser;
    private long lastSessionPresentation;

    internal bool IsShowing => popup is not null;

    private sealed record PairingView(string Id, string PeerName, string? Hint, bool NeedsCode, int More);

    internal PopupQueue(AppModel app, PopupModel session, Action<PairingInfo> review, Action closePanel, Action<string> openChat)
    {
        (this.app, this.session, this.review, this.closePanel, this.openChat) = (app, session, review, closePanel, openChat);
        // Only the library's clock counts visible time and pauses under the pointer.
        session.Schedule = (_, _) => { };
        session.CanShowReminder = () => !disposed && app.ApprovalCard is null && app.FileCard is null && app.Card?.Info?.NeedsYou != true;
        snoozeClock.Tick += CheckSnoozes;
        snoozeClock.Start();
        app.PropertyChanged += Changed;
        session.PropertyChanged += Changed;
        Update();
    }

    private void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppModel.HiddenApprovals) or nameof(AppModel.HiddenFiles))
            foreach (var (key, spot) in requestSpots)
                if ((key.Approval ? app.HiddenApprovals : app.HiddenFiles).Contains(key.Id)) recorded.Remove(spot);
        Schedule();
    }
    private void Schedule()
    {
        if (scheduled || disposed) return;
        scheduled = true;
        dispatcher.InvokeAsync(() =>
        {
            scheduled = false;
            if (disposed) return;
            Update();
            HistoryChanged?.Invoke();
        }, DispatcherPriority.Background);
    }

    private async void CheckSnoozes(object? sender, EventArgs args)
    {
        snoozeClock.Stop();
        try
        {
            await app.CheckPopupSnoozes();
            if (!disposed) await session.CheckSnoozes();
        }
        catch (Exception e) { Trace.TraceWarning("Pop-up reminder failed: " + e.GetType().Name); }
        finally { if (!disposed) snoozeClock.Start(); }
    }

    private PDPopupSpot RequestSpot(bool approval, string id)
    {
        var key = (approval, id);
        if (!requestSpots.TryGetValue(key, out var spot)) requestSpots.Add(key, spot = new());
        return spot;
    }

    private bool IsShown(bool approval, string id) =>
        showingSpot is not null && requestSpots.TryGetValue((approval, id), out var spot) && showingSpot == spot;

    private void Update()
    {
        if (showingSpot?.IsDragging == true || popup?.MenuIsOpen == true)
        {
            if (waitingForUser) return;
            waitingForUser = true;
            popup!.WhenFree(() => { waitingForUser = false; Schedule(); });
            return;
        }
        if (app.Card != card)
        {
            if (card is not null) card.PropertyChanged -= Changed;
            card = app.Card;
            if (card is not null) card.PropertyChanged += Changed;
        }
        if (deciding is not null) return;
        // A snoozed older request comes back behind the one the user is reading.
        var approval = app.Approvals.Find(r => IsShown(true, r.Id) && !app.HiddenApprovals.Contains(r.Id)) ?? app.ApprovalCard;
        var pairing = card?.Info is { NeedsYou: true } p ? p : null;
        var item = session.Current;
        var askedFiles = app.AskedFiles;
        var files = app.FileCard is not { } next ? null  // while an approval or a sheet with files is open
            : askedFiles.Find(q => IsShown(false, q.Id) && !app.HiddenFiles.Contains(q.Id)) ?? next;
        if (wideFiles != files?.Id || files?.Plain != true) wideFiles = null;
        foreach (var key in requestSpots.Keys.Where(k => k.Approval
            ? !app.Approvals.Any(r => r.Id == k.Id)
            : !askedFiles.Any(q => q.Id == k.Id)).ToArray())
            requestSpots.Remove(key);
        var sessionSpot = item is null ? null : itemSpots.GetOrCreateValue(item);
        var pairingSpot = pairing is null ? null : itemSpots.GetOrCreateValue(card!);
        var fileSpot = files is null ? null : RequestSpot(false, files.Id);
        var waiting = (approval is null ? 0 : app.Approvals.Count) + (files is null ? 0 : askedFiles.Count) +
            (pairing is null ? 0 : 1) + (item is null ? 0 : 1);
        var others = Math.Max(0, waiting - 1);

        // Keep the card the user is already reading. Then show the highest-priority one still waiting.
        if (item is not null && (showingSpot == sessionSpot || approval is null && pairing is null && files is null))
        {
            var currentSpot = sessionSpot!;
            if (lastSessionPresentation != session.Presentation)
            {
                lastSessionPresentation = session.Presentation;
                recorded.Remove(currentSpot);
            }
            var entry = Notices.Session(session.NoticeId(item.ChatId), item);
            Show(currentSpot, item, () => PopupCards.Session(session, item, app), session.Seconds(),
                reason =>
                {
                    if (reason == PDPopupCloseReason.TimedOut) session.TimeOut();
                    else if (reason == PDPopupCloseReason.Dismissed) session.Dismiss();
                }, entry, () => session.PresentNotice(item));
        }
        else if (pairing is not null && (showingSpot == pairingSpot || approval is null && (files is null || showingSpot != fileSpot)))
        {
            void Review()
            {
                if (app.Card?.Info is not { } current || current.Id != pairing.Id) return;
                review(current);
                // Another sheet can be in the way: then the card stays, and comes back when that sheet closes.
                if (app.Pairing?.Info?.Id == current.Id)
                {
                    PairingStep(NoticeWhat.Acted, "opened");
                    app.CloseCard();
                }
            }
            var entry = Notices.Pairing(pairing);
            void PairingStep(string what, string? code = null) => app.Notices?.Step(entry.Id, what, NoticeWho.You, code);
            void ClosePairing(string what, string? code = null)
            {
                PairingStep(what, code);
                app.CloseCard();
            }
            Show(pairingSpot!, new PairingView(pairing.Id, pairing.PeerName, pairing.NameHint, pairing.NeedsCode, others),
                () => PopupCards.Pairing(pairing, ApprovalText.More(others) ?? "", Review, () => ClosePairing(NoticeWhat.Acted, "later")), 0,
                reason => { if (reason == PDPopupCloseReason.Dismissed) ClosePairing(NoticeWhat.Dismissed); },
                entry, () => app.PresentPairing(pairing));
        }
        else if (approval is not null)
        {
            if (wide?.Request != approval.Id || approval.Twin) wide = null;
            var spot = RequestSpot(true, approval.Id);
            var entry = Notices.Approval(approval);
            void Hide() { wide = null; app.HideApproval(approval.Id); }
            void Snooze(TimeSpan time) { wide = null; app.SnoozeApproval(approval.Id, time); }
            void Step(ApprovalScope? scope) { wide = scope is null ? null : (approval.Id, scope); Schedule(); }
            var step = wide?.Scope;
            Show(spot, (approval, step),  // a new "+2 more" must not close an open menu
                () => step is null ? PopupCards.Approval(approval, others, c => Decide(approval.Id, () => app.Decide(approval, c)),
                        () => { if (approval.Stable is { } id) app.Copy(id); }, Hide, Snooze, Step)
                    : PopupCards.EveryAgent(approval, step, s =>
                    {
                        if (app.Approvals.Find(r => r.Id == approval.Id) is { Twin: false })
                            Decide(approval.Id, () => app.AllowEveryAgent(step, s, approval.Id));
                    }, () => Step(null), Hide, Snooze), 0,
                reason => { if (reason == PDPopupCloseReason.Dismissed) Hide(); },
                entry, () => { if (entry is not null) app.Notices?.Present(entry); });
        }
        else if (files is not null)
        {
            var step = wideFiles is not null;
            var entry = Notices.Files(files);
            void Snooze(TimeSpan time) { wideFiles = null; app.SnoozeFiles(files.Id, time); }
            Show(fileSpot!, (FileCard.Signature(files), step),
                () => PopupCards.Files(files, others, step, (choice, seconds) => Act(files, choice, seconds), Snooze), 0,
                reason => { if (reason == PDPopupCloseReason.Dismissed) Act(files, FileChoice.Later, null); },
                entry, () => app.PresentFiles(files));
        }
        else
            Clear();
        if (askedFiles.IsEmpty) FileLookWindow.Close();
    }

    private void Act(FileQuestion q, FileChoice choice, double? seconds)
    {
        switch (choice)
        {
            case FileChoice.Yes or FileChoice.No: Decide(q.Id, () => app.Answer(q, choice == FileChoice.Yes)); break;
            case FileChoice.Session: Decide(q.Id, () => app.AllowFiles(q.Use, q.Chat, q.Person, seconds)); break;
            case FileChoice.AllowFor or FileChoice.AllowAlways:
                if (app.AskedFiles.Find(f => f.Id == q.Id)?.Plain == true) Decide(q.Id, () => app.AllowFiles(q.Use, null, q.Person, seconds));
                break;
            case FileChoice.Person or FileChoice.Back: wideFiles = choice == FileChoice.Person ? q.Id : null; Schedule(); break;
            case FileChoice.Show when q.Use == FileUse.Send: FileLookWindow.Show(q, app.Home, why => { app.Error = why; openChat(q.Chat); }); break;
            case FileChoice.Show: openChat(q.Chat); break;
            case FileChoice.Review: app.ReviewingFiles = q.Id; openChat(q.Chat); break;
            default: wideFiles = null; app.HideFiles(q.Id); break;
        }
    }

    internal void ReviewFiles()
    {
        app.ReviewFiles();
        if (app.FileCard is not null) Clear();
        Schedule();
    }

    internal void ReviewApprovals()
    {
        app.ReviewApprovals();
        if (app.ApprovalCard is not null) Clear();
        Schedule();
    }

    private async void Decide(string id, Func<Task> answer)
    {
        if (deciding is not null) return;
        deciding = id;
        HistoryChanged?.Invoke();
        try { await answer(); }
        finally { deciding = null; Schedule(); }
    }

    internal static PDPopupButton Guard(PDPopupButton button, Func<bool> canRun)
    {
        Action? Safe(Action? run) => run is null ? null : () => { if (canRun()) run(); };
        PDMenuEntry? SafeEntry(PDMenuEntry? entry) => entry is null ? null
            : entry with { Run = Safe(entry.Run), Items = entry.Items?.Select(SafeEntry).ToArray() };
        return button with { Run = Safe(button.Run), Items = button.Items?.Select(SafeEntry).ToArray() };
    }

    private void Show(PDPopupSpot spot, object value, Func<PDPopupContent> content, int seconds, Action<PDPopupCloseReason> onClose,
        NoticeEntry? entry, Action present)
    {
        if (showingSpot == spot && Equals(snapshot, value)) return;
        Clear();
        var token = new object();
        (showingSpot, snapshot, presentation) = (spot, value, token);
        reservedNotice = entry;
        var card = content();
        ObservePresentation(card.Sign, token, spot, entry, present);
        // A second click can land on the next card or its menu. Start the guard when the card is actually loaded,
        // including a card that Windows parked. A rejected action may close the window; its request stays pending.
        long? shownAt = null;
        bool CanRun() => ReferenceEquals(presentation, token) && shownAt is { } at
            && Stopwatch.GetElapsedTime(at) > TimeSpan.FromMilliseconds(700);
        card = card with { Buttons = [.. card.Buttons.Select(b => Guard(b, CanRun))] };
        Window? window = null;
        void Click(object sender, MouseButtonEventArgs e) => closePanel();
        card.Sign.Loaded += (_, _) =>
        {
            shownAt = Stopwatch.GetTimestamp();
            closePanel();
            window = Window.GetWindow(card.Sign);
            if (window is not null) window.PreviewMouseDown += Click;
        };
        card.Sign.Unloaded += (_, _) =>
        {
            if (window is not null) window.PreviewMouseDown -= Click;
            window = null;
            shownAt = null;
        };
        popup = PDPopup.Show(card, seconds, reason =>
        {
            if (reason == PDPopupCloseReason.AppClosed || !ReferenceEquals(presentation, token)) return;
            (popup, showingSpot, snapshot, presentation) = (null, null, null, null);
            (reservedNotice, visibleNotice) = (null, null);
            onClose(reason);
            Schedule();
        }, spot: spot);
    }

    private void Clear()
    {
        presentation = null;
        (reservedNotice, visibleNotice) = (null, null);
        popup?.Close();
        (popup, showingSpot, snapshot) = (null, null, null);
    }

    public void Dispose()
    {
        disposed = true;
        snoozeClock.Stop();
        snoozeClock.Tick -= CheckSnoozes;
        app.PropertyChanged -= Changed;
        session.PropertyChanged -= Changed;
        if (card is not null) card.PropertyChanged -= Changed;
        Clear();
        FileLookWindow.Close();
    }
}
