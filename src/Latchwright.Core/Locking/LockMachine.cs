namespace Latchwright.Core.Locking;

/// <summary>
/// The course of a lock. Knows no clock and no Win32: every call gets the current time and returns
/// what has to be done.
/// </summary>
/// <param name="limit">Development builds never lock longer than this.</param>
public sealed class LockMachine(LockSetup setup, TimeSpan? limit = null)
{
    public static readonly TimeSpan CountdownTime = TimeSpan.FromSeconds(3), ArmingLimit = TimeSpan.FromSeconds(2),
        TrialLimit = TimeSpan.FromSeconds(10), DrainLimit = TimeSpan.FromSeconds(5), HintInterval = TimeSpan.FromSeconds(5);
    /// <summary>The hook and RegisterHotKey may both report the same press.</summary>
    static readonly TimeSpan SamePress = TimeSpan.FromMilliseconds(500);
    const int MaxReinstalls = 3;
    /// <summary>Only losses in quick succession show that the hooks do not hold.</summary>
    static readonly TimeSpan LossMemory = TimeSpan.FromSeconds(30);

    readonly List<Effect> _effects = [];
    LockSetup _setup = setup;
    /// <summary>Hotkeys under test, not yet saved.</summary>
    (Hotkey Lock, Hotkey Unlock)? _candidate;
    bool _trial, _leaky;
    int _reinstalls;
    TimeSpan _deadline = TimeSpan.MaxValue;
    TimeSpan _releasedAt = TimeSpan.MinValue, _messageAt, _lockedAt, _lostAt;

    public LockState State { get; private set; }
    public bool IsLocked => State == LockState.Locked;
    /// <summary>Nothing is going on, so an update may be installed.</summary>
    public bool IsIdle => State == LockState.Free;
    public bool IsTrial => _trial;
    /// <summary>The lock does not cover everything at the moment.</summary>
    public bool IsLeaky => IsLocked && _leaky;
    /// <summary>When the lock ends by itself.</summary>
    public TimeSpan? Deadline => IsLocked && _deadline != TimeSpan.MaxValue ? _deadline : null;

    Hotkey Unlock => _candidate?.Unlock ?? _setup.UnlockHotkey;

    public Refusal CanLock(bool trial = false) =>
        !trial && !_setup.SetupDone ? Refusal.SetupPending
        : !_setup.Options.LocksAnything ? Refusal.NothingToLock
        : !HotkeyCheck.IsUsable(Unlock) ? Refusal.NoHotkey
        : Refusal.None;

    /// <summary>One of the registered hotkeys, reported by Windows.</summary>
    public IReadOnlyList<Effect> HotkeyPressed(Hotkey hotkey, TimeSpan now)
    {
        switch (State)
        {
            case LockState.Locked when hotkey == Unlock: Free(Release.Hotkey, now); break;
            case LockState.Countdown or LockState.Arming when hotkey == Unlock || hotkey == _setup.LockHotkey: Cancel(); break;
            case LockState.Free when hotkey == _setup.LockHotkey && !IsSamePress(now): Begin(countdown: false, trial: false, now); break;
        }
        return Take();
    }

    /// <summary>The hook recognised the release hotkey; the filter already stopped discarding.</summary>
    public IReadOnlyList<Effect> ReleasedByHook(TimeSpan now)
    {
        if (State == LockState.Locked) Free(Release.Hotkey, now);
        return Take();
    }

    /// <summary>From the tray menu or the settings window.</summary>
    public IReadOnlyList<Effect> LockNow(TimeSpan now)
    {
        if (State is LockState.Free or LockState.Draining) { FinishDraining(); Begin(countdown: true, trial: false, now); }
        return Take();
    }

    /// <summary>A short lock that tests hotkeys; allowed before the setup is finished.</summary>
    public IReadOnlyList<Effect> Try(Hotkey lockHotkey, Hotkey unlockHotkey, TimeSpan now)
    {
        if (State is not (LockState.Free or LockState.Draining)) return Take();
        FinishDraining();
        _candidate = (lockHotkey, unlockHotkey);
        Begin(countdown: true, trial: true, now);
        return Take();
    }

    public IReadOnlyList<Effect> KeysReleased(TimeSpan now)
    {
        if (State == LockState.Arming) Engage(now);
        return Take();
    }

    public IReadOnlyList<Effect> Drained(TimeSpan now)
    {
        FinishDraining();
        return Take();
    }

    public IReadOnlyList<Effect> TimerElapsed(TimeSpan now)
    {
        // Timers may fire a little early, or belong to an earlier state.
        if (now < _deadline)
        {
            if (_deadline != TimeSpan.MaxValue) _effects.Add(new StartTimer(_deadline - now));
            return Take();
        }
        switch (State)
        {
            case LockState.Countdown: Arm(now); break;
            case LockState.Arming: Engage(now); break;
            case LockState.Locked: Free(_trial ? Release.TrialExpired : Release.TimeLimit, now); break;
            case LockState.Draining: FinishDraining(); break;
        }
        return Take();
    }

    /// <summary>Windows takes over: ends everything at once, without waiting for keys.</summary>
    public IReadOnlyList<Effect> Interrupt(Release reason, TimeSpan now)
    {
        if (State == LockState.Locked) Free(reason, now);
        else if (State is LockState.Countdown or LockState.Arming) Cancel();
        FinishDraining();
        return Take();
    }

    /// <summary>Somebody used a locked device.</summary>
    public IReadOnlyList<Effect> InputDiscarded(TimeSpan now)
    {
        if (State == LockState.Locked && _setup.Hint && now - _messageAt >= HintInterval) { _messageAt = now; _effects.Add(new ShowHint(Unlock, _leaky)); }
        return Take();
    }

