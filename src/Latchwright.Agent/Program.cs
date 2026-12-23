using Latchwright.Agent;

AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write($"fatal: {e.ExceptionObject}");

switch (args)
{
    case ["--update-check"]: return Updater.Check();
    case ["--update-apply", var target, var version, .. var rest]: return Updater.Apply(target, version, rest.Contains("--show"));
    case ["--quit"]: return RunningAgent.Quit();
    case ["--kill"]: return RunningAgent.Kill();
    case ["--uninstall"]:
        Autostart.Set(false);
        return RunningAgent.Quit();
}

// Services have no desktop.
using (var self = System.Diagnostics.Process.GetCurrentProcess()) if (self.SessionId == 0) return 5;

#if UPDATE_TEST
// Marks the version that build/Test-Update.ps1 uses to test going back.
if (File.Exists(Path.Combine(AppContext.BaseDirectory, "Settings", "broken"))) return 9;
#endif
var start = StartOptions.Parse(args);
using var single = new Mutex(false, RunningAgent.MutexName);
bool free;
try { free = single.WaitOne(start.Restarted ? 10_000 : 0); }
catch (AbandonedMutexException) { free = true; }
if (!free)
{
    // Starting the program again opens its settings.
    if (!start.Background) RunningAgent.OpenSettings();
    return 0;
}
new AgentApp(start).Run();
return 0;

/// <param name="Background">Started with Windows: no window.</param>
/// <param name="Restarted">Started by the rescue thread of a copy that hung.</param>
/// <param name="DryRun">Everything works as usual, but no input is ever held back.</param>
/// <param name="TestHang">"main" or "hook": this thread hangs as soon as the lock is on. Only in a dry run.</param>
/// <param name="TestUnhook">Removes the hooks behind the back of the program. Only in a dry run.</param>
sealed record StartOptions(bool Background, bool Restarted, bool DryRun, string? TestHang, bool TestUnhook)
{
    public static StartOptions Parse(string[] args)
    {
        var dry = args.Contains("--dry-run");
        var restarted = args.Contains("--restarted");
        return new(restarted || args.Contains("--background"), restarted, dry,
            dry ? args.FirstOrDefault(a => a.StartsWith("--test-hang="))?.Split('=')[1] : null, dry && args.Contains("--test-unhook"));
    }
}
