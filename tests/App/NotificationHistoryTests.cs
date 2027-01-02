using PadinaKit;
using static PadinaKit.NoticeWhat;
using RequestState = AgentsMessager.App.HistoryAvailability.RequestState;
using HistorySession = AgentsMessager.App.HistoryAvailability.SessionState;
using AgentsMessager.App;
using FileEnd = AgentsMessager.FileQuestionEnd.Kind;

namespace AgentsMessager.Tests;

public sealed class NotificationHistoryTests : World
{
    private static readonly DateTimeOffset At = DateTimeOffset.Parse("2026-12-31T10:00:00Z");
    private const string Marker = "PRIVATE-FIXTURE-MARKER";

    [Theory]
    [InlineData(RequestEnd.Allowed, Acted, NoticeWho.You, "allowed", "You allowed it")]
    [InlineData(RequestEnd.Denied, Acted, NoticeWho.You, "denied", "You denied it")]
    [InlineData(RequestEnd.Answered, Resolved, NoticeWho.App, "answered", "An earlier permission answered it")]
    [InlineData(RequestEnd.Left, Resolved, NoticeWho.App, "left", "The agent left")]
    [InlineData(RequestEnd.Moved, Resolved, NoticeWho.App, "moved", "The agent went on with a new session")]
    [InlineData(RequestEnd.Off, Resolved, NoticeWho.App, "off", "Approvals were switched off")]
    [InlineData(RequestEnd.Elsewhere, Resolved, NoticeWho.App, "elsewhere", "It no longer waits for you")]
    public async Task ApprovalEndings(RequestEnd reason, string what, string who, string code, string sentence)
    {
        var notices = new Notices(new Home(Dirs.New()));
        var entry = Entry("approval");
        notices.Present(entry, At);
        notices.RequestEnded(entry.Id.ToString(), reason);
        var step = (await Entries(notices)).Single().Steps.Last();
        Assert.Equal((what, who, code), (step.What, step.Who, step.Code));
        Assert.Equal(sentence, Notices.Words(step));
    }

    [Theory]
    [InlineData(FileEnd.Sent, true, Acted, NoticeWho.You, "sent")]
    [InlineData(FileEnd.Sent, false, Resolved, NoticeWho.Elsewhere, "elsewhere")]
    [InlineData(FileEnd.NotSent, false, Acted, NoticeWho.You, "notSent")]
    [InlineData(FileEnd.TakenBack, false, Resolved, NoticeWho.Elsewhere, "takenBack")]
    [InlineData(FileEnd.Elsewhere, false, Resolved, NoticeWho.Elsewhere, "elsewhere")]
    [InlineData(FileEnd.Saved, true, Acted, NoticeWho.You, "saved")]
    [InlineData(FileEnd.Saved, false, Resolved, NoticeWho.Elsewhere, "elsewhere")]
    [InlineData(FileEnd.Refused, false, Acted, NoticeWho.You, "refused")]
    [InlineData(FileEnd.Unavailable, false, Resolved, NoticeWho.Elsewhere, "takenBack")]
    public async Task FileEndings(FileEnd reason, bool asked, string what, string who, string code)
    {
        var notices = new Notices(new Home(Dirs.New()));
        var q = Question();
        notices.PresentFiles(q, At);
        if (reason == FileEnd.Sent && asked) notices.FileQuestionEnded(q.Id, new(FileEnd.Sending), At.AddSeconds(1));
        notices.FileQuestionEnded(q.Id, new(reason, q.Items[0].Id, asked), At.AddSeconds(2));
        var step = (await Entries(notices)).Single().Steps.Last();
        Assert.Equal((what, who, code), (step.What, step.Who, step.Code));
    }

