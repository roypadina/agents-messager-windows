namespace AgentsMessager.App;

internal sealed record MessageCount(Dictionary<string, long> Seq, long Total)
{
    internal static (MessageCount Count, int Added, bool Received) Read(MessageCount? previous, IReadOnlyList<Chat> chats)
    {
        var seq = new Dictionary<string, long>(previous?.Seq ?? [], StringComparer.Ordinal);
        var added = 0;
        var received = false;
        foreach (var chat in chats)
        {
            var last = chat.Messages.LastOrDefault()?.Seq ?? 0;
            var seen = previous is null ? last : seq.GetValueOrDefault(chat.Info.Id);
            foreach (var message in chat.Messages)
            {
                if (message.Seq <= seen) continue;
                added++;
                received |= !message.Mine;
            }
            // A clear can restart the numbering. Keep the old mark, as on the Mac.
            seq[chat.Info.Id] = Math.Max(seen, last);
        }
        return (new(seq, (previous?.Total ?? 0) + added), added, received);
    }
}
