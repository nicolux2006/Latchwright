using System.Diagnostics;
using static LockProbe.Native;

namespace LockProbe;

/// <summary>Starts one test at a time and counts what reaches a normal window meanwhile.</summary>
sealed unsafe class ProbeWindow : Form, IMessageFilter
{
    sealed record Test(string Mode, string Title, string Text, bool KillEarly = false);

    static readonly Test[] Tests =
    [
        new("exit", "1  Notausstieg", "Sperrt Tastatur und Maus.\nDrücke Strg+Alt+Entf, danach Esc oder „Abbrechen“.\nPrüfe: Geht danach alles wieder?"),
        new("hotkey", "2  Kürzel", "Sperrt Tastatur und Maus.\nTippe, klicke links und rechts und drehe das Mausrad.\nDrücke dann Strg+Alt+Umschalt+L."),
        new("kill", "3  Hartes Beenden", "Sperrt Tastatur und Maus.\nBewege die Maus. Nach 5 Sekunden wird das Testprogramm hart beendet.\nPrüfe: Geht danach alles wieder?", KillEarly: true),
        new("touchpad", "4  Touchpad", "Sperrt nur Maus und Touchpad.\nProbiere: Zeiger, Tippen, Scrollen und Zoomen mit zwei Fingern, Wischen mit drei und vier Fingern.\nMerke dir, was trotzdem ging."),
        new("special", "5  Sondertasten", "Sperrt nur die Tastatur.\nProbiere: Windows, Win+G, Lautstärke, Helligkeit (Fn), Copilot-Taste. Ganz zuletzt Win+L (dann neu anmelden).\nMerke dir, was trotzdem ging."),
        new("elevated", "6  Adminfenster", "ZUERST ein Terminal „Als Administrator“ öffnen, UAC bestätigen, dann erst hier starten.\nKlicke danach in das Adminfenster: Erst dann beginnt die Sperre der Tastatur. Tippe dort.\nMerke dir, ob sie ankamen."),
        new("hang", "7  Hook-Ausfall", "Sperrt nur die Tastatur, das Testprogramm stellt sich dabei absichtlich tot.\nDieses Fenster vorne lassen, keine Maus. Tippe durchgehend beliebige Buchstaben, bis die Zeit um ist. Tasten können verzögert reagieren."),
    ];

    readonly string _log;
    readonly Label _status = new() { Dock = DockStyle.Top, Height = 90, Font = new Font("Segoe UI", 16, FontStyle.Bold), TextAlign = ContentAlignment.MiddleCenter };
    readonly Label _text = new() { Dock = DockStyle.Top, Height = 150, Font = new Font("Segoe UI", 12), Padding = new Padding(16) };
    readonly FlowLayoutPanel _buttons = new() { Dock = DockStyle.Fill, Padding = new Padding(12), FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 100 };
    readonly WinEventProc _none = (_, _, _, _, _, _, _) => { };
    Process? _child;
    Test? _test;
    Stopwatch _clock = new();
    bool _counting;
    int _rawKeys, _rawMouse, _rawPad, _keys, _chars, _moves, _clicks, _wheels, _gestures, _pointer, _appcommands;

    public ProbeWindow(string log)
    {
        _log = log;
        Text = "LockProbe – Versuche für Latchwright";
        ClientSize = new Size(900, 760);
        StartPosition = FormStartPosition.CenterScreen;
        foreach (var test in Tests)
        {
            var b = new Button { Text = test.Title, AutoSize = false, Size = new Size(840, 58), Font = new Font("Segoe UI", 12), TextAlign = ContentAlignment.MiddleLeft, TabStop = false };
            b.MouseEnter += (_, _) => { if (_test is null) _text.Text = test.Text; };
            b.Click += (_, _) => Begin(test);
            _buttons.Controls.Add(b);
        }
        Controls.Add(_buttons); Controls.Add(_text); Controls.Add(_status);
        Idle("Bereit. Fahre über einen Knopf, um die Anleitung zu lesen.");
        _timer.Tick += (_, _) => Tick();
        Application.AddMessageFilter(this);
    }

    void Idle(string s)
    {
        _status.Text = s; _status.BackColor = Color.FromArgb(220, 240, 220);
        _text.Text = "Jede Sperre endet spätestens nach 15 Sekunden von selbst.\nVorher hinaus: Strg+Alt+Umschalt+L oder Strg+Alt+Entf.\nEs werden nur Anzahlen gezählt, keine Tasten gespeichert.";
        _buttons.Enabled = true;
    }

