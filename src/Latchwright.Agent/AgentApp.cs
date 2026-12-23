using System.Diagnostics;
using Latchwright.Agent.Locking;
using Latchwright.Agent.Shell;
using Latchwright.Core;
using Latchwright.Core.Ipc;
using Latchwright.Core.Locking;
using Latchwright.Core.Settings;
using Latchwright.Core.Updates;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Latchwright.Agent;

/// <summary>Connects Windows with the state machine and shows tray icon, menu and messages.</summary>
sealed unsafe class AgentApp
{
    public static readonly string WindowName = "Latchwright" + InstanceName.Suffix;
    /// <summary>Sent by a second instance.</summary>
    public static readonly uint OpenSettingsMessage = PInvoke.RegisterWindowMessage("LatchwrightOpenSettings");
    /// <summary>No lock lasts longer until release, emergency exit and crash are proven on a real computer.</summary>
    static readonly TimeSpan? DevelopmentLimit = TimeSpan.FromSeconds(60);

    const uint TrayMessage = PInvoke.WM_APP + 2, HookMessage = PInvoke.WM_APP + 3, KeySelect = PInvoke.NIN_SELECT + 1, AnyProcess = uint.MaxValue;
    const nuint LockTimer = 1, KeysTimer = 2, CountdownTimer = 3, UpdateTimer = 4;
    const uint KeysMs = 10;
    static readonly TimeSpan ShortMessage = TimeSpan.FromSeconds(2), LongMessage = TimeSpan.FromSeconds(5), CountdownStep = TimeSpan.FromSeconds(1),
        UpdateInterval = TimeSpan.FromDays(1), InstallRetry = TimeSpan.FromMinutes(15);

    readonly StartOptions _start;
    readonly SettingsStore _store = new(Path.Combine(Log.Folder, "settings.json"));
    readonly AppSettings _settings;
    readonly MessageWindow _window;
    readonly TrayIcon _tray;
    readonly Banner _banner;
    readonly LockMachine _machine;
    readonly InputLock _input;
    readonly Rescue _rescue;
    readonly Surroundings _surroundings;
    readonly uint _taskbarCreated = PInvoke.RegisterWindowMessage("TaskbarCreated");
    /// <summary>Registered hotkeys; the number is the id.</summary>
    readonly List<Hotkey> _registered = [];
    Action _onBalloonClick = () => { };
    readonly SettingsPipe _pipe;
    Hotkey _unlock;
    Hotkey? _taken;
    /// <summary>Hotkeys of a running trial.</summary>
    (Hotkey Lock, Hotkey Unlock)? _candidate;
    TrialResult _trial;
    int _activate;
    bool _showSetup, _recording;
    TimeSpan _countdownEnd;
    bool _leaky;
    UpdatePhase _update;
    Version? _updateVersion;

    public AgentApp(StartOptions start)
    {
        _start = start;
        _settings = _store.Load();
        _unlock = _settings.EffectiveUnlock;
        Strings.SetLanguage(_settings.Language);
        MenuTheme.Apply(_settings.Theme);
        _window = new MessageWindow(WindowName, OnMessage);
        _tray = new TrayIcon(_window.Handle, TrayMessage);
        _banner = new Banner(_window.Handle) { Theme = _settings.Theme };
        _pipe = new SettingsPipe(r => _window.Post(() => OnRequest(r)), () => _window.Post(SendState), () => _window.Post(OnSettingsClosed));
        _machine = new LockMachine(_settings.ToSetup(), DevelopmentLimit);
        _input = new InputLock(_window.Handle, HookMessage, start.DryRun, start.TestUnhook);
        _rescue = new Rescue(_window.Handle, _input);
        _surroundings = new Surroundings(() => Interrupt(Release.SecureDesktop), LeakyChanged);
    }

