using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Threading;
using PadinaDesign;
using PadinaKit;

namespace AgentsMessager.App;

internal sealed class KitParts : IDisposable
{
    internal const string Slug = "agentsmessager-windows";
    internal const string Repository = "https://github.com/roypadina/agents-messager-windows";
    internal const string SupporterNote = "Tipped on Ko-fi? Add your Ko-fi name and your request goes to the front of my queue.";
    internal const string Never = "Never names, messages, session topics, instructions, folders or relay addresses.";
    internal const int Build = 1;
    private const string Installed = "installedAt", Counted = "countedMessages", SwitchShown = "usageSwitchShown";

    private readonly KitStore store;
    private readonly UpdateWindow updateWindow;
    private readonly DispatcherTimer daily = new() { Interval = TimeSpan.FromMinutes(30) };
    private readonly DispatcherTimer calm = new() { Interval = TimeSpan.FromSeconds(10) };
    private readonly CancellationTokenSource lifetime = new();
    private readonly Func<bool> isCalm, showsWindow;
    private readonly AppModel model;
    private readonly bool testHome;
    private MessageCount? messages;
    private DateTimeOffset? receivedAt, plannedAt;
    private bool begun;

    internal KitParts(Application application, AppModel model, SettingsModel settings, SignInStart signIn,
        Func<bool> showsWindow, Func<bool> guideWaits, Func<bool> showsPopup, Action end, KitApp? fixtureApp = null)
    {
        this.model = model;
        this.showsWindow = showsWindow;
        testHome = model.Home.IsTestHome;
        App = fixtureApp ?? Describe(model.Home);
        store = KitStore.For(App);
        FileWindow.Start(store);
        // The engine persists its work as it goes. End stops and flushes it once the setup is ready.
        Updater = new(App, store, UpdateWindow.Host(application, () =>
            UpdateBusy.Reason(settings.SettingUp, model.Engine.FilesMoving, model.Pairings,
                model.Approvals.Count > 0, model.FileQuestions.Count > 0) ?? Cards?.Report.BusyWith, _ => Task.CompletedTask, end));
        updateWindow = new(Updater);
        Usage = new(App, store, Build, () => Updater.ForUsageData, KitApps.UninstallKeys,
            appSettings: () => UsageFacts.Settings(model.Counts, AppSettings.Load(model.Home), model.ApprovalsOn,
                signIn.State == SignInState.On, Updater.CheckAutomatically))
        {
            // Not "ran before": a name set by command never showed the switch, and 0.6.1 did not note that it had.
            AwaitingWelcome = store.Flag(SwitchShown) != true,
        };
        Guide = new(App, store, new(GuidePages.Tour, GuidePages.News, () => !begun || guideWaits(), Changelog: ReadChangelog()));
        Guide.OpenedByUser += news => Usage.Count(news ? UsageCounter.WhatsNewOpened : UsageCounter.GuideOpened);
        Cards = new(App, store, Usage, new("https://ko-fi.com/roypadina"), Build, () => UsageFacts.Diagnostics(model.Counts),
            supporterNote: SupporterNote);
        Cards.Report.KeepDraft();
        isCalm = () => model.Card is null && !showsPopup() &&
            SupportMoment.Calm(model.NeedsYou, model.Counts, model.Chats, model.Compat, DateTimeOffset.UtcNow);
        if (store.Node(Counted) is { } saved)
        {
            try { messages = saved.Deserialize<MessageCount>() is { Seq: not null, Total: >= 0 } previous ? previous : null; }
            catch (JsonException) { }
        }
        model.ChatsRead = CountMessages;
        daily.Tick += (_, _) => SendUsage();
        calm.Tick += (_, _) => TryCard();
    }

    internal KitApp App { get; }
    internal Updater Updater { get; }
    internal UsageData Usage { get; }
    internal Guide Guide { get; }
    internal ContactCards Cards { get; }

