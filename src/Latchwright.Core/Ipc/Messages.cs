using System.Text.Json.Serialization;
using Latchwright.Core.Locking;
using Latchwright.Core.Settings;

namespace Latchwright.Core.Ipc;

public enum PipeCommand { SetLock, SetGeneral, SetAutostart, Recording, TryHotkeys, LockNow, ShowSetup, FinishSetup, CheckUpdate, InstallUpdate, OpenLog }

/// <summary>From the settings window to the agent, one JSON object per line. Unused fields stay null.</summary>
public sealed record PipeRequest
{
    public PipeCommand Command { get; set; }
    public bool? Flag { get; set; }
    public LockPreferences? Lock { get; set; }
    public GeneralSettings? General { get; set; }
    public Hotkey? Hotkey { get; set; }
    /// <summary>Null: the same as <see cref="Hotkey"/>.</summary>
    public Hotkey? UnlockHotkey { get; set; }
}

public sealed record LockPreferences(LockOptions Options, int? AutoRelease, bool ShowMessages, bool Hint, bool Sound);

public sealed record GeneralSettings(string? Language, string? Theme, bool AutoUpdate);

public enum TrialResult { None, Running, Succeeded, Failed, Taken, Refused }

public enum UpdatePhase { Unknown, Checking, UpToDate, Ready, Installing, Failed, RolledBack, LowBattery }

/// <summary>From the agent to the settings window: always the complete state.</summary>
public sealed class PipeState
{
    public AppSettings Settings { get; set; } = new();
    public string Version { get; set; } = "";
    public bool Autostart { get; set; }
    public LockState State { get; set; }
    /// <summary>A program with more rights receives its input in spite of the lock.</summary>
    public bool Leaky { get; set; }
    public TrialResult Trial { get; set; }
    /// <summary>A saved hotkey that another program uses.</summary>
    public Hotkey? Taken { get; set; }
    public bool ShowSetup { get; set; }
    public UpdatePhase Update { get; set; }
    public string? UpdateVersion { get; set; }
    /// <summary>Counts up when the window should come to the front.</summary>
    public int Activate { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(PipeRequest))]
[JsonSerializable(typeof(PipeState))]
public sealed partial class PipeJson : JsonSerializerContext;

public static class PipeName
{
    /// <summary>One pipe per Windows session.</summary>
    public static string For(int sessionId) => $"Latchwright.Settings.{sessionId}{InstanceName.Suffix}";
}