    public void Run()
    {
        Log.Write($"started, version {Version}{(_start.DryRun ? ", dry run" : "")}{(_start.Restarted ? ", after a rescue" : "")}");
        ShowStatus();
        Guard("autostart", Autostart.RepairPath);
        PInvoke.WTSRegisterSessionNotification(_window.Handle, 0);
        var suspend = PInvoke.RegisterSuspendResumeNotification((HANDLE)(nint)_window.Handle.Value, REGISTER_NOTIFICATION_FLAGS.DEVICE_NOTIFY_WINDOW_HANDLE);
        RegisterHotkeys();
        if (_taken is { } taken) Notify(Strings.HotkeyTaken(taken), OpenSettings);
        if (!_start.Background) OpenSettings();
        // Posted, so it also proves that the message loop runs.
        _window.Post(Updater.MarkStarted);
        ReadStoredUpdate();
        ScheduleUpdate(Updater.FirstCheck);
        MessageWindow.RunLoop();

        _input.Remove();
        _surroundings.Watch(false);
        _tray.Dispose();
        PInvoke.UnregisterSuspendResumeNotification(suspend);
        PInvoke.WTSUnRegisterSessionNotification(_window.Handle);
        Log.Write("exit");
    }

    static string Version => Updater.Current.ToString(3);

    // --- state machine

    void Apply(IReadOnlyList<Effect> effects)
    {
        foreach (var effect in effects)
        {
            switch (effect)
            {
                case StartTimer t: PInvoke.SetTimer(_window.Handle, LockTimer, (uint)Math.Clamp(Math.Ceiling(t.Delay.TotalMilliseconds), 10, int.MaxValue), null); break;
                case StopTimer: PInvoke.KillTimer(_window.Handle, LockTimer); break;
                case WatchKeys: if (!AllKeysUp()) PInvoke.SetTimer(_window.Handle, KeysTimer, KeysMs, null); break;
                case StopWatchingKeys: PInvoke.KillTimer(_window.Handle, KeysTimer); break;
                case EngageLock e:
                    // An open menu would wait for a click that never comes.
                    PInvoke.EndMenu();
                    if (!_input.Engage(e.Options, e.Unlock))
                    {
                        // Never say "locked" when it is not.
                        Apply(_machine.HookFailed(Clock.Now));
                        return;
                    }
                    Log.Write("locked");
                    if (_start.TestHang is { } hang) TestHang(hang);
                    break;
                case ChangeLock c: _input.Change(c.Options, c.Unlock); break;
                case DrainLock: _input.Drain(); break;
                case RemoveHooks:
                    _input.Remove();
                    Log.Write("hooks removed");
                    break;
                case ReinstallHooks:
                    Log.Write("Windows removed a hook, installing it again");
                    _input.Reinstall();
                    break;
                case ShowCountdown c:
                    (_unlock, _countdownEnd) = (c.Unlock, Clock.Now + c.Duration);
                    ShowCountdownStep();
                    break;
                case ShowLocked l:
                    _unlock = l.Unlock;
                    ShowLockedMessage(l.Trial ? Strings.TrialLocked : Strings.Locked, l.Leaky, force: false);
                    if (_settings.Sound) Tones.Locked();
                    break;
                case ShowHint h: ShowLockedMessage(Strings.Locked, h.Leaky, force: true); break;
                case ShowReleased r:
                    Log.Write($"released: {r.Reason}");
                    PInvoke.KillTimer(_window.Handle, CountdownTimer);
                    var reason = Strings.Reason(r.Reason);
                    if (_settings.ShowMessages || r.Reason == Release.HooksFailed) _banner.Show(new(Banner.UnlockedIcon, Strings.Unlocked, reason), reason is null ? ShortMessage : LongMessage);
                    else _banner.Hide();
                    if (_settings.Sound) Tones.Free();
                    break;
                case ShowRefusal r:
                    Log.Write($"not locked: {r.Reason}");
                    _banner.Show(new(Banner.WarningIcon, Strings.CannotLock, Strings.Refused(r.Reason)), LongMessage);
                    break;
                case HideMessage:
                    PInvoke.KillTimer(_window.Handle, CountdownTimer);
                    _banner.Hide();
                    break;
                case HotkeysProven p:
                    _settings.Hotkey = p.Lock;
                    _settings.UnlockHotkey = p.Unlock == p.Lock ? null : p.Unlock;
                    _settings.ProvenHotkey = p.Unlock;
                    SaveSettings();
                    Log.Write("the release hotkey works");
                    EndTrial(TrialResult.Succeeded);
                    break;
                case TrialFailed:
                    Log.Write("trial without the release hotkey");
                    EndTrial(TrialResult.Failed);
                    break;
            }
        }
        _surroundings.Watch(_machine.State is LockState.Countdown or LockState.Arming or LockState.Locked);
        _rescue.Set(_machine.State is LockState.Locked or LockState.Draining && _input.Running, _machine.Deadline, _machine.IsLeaky);
        ShowStatus();
    }

