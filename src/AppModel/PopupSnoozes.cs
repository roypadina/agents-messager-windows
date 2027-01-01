namespace AgentsMessager.App;

/// <summary>Checks deadlines on the app's thread. Wall time spent with the PC asleep counts.</summary>
internal sealed class PopupSnoozes(Func<DateTimeOffset>? clock = null)
{
    // shortcut: snoozes end with the app.
    private readonly Dictionary<string, Entry> pending = new(StringComparer.Ordinal);
    private readonly Func<DateTimeOffset> now = clock ?? (() => DateTimeOffset.UtcNow);
    private bool checking;

    private sealed record Entry(DateTimeOffset Due, Action Wake, Func<Task<bool>>? StillWaiting);

    internal void Later(string id, TimeSpan duration, Action wake, Func<Task<bool>>? stillWaiting = null) =>
        pending[id] = new(now() + duration, wake, stillWaiting);

    internal void Cancel(string id) => pending.Remove(id);
    internal void CancelAll() => pending.Clear();

    internal async Task Check()
    {
        if (checking || pending.Count == 0) return;
        checking = true;
        try
        {
            var at = now();
            foreach (var (id, entry) in pending.Where(pair => pair.Value.Due <= at).OrderBy(pair => pair.Value.Due).ToArray())
            {
                if (!IsCurrent(id, entry)) continue;
                var stillWaiting = entry.StillWaiting is null || await entry.StillWaiting();
                // Review, Hide or a new snooze may have happened during the engine read.
                if (!IsCurrent(id, entry)) continue;
                pending.Remove(id);
                if (stillWaiting) entry.Wake();
            }
        }
        finally { checking = false; }
    }

    private bool IsCurrent(string id, Entry entry) =>
        pending.TryGetValue(id, out var current) && ReferenceEquals(current, entry);
}
