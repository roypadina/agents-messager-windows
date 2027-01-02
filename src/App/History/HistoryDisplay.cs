using System.ComponentModel;
using System.Windows;
using System.Windows.Threading;
using PadinaDesign;
using PadinaKit;

namespace AgentsMessager.App;

internal sealed class HistoryDisplay : IDisposable
{
    internal const string Title = "Notification History";

    private readonly Notices notices;
    private readonly AppModel model;
    private readonly PopupQueue popups;
    private readonly Updater updater;
    private readonly IDisposable updates;
    private readonly HistoryNavigation navigation;
    private readonly Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
    private readonly DispatcherTimer daily = new(DispatcherPriority.Background) { Interval = TimeSpan.FromDays(1) };
    private NoticeFeed? feed;
    private NoticeHistoryPage? page;
    private PairingModel? pairing;
    private bool reloadPending;
    private bool disposed;
    internal NoticeHistoryWindow? Window { get; private set; }

    internal HistoryDisplay(Notices notices, AppModel model, PopupQueue popups, Updater updater, Action<string> openSession,
        Action<string> bringFiles, Action<PairingInfo> bringPairing)
    {
        (this.notices, this.model, this.popups, this.updater) = (notices, model, popups, updater);
        navigation = new(model, openSession, entry => popups.ReviewFromHistory(entry, bringFiles, bringPairing));
        updates = NoticeUpdates.Record(notices.History, updater);
        model.PropertyChanged += ModelChanged;
        model.Settings.PropertyChanged += DaysChanged;
        popups.HistoryChanged += Reload;
        updater.Changed += UpdateChanged;
        daily.Tick += Trim;
        daily.Start();
    }

    internal void Bring()
    {
        if (disposed) return;
        if (Window is null)
        {
            feed = new(notices.History);
            page = new(feed, Presentation(Live), () => model.Settings.HistoryDays);
            Window = new(page, Title);
            Window.Closing += (_, e) =>
            {
                if (disposed) return;
                e.Cancel = true;
                Window.Hide();
            };
        }
        Window.Bring();
        Reload();
    }

    internal NoticeLive Live(NoticeEntry entry)
    {
        if (entry.Kind == "update")
        {
            var update = NoticeUpdates.Live(entry, updater);
            return update.Buttons is null ? update with { Why = "This update is no longer offered." } : update;
        }
        return Buttons(entry, popups.HistoryState(entry), navigation);
    }

    internal static NoticeHistoryApp Presentation(Func<NoticeEntry, NoticeLive> live) => new()
    {
        Live = live,
        Words = Notices.Words,
        Icon = kind => kind switch
        {
            "session" => (PDGlyph.Chat, PDMark.Bubble),
            "approval" => (PDGlyph.Shield, PDMark.Square),
            "files" => (PDGlyph.File, PDMark.Square),
            "pairing" => (PDGlyph.Link, PDMark.Circle),
            _ => NoticeUpdates.Icon(kind)
        }
    };

    internal static NoticeLive Buttons(NoticeEntry entry, HistoryAvailability state, HistoryNavigation navigation)
    {
        var live = state.Live(entry);
        var stamp = string.Join('\n', entry.Id.ToString(), entry.Title, entry.Place,
            entry.Refs.GetValueOrDefault("chat"), entry.Refs.GetValueOrDefault("request"), entry.Refs.GetValueOrDefault("question"),
            entry.Refs.GetValueOrDefault("items"), entry.Refs.GetValueOrDefault("pairing"));
        var buttons = live.Actions.Select(action =>
        {
            var (title, glyph, tip, prominent) = action switch
            {
                HistoryAction.OpenSession => ("Open session", PDGlyph.Chat, "", false),
                HistoryAction.CopyId => ("Copy ID", PDGlyph.Copy, "", false),
                HistoryAction.AgentPrompt => ("Send to agent", PDGlyph.Clipboard, "Copy the join prompt to paste into an agent", false),
                _ => ("Review", PDGlyph.Open, "", true)
            };
            return new NoticeButton(action.ToString(), title, () => _ = navigation.Perform(action, entry), glyph, tip,
                Prominent: prominent, Stamp: stamp);
        }).ToArray();
        return new(buttons, live.Why, live.Showing);
    }

    private void Trim(object? sender, EventArgs e) => _ = notices.Trim(model.Settings.HistoryDays, DateTimeOffset.UtcNow);
    private void UpdateChanged(UpdateState _) => dispatcher.InvokeAsync(Reload);

    private void DaysChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SettingsModel.HistoryDays)) page?.DaysChanged();
    }

    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(AppModel.Pairing))
        {
            if (pairing is not null) pairing.PropertyChanged -= ModelChanged;
            pairing = model.Pairing;
            if (pairing is not null) pairing.PropertyChanged += ModelChanged;
        }
        Reload();
    }

    internal void Reload()
    {
        if (disposed || reloadPending || Window is not { IsVisible: true }) return;
        reloadPending = true;
        dispatcher.InvokeAsync(() =>
        {
            reloadPending = false;
            if (!disposed && Window is { IsVisible: true }) feed?.Reload();
        }, DispatcherPriority.Background);
    }

    public void Dispose()
    {
        disposed = true;
        daily.Stop();
        daily.Tick -= Trim;
        updates.Dispose();
        updater.Changed -= UpdateChanged;
        model.PropertyChanged -= ModelChanged;
        model.Settings.PropertyChanged -= DaysChanged;
        popups.HistoryChanged -= Reload;
        if (pairing is not null) pairing.PropertyChanged -= ModelChanged;
        Window?.Close();
        Window = null;
    }
}