    /// <summary>A lock that does not hold everything is always said, whatever the settings are.</summary>
    void ShowLockedMessage(string title, bool leaky, bool force)
    {
        if (!leaky && !force && !_settings.ShowMessages) { _banner.Hide(); return; }
        _banner.Show(new(leaky ? Banner.WarningIcon : Banner.LockedIcon, leaky ? Strings.PartlyLocked : title, Strings.UnlockWith, Strings.Keys(_unlock), leaky ? Strings.LeakyDetail : null), leaky ? LongMessage : ShortMessage);
    }

    void ShowCountdownStep()
    {
        var left = (int)Math.Ceiling((_countdownEnd - Clock.Now).TotalSeconds);
        if (_machine.State != LockState.Countdown || left <= 0) { PInvoke.KillTimer(_window.Handle, CountdownTimer); return; }
        _banner.Show(new(Banner.ClockIcon, Strings.LocksIn(left), Strings.UnlockWith, Strings.Keys(_unlock)), LongMessage);
        PInvoke.SetTimer(_window.Handle, CountdownTimer, (uint)CountdownStep.TotalMilliseconds, null);
    }

    /// <summary>Continues at once if nothing is down.</summary>
    bool AllKeysUp()
    {
        if (KeyState.Down().Count > 0) return false;
        _window.Post(() => Apply(_machine.KeysReleased(Clock.Now)));
        return true;
    }

    void LeakyChanged(bool leaky)
    {
        if (leaky == _leaky) return;
        _leaky = leaky;
        // What was pressed or let go there stayed invisible.
        if (!leaky) _input.Forget();
        Apply(_machine.SetLeaky(leaky, Clock.Now));
    }

    void Interrupt(Release reason)
    {
        if (!_machine.IsIdle) Apply(_machine.Interrupt(reason, Clock.Now));
    }

    void OnHook(HookNews news)
    {
        // A late message of a lock that is over.
        if (!_input.Running) return;
        Apply(news switch
        {
            HookNews.Unlock => _machine.ReleasedByHook(Clock.Now),
            HookNews.Hint => _machine.InputDiscarded(Clock.Now),
            HookNews.Drained => _machine.Drained(Clock.Now),
            HookNews.Lost => _machine.HookLost(Clock.Now),
            _ => _machine.HookFailed(Clock.Now),
        });
    }

    void TestHang(string thread)
    {
        static void Hang() { Log.Write("test: hanging now"); while (true) Thread.Sleep(1000); }
        if (thread == "hook") _input.Hang(Hang); else _window.Post(Hang);
    }

    /// <summary>None while a new hotkey is being recorded, otherwise it would lock instead, and none while an update ends this program.</summary>
    void RegisterHotkeys()
    {
        for (var id = 0; id < _registered.Count; id++) PInvoke.UnregisterHotKey(_window.Handle, id);
        _registered.Clear();
        _taken = null;
        if (_recording || _update == UpdatePhase.Installing) return;
        var (lockKey, unlockKey) = _candidate ?? (_settings.Hotkey, _settings.EffectiveUnlock);
        foreach (var hotkey in new[] { lockKey, unlockKey }.Distinct())
            if (PInvoke.RegisterHotKey(_window.Handle, _registered.Count, (HOT_KEY_MODIFIERS)hotkey.Modifiers | HOT_KEY_MODIFIERS.MOD_NOREPEAT, hotkey.Key)) _registered.Add(hotkey);
            else _taken ??= hotkey;
        if (_taken is not null) Log.Write("a hotkey is used by another program");
    }

    // --- messages

