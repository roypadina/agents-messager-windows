using System.Collections.Immutable;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using AgentsMessager.App;
using PadinaDesign;
using PadinaKit;
using RequestState = AgentsMessager.App.HistoryAvailability.RequestState;
using HistorySession = AgentsMessager.App.HistoryAvailability.SessionState;

namespace AgentsMessager.Tests;

public sealed class NotificationHistoryTests
{
    [Fact]
    public Task OnlyAnActuallyVisiblePresentationIsRecordedAndRebuildsDoNotCount() => WpfHost.Run(async () =>
    {
        await using var world = new PictureWorld();
        var (dana, _, open, _) = await world.Fixture();
        var notices = new Notices(dana.Peer.Home);
        dana.Model.Notices = notices;
        var approval = Approval(open);
        SetApprovals(dana.Model, approval);
        using var offscreen = new OffscreenPopups();
        using var queue = Queue(dana);
        await notices.Flush();
        Assert.Empty((await notices.History.Load()).Entries);  // parked: the queue has a card but the window isn't visible

        using (var host = new PopupHost(offscreen.Root))
        {
            Assert.Empty((await notices.History.Load()).Entries);  // even with a window allocated
            await host.Show();
            Assert.Equal(NoticeWhat.Shown, Assert.Single(await Steps()).What);
            host.Window.Hide();
            await host.Show();
            Assert.Single(await Steps());
        }

        SetApprovals(dana.Model, approval with { Name = "Redrawn" });
        await Idle();
        using (var host = new PopupHost(offscreen.Root)) await host.Show();
        Assert.Single(await Steps());

        dana.Model.HideApproval(approval.Id);
        await Idle();
        dana.Model.RevealApproval(approval.Id);
        await Idle();
        using (var host = new PopupHost(offscreen.Root)) await host.Show();
        Assert.Equal([NoticeWhat.Shown, NoticeWhat.Acted, NoticeWhat.ShownAgain], (await Steps()).Select(s => s.What));

        async Task<IReadOnlyList<NoticeStep>> Steps()
        {
            await notices.Flush();
            return Assert.Single((await notices.History.Load()).Entries).Steps;
        }
    });

    [Fact]
    public Task ReviewCannotReplaceASessionPopup() => WpfHost.Run(async () =>
    {
        await using var world = new PictureWorld();
        var (dana, _, open, requestChat) = await world.Fixture();
        await dana.Engine.SetApprovalGate(true);
        await dana.Model.Refresh();
        var approval = dana.Model.Approvals.First(r => r.ChatId == open);
        foreach (var waiting in dana.Model.Approvals) dana.Model.HideApproval(waiting.Id);
        using var offscreen = new OffscreenPopups();
        var session = new PopupModel(dana.Engine, _ => { });
        using var queue = Queue(dana, session);
        var entry = Notices.Approval(approval)!;
        var navigation = new HistoryNavigation(dana.Model, _ => { },
            item => queue.ReviewFromHistory(item, _ => { }, _ => { }));
        NoticeLive Live(NoticeEntry item) => HistoryDisplay.Buttons(item, queue.HistoryState(item), navigation);
        var wasAvailable = Assert.Single(Live(entry).Buttons!);
        await session.Show(requestChat);
        await Idle();
        using var host = new PopupHost(offscreen.Root);
        await host.Show();
        var reserved = offscreen.Popup;
        Assert.False(InvokeMenu(Live, entry, wasAvailable));
        var live = queue.HistoryState(entry).Live(entry);
        Assert.Empty(live.Actions);
        Assert.Equal("Another pop-up is open.", live.Why);
        await queue.ReviewFromHistory(entry, _ => throw new InvalidOperationException(), _ => throw new InvalidOperationException());
        Assert.Contains(approval.Id, dana.Model.HiddenApprovals);
        Assert.Same(reserved, offscreen.Popup);
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task AWarningClosesTheSecondStep(bool approval) => WpfHost.Run(async () =>
    {
        await using var world = new PictureWorld();
        var dana = await world.Make("Dana");
        using var offscreen = new OffscreenPopups();
        var request = Approval("chat");
        var files = Question();
        if (approval) SetApprovals(dana.Model, request);
        else SetFiles(dana.Model, files);
        using var queue = Queue(dana);
        var card = offscreen.Card;
        card.Sign.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        await Task.Delay(750);
        if (approval) card.Buttons.Single(b => b.Text == "Every agent…").Items![0]!.Run!();
        else card.Buttons.Single(b => b.Text == "All sessions…").Run!();
        await Idle();
        var second = offscreen.Card;
        Assert.NotEqual(card.Title, second.Title);
        if (approval) SetApprovals(dana.Model, request with { Twin = true });
        else SetFiles(dana.Model, files with { Items = [files.Items[0] with { Lies = true, Note = "Content doesn't fit its name" }] });
        await Idle();
        Assert.NotEqual(second.Title, offscreen.Card.Title);
        Assert.DoesNotContain(offscreen.Card.Buttons, b => b.Text is "Every agent…" or "All sessions…");
    });

    [Fact]
    public Task HistorySheetSuppressesBothMouseEventsFor700Milliseconds() => WpfHost.Run(async () =>
    {
        var window = new Window();
        HistorySheetGuard.Attach(window);
        foreach (var routed in new[] { UIElement.PreviewMouseDownEvent, UIElement.PreviewMouseUpEvent })
        {
            var early = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = routed };
            window.RaiseEvent(early);
            Assert.True(early.Handled);
        }
        Assert.False(HistorySheetGuard.AcceptsMouse(TimeSpan.FromMilliseconds(699)));
        Assert.True(HistorySheetGuard.AcceptsMouse(TimeSpan.FromMilliseconds(700)));
        await Task.Delay(750);
        var late = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseDownEvent };
        window.RaiseEvent(late);
        Assert.False(late.Handled);
    });

