using Latchwright.Core.Locking;

namespace Latchwright.Core.Tests;

/// <summary>
/// A keyboard, a mouse, Windows and an agent with virtual time. Knows which keys are really down
/// and which ones Windows believes to be down.
/// </summary>
sealed class Desk
{
    public const uint Ctrl = 0xA2, RightCtrl = 0xA3, Shift = 0xA0, Alt = 0xA4, AltGr = 0xA5, Win = 0x5B, L = 'L', A = 'A', VolumeUp = 0xAF;

    public TimeSpan Now = TimeSpan.FromHours(3);
    public LockSetup Setup;
    public readonly LockMachine Machine;
    public readonly HashSet<uint> Pressed = [], SeenByWindows = [];
    public readonly List<Effect> Log = [];
    /// <summary>Events that reached other programs.</summary>
    public int Arrived;
    public InputFilter? Filter;
    /// <summary>Windows removed the hooks, or a program with administrator rights hides the input.</summary>
    public bool Blind;
    TimeSpan? _timer;
    bool _watching, _keyboardHook, _mouseHook;

    public Desk(LockOptions? options = null, bool proven = true, TimeSpan? limit = null, Hotkey? unlock = null)
    {
        Setup = new(options ?? new(), Hotkey.Default, unlock ?? Hotkey.Default, proven);
        Machine = new(Setup, limit);
    }

    public LockState State => Machine.State;
    public bool Hooked => _keyboardHook || _mouseHook;
    public int Count<T>() => Log.OfType<T>().Count();
    public Release Reason => Log.OfType<ShowReleased>().Last().Reason;

    public void Do(IReadOnlyList<Effect> effects)
    {
        foreach (var e in effects)
        {
            Log.Add(e);
            switch (e)
            {
                case StartTimer t: _timer = Now + t.Delay; break;
                case StopTimer: _timer = null; break;
                case WatchKeys: _watching = true; break;
                case StopWatchingKeys: _watching = false; break;
                case EngageLock l: Filter = new(l.Options, l.Unlock, SeenByWindows); (_keyboardHook, _mouseHook) = (l.Options.Keyboard, l.Options.LocksMouse); break;
                case ChangeLock c: Filter!.Change(c.Options, c.Unlock); _keyboardHook |= c.Options.Keyboard; _mouseHook |= c.Options.LocksMouse; break;
                case DrainLock: Filter!.Release(); break;
                case RemoveHooks: (_keyboardHook, _mouseHook, Filter) = (false, false, null); break;
            }
        }
        if (_watching && Pressed.Count == 0) { _watching = false; Do(Machine.KeysReleased(Now)); }
        if (State == LockState.Draining && Filter!.Drained) Do(Machine.Drained(Now));
    }

    public void Wait(double seconds)
    {
        var end = Now + TimeSpan.FromSeconds(seconds);
        for (var i = 0; _timer is { } t && t <= end; i++)
        {
            Assert.True(i < 1000, "the machine never comes to rest");
            Now = t; _timer = null;
            Do(Machine.TimerElapsed(Now));
        }
        Now = end;
    }

    public void Down(uint key) { Pressed.Add(key); Event(key, down: true, injected: false); }
    public void Up(uint key) { Pressed.Remove(key); Event(key, down: false, injected: false); Do([]); }
    public void Tap(params uint[] keys) { foreach (var k in keys) { Down(k); Wait(0.02); } foreach (var k in keys.Reverse()) { Up(k); Wait(0.02); } }
    public void TapHotkey() => Tap(Ctrl, Alt, Shift, L);

    public void Event(uint key, bool down, bool injected)
    {
        var button = key < 8;
        var hooked = !Blind && (button ? _mouseHook : _keyboardHook);
        if (hooked)
        {
            var d = button ? Filter!.Button(key, down, injected) : Filter!.Key(key, down, injected);
            if (d.Unlock) Do(Machine.ReleasedByHook(Now));
            if (d.Hint) Do(Machine.InputDiscarded(Now));
            if (d.Drained) Do(Machine.Drained(Now));
            if (d.Swallow) return;
        }
        Arrived++;
        var repeated = down && !SeenByWindows.Add(key);
        if (!down) SeenByWindows.Remove(key);
        // RegisterHotKey with MOD_NOREPEAT.
        if (!down || repeated || button) return;
        var modifiers = 0u;
        foreach (var k in SeenByWindows) modifiers |= Hotkey.ModifierOf(k);
        foreach (var h in new[] { Setup.LockHotkey, Setup.UnlockHotkey }.Distinct())
            if (h.Key == key && h.Modifiers == modifiers) Do(Machine.HotkeyPressed(h, Now));
    }

    public void AssertNothingStuck()
    {
        Assert.Empty(Pressed);
        Assert.True(SeenByWindows.Count == 0, $"still down for Windows: {string.Join(", ", SeenByWindows)}");
        Assert.False(Hooked);
        Assert.Equal(LockState.Free, State);
    }
}