    nint? OnMessage(uint message, nuint wParam, nint lParam)
    {
        if (message == _taskbarCreated) { _tray.Recreate(); return 0; }
        if (message == OpenSettingsMessage) { OpenSettings(); return 0; }
        switch (message)
        {
            // Notify icon version 4: the event is in the low word.
            case TrayMessage:
                switch ((uint)(lParam & 0xFFFF))
                {
                    case PInvoke.WM_CONTEXTMENU: ShowMenu(); break;
                    case PInvoke.WM_LBUTTONDBLCLK or KeySelect: OpenSettings(); break;
                    case PInvoke.NIN_BALLOONUSERCLICK: _onBalloonClick(); break;
                }
                return 0;
            case HookMessage: OnHook((HookNews)wParam); return 0;
            case PInvoke.WM_TIMER: OnTimer(wParam); return 0;
            case PInvoke.WM_HOTKEY when (int)wParam < _registered.Count: Apply(_machine.HotkeyPressed(_registered[(int)wParam], Clock.Now)); return 0;
            case PInvoke.WM_SETTINGCHANGE:
                MenuTheme.Apply(_settings.Theme);
                ShowStatus();
                return null;
            case PInvoke.WM_WTSSESSION_CHANGE:
                if ((uint)wParam == PInvoke.WTS_SESSION_LOCK) Interrupt(Release.SessionLocked);
                else if ((uint)wParam is PInvoke.WTS_CONSOLE_CONNECT or PInvoke.WTS_CONSOLE_DISCONNECT or PInvoke.WTS_REMOTE_CONNECT or PInvoke.WTS_REMOTE_DISCONNECT or PInvoke.WTS_SESSION_LOGOFF) Interrupt(Release.SessionChanged);
                return 0;
            case PInvoke.WM_POWERBROADCAST:
                if ((uint)wParam == PInvoke.PBT_APMSUSPEND) Interrupt(Release.Standby);
                return 1;
            case PInvoke.WM_QUERYENDSESSION:
                // A program may ask the user whether to save something.
                Interrupt(Release.SessionEnding);
                return 1;
            // Asks the agent to exit, for example from an installer.
            case PInvoke.WM_CLOSE: Exit(); return 0;
            case PInvoke.WM_ENDSESSION when wParam != 0: Log.Write("session ends"); return 0;
        }
        return null;
    }

    void OnTimer(nuint timer)
    {
        switch (timer)
        {
            case LockTimer:
                PInvoke.KillTimer(_window.Handle, LockTimer);
                Apply(_machine.TimerElapsed(Clock.Now));
                break;
            case KeysTimer: if (AllKeysUp()) PInvoke.KillTimer(_window.Handle, KeysTimer); break;
            case CountdownTimer: ShowCountdownStep(); break;
            case UpdateTimer:
                PInvoke.KillTimer(_window.Handle, UpdateTimer);
                OnUpdateTimer();
                break;
            case Banner.HideTimer: _banner.Hide(); break;
            case Banner.FadeTimer: _banner.OnFade(); break;
        }
    }

    // --- actions

    void ShowMenu()
    {
        var entries = new List<MenuEntry>();
        if (_settings.SetupDone)
        {
            // Only the hotkey releases, even if the mouse is free.
            entries.Add(_machine.IsLocked ? new(Strings.LockedMenu(_unlock)) : new(Strings.LockNow, _update == UpdatePhase.Installing ? null : () => Apply(_machine.LockNow(Clock.Now))));
            entries.Add(new(null));
        }
        entries.Add(new(_settings.SetupDone ? Strings.Settings : Strings.ContinueSetup, OpenSettings, Default: true));
        // Ending the program would release as well.
        entries.Add(new(Strings.Exit, _machine.IsLocked ? null : Exit));
        PopupMenu.Show(_window.Handle, entries);
    }

    static void Exit() => PInvoke.PostQuitMessage(0);

    void SaveSettings() => Guard("saving the settings", () => _store.Save(_settings));

    void ShowStatus()
    {
        _tray.Update(_machine.IsLocked, "Latchwright\n" + (
            _machine.IsLeaky ? Strings.TipLeaky
            : _machine.IsLocked ? Strings.LockedMenu(_unlock)
            : _settings.SetupDone ? Strings.TipFree(_settings.Hotkey) : Strings.TipSetup));
        SendState();
    }

    void Notify(string text, Action onClick)
    {
        _onBalloonClick = onClick;
        _tray.Notify("Latchwright", text);
    }

    static void Guard(string what, Action action)
    {
        try { action(); }
        catch (Exception e) { Log.Write($"{what} failed: {e.Message}"); }
    }

