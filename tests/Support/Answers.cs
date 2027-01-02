namespace AgentsMessager.Tests;

/// <summary>Answers of a user who just looked at the card. The app passes what its card showed.</summary>
public static class Answers
{
    public static async Task DecideApproval(this Engine engine, string id, ApprovalChoice choice)
    {
        var request = (await engine.ApprovalRequests()).Find(r => r.Id == id) ?? throw new AMError("this request is gone");
        await engine.DecideApproval(request, choice);
    }

    public static async Task SaveFiles(this Engine engine, string chat, string message)
    {
        var shown = await engine.Read(e => (e.ChatsCore().Find(c => c.Info.Id == chat)?.Messages.Find(m => m.Id == message)?.Files ?? [])
            .ToDictionary(f => f.Ref.Id, f => f.Mark?.Why, StringComparer.Ordinal));
        await engine.SaveFiles(chat, message, shown);
    }
}