    [Fact]
    public async Task AskAgainWithChangedWarningsAndExpire()
    {
        var notices = new Notices(new Home(Dirs.New()));
        var q = Question();
        var entry = Notices.Files(q);
        Assert.True(HistoryAvailability.Matches(q, entry));
        Assert.False(HistoryAvailability.Matches(q with { Chat = "another" }, entry));
        Assert.False(HistoryAvailability.Matches(q with { Items = [q.Items[0] with { Note = "a new warning" }] }, entry));
        Assert.False(HistoryAvailability.Matches(q with { Items = [q.Items[0] with { Lies = true }] }, entry));
        Assert.False(HistoryAvailability.Matches(q with { Items = [] }, entry));
        notices.PresentFiles(q, At);
        notices.FileQuestionEnded(q.Id, new(FileEnd.Unavailable, q.Items[0].Id), At.AddDays(3));
        Assert.Equal("expired", (await Entries(notices)).Single().Steps.Last().Code);
    }

    [Theory]
    [InlineData("session", nameof(HistorySession.Open), nameof(RequestState.Gone), 3, null)]
    [InlineData("session", nameof(HistorySession.Closed), nameof(RequestState.Gone), 2, "The session ended.")]
    [InlineData("session", nameof(HistorySession.Gone), nameof(RequestState.Gone), 1, "The session is gone.")]
    [InlineData("approval", nameof(HistorySession.Open), nameof(RequestState.Waiting), 1, null)]
    [InlineData("files", nameof(HistorySession.Open), nameof(RequestState.Waiting), 1, null)]
    [InlineData("pairing", nameof(HistorySession.Gone), nameof(RequestState.Waiting), 1, null)]
    [InlineData("files", nameof(HistorySession.Open), nameof(RequestState.Queued), 0, "Another request is answered first.")]
    [InlineData("approval", nameof(HistorySession.Open), nameof(RequestState.OtherPopup), 0, "Another pop-up is open.")]
    [InlineData("files", nameof(HistorySession.Open), nameof(RequestState.Working), 0, "The files are being worked on.")]
    [InlineData("pairing", nameof(HistorySession.Gone), nameof(RequestState.Working), 0, "The pairing is in progress.")]
    [InlineData("files", nameof(HistorySession.Open), nameof(RequestState.Changed), 1, "The question has changed.")]
    [InlineData("files", nameof(HistorySession.Open), nameof(RequestState.Gone), 1, "This request is no longer waiting.")]
    [InlineData("approval", nameof(HistorySession.Gone), nameof(RequestState.Gone), 0, "The session is gone.")]
    [InlineData("pairing", nameof(HistorySession.Gone), nameof(RequestState.Gone), 0, "The pairing ended.")]
    [InlineData("unknown", nameof(HistorySession.Gone), nameof(RequestState.Gone), 0, null)]
    public void LiveStates(string kind, string session, string request, int count, string? why)
    {
        var live = new HistoryAvailability(Enum.Parse<HistorySession>(session), Enum.Parse<RequestState>(request)).Live(Entry(kind));
        Assert.Equal(count, live.Actions.Count);
        Assert.Equal(why, live.Why);
        if (request == nameof(RequestState.Waiting))
            Assert.Contains(Assert.Single(live.Actions), new[] { HistoryAction.ReviewApproval, HistoryAction.ReviewFiles, HistoryAction.ReviewPairing });
    }

    [Theory]
    [InlineData(null, 7)]
    [InlineData("null", 7)]
    [InlineData("\"12\"", 7)]
    [InlineData("3.5", 7)]
    [InlineData("900", 7)]
    [InlineData("{}", 7)]
    [InlineData("1", 1)]
    [InlineData("365", 365)]
    public void InvalidHistoryDaysKeepOtherSettings(string? value, int days)
    {
        var home = new Home(Dirs.New());
        var fields = value is null ? "" : $",\"historyDays\":{value}";
        File.WriteAllText(home.File("settings.json"), "{\"popupSeconds\":23,\"sendFiles\":false,\"excludedFolders\":[\"~/fixture\"]" + fields + "}");
        var loaded = AppSettings.Load(home);
        Assert.Equal(days, loaded.HistoryDays);
        Assert.Equal(23, loaded.Popup);
        Assert.False(loaded.SendFiles);
        Assert.Equal(["~/fixture"], loaded.Folders);
        loaded.Save(home);
        Assert.Equal(days, AppSettings.Load(home).HistoryDays);
    }