    void OpenSettings()
    {
        // The click on the tray icon gives us the right to bring a window to the front; pass it on.
        PInvoke.AllowSetForegroundWindow(AnyProcess);
        if (_pipe.Connected)
        {
            _activate++;
            SendState();
            return;
        }
        _pipe.Listen();
        var path = Path.Combine(AppContext.BaseDirectory, "Settings", "Latchwright.Settings.exe");
        if (!File.Exists(path)) { Notify(Strings.SettingsMissing, () => { }); return; }
        Guard("opening the settings window", () => Process.Start(new ProcessStartInfo(path) { UseShellExecute = false })?.Dispose());
    }

    // --- updates

    void ScheduleUpdate(TimeSpan delay)
    {
        if (_settings is { SetupDone: true, AutoUpdate: true }) PInvoke.SetTimer(_window.Handle, UpdateTimer, (uint)delay.TotalMilliseconds, null);
        else PInvoke.KillTimer(_window.Handle, UpdateTimer);
    }

    void ReadStoredUpdate()
    {
        _updateVersion = Updater.Pending();
        if (_updateVersion is { } version) _update = Updater.HasFailed(version) ? UpdatePhase.RolledBack : UpdatePhase.Ready;
    }

    void OnUpdateTimer()
    {
        if (!_settings.AutoUpdate) return;
        if (_update == UpdatePhase.Ready) InstallAtGoodMoment();
        else CheckForUpdate();
        ShowStatus();
    }

