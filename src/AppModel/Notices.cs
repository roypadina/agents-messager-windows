using PadinaKit;
using static PadinaKit.NoticeWhat;
using FileEnd = AgentsMessager.FileQuestionEnd.Kind;

namespace AgentsMessager.App;

/// <summary>Records what happened. The app and engine only enqueue work, including when the file is unreadable.</summary>
internal sealed class Notices(Home home)
{
    internal NoticeHistory History { get; } = new(home.File("notices.jsonl"));
    internal Action OnClearFailed { get; set; } = () => { };

    private readonly object queue = new();
    private Task tail = Task.CompletedTask;
    // Only the queue reads or changes these runs.
    private readonly Dictionary<string, FileRun> fileRuns = new(StringComparer.Ordinal);

    private sealed class FileRun(FileQuestion question)
    {
        internal readonly HashSet<string> Items = question.Items.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
        internal readonly DateTimeOffset At = question.At;
        internal readonly HashSet<string> Outcomes = new(StringComparer.Ordinal);
        internal bool SendingByUser;
    }

    private Task<T> Queue<T>(Func<T> work, T failure)
    {
        lock (queue)
        {
            var next = tail.ContinueWith(_ =>
            {
                try { return work(); }
                catch (Exception) { return failure; }
            }, CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
            tail = next;
            return next;
        }
    }

    private Task Queue(Action work) => Queue(() => { work(); return true; }, false);

    internal void Start(int days, IReadOnlySet<string> chats, IReadOnlyList<AuditEntry> audit, DateTimeOffset at)
    {
        _ = Queue(() =>
        {
            try { History.Trim(days, at); }
            catch (Exception) { }
            try
            {
                var clears = audit.Where(e => e.Kind == "clear").ToArray();
                History.Remove(entry => entry.Refs.GetValueOrDefault("chat") is { } chat &&
                    (!chats.Contains(chat) || clears.Any(c => (c.Chat is null || c.Chat == chat) &&
                        (entry.Steps.LastOrDefault()?.At ?? DateTimeOffset.MinValue).ToUnixTimeMilliseconds() <= c.At)));
            }
            catch (Exception) { }
            History.InterruptOpen(entry => entry.Kind != "update" && entry.Steps.LastOrDefault()?.At < at, at);
        });
    }

    internal Task<int?> Count(int days, DateTimeOffset at) => Queue(() => History.Count(days, at), null);
    internal Task<bool> Trim(int days, DateTimeOffset at) => Queue(() => { History.Trim(days, at); return true; }, false);

    internal void Clear(IReadOnlySet<string>? chats, DateTimeOffset? at = null)
    {
        var time = at ?? DateTimeOffset.UtcNow;
        _ = Queue(() =>
        {
            try
            {
                if (chats is null) History.Clear();
                else History.Remove(entry => entry.Refs.GetValueOrDefault("chat") is { } chat && chats.Contains(chat)
                    && (entry.Steps.LastOrDefault()?.At ?? DateTimeOffset.MinValue) <= time);
            }
            catch (Exception) { OnClearFailed(); }
        });
    }

    internal void Present(NoticeEntry entry, DateTimeOffset? at = null)
    {
        var time = at ?? DateTimeOffset.UtcNow;
        _ = Queue(() => History.Present(entry, at: time));
    }

    internal void Begin(NoticeEntry entry) => _ = Queue(() => History.Begin(entry));

    internal void Step(Guid id, string what, string who, string? code = null, DateTimeOffset? at = null, DateTimeOffset? until = null)
    {
        var step = new NoticeStep(at ?? DateTimeOffset.UtcNow, what, who, code, Until: until);
        _ = Queue(() => History.Step(id, step));
    }

    internal async Task Flush(TimeSpan? limit = null)
    {
        var pending = Queue(() => History.Flush(limit), false);
        try { await pending.WaitAsync(limit ?? TimeSpan.FromSeconds(3)).ConfigureAwait(false); }
        catch (TimeoutException) { }
    }

    internal void RequestEnded(string id, RequestEnd reason)
    {
        if (!Guid.TryParse(id, out var entry)) return;
        var user = reason is RequestEnd.Allowed or RequestEnd.Denied;
        Step(entry, user ? Acted : Resolved, user ? NoticeWho.You : NoticeWho.App, reason.ToString().ToLowerInvariant());
    }

    internal void PresentFiles(FileQuestion question, DateTimeOffset? at = null)
    {
        var time = at ?? DateTimeOffset.UtcNow;
        _ = Queue(() =>
        {
            var run = new FileRun(question);
            if (fileRuns.TryGetValue(question.Id, out var earlier)) run.Items.UnionWith(earlier.Items);  // one can still be on its way
            fileRuns[question.Id] = run;
            History.Present(Files(question), at: time);
        });
    }

    internal void FileQuestionEnded(string id, FileQuestionEnd reason, DateTimeOffset? at = null)
    {
        var time = at ?? DateTimeOffset.UtcNow;
        _ = Queue(() =>
        {
            if (FileStep(id, reason, time) is { } step) History.Step(NoticeHistory.Id(id), step);
        });
    }

    private NoticeStep? FileStep(string id, FileQuestionEnd reason, DateTimeOffset at)
    {
        if (!fileRuns.TryGetValue(id, out var run))
            return reason.What == FileEnd.Sent ? new(at, Resolved, NoticeWho.App, "sent") : null;
        if (reason.What == FileEnd.Sending)
        {
            run.SendingByUser = true;
            return null;
        }

        var step = reason.What switch
        {
            FileEnd.Sent when run.SendingByUser => new NoticeStep(at, Acted, NoticeWho.You, "sent"),
            FileEnd.NotSent => new(at, Acted, NoticeWho.You, "notSent"),
            FileEnd.TakenBack => new(at, Resolved, NoticeWho.Elsewhere, "takenBack"),
            FileEnd.Saved when reason.Asked => new(at, Acted, NoticeWho.You, "saved"),
            FileEnd.Refused => new(at, Acted, NoticeWho.You, "refused"),
            FileEnd.Unavailable => new(at, Resolved, NoticeWho.Elsewhere, FilesExpired(run.At, at) ? "expired" : "takenBack"),
            _ => new(at, Resolved, NoticeWho.Elsewhere, "elsewhere")
        };
        if (reason.Item is not null)
        {
            if (reason.Item is not { } item || !run.Items.Remove(item)) return null;
            if (run.Items.Count == 0) fileRuns.Remove(id);
            return run.Outcomes.Add(step.Code!) ? step : null;
        }
        fileRuns.Remove(id);
        return step;
    }

    internal void FilesGone(string id, string code, DateTimeOffset? at = null)
    {
        var time = at ?? DateTimeOffset.UtcNow;
        _ = Queue(() =>
        {
            if (!fileRuns.TryGetValue(id, out var run) || run.SendingByUser) return;
            fileRuns.Remove(id);
            History.Step(NoticeHistory.Id(id), new(time, Resolved, NoticeWho.Elsewhere, code));
        });
    }

    internal static NoticeEntry Session(Guid id, PopupModel.Item item) => new()
    {
        Id = id, Kind = "session", Title = item.IsRequest ? "New session" : "No agent is listening",
        Place = Place(item.Who, item.Title), Refs = new Dictionary<string, string> { ["chat"] = item.ChatId }
    };

    internal static NoticeEntry? Approval(ApprovalRequest request)
    {
        if (!Guid.TryParse(request.Id, out var id)) return null;
        var (title, person) = request.Change?.Kind switch
        {
            ApprovalChange.ChangeKind.Folder => ("An agent asks to take a folder off your excluded list", request.With),
            ApprovalChange.ChangeKind.MyName => ("An agent asks to change your name", request.With),
            ApprovalChange.ChangeKind.Unblock => ("An agent asks to unblock a connection", request.Change!.Value),
            ApprovalChange.ChangeKind.Block => ("An agent asks to block a connection", request.Change!.Value),
            ApprovalChange.ChangeKind.Remove => ("An agent asks to remove a connection", request.Change!.Value),
            _ => (request.ChatId is null ? "An agent asks to start a session" : "An agent asks to use a session", request.With)
        };
        var refs = new Dictionary<string, string> { ["request"] = request.Id };
        if (request.ChatId is { } chat) refs["chat"] = chat;
        return new() { Id = id, Kind = "approval", Title = title, Place = Place(AgentName(request), person ?? ""), Refs = refs };
    }

    /// <summary>An agent without a name is called after its folder on the card. The file gets only which agent it is.</summary>
    private static string AgentName(ApprovalRequest request)
    {
        var folder = " · " + Engine.FolderLabel(request.Cwd);
        return folder.Length > 3 && request.Name.EndsWith(folder, StringComparison.Ordinal) ? request.Name[..^folder.Length] : request.Name;
    }

    internal static NoticeEntry Files(FileQuestion question)
    {
        var count = question.Items.Count == 1 ? "1 file" : FormattableString.Invariant($"{question.Items.Count} files");
        return new()
        {
            Id = NoticeHistory.Id(question.Id), Kind = "files",
            Title = question.Use == FileUse.Send ? "An agent wants to send " + count : count + " to save",
            Place = Place(question.With, question.Topic),
            Refs = new Dictionary<string, string>
            {
                ["question"] = question.Id, ["chat"] = question.Chat, ["items"] = string.Join(',', ItemKeys(question).Order(StringComparer.Ordinal))
            }
        };
    }

    internal static bool FilesExpired(DateTimeOffset at, DateTimeOffset now) =>
        now.ToUnixTimeMilliseconds() - at.ToUnixTimeMilliseconds() >= Engine.FileKeepMs;

    internal static HashSet<string> ItemKeys(FileQuestion question) => question.Items.Select(i =>
        NoticeHistory.Id(string.Join('\n', i.Id, i.Sha, i.Note ?? "", i.Unusual ? "true" : "false", i.Secret is null ? "false" : "true"))
            .ToString().ToUpperInvariant()).ToHashSet(StringComparer.Ordinal);

    internal static NoticeEntry Pairing(PairingInfo pairing) => new()
    {
        Id = NoticeHistory.Id(pairing.Id), Kind = "pairing", Title = "A connection waits for your check",
        Place = Shown.Plain(pairing.PeerName), Refs = new Dictionary<string, string> { ["pairing"] = pairing.Id }
    };

    private static string Place(string first, string second) =>
        string.Join(" · ", new[] { Shown.Plain(first), Shown.Plain(second) }.Where(s => s.Length != 0));

    internal static string? Words(NoticeStep step) => (step.What, step.Code) switch
    {
        (NotShown, "busy") => "Not shown: another pop-up was open",
        (Acted, "agentPrompt") => "You copied the prompt for an agent",
        (Acted, "declined") => "You declined the session",
        (Acted, "later") => "You put it off",
        (Acted, "allowed") => "You allowed it",
        (Acted, "denied") => "You denied it",
        (Acted, "saved") => "You saved files",
        (Acted, "refused") => "You refused files",
        (Acted, "sent") => "You sent files",
        (Acted, "notSent") => "You chose not to send the files",
        (Acted, "connected") => "You connected",
        (Resolved, "answered") => "An earlier permission answered it",
        (Resolved, "left") => "The agent left",
        (Resolved, "moved") => "The agent went on with a new session",
        (Resolved, "off") => "Approvals were switched off",
        (Resolved, "takenBack") => "The files were taken back",
        (Resolved, "expired") => "The files expired",
        (Resolved, "sent") => "The files were sent",
        (Resolved, "elsewhere") => "It no longer waits for you",
        (_, "updateShown") => "Shown: the update was ready",
        (_, "updateOpened") => "You opened What's New",
        (_, "updateClosed") => "You closed the update notice",
        (_, "updateLater") => step.Until is { } until ? $"You chose Later, until {until.LocalDateTime:g}" : "You chose Later",
        _ => null
    };
}
