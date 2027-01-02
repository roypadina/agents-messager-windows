using System.Diagnostics;

namespace AgentsMessager.Tests;

/// <summary>An answer counts for the session that asked and for what the card showed.</summary>
public sealed class ApprovalAnswerTests : EngineTestCase
{
    private SessionInfo Agent(string id = "x", string? stable = "first", int? pid = null) =>
        Session with { Id = id, Stable = stable, Pid = pid };

    private async Task<(Peer B, string Chat, string Person, Dictionary<string, RequestEnd> Ends)> World()
    {
        var (a, b) = await Paired();
        await Hello(a);
        var chat = (await a.E.Create("bob", "Release plan", "start", "s1")).ChatId;
        await Eventually("on b", async () => (await b.E.Read(e => e.ChatsCore())).Count != 0);
        await b.E.SetApprovalGate(true);
        var ends = new Dictionary<string, RequestEnd>();
        await b.E.SetNoticeObservers((id, end) => ends.Add(id, end), null, null);
        return (b, chat, a.Pub, ends);
    }

    private static async Task<bool> May(Peer p, string chat)
    {
        try { await p.E.Join(chat, "x"); return true; }
        catch (ApprovalWait) { return false; }
    }

    private static async Task<ApprovalRequest> Only(Peer p) =>
        Assert.Single(await p.E.ApprovalRequests(), r => r.SessionId == "x");

    [Theory]
    [InlineData(ApprovalChoice.ChoiceKind.Once)]
    [InlineData(ApprovalChoice.ChoiceKind.Until)]
    [InlineData(ApprovalChoice.ChoiceKind.Always)]
    public async Task AnAnswerDoesNotPassToTheNextSessionOfTheAgent(ApprovalChoice.ChoiceKind kind)
    {
        var choice = kind switch
        {
            ApprovalChoice.ChoiceKind.Once => ApprovalChoice.Once,
            ApprovalChoice.ChoiceKind.Until => ApprovalChoice.Until(3600),
            _ => ApprovalChoice.Always
        };
        var (b, chat, _, ends) = await World();
        await b.E.HookStart(Agent());
        Assert.False(await May(b, chat));
        var asked = await Only(b);
        await b.E.HookStart(Agent(stable: "second"));
        await Assert.ThrowsAsync<AMError>(() => b.E.DecideApproval(asked, choice));
        Assert.False(await May(b, chat));
        Assert.Empty(await b.E.SavedApprovals());
        Assert.Equal(RequestEnd.Moved, ends[asked.Id]);

        var again = await Only(b);
        Assert.Equal("second", again.Stable);
        Assert.NotEqual(asked.Id, again.Id);
        await b.E.DecideApproval(again, ApprovalChoice.Always);
        Assert.True(await May(b, chat));
    }

    [Fact]
    public async Task AnEarlierYesEndsWithTheSessionItWasFor()
    {
        var (b, chat, person, _) = await World();
        await b.E.HookStart(Agent());
        Assert.False(await May(b, chat));
        await b.E.DecideApproval(await Only(b), ApprovalChoice.Once);
        Assert.True(await May(b, chat));

        Task Start() => b.E.Create("alice", "New", "hi", "x");
        await Assert.ThrowsAsync<ApprovalWait>(Start);
        await b.E.DecideApproval(await Only(b), ApprovalChoice.Once);  // not used yet
        await b.E.HookStart(Agent(stable: "second"));
        var asked = await Only(b);  // it still holds the session, so the user is asked without the agent trying
        Assert.Equal(chat, asked.ChatId);
        Assert.Equal("second", asked.Stable);
        await Assert.ThrowsAsync<ApprovalWait>(Start);

        await b.E.AllowEveryAgent(ApprovalScope.EverySession(person));
        await b.E.HookStart(Agent(stable: "third"));
        Assert.True(await May(b, chat));
    }

