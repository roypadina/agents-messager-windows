using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using AgentsMessager;
using AgentsMessager.Tests;

switch (args)
{
    case ["local-identity", var folder]:
        if (OperatingSystem.IsWindows())
            Identity.Protector = new WindowsSecrets();
        Seed.SeedIdentity(new Home(folder), "Example");
        return 0;
    case ["seed", var folder]:
        if (OperatingSystem.IsWindows())
            Identity.Protector = new WindowsSecrets();
        await using (var seed = new Seed())
            await seed.Write(new Home(folder));
        return 0;
    case ["agent", var pidFile, var file, .. var command]:
        return await RunAgent(pidFile, file, command);
    default:
        throw new ArgumentException("Expected local-identity <folder>, seed <folder> or agent <pid-file> <exe> <arguments…>.");
}

static async Task<int> RunAgent(string pidFile, string file, string[] command)
{
    // Each command has its own parent, like agents in separate hosts.
    var start = new ProcessStartInfo(file)
    {
        UseShellExecute = false,
        CreateNoWindow = true,
        RedirectStandardInput = true,
        RedirectStandardOutput = true,
        RedirectStandardError = true
    };
    foreach (var word in command)
        start.ArgumentList.Add(word);
    using var child = Process.Start(start) ?? throw new InvalidOperationException("The agent command did not start.");
    File.WriteAllText(pidFile, child.Id.ToString(CultureInfo.InvariantCulture));
    var output = child.StandardOutput.BaseStream.CopyToAsync(Console.OpenStandardOutput());
    var errors = child.StandardError.BaseStream.CopyToAsync(Console.OpenStandardError());
    _ = CopyInput(child);
    await child.WaitForExitAsync();
    await Task.WhenAll(output, errors);
    return child.ExitCode;

    static async Task CopyInput(Process child)
    {
        using var input = Console.OpenStandardInput();
        using var pipe = child.StandardInput.BaseStream;
        try { await input.CopyToAsync(pipe); }
        catch (IOException) { } // Child exited while its input was open.
    }
}

sealed class Seed : EngineTestCase
{
    private const string LocalRelay = "http://127.0.0.1:9";

    internal async Task Write(Home home)
    {
        var other = new Home(Dirs.New());
        SeedIdentity(home, "Dana");
        SeedIdentity(other, "Noam");
        Clock.Advance((DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - Clock.Ms) / 86_400_000d);
        var a = await Peer("Dana", home);
        var b = await Peer("Noam", other);
        var invite = await a.E.CreateInvite("Noam");
        var opened = await b.E.OpenInvite(invite.Link);
        await b.E.ContinuePairing(opened.Id);
        await Eventually("inviter asks to use the local relay",
            async () => (await a.E.Pairings()).Any(p => p.PeerKey == b.Pub));
        var incoming = (await a.E.Pairings()).Single(p => p.PeerKey == b.Pub);
        incoming = await a.E.ContinuePairing(incoming.Id);
        await Eventually("both pairing codes are ready",
            async () => (await b.E.Pairings()).Any(p => p.Id == opened.Id && p.State == "revealed"));
        var revealed = (await b.E.Pairings()).Single(p => p.Id == opened.Id);
        if (!incoming.Code.SequenceEqual(revealed.Code))
            throw new InvalidOperationException("The made-up pairing codes disagree.");
        await a.E.ConfirmPairing(incoming.Id, revealed.Code, "Noam");
        await b.E.ConfirmPairing(revealed.Id, revealed.Code, "Dana");
        await Active(a, b);

        var agent = Session with { Stable = "review-agent" };
        await a.E.Hello(agent);
        var created = await a.E.Create("Noam", "Review requests", "Please review the draft.", Session.Id);
        await Eventually("the made-up peer received the session",
            async () => (await b.E.Chats()).Any(chat => chat.Info.Id == created.ChatId));
        await a.E.SetApprovalGate(true);
        try { await a.E.RequireApproval(created.ChatId, agent.Id); }
        catch (ApprovalWait wait) when (!wait.Denied) { }
        var request = (await a.E.ApprovalRequests()).Single();
        await a.E.DecideApproval(request.Id, ApprovalChoice.Always);
        if ((await a.E.SavedApprovals()).Single().ChatId != created.ChatId)
            throw new InvalidOperationException("The fixture did not save its approval.");
        await a.E.AllowFiles(FileUse.Send, created.ChatId, b.Pub);
        Console.WriteLine(created.ChatId);
    }

    internal static void SeedIdentity(Home home, string name)
    {
        Identity.LoadOrCreate(home, name);
        // Preserve the engine's stored DPAPI values. The installed copy may only contact loopback.
        var json = JsonNode.Parse(File.ReadAllText(home.IdentityPath))!.AsObject();
        json["relay"] = LocalRelay;
        File.WriteAllText(home.IdentityPath, json.ToJsonString());
    }
}