    void CheckForUpdate()
    {
        if (_update is UpdatePhase.Checking or UpdatePhase.Installing) return;
        _update = UpdatePhase.Checking;
        ScheduleUpdate(UpdateInterval);
        Process? process = null;
        Guard("update check", () => process = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, ["--update-check"]) { UseShellExecute = false }));
        if (process is null) { _update = UpdatePhase.Failed; return; }
        WhenExited(process, code => CheckFinished((Updater.Result)code));
    }

    /// <summary>Runs the action with the exit code on this thread.</summary>
    void WhenExited(Process process, Action<int> action) => new Thread(() =>
    {
        process.WaitForExit();
        var code = process.ExitCode;
        process.Dispose();
        _window.Post(() => action(code));
    }) { IsBackground = true }.Start();

    void CheckFinished(Updater.Result result)
    {
        _updateVersion = null;
        _update = result == Updater.Result.UpToDate ? UpdatePhase.UpToDate : UpdatePhase.Failed;
        if (result == Updater.Result.Ready) ReadStoredUpdate();
        Log.Write($"update check: {_update} {_updateVersion?.ToString(3)}");
        if (_update == UpdatePhase.Ready && _settings.AutoUpdate) InstallAtGoodMoment();
        ShowStatus();
    }

    /// <summary>Without asking: not during a lock, while the settings are open or with a low battery.</summary>
    void InstallAtGoodMoment()
    {
        ScheduleUpdate(InstallRetry);
        if (InstallGate.IsOpen(_pipe.Connected, _machine.IsIdle, Clock.OnBattery, Clock.BatteryPercent)) Install(showSettings: false);
        else Log.Write("update waits for a better moment");
    }

    void Install(bool showSettings)
    {
        if (_update is not (UpdatePhase.Ready or UpdatePhase.RolledBack or UpdatePhase.LowBattery) || _updateVersion is null || !_machine.IsIdle) return;
        if (!InstallGate.HasPower(Clock.OnBattery, Clock.BatteryPercent)) { _update = UpdatePhase.LowBattery; return; }
        // From here on nothing may lock: ending this program would release it.
        _update = UpdatePhase.Installing;
        RegisterHotkeys();
        ShowStatus();
        var process = Updater.Begin(_updateVersion, showSettings);
        if (process is null) { _update = UpdatePhase.Failed; RegisterHotkeys(); return; }
        // Normally this program ends long before. Otherwise nothing was changed and it may try again.
        WhenExited(process, _ =>
        {
            Log.Write("the update did not begin");
            _update = UpdatePhase.Failed;
            ReadStoredUpdate();
            RegisterHotkeys();
            ScheduleUpdate(InstallRetry);
            ShowStatus();
        });
    }

    // --- settings window

    void SendState()
    {
        if (!_pipe.Connected) return;
        _pipe.Send(new PipeState
        {
            Settings = _settings,
            Version = Version,
            Autostart = Autostart.IsEnabled,
            State = _machine.State,
            Leaky = _machine.IsLeaky,
            Trial = _trial,
            Taken = _taken,
            ShowSetup = _showSetup || !_settings.SetupDone,
            Update = _update,
            UpdateVersion = _updateVersion?.ToString(3),
            Activate = _activate,
        });
    }

    void OnSettingsClosed()
    {
        (_showSetup, _trial) = (false, TrialResult.None);
        SetRecording(false);
    }

    void OnRequest(PipeRequest r)
    {
        Log.Write($"settings window: {r.Command}");
        Guard(r.Command.ToString(), () => Execute(r));
        ShowStatus();
    }

    void Execute(PipeRequest r)
    {
        switch (r.Command)
        {
            case PipeCommand.SetLock when r.Lock is { Options: { } options } l:
                (_settings.Lock, _settings.AutoRelease, _settings.ShowMessages, _settings.Hint, _settings.Sound) = (options, l.AutoRelease, l.ShowMessages, l.Hint, l.Sound);
                _settings.Normalize();
                SaveSettings();
                Apply(_machine.Change(_settings.ToSetup(), Clock.Now));
                break;
            case PipeCommand.SetGeneral when r.General is { } g:
                var auto = _settings.AutoUpdate;
                (_settings.Language, _settings.Theme, _settings.AutoUpdate) = (g.Language, g.Theme, g.AutoUpdate);
                _settings.Normalize();
                Strings.SetLanguage(_settings.Language);
                MenuTheme.Apply(_settings.Theme);
                _banner.Theme = _settings.Theme;
                SaveSettings();
                if (g.AutoUpdate != auto) ScheduleUpdate(Updater.FirstCheck);
                break;
            case PipeCommand.SetAutostart when r.Flag is { } on: Autostart.Set(on); break;
            case PipeCommand.Recording when r.Flag is { } on: SetRecording(on); break;
            case PipeCommand.TryHotkeys when r.Hotkey is { } hotkey: TryHotkeys(hotkey, r.UnlockHotkey ?? hotkey); break;
            case PipeCommand.LockNow when _update != UpdatePhase.Installing: Apply(_machine.LockNow(Clock.Now)); break;
            case PipeCommand.ShowSetup: _showSetup = true; break;
            case PipeCommand.FinishSetup:
                _showSetup = false;
                if (_settings.SetupDone) break;
                _settings.SetupDone = true;
                SaveSettings();
                Log.Write("setup finished");
                ScheduleUpdate(Updater.FirstCheck);
                Apply(_machine.Change(_settings.ToSetup(), Clock.Now));
                break;
            case PipeCommand.CheckUpdate: CheckForUpdate(); break;
            case PipeCommand.InstallUpdate: Install(showSettings: true); break;
            case PipeCommand.OpenLog: Process.Start(new ProcessStartInfo("notepad.exe", [Log.FilePath]) { UseShellExecute = false })?.Dispose(); break;
        }
    }

    void SetRecording(bool on)
    {
        if (on) _trial = TrialResult.None;
        if (on == _recording) return;
        _recording = on;
        RegisterHotkeys();
    }

    /// <summary>New hotkeys are saved only after they released a short lock.</summary>
    void TryHotkeys(Hotkey lockKey, Hotkey unlockKey)
    {
        if (!_machine.IsIdle || _update == UpdatePhase.Installing) return;
        SetRecording(false);
        if (!new[] { lockKey, unlockKey }.All(HotkeyCheck.IsUsable)) { _trial = TrialResult.Refused; return; }
        _candidate = (lockKey, unlockKey);
        RegisterHotkeys();
        if (_taken is not null) { EndTrial(TrialResult.Taken); return; }
        _trial = TrialResult.Running;
        Apply(_machine.Try(lockKey, unlockKey, Clock.Now));
    }

    void EndTrial(TrialResult result)
    {
        // The first lock after a skipped setup is a trial as well, with the saved hotkeys.
        _trial = result;
        if (_candidate is null) return;
        _candidate = null;
        RegisterHotkeys();
    }
}