    [Fact]
    public Task ACardThatWasPushedAsideIsShownAgainAndOneFromHistoryIgnoresTheFirstClick() => WpfHost.Run(async () =>
    {
        await using var world = new PictureWorld();
        var (dana, _, open, _) = await world.Fixture();
        await dana.Engine.SetApprovalGate(true);
        await dana.Model.Refresh();
        var notices = dana.Model.Notices = new Notices(dana.Peer.Home);
        foreach (var waiting in dana.Model.Approvals) dana.Model.HideApproval(waiting.Id);
        var approval = dana.Model.Approvals.First(r => r.ChatId == open);
        var question = Question();
        SetFiles(dana.Model, question);
        using var offscreen = new OffscreenPopups();
        using var queue = Queue(dana);
        using (var host = new PopupHost(offscreen.Root)) await host.Show();

        await queue.ReviewFromHistory(Notices.Approval(approval)!, _ => { }, _ => { });
        Assert.Contains(approval.Id, dana.Model.HiddenApprovals);  // the file card is in front: nothing moves
        dana.Model.RevealApproval(approval.Id);
        await Idle();
        using (var host = new PopupHost(offscreen.Root)) await host.Show();
        dana.Model.HideApproval(approval.Id);
        await Idle();
        using (var host = new PopupHost(offscreen.Root)) await host.Show();
        await notices.Flush();
        var files = (await notices.History.Load()).Entries.Single(e => e.Kind == "files");
        Assert.Equal([NoticeWhat.Shown, NoticeWhat.ShownAgain], files.Steps.Select(s => s.What));

        dana.Model.HideFiles(question.Id);
        await Idle();
        await queue.ReviewFromHistory(Notices.Approval(approval)!, _ => { }, _ => { });
        await Idle();
        using (var host = new PopupHost(offscreen.Root))
        {
            await host.Show();
            var early = new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseDownEvent };
            host.Window.RaiseEvent(early);
            Assert.True(early.Handled);
        }
    });

    [Fact]
    public Task CtrlYRemainsRedoInEditorsAndTheTrayReachesHistory() => WpfHost.Run(() =>
    {
        Assert.True(PanelParts.HistoryShortcut(Key.Y, ModifierKeys.Control, new Button()));
        Assert.False(PanelParts.HistoryShortcut(Key.Y, ModifierKeys.Control, new TextBox()));
        Assert.False(PanelParts.HistoryShortcut(Key.Y, ModifierKeys.Control, new RichTextBox()));
        Assert.False(PanelParts.HistoryShortcut(Key.Y, ModifierKeys.Control | ModifierKeys.Shift, null));
        var opened = 0;
        var actions = new WindowActions(_ => { }, () => { }, () => { }, () => { }, () => { }, History: () => opened++);
        var names = StatusTray.Menu(actions, false, () => { }, [], new("Check for Updates"), [], [], () => { }).ToList();
        var log = names.FindIndex(item => item?.Title == "Log…");
        Assert.Equal(HistoryDisplay.Title, names[log + 1]?.Title);
        names[log + 1]!.Run!();
        Assert.Equal(1, opened);
    });

    [Fact]
    public Task HistoryButtonsAndTheirMenuRoutesNeverAnswerAnyQuestion() => WpfHost.Run(async () =>
    {
        await using var world = new PictureWorld();
        var (dana, noam, chat, _) = await world.Fixture();
        var engine = dana.Engine;
        await engine.SetApprovalGate(true);
        await PictureWorld.WaitFor("file support", async () => (await noam.Engine.Connections()).Any(c => c.Fc is > 0));
        var path = noam.Peer.Home.File("fixture.txt");
        File.WriteAllText(path, "Sample");
        var send = await noam.Engine.SendFiles(chat, Engine.CopyToSend([path], noam.Peer.Home));
        await noam.Engine.AnswerSend(send, true);
        await PictureWorld.WaitFor("file question", async () => (await engine.FileQuestions()).Count == 1);

        var visitor = await world.Make("Maya");
        var invite = await engine.CreateInvite("Maya");
        await visitor.Engine.OpenInvite(invite.Link);
        await PictureWorld.WaitFor("pairing code", async () => (await engine.Pairings()).Any(p => p.NeedsCode));
        await dana.Model.Refresh();
        var requests = await engine.ApprovalRequests();
        Assert.NotEmpty(requests);
        var files = Assert.Single(await engine.FileQuestions());
        var pairing = Assert.Single(await engine.Pairings(), p => p.NeedsCode);
        await PictureWorld.WaitFor("outbox", () => engine.Read(e => e.S.Outbox.Count == 0));
        var before = await Snapshot(engine);
        var answers = 0;
        await engine.SetNoticeObservers((_, _) => Interlocked.Increment(ref answers), (_, _) => Interlocked.Increment(ref answers), null);
        var entries = new[]
        {
            Notices.Session(Guid.NewGuid(), new PopupModel.Item(chat, "Noam", "Fixture", false)),
            Notices.Approval(requests[0])!,
            Notices.Files(files),
            Notices.Pairing(pairing)
        };

        using var offscreen = new OffscreenPopups();
        using var queue = Queue(dana);
        var tasks = new List<Task>();
        var reviewed = new List<string>();
        foreach (var request in requests) dana.Model.HideApproval(request.Id);
        dana.Model.CloseCard();
        dana.Model.HideFiles(files.Id);
        await Idle();
        var nav = new HistoryNavigation(dana.Model, dana.Model.Select, entry =>
        {
            reviewed.Add(entry.Kind);
            var task = queue.ReviewFromHistory(entry, _ => { }, _ => { });
            tasks.Add(task);
            return task;
        });

        foreach (var entry in entries)
        {
            // Give each real waiting request its turn without answering one in order to reach another.
            if (entry.Kind is "files" or "pairing")
            {
                foreach (var request in requests) dana.Model.HideApproval(request.Id);
                dana.Model.CloseCard();
                if (entry.Kind == "pairing") dana.Model.HideFiles(files.Id);
                await Idle();
            }

            if (entry.Kind != "session") Assert.Equal(RequestState.Waiting, queue.HistoryState(entry).Request);
            foreach (var session in Enum.GetValues<HistorySession>())
            foreach (var question in Enum.GetValues<RequestState>())
            {
                var state = new HistoryAvailability(session, question);
                NoticeLive Live(NoticeEntry e) => HistoryDisplay.Buttons(e, state, nav);
                var buttons = Live(entry).Buttons!;
                if (entry.Kind != "session" && question == RequestState.Waiting)
                    Assert.Equal("Review", Assert.Single(buttons).Title);

                foreach (var button in buttons)
                {
                    Assert.Null(button.Menu);
                    button.Run!();  // the card
                    await Task.WhenAll(tasks);
                    Assert.True(InvokeMenu(Live, entry, button));  // the kit routes the context menu through this same validation
                    await Task.WhenAll(tasks);
                }
            }
            if (entry.Kind == "approval")
            {
                Assert.DoesNotContain(requests[0].Id, dana.Model.HiddenApprovals);
                Assert.All(requests.Skip(1), other => Assert.Contains(other.Id, dana.Model.HiddenApprovals));
            }
            if (entry.Kind == "files") Assert.DoesNotContain(files.Id, dana.Model.HiddenFiles);
            if (entry.Kind == "pairing") Assert.Equal(pairing.Id, dana.Model.Card?.Info?.Id);
        }
        Assert.Equal(new[] { "approval", "files", "pairing" }, reviewed.Distinct());

        using var updater = UpdateFixture(dana.Peer.Home);
        using var history = new HistoryDisplay(new Notices(dana.Peer.Home), dana.Model, queue, updater, _ => { }, _ => { }, _ => { });
        var update = new NoticeEntry
        {
            Kind = "update", Title = "Version 2.0 is ready", Refs = new Dictionary<string, string> { ["version"] = "2.0" }
        };
        Assert.Empty(history.Live(update).Buttons ?? []);
        typeof(Updater).GetField("state", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(updater, new UpdateState(UpdateStatus.Available, "2.0"));
        var whatsNew = Assert.Single(history.Live(update).Buttons!);
        Assert.Equal("What's New…", whatsNew.Title);
        whatsNew.Run!();
        Assert.True(InvokeMenu(history.Live, update, whatsNew));
        Assert.Equal(before, await Snapshot(engine));
        Assert.Equal(0, Volatile.Read(ref answers));
    });

    internal static Updater UpdateFixture(Home home) => new(new KitApp
    {
        Name = "Agents Messager", Slug = "agents-messager", Version = "1.0", DataFolder = home.Path,
        Repo = new Uri("https://example.invalid/owner/app"), UpdateFeed = new Uri("https://example.invalid/appcast"),
        UpdateKey = "fixture"
    }, new KitStore(null), new(() => null, _ => Task.CompletedTask, () => { }, run => run(), () => TimeSpan.Zero));

    private static bool InvokeMenu(Func<NoticeEntry, NoticeLive> live, NoticeEntry entry, NoticeButton button) =>
        (bool)typeof(NoticeHistoryPage).Assembly.GetType("PadinaKit.NoticeViewRules")!
            .GetMethod("Invoke", BindingFlags.Static | BindingFlags.NonPublic)!.Invoke(null, [live, entry, button, null])!;

    private static Task<string> Snapshot(Engine engine) => engine.On(async () => System.Text.Json.JsonSerializer.Serialize(new
    {
        Requests = await engine.ApprovalRequests(), Allowed = await engine.AllowedAgents(), Saved = await engine.SavedApprovals(),
        Wide = await engine.WideApprovals(), Files = await engine.FileQuestions(), Rules = await engine.FileAllowances(),
        Pairings = await engine.Pairings(), Chats = await engine.Chats(), Posts = engine.S.Outbox.Keys.Order().ToArray(),
        Agents = engine.Sessions.OrderBy(s => s.Key).Select(s => new { s.Key, s.Value.AllowedOnce, s.Value.Permits, s.Value.Denied, s.Value.Notices })
    }));

    private static async Task Idle() => await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
    private static PopupQueue Queue(PictureWorld.Person person, PopupModel? popup = null) =>
        new(person.Model, popup ?? new PopupModel(person.Engine, _ => { }), _ => { }, () => { }, _ => { });

    private static ApprovalRequest Approval(string chat) => new(Guid.NewGuid().ToString(), "session", chat, "claude",
        "Review agent", @"C:\Demo", chat, "Review requests", "Noam", true, DateTimeOffset.UtcNow, null, Person: "fixture-person");

    private static FileQuestion Question() => new()
    {
        Id = "fixture", Use = FileUse.Save, Chat = "chat", Person = "fixture-person", With = "Dana", Topic = "Review",
        At = DateTimeOffset.UtcNow, Items = [new()
        {
            Id = "item", Name = "fixture.txt", Size = 10, Kind = FileKind.Text, Lies = false, Sha = "sha", Path = ""
        }]
    };

    private static void SetApprovals(AppModel model, params ApprovalRequest[] requests) =>
        typeof(AppModel).GetProperty(nameof(AppModel.Approvals))!.SetValue(model, requests.ToImmutableList());

    private static void SetFiles(AppModel model, params FileQuestion[] questions) =>
        typeof(AppModel).GetProperty(nameof(AppModel.FileQuestions))!.SetValue(model, questions.ToImmutableList());

    private sealed class PopupHost(FrameworkElement root) : IDisposable
    {
        internal Window Window { get; } = new()
        {
            Content = root, ShowActivated = false, ShowInTaskbar = false, WindowStyle = WindowStyle.None,
            Left = -32000, Top = -32000, Width = 480, Height = 280, WindowStartupLocation = WindowStartupLocation.Manual
        };
        internal async Task Show() { Window.Show(); await Idle(); }
        public void Dispose() { Window.Content = null; Window.Close(); }
    }

    private sealed class OffscreenPopups : IDisposable
    {
        private readonly PropertyInfo offscreen = typeof(PDPopup).GetProperty("Offscreen", BindingFlags.Static | BindingFlags.NonPublic)!;
        internal FrameworkElement Root { get; private set; } = null!;
        internal PDPopup Popup { get; private set; } = null!;
        internal PDPopupContent Card => (PDPopupContent)typeof(PDPopup).GetField("_said", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Popup)!;
        internal OffscreenPopups()
        {
            Action<PDPopup, FrameworkElement, Rect> place = (p, root, _) => (Popup, Root) = (p, root);
            offscreen.SetValue(null, (new Rect(0, 0, 1024, 768), place));
        }
        public void Dispose() => offscreen.SetValue(null, null);
    }
}
