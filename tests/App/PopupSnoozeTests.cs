using AgentsMessager.App;

namespace AgentsMessager.Tests;

public sealed class PopupSnoozeTests : World
{
    private static readonly TimeSpan Short = TimeSpan.FromMinutes(15);

    [Fact]
    public Task ARequestReturnsAsTheSameItemWithItsOwnTimeout() => UiThread.Run(async () =>
    {
        var (dana, noam, request) = await Fixture();
        var at = DateTimeOffset.UnixEpoch;
        var timers = new List<Action>();
        var popup = new PopupModel(dana.Engine, _ => { }, () => at) { Schedule = (_, fire) => timers.Add(fire) };
        await popup.Show(request);
        var original = popup.Current!;
        popup.Snooze(Short);
        Assert.Null(popup.Current);
        await popup.Show(request);  // an incoming event for the same chat cannot repeat the pop-up
        Assert.Null(popup.Current);
        at += Short - TimeSpan.FromSeconds(1);
        await popup.CheckSnoozes();
        Assert.Null(popup.Current);

        var second = await OpenChat(noam, dana, "Dana", "Another request", "Could you check this?", "n9");
        await popup.Show(second);
        at += TimeSpan.FromHours(1);  // time asleep counts
        await popup.CheckSnoozes();
        Assert.Equal(second, popup.Current?.ChatId);
        popup.Dismiss();
        await Eventually("the snoozed request is shown", () => Task.FromResult(ReferenceEquals(original, popup.Current)));
        timers[0]();
        Assert.Same(original, popup.Current);
        timers[^1]();
        Assert.Null(popup.Current);
    });

    [Fact]
    public Task ARequestThatWasJoinedWhileSnoozedStaysAway() => UiThread.Run(async () =>
    {
        var (dana, _, request) = await Fixture();
        var at = DateTimeOffset.UnixEpoch;
        var popup = new PopupModel(dana.Engine, _ => { }, () => at) { Schedule = (_, _) => { } };
        await popup.Show(request);
        Assert.True(popup.Current?.IsRequest);
        popup.Snooze(Short);
        await dana.Engine.Join(request, "d1");
        at += Short;
        await popup.CheckSnoozes();
        Assert.Null(popup.Current);
    });

    [Fact]
    public Task AnUnattendedMessageIsCheckedAgainWhenItCanBeShown() => UiThread.Run(async () =>
    {
        var (dana, noam, _) = await Fixture();
        var chat = dana.Model.SelectedChat!;
        await dana.Engine.Disconnect("d1");
        await dana.Engine.Disconnect("d2");
        await noam.Engine.Send(chat, "A new note", "claude", "n1");
        await Eventually("the unread message arrives", async () =>
            (await dana.Engine.ChatList()).Single(c => c.ChatId == chat).UnreadUnattended > 0);
        var at = DateTimeOffset.UnixEpoch;
        var free = true;
        var popup = new PopupModel(dana.Engine, _ => { }, () => at)
            { Schedule = (_, _) => { }, CanShowReminder = () => free };
        await popup.Show(chat);
        var original = popup.Current!;
        Assert.False(original.IsRequest);
        popup.Snooze(Short);
        at += Short;
        await popup.CheckSnoozes();
        Assert.Same(original, popup.Current);

        popup.Snooze(Short);
        free = false;
        at += Short;
        await popup.CheckSnoozes();
        Assert.Null(popup.Current);
        await dana.Engine.Hello(new SessionInfo { Id = "d3", Agent = "claude", Cwd = Folder("d3") });
        await dana.Engine.Join(chat, "d3");
        Assert.Equal(0, (await dana.Engine.ChatList()).Single(c => c.ChatId == chat).UnreadUnattended);
        free = true;
        await popup.CheckSnoozes();
        Assert.Null(popup.Current);
    });

    [Fact]
    public async Task CancelOrReplaceWhileCheckingKeepsAnOldWakeFromRunning()
    {
        var at = DateTimeOffset.UnixEpoch;
        var snoozes = new PopupSnoozes(() => at);
        var stillWaiting = new TaskCompletionSource<bool>();
        var wakes = new List<string>();
        snoozes.Later("one", Short, () => wakes.Add("old"), () => stillWaiting.Task);
        snoozes.Later("two", Short, () => wakes.Add("cancelled"));
        at += Short;
        var check = snoozes.Check();
        snoozes.CancelAll();
        snoozes.Later("one", Short, () => wakes.Add("new"));
        stillWaiting.SetResult(true);
        await check;
        Assert.Empty(wakes);
        at += Short;
        await snoozes.Check();
        Assert.Equal(["new"], wakes);
    }
}