    [Fact]
    public async Task StartupTrimsRemovesGoneAndClearedChatsThenInterrupts()
    {
        var home = new Home(Dirs.New());
        var notices = new Notices(home);
        var recent = At.AddDays(-1);
        notices.Present(Entry("session", "old"), At.AddDays(-8));
        notices.Present(Entry("files", "gone"), recent);
        notices.Present(Entry("approval", "cleared"), recent);
        var waiting = Entry("session", "waiting");
        var update = new NoticeEntry { Kind = "update", Title = "Version 2.0 is ready" };
        notices.Present(waiting, recent);
        notices.Present(update, recent);
        await notices.Flush();
        var restarted = new Notices(home);
        restarted.Start(7, new HashSet<string> { "old", "cleared", "waiting" },
            [new("clear", "cleared", "cli", 1, null, At.AddHours(-1).ToUnixTimeMilliseconds())], At);
        var result = await Entries(restarted);
        Assert.Equal(2, result.Count);
        Assert.Equal([NoticeWhat.Shown, Interrupted], result.Single(x => x.Id == waiting.Id).Steps.Select(s => s.What));
        Assert.Equal(NoticeWhat.Shown, Assert.Single(result.Single(x => x.Id == update.Id).Steps).What);
    }

    [Fact]
    public async Task SessionClearKeepsOtherEntriesAndLaterPresentations()
    {
        var notices = new Notices(new Home(Dirs.New()));
        var earlier = Entry("session", "one");
        var after = Entry("approval", "one");
        var other = Entry("session", "two");
        notices.Present(earlier, At);
        notices.Present(other, At);
        notices.Clear(new HashSet<string> { "one" }, At);
        notices.Present(after, At.AddSeconds(1));
        Assert.Equal(new[] { after.Id, other.Id }.Order(), (await Entries(notices)).Select(e => e.Id).Order());
        notices.Clear(null, At.AddSeconds(2));
        Assert.Empty(await Entries(notices));
    }

    [Fact]
    public async Task ClearFailureHasOnlyTheFixedAppError()
    {
        var home = new Home(Dirs.New());
        Directory.CreateDirectory(home.File("notices.jsonl"));
        var failed = false;
        var notices = new Notices(home) { OnClearFailed = () => failed = true };
        notices.Clear(null);
        await notices.Flush();
        Assert.True(failed);
    }