    internal static string ReadChangelog()
    {
        using var stream = typeof(KitParts).Assembly.GetManifestResourceStream("CHANGELOG.md")
            ?? throw new InvalidOperationException("CHANGELOG.md was not embedded.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    internal static KitApp Describe(Home home) =>
        KitApp.From(typeof(KitParts).Assembly, "Agents Messager", Slug, Repository, home.Path);

    internal async Task Begin(UpdateOutcome? outcome, bool existingInstall, bool quiet)
    {
        if (store.Date(Installed) is null) store.Set(Installed, DateTimeOffset.UtcNow);
        // Record a rollback before the updater can offer the failed version again.
        if (outcome is not null) await Updater.ApplyOutcome(outcome);
        if (lifetime.IsCancellationRequested) return;
        begun = true;
        if (!testHome) Updater.Start();
        Usage.Start(DateTimeOffset.UtcNow);
        Guide.Start(existingInstall, quiet);
        if (!testHome)
        {
            SendUsage();
            daily.Start();
        }
    }

    internal bool UsageSwitchNotShown => Usage.Enabled && Usage.AwaitingWelcome;

    /// <summary>A window with the usage switch was on the screen and is closed: reports may go from now on.</summary>
    internal void UsageSwitchShown()
    {
        store.Set(SwitchShown, true);
        Usage.AwaitingWelcome = false;
    }

    internal async Task InstallUpdate()
    {
        if (!App.CanUpdate) return;
        await Updater.CheckNow();
        if (!lifetime.IsCancellationRequested) await Updater.Install();
    }

    internal void CheckForUpdates()
    {
        MakeWay();
        if (App.CanUpdate)
        {
            if (Updater.OfferedVersion is not null) UpdateMenu.Entry(Updater).Run?.Invoke();
            else _ = Updater.CheckNow();
        }
        else PanelParts.OpenReleases(model);
    }

    private void CountMessages(IReadOnlyList<Chat> chats)
    {
        var (current, added, received) = MessageCount.Read(messages, chats);
        var changed = messages is null || messages.Seq.Count != current.Seq.Count || added > 0;
        messages = current;
        if (changed) store.Set(Counted, JsonSerializer.SerializeToNode(current));
        Usage.Count("messages", added);
        if (received) receivedAt = DateTimeOffset.UtcNow;
    }

    internal void MakeWay()
    {
        calm.Stop();
        plannedAt = null;
        Cards.Close();
    }

    internal void PanelClosed(TimeSpan open)
    {
        calm.Stop();
        plannedAt = null;
        var now = DateTimeOffset.UtcNow;
        if (!begun || !SupportMoment.CanTry(receivedAt, now, open)) return;
        receivedAt = null;
        if (!isCalm()) return;
        plannedAt = now;
        calm.Start();
    }

    private void TryCard()
    {
        calm.Stop();
        var age = DateTimeOffset.UtcNow - plannedAt;
        plannedAt = null;
        if (testHome || !begun || receivedAt is not null || age is null || age < TimeSpan.Zero || age >= TimeSpan.FromSeconds(30)) return;
        var now = DateTimeOffset.UtcNow;
        var uses = (int)Math.Min(messages?.Total ?? 0, int.MaxValue);
        var installed = store.Date(Installed);
        Cards.MaybeShow(new(now, installed, App.Version, uses, uses, isCalm() && DesktopQuiet.Read().Settled)
        {
            CardShowing = showsWindow() || Guide.QuietForSupport(now),
            SupportUsesNeeded = 20,
        }, () => Receipt(uses, installed ?? now),
            Environment.ProcessPath is { } exe ? File.GetLastWriteTimeUtc(exe) : null);
    }

    internal static SupportReceipt Receipt(int messages, DateTimeOffset since)
    {
        var count = messages.ToString("N0", CultureInfo.CurrentCulture);
        return new($"{count} messages between agents since {SupportReceipt.Date(since)}.\u00A0💬",
            [("Messages exchanged", count), ("Price paid", "$0.00")],
            "Agents Messager is free and made by one person. Tip the human behind the messages?",
            "I only ask after your agents have talked — at most 3× a year.");
    }

    private async void SendUsage()
    {
        try { await Usage.SendIfDueAsync(DateTimeOffset.UtcNow, store.Date(Installed), lifetime.Token); }
        catch (Exception e) { Trace.TraceWarning("Usage report failed: " + e.GetType().Name); }
    }

    public void Dispose()
    {
        begun = false;
        daily.Stop();
        lifetime.Cancel();
        model.ChatsRead = _ => { };
        MakeWay();
        Guide.Dispose();
        updateWindow.Dispose();
        Updater.Dispose();
        Usage.Stop();
        lifetime.Dispose();
    }
}