    /// <summary>The program in front runs with administrator rights, or no longer does.</summary>
    public IReadOnlyList<Effect> SetLeaky(bool leaky, TimeSpan now)
    {
        if (_leaky == leaky) return [];
        _leaky = leaky;
        if (State == LockState.Locked && leaky) { _messageAt = now; _effects.Add(new ShowLocked(Unlock, _trial, leaky)); }
        return Take();
    }

    /// <summary>Windows removed a hook without telling. If it keeps doing so, the lock ends instead of pretending.</summary>
    public IReadOnlyList<Effect> HookLost(TimeSpan now)
    {
        if (State == LockState.Draining) FinishDraining();
        if (State == LockState.Locked)
        {
            if (now - _lostAt > LossMemory) _reinstalls = 0;
            _lostAt = now;
            if (++_reinstalls > MaxReinstalls) HooksUnavailable(now);
            else _effects.Add(new ReinstallHooks());
        }
        return Take();
    }

    /// <summary>The hooks could not be installed.</summary>
    public IReadOnlyList<Effect> HookFailed(TimeSpan now)
    {
        if (State == LockState.Locked) HooksUnavailable(now);
        return Take();
    }

    public IReadOnlyList<Effect> Change(LockSetup setup, TimeSpan now)
    {
        var before = _setup;
        _setup = setup;
        if (State == LockState.Locked)
        {
            if (!setup.Options.LocksAnything) Free(Release.NothingToLock, now);
            else
            {
                if (setup.Options != before.Options || setup.UnlockHotkey != before.UnlockHotkey) _effects.Add(new ChangeLock(setup.Options, Unlock));
                if (setup.AutoRelease != before.AutoRelease) SetDeadline(_lockedAt + LongestLock(), now); // counts from the start, so changes cannot extend a limit
            }
        }
        else if (State is LockState.Countdown or LockState.Arming && CanLock(_trial) is not Refusal.None and var refusal)
        {
            Cancel();
            _effects.Add(new ShowRefusal(refusal));
        }
        return Take();
    }

    // ---

    bool IsSamePress(TimeSpan now) => _releasedAt != TimeSpan.MinValue && now - _releasedAt < SamePress;

    void Begin(bool countdown, bool trial, TimeSpan now)
    {
        if (CanLock(trial) is not Refusal.None and var refusal)
        {
            _candidate = null;
            _effects.Add(new ShowRefusal(refusal));
            if (trial) _effects.Add(new TrialFailed());
            return;
        }
        _trial = trial || !_setup.Proven;
        if (!countdown) { Arm(now); return; }
        State = LockState.Countdown;
        _effects.Add(new ShowCountdown(CountdownTime, Unlock));
        SetDeadline(now + CountdownTime, now);
    }

    void Arm(TimeSpan now)
    {
        State = LockState.Arming;
        SetDeadline(now + ArmingLimit, now);
        _effects.Add(new WatchKeys());
    }

    void Engage(TimeSpan now)
    {
        State = LockState.Locked;
        (_reinstalls, _messageAt, _lockedAt) = (0, now, now);
        _effects.Add(new StopWatchingKeys());
        _effects.Add(new EngageLock(_setup.Options, Unlock));
        _effects.Add(new ShowLocked(Unlock, _trial, _leaky));
        SetDeadline(now + LongestLock(), now);
    }

    /// <summary>A little over a century if there is no limit.</summary>
    TimeSpan LongestLock()
    {
        TimeSpan?[] limits = [_trial ? TrialLimit : null, _setup.AutoRelease, limit];
        return limits.Min() ?? TimeSpan.MaxValue / 2;
    }

    void SetDeadline(TimeSpan deadline, TimeSpan now)
    {
        var unlimited = deadline - now >= TimeSpan.MaxValue / 2;
        _deadline = unlimited ? TimeSpan.MaxValue : deadline;
        _effects.Add(unlimited ? new StopTimer() : new StartTimer(deadline > now ? deadline - now : TimeSpan.Zero));
    }

    void Cancel()
    {
        if (State == LockState.Arming) _effects.Add(new StopWatchingKeys());
        _effects.Add(new HideMessage());
        EndTrial(succeeded: false);
        Rest();
    }

    void HooksUnavailable(TimeSpan now)
    {
        Free(Release.HooksFailed, now);
        FinishDraining();
    }

    void Free(Release reason, TimeSpan now)
    {
        State = LockState.Draining;
        if (reason == Release.Hotkey) _releasedAt = now;
        _effects.Add(new DrainLock());
        _effects.Add(new ShowReleased(reason));
        SetDeadline(now + DrainLimit, now);
        EndTrial(succeeded: reason == Release.Hotkey);
    }

    void EndTrial(bool succeeded)
    {
        if (_trial)
        {
            var tested = _candidate ?? (_setup.LockHotkey, _setup.UnlockHotkey);
            if (succeeded)
            {
                _setup = _setup with { LockHotkey = tested.Lock, UnlockHotkey = tested.Unlock, Proven = true };
                _effects.Add(new HotkeysProven(tested.Lock, tested.Unlock));
            }
            else _effects.Add(new TrialFailed());
        }
        (_trial, _candidate) = (false, null);
    }

    void FinishDraining()
    {
        if (State != LockState.Draining) return;
        _effects.Add(new RemoveHooks());
        Rest();
    }

    void Rest()
    {
        State = LockState.Free;
        _deadline = TimeSpan.MaxValue;
        _effects.Add(new StopTimer());
    }

    IReadOnlyList<Effect> Take()
    {
        Effect[] result = [.. _effects];
        _effects.Clear();
        return result;
    }
}