    [Fact]
    public async Task AnotherAgentUnderTheSameNameDoesNotGetTheAnswer()
    {
        var start = OperatingSystem.IsWindows()
            ? new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 60 127.0.0.1")
            : new ProcessStartInfo("/bin/sleep", "60");
        start.CreateNoWindow = true;
        start.UseShellExecute = false;
        using var old = Process.Start(start)!;
        try
        {
            var (b, chat, _, ends) = await World();
            await b.E.Hello(Agent(pid: old.Id));
            Assert.False(await May(b, chat));
            var asked = await Only(b);
            old.Kill();
            old.WaitForExit();  // the async one can return before Windows says that the process is gone
            await b.E.Hello(Agent(stable: "other", pid: Environment.ProcessId));
            await Assert.ThrowsAsync<AMError>(() => b.E.DecideApproval(asked, ApprovalChoice.Always));
            Assert.False(await May(b, chat));
            Assert.Equal(RequestEnd.Moved, ends[asked.Id]);
            Assert.Equal("other", (await Only(b)).Stable);
        }
        finally
        {
            if (!old.HasExited) old.Kill();
        }
    }

    [Fact]
    public async Task AThreadSwitchOfAnAgentWithoutHooksIsAnotherSession()
    {
        var (b, chat, _, ends) = await World();
        // One fixed name for every thread of the process, as with AGENTS_MESSAGER_SESSION.
        await b.E.Identify(Agent(stable: "x"));
        await b.E.Identify(Agent(stable: "thread-1"));
        Assert.False(await May(b, chat));
        var asked = await Only(b);
        Assert.Equal("thread-1", asked.Stable);
        await b.E.Identify(Agent(stable: "thread-2"));
        await Assert.ThrowsAsync<AMError>(() => b.E.DecideApproval(asked, ApprovalChoice.Always));
        Assert.Equal(RequestEnd.Moved, ends[asked.Id]);
        Assert.False(await May(b, chat));
        await b.E.DecideApproval(await Only(b), ApprovalChoice.Always);
        await b.E.Identify(Agent(stable: "thread-3"));
        Assert.False(await May(b, chat));
        await b.E.Identify(Agent(stable: "thread-2"));
        Assert.True(await May(b, chat));  // what was saved for a session stays
    }

