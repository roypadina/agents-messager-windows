using AgentsMessager;

// Fail after the new app has changed Claude Code's cached plugin.
if (args is not ["--updated-from", ..]) return 0;
var version = typeof(Program).Assembly.GetName().Version!.ToString(3);
return new AutoSetup(version, existingInstall: true).Run() is AutoSetup.Outcome.Refreshed { Ok: true } ? 1 : 2;
