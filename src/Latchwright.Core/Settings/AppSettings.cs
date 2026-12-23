using System.Text.Json.Serialization;
using Latchwright.Core.Locking;

namespace Latchwright.Core.Settings;

public sealed class AppSettings
{
    public const int MinAutoRelease = 1, MaxAutoRelease = 120;

    /// <summary>"de", "en" or null for the Windows language.</summary>
    public string? Language { get; set; }
    /// <summary>"light", "dark" or null for the Windows setting.</summary>
    public string? Theme { get; set; }
    public bool AutoUpdate { get; set; } = true;
    /// <summary>Until then only trials lock anything and nothing is downloaded.</summary>
    public bool SetupDone { get; set; }
    public LockOptions Lock { get; set; } = new();
    public Hotkey Hotkey { get; set; } = Hotkey.Default;
    /// <summary>Null: the same as <see cref="Hotkey"/>.</summary>
    public Hotkey? UnlockHotkey { get; set; }
    /// <summary>The release hotkey that worked in a trial. Any other one has to be tried first.</summary>
    public Hotkey? ProvenHotkey { get; set; }
    /// <summary>Minutes, or null for never.</summary>
    public int? AutoRelease { get; set; }
    public bool ShowMessages { get; set; } = true;
    public bool Hint { get; set; } = true;
    public bool Sound { get; set; }

    [JsonIgnore] public Hotkey EffectiveUnlock => UnlockHotkey ?? Hotkey;

    public AppSettings Normalize()
    {
        Language = Language is "de" or "en" ? Language : null;
        Theme = Theme is "light" or "dark" ? Theme : null;
        Lock ??= new();
        if (!HotkeyCheck.IsUsable(Hotkey)) Hotkey = Hotkey.Default;
        if (!HotkeyCheck.IsUsable(UnlockHotkey) || UnlockHotkey == Hotkey) UnlockHotkey = null;
        if (AutoRelease is { } minutes) AutoRelease = Math.Clamp(minutes, MinAutoRelease, MaxAutoRelease);
        return this;
    }

    public LockSetup ToSetup() => new(Lock with { }, Hotkey, EffectiveUnlock, ProvenHotkey == EffectiveUnlock)
    {
        SetupDone = SetupDone,
        AutoRelease = AutoRelease is { } minutes ? TimeSpan.FromMinutes(minutes) : null,
        Hint = Hint,
    };
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(AppSettings))]
public sealed partial class CoreJson : JsonSerializerContext;