    /// <summary>Nothing but the name says that the new process is the agent that asked, or not even that.</summary>
    [Theory]
    [InlineData("x", "x")]
    [InlineData("first", null)]
    public async Task ANewProcessThatCannotShowItIsTheSameSessionIsAskedAgain(string before, string? after)
    {
        var start = OperatingSystem.IsWindows()
            ? new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "PING.EXE"), "-n 60 127.0.0.1")
            : new ProcessStartInfo("/bin/sleep", "60");
        start.CreateNoWindow = true;
        start.UseShellExecute = false;
        using var old = Process.Start(start)!;
        try
        {
            var (b, chat, _, ends) = await World();
            await b.E.Hello(Agent(stable: before, pid: old.Id));
            Assert.False(await May(b, chat));
            var asked = await Only(b);
            old.Kill();
            old.WaitForExit();  // the async one can return before Windows says that the process is gone
            await b.E.Hello(Agent(stable: after, pid: Environment.ProcessId));
            await Assert.ThrowsAsync<AMError>(() => b.E.DecideApproval(asked, ApprovalChoice.Always));
            Assert.Equal(RequestEnd.Moved, ends[asked.Id]);
            Assert.False(await May(b, chat));
            Assert.Equal(after, (await Only(b)).Stable);
        }
        finally
        {
            if (!old.HasExited) old.Kill();
        }
    }

    [Fact]
    public async Task TheSameSessionKeepsItsQuestion()
    {
        var (b, chat, _, _) = await World();
        await b.E.HookStart(Agent());
        Assert.False(await May(b, chat));
        var asked = await Only(b);
        await b.E.HookStart(Agent());
        await b.E.HookStop(Agent());
        await b.E.Hello(Agent(stable: "stale"));  // an MCP server's ID does not win over the hook's
        await b.E.DecideApproval(asked, ApprovalChoice.Always);
        Assert.True(await May(b, chat));
    }

    [Fact]
    public async Task ALastingYesIsCheckedAgainstWhatIsNew()
    {
        var (b, chat, person, _) = await World();
        await b.E.HookStart(Agent(pid: Environment.ProcessId));
        Assert.False(await May(b, chat));
        var seen = await Only(b);
        Assert.False(seen.Twin);
        await b.E.HookStart(Agent("y"));  // the card does not say another agent has the ID yet
        foreach (var scope in new[] { ApprovalScope.Session(chat), ApprovalScope.EverySession(person) })
            await Assert.ThrowsAsync<ApprovalChanged>(() => b.E.AllowEveryAgent(scope, seen: seen));
        foreach (var choice in new[] { ApprovalChoice.Once, ApprovalChoice.Until(3600), ApprovalChoice.Always })
            await Assert.ThrowsAsync<ApprovalChanged>(() => b.E.DecideApproval(seen, choice));
        Assert.Empty(await b.E.WideApprovals());
        Assert.Empty(await b.E.SavedApprovals());

        var now = await Only(b);
        Assert.Equal(seen.Id, now.Id);
        Assert.True(now.Twin);
        await b.E.DecideApproval(now, ApprovalChoice.Once);
        Assert.True(await May(b, chat));
    }

    [Fact]
    public async Task AWarningThatWentAwayIsNoReasonToAskAgain()
    {
        var (b, chat, _, _) = await World();
        await b.E.HookStart(Agent(pid: Environment.ProcessId));
        Assert.False(await May(b, chat));
        var seen = (await Only(b)) with { Twin = true };  // the card still says so
        await b.E.DecideApproval(seen, ApprovalChoice.Once);
        Assert.True(await May(b, chat));
    }

    [Fact]
    public async Task AnIdLearnedAfterTheQuestionIsShownFirst()
    {
        var (b, chat, _, _) = await World();
        await b.E.Hello(Agent(stable: null, pid: Environment.ProcessId));
        Assert.False(await May(b, chat));
        var seen = await Only(b);
        Assert.False(seen.Remembers);
        await b.E.HookStart(Agent(pid: Environment.ProcessId));
        await Assert.ThrowsAsync<ApprovalChanged>(() => b.E.DecideApproval(seen, ApprovalChoice.Always));

        var now = await Only(b);
        Assert.Equal(seen.Id, now.Id);
        Assert.Equal("first", now.Stable);
        Assert.True(now.Remembers);
        await b.E.DecideApproval(now, ApprovalChoice.Always);
        Assert.True(await May(b, chat));
    }

    [Fact]
    public async Task ANoCountsWhateverIsNew()
    {
        var (b, chat, _, _) = await World();
        await b.E.HookStart(Agent(pid: Environment.ProcessId));
        Assert.False(await May(b, chat));
        var seen = await Only(b);
        await b.E.HookStart(Agent("y"));
        await b.E.DecideApproval(seen, ApprovalChoice.Deny);
        Assert.DoesNotContain(await b.E.ApprovalRequests(), r => r.SessionId == "x");
    }

    [Fact]
    public async Task TheNewSessionHearsOnceThatItsQuestionIsClosed()
    {
        var (b, _, _, _) = await World();
        await b.E.HookStart(Agent(), ctx: true);
        await Assert.ThrowsAsync<ApprovalWait>(() => b.E.Create("alice", "New", "hi", "x"));
        var second = Agent(stable: "second");
        Assert.Equal(Doorbell.Moved, await b.E.HookStart(second, ctx: true));
        Assert.False((await b.E.HookStop(second, ctx: true)).Block);
        Assert.Empty(await b.E.ApprovalRequests());
    }
}
