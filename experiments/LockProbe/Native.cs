using System.Runtime.InteropServices;

namespace LockProbe;

static unsafe class Native
{
    public const uint LLKHF_INJECTED = 0x10, LLMHF_INJECTED = 1;
    [StructLayout(LayoutKind.Sequential)] public struct KBDLL { public uint vk, scan, flags, time; public nuint extra; }
    [StructLayout(LayoutKind.Sequential)] public struct MSLL { public int x, y; public uint data, flags, time; public nuint extra; }
    [StructLayout(LayoutKind.Sequential)] public struct MSG { public nint hwnd; public uint message; public nuint w; public nint l; public uint time; public int x, y; }
    [StructLayout(LayoutKind.Sequential)] public struct LASTINPUT { public uint size, time; }
    [StructLayout(LayoutKind.Sequential)] public struct RAWDEVICE { public ushort page, usage; public uint flags; public nint hwnd; }
    [StructLayout(LayoutKind.Sequential)] public struct RAWHEADER { public uint type, size; public nint device; public nuint w; }
    public delegate nint HookProc(int code, nuint w, nint l);
    public delegate void WinEventProc(nint hook, uint ev, nint hwnd, int obj, int child, uint thread, uint time);

    [DllImport("user32", EntryPoint = "SetWindowsHookExW", SetLastError = true)] public static extern nint SetWindowsHookEx(int id, HookProc proc, nint module, uint thread);
    [DllImport("user32")] public static extern bool UnhookWindowsHookEx(nint h);
    [DllImport("user32")] public static extern nint CallNextHookEx(nint h, int code, nuint w, nint l);
    [DllImport("user32", EntryPoint = "GetMessageW")] public static extern int GetMessage(out MSG m, nint hwnd, uint min, uint max);
    [DllImport("user32", EntryPoint = "PeekMessageW")] public static extern bool PeekMessage(out MSG m, nint hwnd, uint min, uint max, uint remove);
    [DllImport("user32", EntryPoint = "PostThreadMessageW")] public static extern bool PostThreadMessage(uint thread, uint msg, nuint w, nint l);
    [DllImport("kernel32")] public static extern uint GetCurrentThreadId();
    [DllImport("kernel32", EntryPoint = "GetModuleHandleW")] public static extern nint GetModuleHandle(nint name);
    [DllImport("user32", SetLastError = true)] public static extern bool RegisterHotKey(nint hwnd, int id, uint mods, uint vk);
    [DllImport("user32")] public static extern bool UnregisterHotKey(nint hwnd, int id);
    [DllImport("user32")] public static extern short GetAsyncKeyState(int vk);
    [DllImport("user32")] public static extern bool GetLastInputInfo(ref LASTINPUT i);
    [DllImport("user32")] public static extern nint SetWinEventHook(uint min, uint max, nint module, WinEventProc proc, uint pid, uint thread, uint flags);
    [DllImport("user32")] public static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
    [DllImport("user32")] public static extern nint GetForegroundWindow();
    [DllImport("user32", SetLastError = true)] public static extern bool RegisterRawInputDevices(RAWDEVICE[] d, uint n, uint size);
    [DllImport("user32")] public static extern uint GetRawInputData(nint h, uint cmd, void* data, uint* size, uint header);
    [DllImport("kernel32")] public static extern nint OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32")] public static extern bool CloseHandle(nint h);
    [DllImport("kernel32")] public static extern bool TerminateProcess(nint h, uint code);
    [DllImport("kernel32")] public static extern nint GetCurrentProcess();
    [DllImport("advapi32")] public static extern bool OpenProcessToken(nint p, uint access, out nint token);
    [DllImport("advapi32")] public static extern bool GetTokenInformation(nint token, int cls, out uint value, uint size, out uint needed);
    [DllImport("wtsapi32")] public static extern bool WTSRegisterSessionNotification(nint hwnd, uint flags);

    /// <summary>null = not readable for a normal program.</summary>
    public static bool? IsElevated(nint hwnd)
    {
        const uint QueryLimited = 0x1000, TokenQuery = 8;
        const int TokenElevation = 20;
        GetWindowThreadProcessId(hwnd, out var pid);
        var p = OpenProcess(QueryLimited, false, pid);
        if (p == 0) return null;
        try
        {
            if (!OpenProcessToken(p, TokenQuery, out var token)) return null;
            try { return GetTokenInformation(token, TokenElevation, out var v, 4, out _) ? v != 0 : null; }
            finally { CloseHandle(token); }
        }
        finally { CloseHandle(p); }
    }
}
