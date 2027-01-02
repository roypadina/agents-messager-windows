using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using PadinaDesign;
using PadinaKit;
using Icon = System.Drawing.Icon;

namespace AgentsMessager.App;

internal sealed class StatusTray : IDisposable
{
    private readonly AppModel model;
    private readonly WindowActions actions;
    private readonly Action reviewApprovals, reviewFiles;
    private readonly PDTray tray;
    private readonly KitParts kit;
    private readonly DispatcherTimer retryIcon = new() { Interval = TimeSpan.FromSeconds(30) };
    private Dictionary<TrayState, Icon> icons = [];
    private PDPanelWindow? panel;

    internal StatusTray(AppModel model, WindowActions actions, Action reviewApprovals, Action reviewFiles, KitParts kit)
    {
        this.model = model;
        this.actions = actions;
        this.kit = kit;
        (this.reviewApprovals, this.reviewFiles) = (reviewApprovals, reviewFiles);
        icons = MakeIcons();
        // NotifyIcon, underneath PDTray, re-adds its icon on Explorer's TaskbarCreated message.
        tray = new PDTray(icons[State(model.Counts, model.NeedsYou)], Toggle, () =>
        {
            ClosePanel();
            return Menu(actions, model.Compat.UpdateRequired, () => PanelParts.OpenReleases(model),
                kit.Cards.Entries(), UpdateMenu.Entry(kit.Updater), ContactMenu.Entries(kit.Cards.Report),
                kit.Guide.MenuEntries(), kit.Cards.OpenTip);
        });
        model.PropertyChanged += Changed;
        PDLook.Changed += ReloadIcons;
        Update();
        // At sign-in Explorer may have missed the first icon before it was ready.
        retryIcon.Tick += (_, _) =>
        {
            retryIcon.Stop();
            tray.ShowAgain();
        };
        retryIcon.Start();
    }

    internal static TrayState State(Counts? counts, bool needsYou) => needsYou ? TrayState.NeedsYou :
        StatusItem.Numbers(counts).Waiting > 0 ? TrayState.Unread : TrayState.Clear;

    internal static PDMenuEntry?[] Menu(WindowActions actions, bool updateRequired, Action openReleases,
        IReadOnlyList<PDMenuEntry> cards, PDMenuEntry update, IReadOnlyList<PDMenuEntry> reports,
        IReadOnlyList<PDMenuEntry> guide, Action tip) =>
    [
        .. cards,
        .. (cards.Count > 0 ? new PDMenuEntry?[] { null } : []),
        .. (updateRequired ? new PDMenuEntry?[]
        {
            new("Update Required", Enabled: false),
            actions.CanUpdate ? new("Update Agents Messager…", actions.CheckForUpdate) : new("Open releases page…", openReleases),
            null
        } : []),
        new("Sessions…", () => actions.Tab(MainTab.Chats)),
        new("Connections…", () => actions.Tab(MainTab.Connections)),
        new("Add connection…", actions.Add),
        new("Log…", () => actions.Tab(MainTab.Log)),
        .. (actions.History is { } history ? new[] { new PDMenuEntry(HistoryDisplay.Title, history, "Ctrl+H", PDGlyph.History) } : []),
        null,
        update,
        null,
        new("Settings…", actions.Settings, "Ctrl+,"),
        null,
        .. reports,
        null,
        new("About Agents Messager", actions.About),
        .. guide,
        new("Support on Ko-fi ☕", tip),
        null,
        new("Quit Agents Messager", actions.Quit),
    ];

    private static Dictionary<TrayState, Icon> MakeIcons() => Enum.GetValues<TrayState>().ToDictionary(s => s, AppIcon.TrayIcon);

    private void Changed(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(AppModel.Counts) or nameof(AppModel.NeedsYou)) Update();
    }

    private void Update()
    {
        tray.Icon = icons[State(model.Counts, model.NeedsYou)];
        tray.Tip = StatusItem.Label(model.Counts, model.NeedsYou);
    }

    private void ReloadIcons()
    {
        var previous = icons;
        icons = MakeIcons();
        Update();
        foreach (var icon in previous.Values) icon.Dispose();
    }

    private void Toggle()
    {
        if (panel is not null) { ClosePanel(); return; }
        kit.MakeWay();
        var actionsInside = actions with
        {
            Tab = tab => Run(() => actions.Tab(tab)), Add = () => Run(actions.Add),
            History = () => Run(() => actions.History?.Invoke()),
            Settings = () => Run(actions.Settings), About = () => Run(actions.About), Quit = () => Run(actions.Quit),
            CheckForUpdate = () => Run(actions.CheckForUpdate ?? (() => PanelParts.OpenReleases(model))),
        };
        var content = StatusPanelView.Build(model, actionsInside, () => Run(reviewApprovals), () => Run(reviewFiles));
        var room = SystemParameters.WorkArea;
        var width = Math.Max(1, Math.Min(400, room.Width - 24));
        content.Measure(new Size(width, Math.Max(1, room.Height - 24)));
        panel = new PDPanelWindow(width, Math.Ceiling(content.DesiredSize.Height)) { Content = content };
        PanelParts.WindowKeys(panel, actionsInside.Settings, history: actionsInside.History);
        var shownAt = Stopwatch.GetTimestamp();
        panel.Closed += (_, _) =>
        {
            tray.PanelClosed = DateTime.UtcNow;
            panel = null;
            kit.PanelClosed(Stopwatch.GetElapsedTime(shownAt));
        };
        panel.ShowAtTray();
    }

    private void Run(Action action) { ClosePanel(); action(); }

    internal void ClosePanel() => panel?.Close();

    public void Dispose()
    {
        retryIcon.Stop();
        ClosePanel();
        model.PropertyChanged -= Changed;
        PDLook.Changed -= ReloadIcons;
        tray.Dispose();
        foreach (var icon in icons.Values) icon.Dispose();
    }
}

internal sealed record WindowActions(Action<MainTab> Tab, Action Add, Action Settings, Action About, Action Quit,
    bool CanUpdate = false, Action? CheckForUpdate = null, Action? ReportBug = null, Action? History = null);