    [Theory]
    [InlineData("claude · PRIVATE-FIXTURE-MARKER", "/made-up/PRIVATE-FIXTURE-MARKER", "claude · Noam")]
    [InlineData("My Agent · a · b", @"C:\made-up\a · b\", "My Agent · Noam")]
    [InlineData("Review agent", "/made-up/PRIVATE-FIXTURE-MARKER", "Review agent · Noam")]
    [InlineData("claude", "/", "claude · Noam")]
    public void AnUnnamedAgentIsKeptWithoutItsFolder(string name, string cwd, string place) =>
        Assert.Equal(place, Notices.Approval(new(Guid.NewGuid().ToString(), "s", "t", "claude", name, cwd, "chat", "Topic", "Noam", true, At, null))!.Place);

    [Fact]
    public async Task ASecondPresentationStillWaitsForAFileThatIsOnItsWay()
    {
        var notices = new Notices(new Home(Dirs.New()));
        var rest = Question();
        var both = rest with { Items = [rest.Items[0], rest.Items[0] with { Id = "saving" }] };
        notices.PresentFiles(both, At);
        notices.PresentFiles(rest, At.AddSeconds(1));
        notices.FileQuestionEnded(rest.Id, new(FileEnd.Saved, "saving", true), At.AddSeconds(2));
        Assert.Equal("saved", (await Entries(notices)).Single().Steps.Last().Code);
    }

    [Fact]
    public async Task SavingTheDaysKeepsWhatAnAgentChangedMeanwhile()
    {
        var local = await Person("Dana");
        var settings = local.Model.Settings;
        await local.Engine.ExcludeFolder("~/fixture", exclude: true, "app");
        Assert.Null(await settings.SaveHistoryDays(30));
        settings.HistoryDaysSaved(30);
        Assert.Equal(30, settings.HistoryDays);
        Assert.Equal((30, "~/fixture"), (AppSettings.Load(local.Home).HistoryDays, Assert.Single(AppSettings.Load(local.Home).Folders)));
    }

    [Fact]
    public async Task OnlyDisplayedNamesTopicAndOpaqueRefsAreKept()
    {
        var local = await Person("Dana");
        var remote = await Person("Noam");
        await Pair(local, remote, "Noam", "Dana");
        var chat = await OpenChat(remote, local, "Dana", "Design review", Marker);
        await local.Engine.SetInstructions(chat, Marker, "app");
        var link = InviteV2.LinkPrefix + Marker;
        local.Model.AddConnection(link);
        local.Model.Error = Marker;
        var home = local.Home;
        var notices = new Notices(home);
        var q = Question();
        var approval = new ApprovalRequest(Guid.NewGuid().ToString(), Marker, Marker, "claude", "Review agent", Marker,
            null, "", "", true, At, Marker, ApprovalChange.Folder(Marker));
        var pairing = new PairingInfo("id-pairing", "inviter", "revealed", "peer", "Noam", [947229], At.AddHours(1), Marker,
            Marker, Marker, NameHint: Marker);
        notices.PresentFiles(q);
        notices.Present(Notices.Approval(approval)!);
        notices.Present(Notices.Pairing(pairing));
        notices.Present(Notices.Session(Guid.NewGuid(), new(chat, "Noam", "Design review", true)));
        await notices.Flush();
        var file = File.ReadAllText(home.File("notices.jsonl"));
        Assert.DoesNotContain(Marker, file);
        Assert.DoesNotContain(link, file);
        Assert.DoesNotContain("947229", file);
        Assert.Contains("Design review", file);
        Assert.Contains("Review agent", file);
        Assert.Contains("Noam", file);
    }

    [Theory]
    [InlineData("timeout", TimedOut, NoticeWho.App, null)]
    [InlineData("dismiss", Dismissed, NoticeWho.You, null)]
    [InlineData("open", Acted, NoticeWho.You, "opened")]
    [InlineData("copy", Acted, NoticeWho.You, "copied")]
    [InlineData("agent", Acted, NoticeWho.You, "agentPrompt")]
    [InlineData("decline", Acted, NoticeWho.You, "declined")]
    [InlineData("snooze", Snoozed, NoticeWho.You, null)]
    public async Task SessionEndings(string action, string what, string who, string? code)
    {
        var local = await Person("Dana");
        var remote = await Person("Noam");
        await Pair(local, remote, "Noam", "Dana");
        var chat = await OpenChat(remote, local, "Dana", "Review", Marker);
        var notices = new Notices(local.Home);
        var popup = new PopupModel(local.Engine, Copied.Add) { Notices = notices, Schedule = (_, _) => { } };
        await popup.Show(chat);
        popup.PresentNotice(popup.Current!);
        switch (action)
        {
            case "timeout": popup.TimeOut(); break;
            case "dismiss": popup.Dismiss(); break;
            case "open": popup.OpenChat(); break;
            case "copy": popup.CopyId(); break;
            case "agent": await popup.SendToAgent(); break;
            case "decline": await popup.Decline(); break;
            case "snooze": popup.Snooze(TimeSpan.FromMinutes(15)); break;
        }
        var step = (await Entries(notices)).Single().Steps.Last();
        Assert.Equal((what, who, code), (step.What, step.Who, step.Code));
        Assert.Equal(action == "snooze", step.Until is not null);
        Assert.DoesNotContain(Marker, File.ReadAllText(local.Home.File("notices.jsonl")));
    }

    [Fact]
    public async Task DisplacedSessionIsNotShownUntilItActuallyAppears()
    {
        var local = await Person("Dana");
        var remote = await Person("Noam");
        await Pair(local, remote, "Noam", "Dana");
        var first = await OpenChat(remote, local, "Dana", "First", "");
        var waiting = await OpenChat(remote, local, "Dana", "Waiting", "", "r2");
        var newer = await OpenChat(remote, local, "Dana", "Newer", "", "r3");
        var notices = new Notices(local.Home);
        var popup = new PopupModel(local.Engine, _ => { }) { Notices = notices, Schedule = (_, _) => { } };
        await popup.Show(first);
        popup.PresentNotice(popup.Current!);
        await popup.Show(waiting);
        Assert.Single(await Entries(notices));
        await popup.Show(newer);
        await Eventually("displaced notification", async () => (await Entries(notices)).Any(x => x.Refs["chat"] == waiting));
        var missed = (await Entries(notices)).Single(x => x.Refs["chat"] == waiting);
        Assert.Equal(NotShown, Assert.Single(missed.Steps).What);
        Assert.DoesNotContain(await Entries(notices), x => x.Refs["chat"] == newer);
        popup.Dismiss();
        await Eventually("newer card", () => popup.Current?.ChatId == newer);
        await popup.Show(waiting);
        popup.Dismiss();
        await Eventually("old card", () => popup.Current?.ChatId == waiting);
        popup.PresentNotice(popup.Current!);
        Assert.Equal([NotShown, ShownAgain], (await Entries(notices)).Single(x => x.Id == missed.Id).Steps.Select(s => s.What));
    }

    [Fact]
    public async Task AppAndAgentClearConnectedRowsAndTheAppCanClearEverything()
    {
        var local = await Person("Dana");
        var remote = await Person("Noam");
        await Pair(local, remote, "Noam", "Dana");
        var one = await OpenChat(remote, local, "Dana", "First", "One");
        var two = await OpenChat(remote, local, "Dana", "Second", "Two", "r2");
        var notices = new Notices(local.Home);
        await local.Engine.SetNoticeObservers(null, null, chats => notices.Clear(chats));
        notices.Present(Entry("session", one));
        notices.Present(Entry("session", two));
        notices.Present(new NoticeEntry { Kind = "pairing", Title = "A connection waits for your check" });

        await local.Engine.ClearHistory(one, "mcp:claude");
        Assert.Equal(2, (await Entries(notices)).Count);
        await local.Model.ClearHistory(two);
        Assert.Equal("pairing", Assert.Single(await Entries(notices)).Kind);
        await local.Model.ClearAllHistory();
        Assert.Empty(await Entries(notices));
    }

    [Fact]
    public async Task ASnoozedChatIsCheckedOnlyWhenItsReminderCanCome()
    {
        var local = await Person("Dana");
        var remote = await Person("Noam");
        await Pair(local, remote, "Noam", "Dana");
        var chat = await OpenChat(remote, local, "Dana", "Review", "Fixture");
        var now = DateTimeOffset.UtcNow;
        var notices = new Notices(local.Home);
        var free = false;
        var popup = new PopupModel(local.Engine, _ => { }, () => now)
        {
            Notices = notices, CanShowReminder = () => free, Schedule = (_, _) => { }
        };
        await popup.Show(chat);
        popup.PresentNotice(popup.Current!);
        popup.Snooze(TimeSpan.FromMinutes(15));
        await local.Engine.Terminate(chat);
        now += TimeSpan.FromMinutes(16);
        await popup.CheckSnoozes();
        Assert.Equal(Snoozed, Assert.Single(await Entries(notices)).Steps.Last().What);  // another card is up: nothing is decided yet
        free = true;
        await popup.CheckSnoozes();
        Assert.Null(popup.Current);
        var step = Assert.Single(await Entries(notices)).Steps.Last();
        Assert.Equal((Resolved, NoticeWho.Elsewhere, "elsewhere"), (step.What, step.Who, step.Code));
    }

    [Theory]
    [InlineData("connected", Acted, NoticeWho.You, "connected")]
    [InlineData("rejected", Acted, NoticeWho.You, "denied")]
    [InlineData("gone", Resolved, NoticeWho.Elsewhere, "elsewhere")]
    public async Task PairingEndingsFollowTheEngine(string action, string what, string who, string code)
    {
        var local = await Person("Dana");
        var remote = await Person("Noam");
        var (pairing, peer, _) = await Reveal(local, remote);
        var notices = local.Model.Notices = new Notices(local.Home);
        local.Model.PresentPairing(pairing);
        await local.Model.Refresh();
        switch (action)
        {
            case "connected":
                await local.Engine.ConfirmPairing(pairing.Id, pairing.Code, "Noam");
                await remote.Engine.ConfirmPairing(peer.Id, peer.Code, "Dana");
                await Eventually("connection", async () => await local.Engine.ConnectedAlias(pairing.Id) is not null);
                break;
            case "rejected":
                local.Model.Review(pairing);
                await local.Model.Pairing!.Reject();
                break;
            case "gone":
                await remote.Engine.RejectPairing(peer.Id);
                await Eventually("pairing ended", async () => (await local.Engine.Pairings()).All(p => p.State == "ended"));
                break;
        }
        await local.Model.Refresh();
        await Eventually("history outcome", async () => Assert.Single(await Entries(notices)).Steps.Count == 2);
        var step = Assert.Single(await Entries(notices)).Steps.Last();
        Assert.Equal((what, who, code), (step.What, step.Who, step.Code));
    }

    [Theory]
    [InlineData("approval", "hide", Acted, "later")]
    [InlineData("approval", "snooze", Snoozed, null)]
    [InlineData("files", "hide", Acted, "later")]
    [InlineData("files", "snooze", Snoozed, null)]
    public async Task PuttingOffAQuestionRecordsOnlyItsPresentationState(string kind, string action, string what, string? code)
    {
        var local = await Person("Dana");
        var notices = local.Model.Notices = new Notices(local.Home);
        var entry = Entry(kind);
        if (kind == "approval")
        {
            notices.Present(entry);
            if (action == "hide") local.Model.HideApproval(entry.Id.ToString());
            else local.Model.SnoozeApproval(entry.Id.ToString(), TimeSpan.FromMinutes(15));
        }
        else
        {
            var files = Question();
            notices.PresentFiles(files);
            if (action == "hide") local.Model.HideFiles(files.Id);
            else local.Model.SnoozeFiles(files.Id, TimeSpan.FromMinutes(15));
        }
        var step = Assert.Single(await Entries(notices)).Steps.Last();
        Assert.Equal((what, NoticeWho.You, code), (step.What, step.Who, step.Code));
        Assert.Equal(action == "snooze", step.Until is not null);
    }

    private static async Task<IReadOnlyList<NoticeEntry>> Entries(Notices notices)
    {
        await notices.Flush();
        return (await notices.History.Load()).Entries;
    }

    private static NoticeEntry Entry(string kind, string chat = "chat") => new()
    {
        Kind = kind, Title = "Fixture", Refs = new Dictionary<string, string> { ["chat"] = chat }
    };

    private static FileQuestion Question() => new()
    {
        Id = "in|fixture", Use = FileUse.Save, Chat = "fixture-chat", Person = "peer", With = "Dana", Topic = "Demo", At = At,
        Cwd = Marker, Items = [new()
        {
            Id = "file-id", Name = Marker + ".txt", Size = 12, Kind = FileKind.Text, Lies = false,
            Sha = "fixture-sha", Path = Marker, Copy = Marker, Note = Marker
        }]
    };
}
