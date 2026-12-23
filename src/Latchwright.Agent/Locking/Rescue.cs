using System.Diagnostics;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Latchwright.Agent.Locking;

/// <summary>
/// While something is locked, a second thread looks once a second: do the window and the hook thread
/// still answer, is the lock over in time, are the hooks still called? If the program hangs, this
/// ends the whole process; Windows then removes the hooks.
/// </summary>
sealed unsafe class Rescue(HWND window, InputLock input)
{
    const uint AnswerMs = 1500;
    const int MaxSilent = 2;
    static readonly TimeSpan Interval = TimeSpan.FromSeconds(1), Unseen = TimeSpan.FromMilliseconds(500), CheckPatience = TimeSpan.FromMilliseconds(200),
        Overdue = TimeSpan.FromSeconds(3), NoRestartBefore = TimeSpan.FromMinutes(10);

    readonly ManualResetEvent _active = new(false);
    Thread? _thread;
    volatile bool _on, _leaky;
    long _deadline;

    /// <param name="deadline">When the lock ends by itself, or null.</param>
    /// <param name="leaky">Some input is known to stay invisible.</param>
    public void Set(bool on, TimeSpan? deadline, bool leaky)
    {
        Volatile.Write(ref _deadline, deadline is { } d ? (long)d.TotalMilliseconds : long.MaxValue);
        _leaky = leaky;
        if (on == _on) return;
        _on = on;
        if (on && _thread is null)
        {
            _thread = new Thread(Watch, 256 * 1024) { IsBackground = true, Priority = ThreadPriority.AboveNormal };
            _thread.Start();
        }
        if (on) _active.Set(); else _active.Reset();
    }

    void Watch()
    {
        int silent = 0, hookSilent = 0;
        while (true)
        {
            if (!_on) (silent, hookSilent) = (0, 0);
            _active.WaitOne();
            var answers = input.Answered;
            input.Ping();
            Thread.Sleep(Interval);
            if (!_on) continue;

            nuint result;
            silent = PInvoke.SendMessageTimeout(window, PInvoke.WM_NULL, 0, 0, SEND_MESSAGE_TIMEOUT_FLAGS.SMTO_BLOCK, AnswerMs, &result) != 0 ? 0 : silent + 1;
            if (silent >= MaxSilent) End("the program does not answer");
            if (!_on) continue;
            hookSilent = input.Answered != answers ? 0 : hookSilent + 1;
            if (hookSilent >= MaxSilent) End("the input hooks do not answer");
            if (Environment.TickCount64 > Volatile.Read(ref _deadline) + Overdue.TotalMilliseconds) End("the lock should be over");

            // Something was used, but not reported to us: a device that is not locked, or a hook that Windows removed.
            if (!_leaky && Clock.LastInput > input.LastCall + Unseen) input.Check(CheckPatience);
        }
    }

    static void End(string reason)
    {
        Log.Write($"rescue: {reason}, ending the process");
        using var self = Process.GetCurrentProcess();
        // Free again after the restart. Not again and again, though.
        if (DateTime.Now - self.StartTime > NoRestartBefore)
            try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["--restarted"]) { UseShellExecute = false })?.Dispose(); }
            catch (Exception e) { Log.Write($"rescue: restart failed: {e.Message}"); }
        PInvoke.TerminateProcess(PInvoke.GetCurrentProcess(), 9);
    }
}
