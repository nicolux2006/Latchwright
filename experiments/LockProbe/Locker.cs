using System.Runtime.InteropServices;
using static LockProbe.Native;

namespace LockProbe;

/// <summary>
/// The process that holds the lock. Three independent things end it: its own deadline thread, the
/// window that started it, and the hot key. Output contains counts only.
/// </summary>
static class Locker
{
    public const int LimitMs = 15_000;
    static readonly long Start = Environment.TickCount64;
    static readonly bool[] Down = new bool[256];
    static bool _keyboard, _mouse, _blockMouse, _block, _hang, _releasing;
    static int _winL, _injectedMedia, _keys, _injected, _moves, _clicks, _wheels, _hidden, _hotkeyHook, _hotkeyRegistered;
    static long _lastHook;
    static uint _hookThread;
    static HookProc? _k, _m;
    static WinEventProc? _e;

    static void Say(string s) { Console.Out.WriteLine($"  {Environment.TickCount64 - Start,6} ms  {s}"); Console.Out.Flush(); }

    static void End(string why)
    {
        // Ending the process removes the hooks, whatever state the hook thread is in.
        try { Say($"END {why}; hook saw keys={_keys} injected={_injected} (media {_injectedMedia}) Win+L={_winL} moves={_moves} clicks={_clicks} wheel={_wheels}; hotkey by hook={_hotkeyHook} by RegisterHotKey={_hotkeyRegistered}; input the hook did not see={_hidden}"); }
        finally { TerminateProcess(GetCurrentProcess(), 0); }
    }

    public static void Run(string mode, bool block)
    {
        new Thread(() => { Thread.Sleep(LimitMs); TerminateProcess(GetCurrentProcess(), 1); }) { IsBackground = true, Priority = ThreadPriority.Highest }.Start();
        new Thread(() => { Thread.Sleep(LimitMs - 1000); End("time limit"); }) { IsBackground = true, Priority = ThreadPriority.Highest }.Start();
        _block = block;
        _keyboard = mode is not "touchpad";
        // Always hooked, so that unseen input can only be the keyboard; blocked only where the test says so.
        _mouse = true;
        _blockMouse = block && mode is not ("elevated" or "hang" or "special");
        _hang = mode == "hang";

        for (var end = Environment.TickCount64 + 2000; Environment.TickCount64 < end && AnyDown();) Thread.Sleep(10);
        Say($"mode {mode}, blocking={block}, still held at start={AnyDown()}");
        var hooks = new Thread(HookThread) { IsBackground = true, Priority = ThreadPriority.Highest };
        hooks.Start();
        new Thread(HealthThread) { IsBackground = true }.Start();

        const uint Foreground = 3, DesktopSwitch = 0x20;
        _e = (_, ev, hwnd, _, _, _, _) =>
        {
            if (ev == DesktopSwitch) End("desktop switch (Ctrl+Alt+Del, UAC or lock screen)");
            Say($"foreground changed, elevated={IsElevated(hwnd)?.ToString() ?? "unknown"}");
        };
        SetWinEventHook(Foreground, Foreground, 0, _e, 0, 0, 0);
        SetWinEventHook(DesktopSwitch, DesktopSwitch, 0, _e, 0, 0, 0);
        Say($"foreground now, elevated={IsElevated(GetForegroundWindow())?.ToString() ?? "unknown"}");
        // Ctrl+Alt+Shift+L
        Say($"RegisterHotKey={RegisterHotKey(0, 1, 1 | 2 | 4 | 0x4000, 0x4C)}");
        while (GetMessage(out var m, 0, 0, 0) > 0) if (m.message == 0x312) { _hotkeyRegistered++; Say("RegisterHotKey fired"); if (_hotkeyHook == 0) End("hotkey through RegisterHotKey"); }
    }

    static bool AnyDown() { for (var i = 1; i < 255; i++) if (GetAsyncKeyState(i) < 0) return true; return false; }

    static void HookThread()
    {
        _hookThread = GetCurrentThreadId();
        _k = Keyboard; _m = Mouse;
        nint k = 0, m = 0;
        if (_keyboard) k = SetWindowsHookEx(13, _k, GetModuleHandle(0), 0);
        if (_mouse) m = SetWindowsHookEx(14, _m, GetModuleHandle(0), 0);
        Say($"LOCKED keyboard={k != 0} mouse={m != 0}");
        while (GetMessage(out _, 0, 0, 0) > 0) { }
    }

    static nint Keyboard(int code, nuint w, nint l)
    {
        if (code < 0) return CallNextHookEx(0, code, w, l);
        var e = Marshal.PtrToStructure<KBDLL>(l);
        _lastHook = Environment.TickCount64;
        _keys++;
        if ((e.flags & LLKHF_INJECTED) != 0) { _injected++; if (e.vk is >= 0xAD and <= 0xB7) _injectedMedia++; }
        var up = (e.flags & 0x80) != 0;
        var vk = e.vk & 0xFF;
        if (vk == 0x4C && !up && !Down[vk] && (Down[0x5B] || Down[0x5C])) _winL++;
        Down[vk] = !up;
        if (_hang && _keys is >= 5 and <= 25) Thread.Sleep(2000);
        if (!up && !_releasing && vk == 0x4C && (Down[0xA2] || Down[0xA3]) && (Down[0xA4] || Down[0xA5]) && (Down[0xA0] || Down[0xA1]))
        {
            _hotkeyHook++; _releasing = true;
            ThreadPool.QueueUserWorkItem(_ => Say("hot key seen by hook, waiting until all keys are up"));
        }
        if (_releasing && !Array.Exists(Down, d => d)) ThreadPool.QueueUserWorkItem(_ => End("hotkey through hook"));
        return _block ? 1 : CallNextHookEx(0, code, w, l);
    }

    static nint Mouse(int code, nuint w, nint l)
    {
        if (code < 0) return CallNextHookEx(0, code, w, l);
        _lastHook = Environment.TickCount64;
        if (w == 0x200) _moves++; else if (w is 0x20A or 0x20E) _wheels++; else _clicks++;
        return _blockMouse ? 1 : CallNextHookEx(0, code, w, l);
    }

    /// <summary>Does Windows still report input times while the hook discards everything?</summary>
    static void HealthThread()
    {
        var seen = 0u;
        var advanced = 0;
        while (true)
        {
            Thread.Sleep(250);
            var i = new LASTINPUT { size = 8 };
            GetLastInputInfo(ref i);
            if (i.time == seen) continue;
            if (seen != 0)
            {
                if (++advanced <= 3) Say($"GetLastInputInfo advanced, {Environment.TickCount64 - _lastHook} ms after the last hook call");
                if (Environment.TickCount64 - _lastHook > 600) _hidden++;
            }
            seen = i.time;
        }
    }
}