    void Write(string s) => File.AppendAllText(_log, s + Environment.NewLine);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        const uint InputSink = 0x100;
        RAWDEVICE[] d = [new() { page = 1, usage = 6, flags = InputSink, hwnd = Handle }, new() { page = 1, usage = 2, flags = InputSink, hwnd = Handle }, new() { page = 0xD, usage = 5, flags = InputSink, hwnd = Handle }];
        Write($"=== window {DateTime.Now:HH:mm:ss}, raw input={RegisterRawInputDevices(d, 3, (uint)sizeof(RAWDEVICE))}, session events={WTSRegisterSessionNotification(Handle, 0)}");
    }

    void Begin(Test test)
    {
        if (_test is not null) return;
        _test = test;
        _buttons.Enabled = false;
        _text.Text = test.Text;
        _status.BackColor = Color.FromArgb(255, 235, 190);
        _child = null;
        _clock = Stopwatch.StartNew();
        _timer.Start();
    }

    void Tick()
    {
        const int Countdown = 5000;
        if (_test is null) return;
        if (_child is null)
        {
            var left = Countdown - _clock.ElapsedMilliseconds;
            if (left > 0) { _status.Text = $"Sperre in {left / 1000 + 1} s – Tasten und Maus loslassen"; return; }
            if (_test.Mode == "elevated" && IsElevated(GetForegroundWindow()) != true)
            {
                if (left < -60_000) { _timer.Stop(); _test = null; Idle("Kein Adminfenster vorne, Test 6 abgebrochen."); return; }
                _status.Text = "Klicke jetzt in das Adminfenster – dann beginnt die Sperre";
                return;
            }
            Launch(_test);
            _clock.Restart();
            return;
        }
        var time = _clock.ElapsedMilliseconds;
        if (!_child.HasExited)
        {
            if (time > (_test.KillEarly ? 5000 : Locker.LimitMs + 1000)) { _child.Kill(); Write($"  window ended the locking process after {time} ms"); }
            _status.Text = $"GESPERRT – noch höchstens {Math.Max(0, Locker.LimitMs - time) / 1000 + 1} s";
            _status.BackColor = Color.FromArgb(255, 205, 200);
            return;
        }
        _counting = false;
        _timer.Stop();
        _child.WaitForExit();
        Write($"  reached a normal window: raw keys={_rawKeys} raw mouse={_rawMouse} raw touchpad={_rawPad}; messages keys={_keys} chars={_chars} appcommands={_appcommands} moves={_moves} clicks={_clicks} wheel={_wheels} gestures={_gestures} pointer={_pointer}");
        int[] modifiers = [0x10, 0x11, 0x12, 0x5B, 0x5C];
        Write($"  modifiers still down after the lock: {modifiers.Count(v => GetAsyncKeyState(v) < 0)}; lock lasted {time} ms");
        var title = _test.Title;
        _test = null;
        Idle($"Frei. „{title}“ ist fertig.");
    }

    void Launch(Test test)
    {
        Write($"--- {test.Title} {DateTime.Now:HH:mm:ss}");
        (_rawKeys, _rawMouse, _rawPad, _keys, _chars, _moves, _clicks, _wheels, _gestures, _pointer, _appcommands) = (0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        _child = new Process { StartInfo = new ProcessStartInfo(Environment.ProcessPath!, ["--lock", test.Mode]) { RedirectStandardOutput = true, UseShellExecute = false } };
        _child.OutputDataReceived += (_, e) => { if (e.Data is { } line) lock (_log) Write(line); };
        _child.Start();
        _child.BeginOutputReadLine();
        _counting = true;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x2B1) Write($"  session event {m.WParam}");
        if (m.Msg == 0x7E && _counting) Write("  display change");
        if (m.Msg == 0x319 && _counting) _appcommands++;
        base.WndProc(ref m);
    }

    /// <summary>Sees posted messages for every control of the window.</summary>
    public bool PreFilterMessage(ref Message m)
    {
        if (_counting) Count(ref m);
        return false;
    }

    void Count(ref Message m)
    {
        switch (m.Msg)
        {
            case 0xFF:
                RAWHEADER h;
                var size = (uint)sizeof(RAWHEADER);
                if (GetRawInputData(m.LParam, 0x10000005, &h, &size, (uint)sizeof(RAWHEADER)) == uint.MaxValue) break;
                if (h.type == 0) _rawMouse++; else if (h.type == 1) _rawKeys++; else _rawPad++;
                break;
            case 0x100 or 0x104: _keys++; break;
            case 0x102: _chars++; break;
            case 0x200: _moves++; break;
            case 0x201 or 0x204 or 0x207: _clicks++; break;
            case 0x20A or 0x20E: _wheels++; break;
            case 0x119: _gestures++; break;
            case >= 0x241 and <= 0x24F: _pointer++; break;
        }
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (_child is { HasExited: false }) _child.Kill();
        base.OnFormClosing(e);
    }
}
