using System.Runtime.InteropServices;

namespace AgentsMessager.Tests;

[Collection(ProcessState.Name)]
public sealed class AgentProgramsTests : IDisposable
{
    private readonly TestDirs dirs = new();
    public void Dispose() => dirs.Dispose();

    private static string Put(string root, string path, string text = "")
    {
        var file = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
        return file;
    }

    private static string Manifest(string root, string entry = "bin/claude.js", string name = "@anthropic-ai/claude-code") =>
        Put(root, "package.json", $$$"""{"name":"{{{name}}}","bin":{"claude":"{{{entry}}}"}}""");

    private static string PathList(params string[] folders) => string.Join(Path.PathSeparator, folders);
    private static string Real(string file) => FileDisk.TryReal(file)!;

    [Fact]
    public void ClaudeUsesThePackageExeAndNativePathWinsEvenFromALaterFolder()
    {
        var npm = dirs.New();
        var native = dirs.New();
        Put(npm, "claude.cmd", "exit /b 99");
        var package = Path.Combine(npm, "node_modules", "@anthropic-ai", "claude-code");
        Manifest(package, "bin/claude.exe");
        var exe = Put(package, "bin/claude.exe");
        Assert.Equal(Real(exe), new AgentPrograms(npm).Claude().Program?.Executable);
        var direct = Put(native, "claude.exe");
        Assert.Equal(Real(direct), new AgentPrograms(PathList(npm, native)).Claude().Program?.Executable);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SetupStartedInTheUsersOwnFolderFindsProgramsBelowIt(bool homeIsInGit)
    {
        var home = dirs.New();
        if (homeIsInGit) Directory.CreateDirectory(Path.Combine(home, ".git"));
        var npm = Path.Combine(home, "AppData", "Roaming", "npm");
        Put(npm, "claude.cmd");
        var package = Path.Combine(npm, "node_modules", "@anthropic-ai", "claude-code");
        Manifest(package, "bin/claude.exe");
        var exe = Put(package, "bin/claude.exe");
        Assert.Equal(Real(exe), new AgentPrograms(npm, home, home).Claude().Program?.Executable);

        // A project below it is still one.
        var project = Path.Combine(home, "work");
        Directory.CreateDirectory(Path.Combine(project, ".git"));
        Put(project, "tools/claude.exe");
        Assert.Equal((null, null), new AgentPrograms(Path.Combine(project, "tools"), project, home).Claude());
    }

    [Fact]
    public void ClaudeUsesNodeBesideTheShimThenOnPathAndReportsUnresolvedScripts()
    {
        var npm = dirs.New();
        var elsewhere = dirs.New();
        var shim = Put(npm, "claude.cmd");
        var package = Path.Combine(npm, "node_modules", "@anthropic-ai", "claude-code");
        var manifest = Manifest(package);
        var script = Put(package, "bin/claude.js");
        var finder = new AgentPrograms(PathList(npm, elsewhere));
        Assert.Equal((null, shim), finder.Claude());
        var remoteNode = Put(elsewhere, "node.exe");
        Assert.Equal(Real(remoteNode), finder.Claude().Program?.Executable);
        var localNode = Put(npm, "node.exe");
        var program = Assert.IsType<AgentProgram>(finder.Claude().Program);
        Assert.Equal(Real(localNode), program.Executable);
        Assert.Equal([Real(script)], program.Prefix);

        File.WriteAllText(manifest, "{ broken");
        Assert.Equal((null, shim), finder.Claude());
        Manifest(package, name: "unrelated");
        Assert.Equal((null, shim), finder.Claude());
        Put(npm, "outside.exe");
        Manifest(package, "../../../outside.exe");
        Assert.Equal((null, shim), finder.Claude());
    }

    [Theory]
    [InlineData("nested", Architecture.X64)]
    [InlineData("sibling", Architecture.Arm64)]
    [InlineData("bundled", Architecture.X64)]
    public void CodexFindsTheNativePackageWithoutNode(string layout, Architecture arch)
    {
        var npm = dirs.New();
        var native = dirs.New();
        Put(npm, "codex.cmd", "exit /b 99");
        const string manifest = """{"name":"@openai/codex"}""";
        var scope = Path.Combine(npm, "node_modules", "@openai");
        var package = Path.Combine(scope, "codex");
        Put(package, "package.json", manifest);
        var platform = arch == Architecture.X64 ? "codex-win32-x64" : "codex-win32-arm64";
        var triple = arch == Architecture.X64 ? "x86_64-pc-windows-msvc" : "aarch64-pc-windows-msvc";
        var target = layout switch
        {
            "nested" => Path.Combine(package, "node_modules", "@openai", platform),
            "sibling" => Path.Combine(scope, platform),
            _ => package
        };
        Put(target, "package.json", """{"name":"unrelated"}""");
        var exe = Put(target, $"vendor/{triple}/bin/codex.exe");
        var paths = new AgentPrograms(PathList(npm, native));
        Assert.Null(paths.Codex(arch));
        Put(target, "package.json", manifest);
        Assert.Equal(Real(exe), paths.Codex(arch));
        Assert.Null(paths.Codex(Architecture.X86));
        var direct = Put(native, "codex.exe");
        Assert.Equal(Real(direct), paths.Codex(arch));
    }

    [Fact]
    public void ProjectAndRelativePathEntriesCannotSupplyPrograms()
    {
        var clone = dirs.New();
        Put(clone, ".git", "gitdir: example");
        var cwd = Path.Combine(clone, "work");
        var bin = Path.Combine(clone, "tools");
        Put(cwd, "claude.exe");
        Put(cwd, "tools/codex.exe");
        Put(bin, "claude.exe");
        Put(bin, "codex.exe");
        var other = dirs.New();
        var original = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = cwd;
            var programs = new AgentPrograms(PathList(".", "tools", cwd, bin, other));
            Assert.Null(programs.Claude().Program);
            Assert.Null(programs.Codex(Architecture.X64));
            var direct = Put(other, "codex.exe");
            Assert.Equal(Real(direct), programs.Codex(Architecture.X64));
        }
        finally { Environment.CurrentDirectory = original; }
    }

    [Fact]
    public void LinksCannotSupplyProgramsFromTheProjectOrOutsideThePackage()
    {
        var project = dirs.New();
        var prefix = dirs.New();
        var available = dirs.New();
        var node = Put(project, "node.exe");
        Put(project, "codex.exe");
        var linked = Path.Combine(available, "linked");
        try { Directory.CreateSymbolicLink(linked, project); }
        catch (Exception e) when (OperatingSystem.IsWindows() &&
            (e is UnauthorizedAccessException || e.HResult == unchecked((int)0x80070522)))
        {
            Assert.Skip("Creating Windows symbolic links requires Developer Mode or elevated privileges.");
        }
        var programs = new AgentPrograms(PathList(linked, prefix), project);
        Assert.Null(programs.Codex(Architecture.X64));
        var shim = Put(prefix, "claude.cmd");
        var package = Path.Combine(prefix, "node_modules", "@anthropic-ai", "claude-code");
        Manifest(package);
        Put(package, "bin/claude.js");
        File.CreateSymbolicLink(Path.Combine(prefix, "node.exe"), node);
        Assert.Equal((null, shim), programs.Claude());

        Manifest(package, "bin/claude.exe");
        var outside = Put(available, "claude.exe");
        File.CreateSymbolicLink(Path.Combine(package, "bin", "claude.exe"), outside);
        Assert.Equal((null, shim), programs.Claude());
    }
}
