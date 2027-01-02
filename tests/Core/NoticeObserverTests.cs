namespace AgentsMessager.Tests;

public sealed class NoticeObserverTests : EngineTestCase
{
    [Theory]
    [InlineData(RequestEnd.Allowed)]
    [InlineData(RequestEnd.Denied)]
    [InlineData(RequestEnd.Left)]
    [InlineData(RequestEnd.Off)]
    [InlineData(RequestEnd.Elsewhere)]
    [InlineData(RequestEnd.Answered)]
    public async Task ApprovalObserversSeeTheResultAndCanThrow(RequestEnd reason)
    {
        var (a, b) = await Paired();
        await Hello(a);
        var chat = (await a.E.Create("bob", "Review", "", "s1", "claude")).ChatId;
        await b.E.SetApprovalGate(true);
        await Hello(b, "agent");
        await Eventually("chat", async () => (await b.E.Chats()).Any(c => c.Info.Id == chat));
        if (reason == RequestEnd.Elsewhere)
        {
            await b.E.ExcludeFolder("~/fixture", true, "agent");
            await Assert.ThrowsAsync<ApprovalWait>(() => b.E.ExcludeFolder("~/fixture", false, "agent"));
        }
        else await Assert.ThrowsAsync<ApprovalWait>(() => b.E.Join(chat, "agent"));
        var one = Assert.Single(await b.E.ApprovalRequests());
        var events = new List<(string, RequestEnd, bool)>();
        await b.E.SetNoticeObservers((id, ended) =>
        {
            events.Add((id, ended, b.E.Requests.ContainsKey(id)));
            throw new InvalidOperationException("observer fixture");
        }, null, null);

        switch (reason)
        {
            case RequestEnd.Allowed: await b.E.DecideApproval(one.Id, ApprovalChoice.Once); break;
            case RequestEnd.Denied: await b.E.DecideApproval(one.Id, ApprovalChoice.Deny); break;
            case RequestEnd.Left: await b.E.Disconnect("agent"); break;
            case RequestEnd.Off: await b.E.SetApprovalGate(false); break;
            case RequestEnd.Elsewhere: await b.E.SetExcludedFolders([]); break;
            case RequestEnd.Answered: await b.E.AllowEveryAgent(ApprovalScope.Session(chat)); break;
        }
        Assert.Equal((one.Id, reason, false), Assert.Single(events));
        Assert.Empty(await b.E.ApprovalRequests());
        if (reason is RequestEnd.Allowed or RequestEnd.Denied or RequestEnd.Off or RequestEnd.Answered)
        {
            var bells = await b.E.Read(e => e.Sessions["agent"].Notices);
            Assert.NotEmpty(bells);
        }
    }

    [Fact]
    public async Task EveryAgentDistinguishesTheClickedRequest()
    {
        var (a, b) = await Paired();
        await Hello(a);
        var chat = (await a.E.Create("bob", "Review", "", "s1", "claude")).ChatId;
        await b.E.SetApprovalGate(true);
        await Eventually("chat", async () => (await b.E.Chats()).Any(c => c.Info.Id == chat));
        foreach (var id in new[] { "first", "second" })
        {
            await Hello(b, id);
            await Assert.ThrowsAsync<ApprovalWait>(() => b.E.Join(chat, id));
        }
        var asks = await b.E.ApprovalRequests();
        var clicked = asks.Single(r => r.SessionId == "second").Id;
        var events = new Dictionary<string, RequestEnd>();
        await b.E.SetNoticeObservers((id, ended) => events.Add(id, ended), null, null);
        await b.E.AllowEveryAgent(ApprovalScope.Session(chat), seen: asks.Single(r => r.Id == clicked));
        Assert.Equal(RequestEnd.Allowed, events[clicked]);
        Assert.Equal(RequestEnd.Answered, events[asks.Single(r => r.Id != clicked).Id]);
    }

    [Theory]
    [InlineData("app", false, false)]
    [InlineData("mcp:claude", false, false)]
    [InlineData("cli", false, false)]
    [InlineData("mcp:claude", true, false)]
    [InlineData("app", true, true)]
    public async Task ClearingObservesCommittedStateEvenWhenCallbackThrows(string by, bool all, bool wipe)
    {
        var (a, b) = await Paired();
        await Hello(a);
        var chat = (await a.E.Create("bob", "Review", "one", "s1", "claude")).ChatId;
        var other = (await a.E.Create("bob", "Second", "two", "s1", "claude")).ChatId;
        var calls = 0;
        IReadOnlySet<string>? notified = null;
        var emptyAtCallback = false;
        await a.E.SetNoticeObservers(null, null, ids =>
        {
            calls++;
            notified = ids;
            emptyAtCallback = a.E.S.Chats[chat].Messages.IsEmpty;
            throw new InvalidOperationException("observer fixture");
        });
        var result = await a.E.ClearHistory(all ? null : chat, by, wipeLog: wipe);
        Assert.Equal(all ? 2 : 1, result.MessagesRemoved);
        Assert.Equal(1, calls);
        Assert.True(emptyAtCallback);
        if (wipe) Assert.Null(notified);
        else Assert.Equal((all ? new[] { chat, other } : [chat]).Order(), notified!.Order());
        Assert.Equal(all, (await a.E.FindChat(other)).Messages.IsEmpty);
        var audit = Assert.Single(await a.E.AuditTrail(), e => e.Kind == "clear");
        Assert.Equal(by, audit.By);
    }
}
