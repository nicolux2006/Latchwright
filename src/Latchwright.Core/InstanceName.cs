namespace Latchwright.Core;

/// <summary>
/// LATCHWRIGHT_DATA redirects settings and log to another folder. Such a test copy also gets its own
/// names for mutex, window, pipe and registry values, so it can run next to the real one.
/// </summary>
public static class InstanceName
{
#if UPDATE_TEST
    // Processes started with administrator rights or by the system do not inherit the variable.
    public static string? DataFolder { get; } = Environment.GetEnvironmentVariable("LATCHWRIGHT_DATA") is { Length: > 0 } f ? f
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Latchwright.Test");
    public static string Suffix { get; } = ".Test";
#else
    public static string? DataFolder { get; } = Environment.GetEnvironmentVariable("LATCHWRIGHT_DATA") is { Length: > 0 } f ? f : null;
    public static string Suffix { get; } = DataFolder is null ? "" : ".Test";
#endif
}
