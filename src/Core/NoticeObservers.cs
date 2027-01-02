namespace AgentsMessager;

public enum RequestEnd { Allowed, Denied, Answered, Left, Off, Elsewhere, Moved }

public readonly record struct FileQuestionEnd(FileQuestionEnd.Kind What, string? Item = null, bool Asked = false)
{
    public enum Kind { Sending, Sent, NotSent, TakenBack, Elsewhere, Saved, Refused, Unavailable }
}

public sealed partial class Engine
{
    private Action<string, RequestEnd>? onRequestEnded;
    private Action<string, FileQuestionEnd>? onFileQuestionEnded;
    private Action<IReadOnlySet<string>?>? onHistoryCleared;

    public Task SetNoticeObservers(Action<string, RequestEnd>? requestEnded,
        Action<string, FileQuestionEnd>? fileQuestionEnded, Action<IReadOnlySet<string>?>? historyCleared) => On(() =>
    {
        (onRequestEnded, onFileQuestionEnded, onHistoryCleared) = (requestEnded, fileQuestionEnded, historyCleared);
    });

    private void NotifyRequestEnded(string id, RequestEnd reason)
    {
        if (Stopped) return;
        try { onRequestEnded?.Invoke(id, reason); }
        catch (Exception) { } // An observer cannot change the result of an answer.
    }

    private void NotifyFileQuestionEnded(string id, FileQuestionEnd reason)
    {
        if (Stopped) return;
        try { onFileQuestionEnded?.Invoke(id, reason); }
        catch (Exception) { }
    }

    private void NotifyHistoryCleared(IReadOnlySet<string>? chats)
    {
        try { onHistoryCleared?.Invoke(chats); }
        catch (Exception) { }
    }
}
