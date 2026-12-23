using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Latchwright.Core.Locking;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Latchwright.Agent.Locking;

/// <summary>What the hook thread tells the window, as wParam of its message.</summary>
enum HookNews { Unlock = 1, Hint, Drained, Lost, Failed }

/// <summary>
/// Holds the input hooks on a thread of their own, only while something is locked. The hooks ask the
/// filter and return at once. Nothing about the input is stored or logged.
/// </summary>
/// <param name="dryRun">Decide as usual, but let everything through.</param>
sealed unsafe class InputLock(HWND window, uint message, bool dryRun, bool testUnhook)
{
    const uint WorkMessage = PInvoke.WM_APP + 1;
    /// <summary>Marks our own events that check whether the hooks are still called.</summary>
    const nuint Mark = 0x4C415443;
    /// <summary>Assigned to no key.</summary>
    const VIRTUAL_KEY ProbeKey = (VIRTUAL_KEY)0xFF;
    const long HintPause = 500;
    static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(1), StopTimeout = TimeSpan.FromSeconds(1);

    static InputLock? _current;
    readonly ConcurrentQueue<Action> _work = [];
    Thread? _thread;
    uint _threadId;
    InputFilter? _filter;
    HHOOK _keyboard, _mouse;
    LockOptions _options = new();
    long _lastKeyboard, _lastMouse, _lastHint, _answered;

    /// <summary>Last sign of life of the hook that was silent for longer.</summary>
    public TimeSpan LastCall => TimeSpan.FromMilliseconds(Math.Max(Volatile.Read(ref _lastKeyboard), Volatile.Read(ref _lastMouse)));
    public long Answered => Volatile.Read(ref _answered);
    public bool Running => _thread is not null;

    /// <returns>False if Windows refused the hooks; then nothing is locked.</returns>
    public bool Engage(LockOptions options, Hotkey unlock)
    {
        Remove();
        _work.Clear();
        _options = options;
        using var ready = new ManualResetEventSlim();
        var installed = false;
        _thread = new Thread(() =>
        {
            _threadId = PInvoke.GetCurrentThreadId();
            // Creates the message queue, so that nothing posted to it gets lost.
            MSG m;
            PInvoke.PeekMessage(&m, HWND.Null, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_NOREMOVE);
            _current = this;
            installed = Hook();
            // Events wait until this thread gets messages, so these keys were down before the lock.
            _filter = new InputFilter(options, unlock, KeyState.Down());
            ready.Set();
            if (installed) Loop();
            Unhook();
            _filter = null;
            _current = null;
        }, 256 * 1024) { IsBackground = true, Priority = ThreadPriority.Highest };
        _thread.Start();
        if (ready.Wait(StartTimeout) && installed)
        {
            if (testUnhook) Post(() => { Log.Write("test: hooks removed"); Unhook(); });
            return true;
        }
        Remove();
        return false;
    }

    public void Change(LockOptions options, Hotkey unlock) => Post(() =>
    {
        _options = options;
        _filter!.Change(options, unlock);
        if (!Hook()) Tell(HookNews.Failed);
    });

    /// <summary>Stops discarding. The hooks stay until the discarded keys are up.</summary>
    public void Drain() => Post(() =>
    {
        _filter!.Release();
        if (_filter.Drained) Tell(HookNews.Drained);
    });

    public void Reinstall() => Post(() =>
    {
        Unhook();
        _filter!.Forget();
        if (!Hook()) Tell(HookNews.Failed);
    });

    /// <summary>Input went to a program that hides it from us.</summary>
    public void Forget() => Post(() => _filter!.Forget());

    /// <summary>The thread counts up <see cref="Answered"/> if it is alive.</summary>
    public void Ping() => Post(() => Volatile.Write(ref _answered, _answered + 1));

    /// <summary>For a test in a dry run.</summary>
    public void Hang(Action forever) => Post(forever);

    /// <summary>
    /// Sends events without any effect through the hooks and reports a hook that was not called.
    /// Runs on another thread.
    /// </summary>
    public void Check(TimeSpan patience)
    {
        var before = Clock.Ticks;
        // The clock has steps of up to 16 ms.
        Thread.Sleep(20);
        var inputs = stackalloc INPUT[3];
        inputs[0] = new() { type = INPUT_TYPE.INPUT_KEYBOARD };
        inputs[0].Anonymous.ki = new() { wVk = ProbeKey, dwFlags = KEYBD_EVENT_FLAGS.KEYEVENTF_KEYUP, dwExtraInfo = Mark };
        inputs[1] = new() { type = INPUT_TYPE.INPUT_MOUSE };
        // Windows calls no hook for a move by 0/0. One pixel and back: the hook discards both.
        inputs[1].Anonymous.mi = new() { dx = 1, dwFlags = MOUSE_EVENT_FLAGS.MOUSEEVENTF_MOVE, dwExtraInfo = Mark };
        inputs[2] = inputs[1];
        inputs[2].Anonymous.mi.dx = -1;
        // Windows refuses while a program with more rights is in front; that case is known anyway.
        if (PInvoke.SendInput(3, inputs, sizeof(INPUT)) != 3) return;
        for (var end = Clock.Now + patience; Unseen(); Thread.Sleep(20))
            if (Clock.Now > end) { Tell(HookNews.Lost); return; }

        bool Unseen() => (_options.Keyboard && Volatile.Read(ref _lastKeyboard) <= before) || (_options.LocksMouse && Volatile.Read(ref _lastMouse) <= before);
    }

