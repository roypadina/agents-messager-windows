using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text;
using AgentsMessager;

LoadEverything();
Console.InputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
Console.Out.NewLine = "\n";
Console.Error.NewLine = "\n";
if (OperatingSystem.IsWindows())
    Identity.Protector = new WindowsSecrets();  // before anything reads or creates an identity
return await CLI.Run(args);

// This one file holds .NET too, and .NET reads each part from the file's path when it is first needed. An update moves the file
// away while agents still run it: from then on every part that is not loaded yet would be missing.
[UnconditionalSuppressMessage("Trimming", "IL2026", Justification = "A part that trimming took out is not needed: the catch skips it.")]
static void LoadEverything()
{
    var seen = new HashSet<string>();
    var open = new Stack<Assembly>([Assembly.GetExecutingAssembly()]);
    while (open.TryPop(out var assembly))
        foreach (var name in assembly.GetReferencedAssemblies())
        {
            if (!seen.Add(name.FullName)) continue;
            try { open.Push(Assembly.Load(name)); }
            catch (Exception e) when (e is IOException or BadImageFormatException) { }
        }
}
