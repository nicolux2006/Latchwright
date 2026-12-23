using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.Security;
using Windows.Win32.System.Threading;
using Windows.Win32.UI.Accessibility;

namespace Latchwright.Agent.Locking;

/// <summary>
/// While something is locked: notices the secure desktop of Windows and programs in front that have
/// more rights than we do. Windows hides their input from us.
/// </summary>
sealed unsafe class Surroundings(Action secureDesktop, Action<bool> leaky)
{
    static Surroundings? _current;
    static readonly uint OwnLevel = Level(PInvoke.GetCurrentProcess()) ?? 0;
    readonly Action _secureDesktop = secureDesktop;
    readonly Action<bool> _leaky = leaky;
    HWINEVENTHOOK _desktop, _foreground;

    public void Watch(bool on)
    {
        if (on != _desktop.IsNull) return;
        if (on)
        {
            _current = this;
            _desktop = PInvoke.SetWinEventHook(PInvoke.EVENT_SYSTEM_DESKTOPSWITCH, PInvoke.EVENT_SYSTEM_DESKTOPSWITCH, HMODULE.Null, &OnEvent, 0, 0, PInvoke.WINEVENT_OUTOFCONTEXT);
            _foreground = PInvoke.SetWinEventHook(PInvoke.EVENT_SYSTEM_FOREGROUND, PInvoke.EVENT_SYSTEM_FOREGROUND, HMODULE.Null, &OnEvent, 0, 0, PInvoke.WINEVENT_OUTOFCONTEXT);
            if (_desktop.IsNull) Log.Write("desktop switches are not reported");
            _leaky(IsAbove(PInvoke.GetForegroundWindow()));
            return;
        }
        PInvoke.UnhookWinEvent(_desktop);
        if (!_foreground.IsNull) PInvoke.UnhookWinEvent(_foreground);
        _desktop = _foreground = default;
        _current = null;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    static void OnEvent(HWINEVENTHOOK hook, uint e, HWND window, int objectId, int childId, uint thread, uint time)
    {
        try
        {
            if (_current is not { } self) return;
            if (e == PInvoke.EVENT_SYSTEM_DESKTOPSWITCH) self._secureDesktop();
            else self._leaky(IsAbove(PInvoke.GetForegroundWindow()));
        }
        catch (Exception x) { Log.Write($"window event: {x.Message}"); }
    }

    static bool IsAbove(HWND window)
    {
        uint id = 0;
        if (window.IsNull || PInvoke.GetWindowThreadProcessId(window, &id) == 0) return false;
        var process = PInvoke.OpenProcess(PROCESS_ACCESS_RIGHTS.PROCESS_QUERY_LIMITED_INFORMATION, false, id);
        if (process.IsNull) return true;
        // If it does not even tell its level, it is above us.
        try { return Level(process) is not { } level || level > OwnLevel; }
        finally { PInvoke.CloseHandle(process); }
    }

    /// <summary>The integrity level that decides which windows may send input to each other.</summary>
    static uint? Level(HANDLE process)
    {
        HANDLE token;
        if (!PInvoke.OpenProcessToken(process, TOKEN_ACCESS_MASK.TOKEN_QUERY, &token)) return null;
        try
        {
            const int size = 256;
            var buffer = stackalloc byte[size];
            uint length;
            if (!PInvoke.GetTokenInformation(token, TOKEN_INFORMATION_CLASS.TokenIntegrityLevel, buffer, size, &length)) return null;
            var sid = ((TOKEN_MANDATORY_LABEL*)buffer)->Label.Sid;
            return *PInvoke.GetSidSubAuthority(sid, (uint)(*PInvoke.GetSidSubAuthorityCount(sid) - 1));
        }
        finally { PInvoke.CloseHandle(token); }
    }
}
