namespace Latchwright.Core.Locking;

public enum LockState
{
    Free,
    /// <summary>Started with the mouse: time to read how to get out.</summary>
    Countdown,
    /// <summary>Waiting until every key and button is up.</summary>
    Arming,
    Locked,
    /// <summary>Free again; the hooks stay until the keys of the hotkey are up.</summary>
    Draining,
}

/// <summary>Why a lock ended.</summary>
public enum Release
{
    Hotkey, TimeLimit, TrialExpired,
    /// <summary>Windows switched to its secure desktop: Ctrl+Alt+Del, UAC prompt or lock screen.</summary>
    SecureDesktop,
    SessionLocked, SessionChanged, Standby, SessionEnding,
    NothingToLock, HooksFailed,
}

public enum Refusal { None, SetupPending, NothingToLock, NoHotkey }

/// <summary>Everything about a lock that the user can set.</summary>
/// <param name="Proven">The release hotkey worked once on this computer. Until then every lock is a trial.</param>
public sealed record LockSetup(LockOptions Options, Hotkey LockHotkey, Hotkey UnlockHotkey, bool Proven)
{
    public bool SetupDone { get; init; } = true;
    public TimeSpan? AutoRelease { get; init; }
    public bool Hint { get; init; } = true;
}

public abstract record Effect;
/// <summary>Replaces a timer that is still running.</summary>
public sealed record StartTimer(TimeSpan Delay) : Effect;
public sealed record StopTimer : Effect;
/// <summary>Answer with <see cref="LockMachine.KeysReleased"/> as soon as no key or button is down.</summary>
public sealed record WatchKeys : Effect;
public sealed record StopWatchingKeys : Effect;
/// <summary>Install hooks for what is locked; the filter starts with the keys that are still down.</summary>
public sealed record EngageLock(LockOptions Options, Hotkey Unlock) : Effect;
/// <summary>New options for a lock that is on. Hooks may be added but not removed.</summary>
public sealed record ChangeLock(LockOptions Options, Hotkey Unlock) : Effect;
/// <summary>Stop discarding; answer with <see cref="LockMachine.Drained"/> when no discarded key is down.</summary>
public sealed record DrainLock : Effect;
public sealed record RemoveHooks : Effect;
public sealed record ReinstallHooks : Effect;
public sealed record ShowCountdown(TimeSpan Duration, Hotkey Unlock) : Effect;
/// <param name="Leaky">A program with administrator rights is in front; Windows hides its input from us.</param>
public sealed record ShowLocked(Hotkey Unlock, bool Trial, bool Leaky) : Effect;
public sealed record ShowHint(Hotkey Unlock, bool Leaky) : Effect;
public sealed record ShowReleased(Release Reason) : Effect;
public sealed record ShowRefusal(Refusal Reason) : Effect;
public sealed record HideMessage : Effect;
/// <summary>The trial succeeded: these hotkeys may be saved and used from now on.</summary>
public sealed record HotkeysProven(Hotkey Lock, Hotkey Unlock) : Effect;
public sealed record TrialFailed : Effect;
