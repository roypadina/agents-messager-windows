using AgentsMessager.App;

namespace AgentsMessager.Tests;

public sealed class KitModelTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly Counts Counts = new(2, 4, 1, 0, 0);
    private static readonly FileUpload Upload = new("send", "chat", ["notes.txt"], "", null, new(0, 2));

    [Fact]
    public void UpdateWaitsForTheMostImportantWork()
    {
        var pairing = new PairingInfo("pair", "inviter", "revealed", "peer", "Dana", [], Now, null, null, null);
        var progress = new Dictionary<string, FileProgress>();
        string? Why(bool setup, bool sending, bool code, bool approval, bool question) =>
            UpdateBusy.Reason(setup, sending ? [Upload] : [], progress, [Session("chat")], code ? [pairing] : [], approval, question);

        Assert.Equal("your agents are being set up", Why(true, true, true, true, true));
        Assert.Equal("a file is being sent or saved", Why(false, true, true, true, true));
        Assert.Equal("a pairing code is waiting for you", Why(false, false, true, true, true));
        Assert.Equal("an agent is waiting for your approval", Why(false, false, false, true, true));
        Assert.Equal("a file question is waiting for you", Why(false, false, false, false, true));
        Assert.Null(Why(false, false, false, false, false));
        progress.Add("file-being-saved", new(0, 2));
        Assert.Equal("a file is being sent or saved", Why(false, false, false, false, true));
        Assert.Null(UpdateBusy.Reason(false, [Upload], new Dictionary<string, FileProgress> { [Upload.Id] = Upload.Progress },
            [Session("chat") with { State = ChatState.Paused }], [pairing with { State = "needsContinue" }], false, false));
        var cannotSend = new FileProgress(1, 2, "no connection to the relay");
        Assert.Null(UpdateBusy.Reason(false, [Upload with { Progress = cannotSend }],
            new Dictionary<string, FileProgress> { [Upload.Id] = cannotSend }, [Session("chat")], [], false, false));
    }

    [Fact]
    public void MessagesAreCountedOnceAcrossRefreshesAndRestarts()
    {
        var (first, added, received) = MessageCount.Read(null, [Session("a", Message(1, false), Message(5, true))]);
        Assert.Equal(0, added);
        Assert.False(received);
        Assert.Equal(5, first.Seq["a"]);

        var next = MessageCount.Read(first, [Session("a", Message(5, true), Message(8, true), Message(9, false)),
            Session("b", Message(1, false))]);
        Assert.Equal(3, next.Added);
        Assert.True(next.Received);
        Assert.Equal(3, next.Count.Total);
        Assert.Equal(5, first.Seq["a"]);
        var afterClear = MessageCount.Read(next.Count, [Session("a", Message(1, false)), Session("b", Message(1, false))]);
        Assert.Equal(0, afterClear.Added);
        Assert.False(afterClear.Received);
        Assert.Equal(9, afterClear.Count.Seq["a"]);
        Assert.Equal(3, afterClear.Count.Total);
        var onlySent = MessageCount.Read(afterClear.Count, [Session("a", Message(10, true))]);
        Assert.Equal(1, onlySent.Added);
        Assert.False(onlySent.Received);
        Assert.Equal(1, onlySent.Count.Seq["b"]);
        Assert.Equal(1, MessageCount.Read(MessageCount.Read(null, []).Count, [Session("a", Message(1, false))]).Added);
    }

    [Fact]
    public void OnlyACalmLookNearAReceivedMessageQualifies()
    {
        var twoSeconds = TimeSpan.FromSeconds(2);
        Assert.True(SupportMoment.CanTry(Now.AddHours(-4).AddSeconds(1), Now, twoSeconds));
        Assert.False(SupportMoment.CanTry(Now.AddHours(-4), Now, twoSeconds));
        Assert.False(SupportMoment.CanTry(Now.AddSeconds(1), Now, twoSeconds));
        Assert.False(SupportMoment.CanTry(null, Now, twoSeconds));
        Assert.False(SupportMoment.CanTry(Now, Now, twoSeconds - TimeSpan.FromMilliseconds(1)));

        var failed = Message(1, true) with { Failed = true };
        var live = Session("a", failed, Message(2, false));
        Assert.True(SupportMoment.Calm(false, Counts, [], new(), Now));
        Assert.False(SupportMoment.Calm(true, Counts, [], new(), Now));
        Assert.False(SupportMoment.Calm(false, Counts with { Waiting = 1 }, [], new(), Now));
        Assert.False(SupportMoment.Calm(false, Counts, [Session("a") with { State = ChatState.Request }], new(), Now));
        Assert.False(SupportMoment.Calm(false, Counts, [], new() { OutOfDate = ["Dana"] }, Now));
        Assert.False(SupportMoment.Calm(false, Counts, [live], new(), Now));
        Assert.True(SupportMoment.Calm(false, Counts, [live], new(), Now.AddDays(1)));
        Assert.True(SupportMoment.Calm(false, Counts, [live with { State = ChatState.Closed }], new(), Now));
        Assert.True(SupportMoment.Calm(false, Counts, [Session("a", failed, Message(2, true))], new(), Now));
    }

    [Fact]
    public void UsageFactsAreExactlyTheRelayKeysAndMacBuckets()
    {
        var settings = new AppSettings
        {
            ExcludedFolders = ["Example/a", "Example/b", "Example/c"],
            PopupSeconds = 20,
            SendFiles = false,
            FilesFolder = "Example/files",
        };
        var expected = new Dictionary<string, string>
        {
            ["connections"] = "1-2", ["sessions"] = "3-5", ["excludedFolders"] = "3-5", ["popupSeconds"] = "custom",
            ["agentApprovals"] = "true", ["sendFiles"] = "false", ["takeFiles"] = "true", ["filesFolder"] = "custom",
            ["launchAtLogin"] = "true", ["autoUpdateChecks"] = "false",
        };
        Assert.Equal(expected, UsageFacts.Settings(Counts, settings, true, true, false));
        Assert.Equal(["Connections: 6-10", "Sessions: 11+"], UsageFacts.Diagnostics(Counts with { Connections = 6, OpenChats = 11 }));
        Assert.Equal(["Connections: 0", "Sessions: 0"], UsageFacts.Diagnostics(null));
        var defaults = UsageFacts.Settings(null, new(), false, false, true);
        Assert.Equal("default", defaults["popupSeconds"]);
        Assert.Equal("default", defaults["filesFolder"]);
        Assert.Equal("true", defaults["sendFiles"]);
        Assert.Equal("0", defaults["excludedFolders"]);
        Assert.Equal("tray icon > Check for Updates, or install the newest version from https://github.com/roypadina/agents-messager-windows/releases",
            Words.HowToUpdate);
    }

    private static Chat Session(string id, params ChatMsg[] messages) => new()
    {
        Info = new() { Id = id, Salt = "", Members = [], Title = "Review requests" },
        With = "peer", State = ChatState.Open, ClosedByMe = false, CreatedAt = 0, Messages = [.. messages],
    };

    private static ChatMsg Message(long seq, bool mine) => new()
    {
        Seq = seq, Mine = mine, Id = $"message-{seq}", Agent = "agent", Text = "Example", Ts = Now.ToUnixTimeMilliseconds(),
    };
}