    public void Remove()
    {
        if (_thread is not { } thread) return;
        Post(() => { Unhook(); PInvoke.PostQuitMessage(0); });
        _thread = null;
        if (!thread.Join(StopTimeout)) Log.Write("the hook thread does not end");
    }

    // --- hook thread

    void Loop()
    {
        MSG m;
        while (PInvoke.GetMessage(&m, HWND.Null, 0, 0) > 0) Work();
    }

    /// <summary>
    /// Also called by the hooks: Windows delivers their calls before posted messages, so steady input
    /// together with a slow hook of another program would hold up everything else.
    /// </summary>
    void Work()
    {
        while (_work.TryDequeue(out var action)) action();
    }

    void Post(Action action)
    {
        if (_thread is null) return;
        _work.Enqueue(action);
        PInvoke.PostThreadMessage(_threadId, WorkMessage, 0, 0);
    }

    void Tell(HookNews news) => PInvoke.PostMessage(window, message, (nuint)news, 0);

    /// <summary>Installs what is missing for the current options.</summary>
    bool Hook()
    {
        var module = (HINSTANCE)(nint)PInvoke.GetModuleHandle((PCWSTR)null);
        if (_options.Keyboard && _keyboard.IsNull) _keyboard = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_KEYBOARD_LL, &OnKey, module, 0);
        if (_options.LocksMouse && _mouse.IsNull) _mouse = PInvoke.SetWindowsHookEx(WINDOWS_HOOK_ID.WH_MOUSE_LL, &OnMouse, module, 0);
        _lastKeyboard = _lastMouse = Clock.Ticks;
        return (!_options.Keyboard || !_keyboard.IsNull) && (!_options.LocksMouse || !_mouse.IsNull);
    }

    void Unhook()
    {
        if (!_keyboard.IsNull) PInvoke.UnhookWindowsHookEx(_keyboard);
        if (!_mouse.IsNull) PInvoke.UnhookWindowsHookEx(_mouse);
        _keyboard = _mouse = HHOOK.Null;
    }

    bool Act(Decision d)
    {
        if (d.Unlock) Tell(HookNews.Unlock);
        if (d.Drained) Tell(HookNews.Drained);
        if (d.Hint && Clock.Ticks - _lastHint > HintPause)
        {
            _lastHint = Clock.Ticks;
            Tell(HookNews.Hint);
        }
        return d.Swallow && !dryRun;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static LRESULT OnKey(int code, WPARAM message, LPARAM data)
    {
        if (code >= 0 && _current is { _filter: { } filter } self)
        {
            self.Work();
            Volatile.Write(ref self._lastKeyboard, Clock.Ticks);
            var e = (KBDLLHOOKSTRUCT*)data.Value;
            if (e->dwExtraInfo == Mark) return (LRESULT)1;
            var injected = (e->flags & KBDLLHOOKSTRUCT_FLAGS.LLKHF_INJECTED) != 0;
            var down = (uint)message.Value is PInvoke.WM_KEYDOWN or PInvoke.WM_SYSKEYDOWN;
            if (self.Act(filter.Key(e->vkCode, down, injected))) return (LRESULT)1;
        }
        return PInvoke.CallNextHookEx(HHOOK.Null, code, message, data);
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static LRESULT OnMouse(int code, WPARAM message, LPARAM data)
    {
        const uint injectedFlag = 1;
        if (code >= 0 && _current is { _filter: { } filter } self)
        {
            self.Work();
            Volatile.Write(ref self._lastMouse, Clock.Ticks);
            var e = (MSLLHOOKSTRUCT*)data.Value;
            if (e->dwExtraInfo == Mark) return (LRESULT)1;
            var injected = (e->flags & injectedFlag) != 0;
            var x = e->mouseData >> 16 == 1 ? InputFilter.X1 : InputFilter.X2;
            var decision = (uint)message.Value switch
            {
                PInvoke.WM_MOUSEMOVE => filter.Move(injected),
                PInvoke.WM_MOUSEWHEEL or PInvoke.WM_MOUSEHWHEEL => filter.Wheel(injected),
                PInvoke.WM_LBUTTONDOWN => filter.Button(InputFilter.Left, true, injected),
                PInvoke.WM_LBUTTONUP => filter.Button(InputFilter.Left, false, injected),
                PInvoke.WM_RBUTTONDOWN => filter.Button(InputFilter.Right, true, injected),
                PInvoke.WM_RBUTTONUP => filter.Button(InputFilter.Right, false, injected),
                PInvoke.WM_MBUTTONDOWN => filter.Button(InputFilter.Middle, true, injected),
                PInvoke.WM_MBUTTONUP => filter.Button(InputFilter.Middle, false, injected),
                PInvoke.WM_XBUTTONDOWN => filter.Button(x, true, injected),
                PInvoke.WM_XBUTTONUP => filter.Button(x, false, injected),
                _ => default,
            };
            if (self.Act(decision)) return (LRESULT)1;
        }
        return PInvoke.CallNextHookEx(HHOOK.Null, code, message, data);
    }
}

static class KeyState
{
    /// <summary>All keys and mouse buttons that are down now.</summary>
    public static List<uint> Down()
    {
        var down = new List<uint>();
        for (var key = 1; key < 0xFF; key++) if (PInvoke.GetAsyncKeyState(key) < 0) down.Add((uint)key);
        return down;
    }
}
