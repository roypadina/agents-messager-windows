using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace AgentsMessager;

internal sealed record AgentProgram(string Executable, ImmutableArray<string> Prefix);

// npm's command shim locates the package. Read the manifest beside it and start the program directly.
internal sealed class AgentPrograms
{
    private const string ClaudePackage = "@anthropic-ai/claude-code";
    private const string CodexPackage = "@openai/codex";
    private readonly string[] excluded;
    private readonly string[] folders;
    private readonly string? home;

    /// <param name="home">Also searched in: `.local\bin`, where Claude Code's own installer puts it, on PATH or not.</param>
    internal AgentPrograms(string path, string? cwd = null, string? home = null)
    {
        this.home = home;
        var current = Path.GetFullPath(cwd ?? Environment.CurrentDirectory);
        var real = FileDisk.TryReal(current) ?? current;
        var user = home ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile, Environment.SpecialFolderOption.DoNotVerify);
        // A terminal starts in the user's folder, and some keep that in git. It is no project: npm's programs are below it.
        excluded = [.. new[] { current, real, ProjectRoot(current), ProjectRoot(real) }
            .Where(dir => !Inside(user, dir) && !Inside(FileDisk.TryReal(user) ?? user, dir))];
        folders = path.Split(Path.PathSeparator).Select(p => p.Trim().Trim('"'))
            .Where(p => SafePath(p, Directory.Exists) is not null).ToArray();
    }

    private static string ProjectRoot(string folder)
    {
        for (var dir = new DirectoryInfo(folder); dir is not null; dir = dir.Parent)
        {
            var git = Path.Combine(dir.FullName, ".git");
            if (Directory.Exists(git) || File.Exists(git)) return dir.FullName;
        }
        return folder;
    }

    private static bool Inside(string path, string folder) =>
        string.Equals(Path.TrimEndingDirectorySeparator(path), Path.TrimEndingDirectorySeparator(folder), StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith(Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    private string? SafePath(string path, Func<string, bool> exists)
    {
        if (!Path.IsPathFullyQualified(path) || !FileDisk.NamesAFile(path)) return null;
        try
        {
            var full = Path.GetFullPath(path);
            if (excluded.Any(dir => Inside(full, dir)) || !exists(full)) return null;
            var real = FileDisk.TryReal(full);
            return real is not null && !excluded.Any(dir => Inside(real, dir)) ? real : null;
        }
        catch (Exception e) when (Files.IsFileError(e)) { return null; }
    }

    private static bool HasExtension(string path, string extension) =>
        Path.GetExtension(path).Equals(extension, StringComparison.OrdinalIgnoreCase);

    internal string? Exe(string path) => SafePath(path, File.Exists) is { } real && HasExtension(real, ".exe") ? real : null;

    private string? Find(string name, IEnumerable<string>? dirs = null) =>
        (dirs ?? folders).Select(d => Path.Combine(d, name))
            .FirstOrDefault(p => SafePath(p, File.Exists) is not null);

    private string? FindExe(string name, IEnumerable<string>? dirs = null) =>
        (dirs ?? folders).Select(d => Exe(Path.Combine(d, name))).FirstOrDefault(p => p is not null);

    private string? PackageFile(string folder, string relative)
    {
        if (Path.IsPathRooted(relative) || SafePath(folder, Directory.Exists) is not { } root) return null;
        try
        {
            var file = Path.GetFullPath(Path.Combine(root, relative));
            return Inside(file, root) && SafePath(file, File.Exists) is { } real && Inside(real, root) ? real : null;
        }
        catch (Exception e) when (Files.IsFileError(e)) { return null; }
    }

    private static string? StringAt(JsonElement element, string key) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(key, out var value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private bool ReadPackage(string folder, string name, string? bin, out string? entry)
    {
        entry = null;
        if (PackageFile(folder, "package.json") is not { } manifest) return false;
        try
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(manifest));
            var json = document.RootElement;
            if (StringAt(json, "name") != name) return false;
            if (bin is not null && json.TryGetProperty("bin", out var bins)) entry = StringAt(bins, bin);
            return true;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException || Files.IsFileError(e)) { return false; }
    }

    internal (AgentProgram? Program, string? Script) Claude()
    {
        // The desktop app's WindowsApps alias opens the desktop app.
        var dirs = (home is null ? folders : folders.Append(Path.Combine(home, ".local", "bin"))).Where(d => !WindowsApps(d) && !WindowsApps(FileDisk.TryReal(d) ?? d)).ToArray();
        if (dirs.Select(d => Exe(Path.Combine(d, "claude.exe")))
            .FirstOrDefault(p => p is not null && !WindowsApps(Path.GetDirectoryName(p)!)) is { } exe)
            return (new(exe, []), null);
        if (Find("claude.cmd", dirs) is not { } shim) return (null, Find("claude.ps1", dirs));
        var prefix = Path.GetDirectoryName(shim)!;
        var package = Path.Combine(prefix, "node_modules", ClaudePackage);
        if (ReadPackage(package, ClaudePackage, "claude", out var entry) && entry is not null &&
            PackageFile(package, entry) is { } program)
        {
            if (HasExtension(program, ".exe")) return (new(program, []), null);
            if (HasExtension(program, ".js") && (Exe(Path.Combine(prefix, "node.exe")) ?? FindExe("node.exe")) is { } node)
                return (new(node, [program]), null);
        }
        return (null, shim);

        static bool WindowsApps(string d) =>
            d.Replace('/', '\\').TrimEnd('\\').EndsWith(@"\Microsoft\WindowsApps", StringComparison.OrdinalIgnoreCase);
    }

    internal bool HasCodex() => FindExe("codex.exe") is not null || Find("codex.cmd") is not null || Find("codex.ps1") is not null;

    internal string? Codex(Architecture architecture)
    {
        if (FindExe("codex.exe") is { } native) return native;
        var (platform, triple) = architecture switch
        {
            Architecture.X64 => ("codex-win32-x64", "x86_64-pc-windows-msvc"),
            Architecture.Arm64 => ("codex-win32-arm64", "aarch64-pc-windows-msvc"),
            _ => (null, null)
        };
        if (platform is null || Find("codex.cmd") is not { } shim) return null;
        var scope = Path.Combine(Path.GetDirectoryName(shim)!, "node_modules", "@openai");
        var package = Path.Combine(scope, "codex");
        if (!ReadPackage(package, CodexPackage, null, out _)) return null;

        var vendor = Path.Combine("vendor", triple!, "bin", "codex.exe");
        foreach (var candidate in new[] { Path.Combine(package, "node_modules", "@openai", platform), Path.Combine(scope, platform) })
        {
            // npm aliases the platform dependency to a platform build of @openai/codex.
            if (ReadPackage(candidate, CodexPackage, null, out _) &&
                PackageFile(candidate, vendor) is { } exe && HasExtension(exe, ".exe")) return exe;
        }
        return PackageFile(package, vendor) is { } bundled && HasExtension(bundled, ".exe") ? bundled : null;
    }

    internal string? OnPath(string exe) => FindExe(exe);
}
