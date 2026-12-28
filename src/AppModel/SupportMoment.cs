namespace AgentsMessager.App;

internal static class SupportMoment
{
    internal static bool Calm(bool needsYou, Counts? counts, IReadOnlyList<Chat> chats, CompatReport compat, DateTimeOffset now) =>
        !needsYou && StatusItem.Numbers(counts).Waiting == 0 && compat.OutOfDate.IsEmpty &&
        !chats.Any(c => c.State == ChatState.Request || (c.State != ChatState.Closed &&
            c.Messages.LastOrDefault(m => m.Mine) is { Failed: true } last &&
            now.ToUnixTimeMilliseconds() - (double)last.Ts < TimeSpan.FromDays(1).TotalMilliseconds));

    internal static bool CanTry(DateTimeOffset? received, DateTimeOffset closed, TimeSpan open) =>
        open >= TimeSpan.FromSeconds(2) && closed - received is { } age && age >= TimeSpan.Zero && age < TimeSpan.FromHours(4);
}
