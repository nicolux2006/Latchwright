using System.Diagnostics;
using Latchwright.Agent.Shell;
using Latchwright.Core;
using Windows.Win32;
using Windows.Win32.Foundation;

namespace Latchwright.Agent;

/// <summary>Talks to the agent that is already running in this session.</summary>
static class RunningAgent
{
    const uint AnyProcess = uint.MaxValue;
    static readonly TimeSpan QuitTimeout = TimeSpan.FromSeconds(10), QuitRepeat = TimeSpan.FromMilliseconds(500);

    public static string MutexName => @"Local\Latchwright" + InstanceName.Suffix;
    static HWND Window => PInvoke.FindWindow(MessageWindow.ClassName, AgentApp.WindowName);

    public static void OpenSettings()
    {
        PInvoke.AllowSetForegroundWindow(AnyProcess);
        PInvoke.PostMessage(Window, AgentApp.OpenSettingsMessage, 0, 0);
    }

    /// <summary>Asks it to exit and waits. 1 if it is still there.</summary>
    public static int Quit()
    {
        Ask();
        using var single = new Mutex(false, MutexName);
        try
        {
            // One request got lost in a test of the updater of Pixelwright, so it is repeated.
            for (var end = Clock.Now + QuitTimeout; !single.WaitOne(QuitRepeat);)
            {
                if (Clock.Now > end) return 1;
                Ask();
            }
        }
        catch (AbandonedMutexException) { }
        single.ReleaseMutex();
        return 0;

        static void Ask()
        {
            var window = Window;
            if (!window.IsNull) PInvoke.PostMessage(window, PInvoke.WM_CLOSE, 0, 0);
        }
    }

    /// <summary>Emergency exit: ends the agent without asking. Windows removes its hooks with it.</summary>
    public static unsafe int Kill()
    {
        uint id = 0;
        if (!Window.IsNull) PInvoke.GetWindowThreadProcessId(Window, &id);
        if (id == 0) return 1;
        using var process = Process.GetProcessById((int)id);
        process.Kill();
        Log.Write("ended by --kill");
        return process.WaitForExit(3000) ? 0 : 1;
    }
}
