using System.Text.Json.Nodes;

const string Name = "agents-messager";
const string Plugin = "agents-messager@agents-messager";
var home = Environment.GetEnvironmentVariable("AM_TEST_CLAUDE_HOME")
    ?? throw new InvalidOperationException("AM_TEST_CLAUDE_HOME is required.");
Directory.CreateDirectory(home);
var file = Path.Combine(home, "state.json");
var cache = Path.Combine(home, "cache");
var state = File.Exists(file) ? JsonNode.Parse(File.ReadAllText(file))!.AsObject() : new JsonObject();
string? Market() => state["marketplace"]?.GetValue<string>();
string? Version() => state["version"]?.GetValue<string>();
void Save() => File.WriteAllText(file, state.ToJsonString());

switch (args)
{
    case ["--version"]:
        Console.WriteLine("2.1.139 (Claude Code)");
        return 0;
    case ["plugin", "list"]:
        if (Version() is { } installed) Console.WriteLine($"{Plugin} ({installed})");
        return 0;
    case ["plugin", "marketplace", "add", var market]:
        if (!File.Exists(Path.Combine(market, ".claude-plugin", "marketplace.json"))) return 1;
        state["marketplace"] = Path.GetFullPath(market);
        Save();
        return 0;
    case ["plugin", "marketplace", "update", Name]:
        return Market() is { } source && Directory.Exists(source) ? 0 : 1;
    case ["plugin", "marketplace", "list"] or ["plugin", "marketplace", "list", "--json"]:
        var path = Market();
        if (args.Length == 4)
        {
            var list = new JsonArray();
            if (path is not null) list.Add((JsonNode)new JsonObject { ["name"] = Name, ["source"] = "directory", ["path"] = path });
            Console.WriteLine(list.ToJsonString());
        }
        else Console.WriteLine(path is null ? "No marketplaces configured" : $"Configured marketplaces:\n  {Name}\n    Source: {path}");
        return 0;
    case ["plugin", "marketplace", "remove", Name]:
        if (!state.Remove("marketplace")) return 1;
        Save();
        return 0;
    case ["plugin", "install" or "update", Plugin, "--scope", "user"]:
        if (Market() is not { } folder) return 1;
        var plugin = Path.Combine(folder, "plugin");
        var manifest = File.ReadAllText(Path.Combine(plugin, ".claude-plugin", "plugin.json"));
        var version = JsonNode.Parse(manifest)!["version"]!.GetValue<string>();
        var to = Path.Combine(cache, version);
        foreach (var from in Directory.EnumerateFiles(plugin, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(to, Path.GetRelativePath(plugin, from));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(from, copy, overwrite: true);
        }
        state["version"] = version;
        Save();
        return 0;
    case ["plugin", "uninstall", Plugin]:
        if (!state.Remove("version")) return 1;
        if (Directory.Exists(cache)) Directory.Delete(cache, recursive: true);
        Save();
        return 0;
    default:
        Console.Error.WriteLine("Unexpected fake Claude Code command: " + string.Join(" ", args));
        return 1;
}
