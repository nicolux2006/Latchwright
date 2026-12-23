#Requires -Version 7
<#
Test of the settings window and the first setup through Windows UI Automation, with its own data
folder. Takes a picture of every page. The agent runs dry, so nothing is ever locked. Waits until
nobody has used the computer for a while, because the window comes to the front.
#>
param([string]$Exe = "$PSScriptRoot/../artifacts/x64/Latchwright.exe", [string]$Pictures = "$PSScriptRoot/../artifacts/pictures", [string]$Language = 'de', [ValidateSet('light', 'dark')][string]$Theme = 'light',
    [switch]$PicturesOnly, [int]$IdleSeconds = 5, [int]$MaxWaitSeconds = 60)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName UIAutomationClient, UIAutomationTypes, System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Ui {
  [StructLayout(LayoutKind.Sequential)] struct LII { public uint cb, time; }
  // Environment.TickCount leaves out standby since .NET 11, GetLastInputInfo does not.
  [DllImport("kernel32.dll")] static extern uint GetTickCount();
  [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LII i);
  public static double Idle() { var i = new LII { cb = 8 }; GetLastInputInfo(ref i); return unchecked(GetTickCount() - i.time) / 1000.0; }
  [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
  [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
  [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
  public static void Keys(params byte[] keys) { foreach (var k in keys) keybd_event(k, 0, 0, IntPtr.Zero); System.Threading.Thread.Sleep(60); Array.Reverse(keys); foreach (var k in keys) keybd_event(k, 0, 2, IntPtr.Zero); }
  [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
  public static int[] Size(IntPtr h) { GetWindowRect(h, out var r); return new[] { r.R - r.L, r.B - r.T }; }
}
'@
[void][Ui]::SetProcessDpiAwarenessContext(-4)
$waited = [Diagnostics.Stopwatch]::StartNew()
while ([Ui]::Idle() -lt $IdleSeconds) {
    if ($waited.Elapsed.TotalSeconds -gt $MaxWaitSeconds) { 'SKIPPED: the computer is in use'; exit 2 }
    Start-Sleep 1
}
New-Item -ItemType Directory -Force $Pictures | Out-Null
$data = Join-Path ([IO.Path]::GetTempPath()) "latchwright-ui-$PID"
New-Item -ItemType Directory $data | Out-Null
$env:LATCHWRIGHT_DATA = $data
$settings = @{ language = $Language; theme = $Theme }
# Without the hint that the hotkey has not been tried.
if ($PicturesOnly) { $settings.provenHotkey = @{ modifiers = 7; key = 0x4C } }
$settings | ConvertTo-Json | Set-Content "$data\settings.json"
$script:failed = 0
function Assert($ok, $what) { if ($ok) { "  ok    $what" } else { "  FAIL  $what"; $script:failed++ } }
function Until([scriptblock]$check, $seconds = 4) {
    $end = [DateTime]::UtcNow.AddSeconds($seconds)
    while ([DateTime]::UtcNow -lt $end) { if (& $check) { return $true }; Start-Sleep -Milliseconds 50 }
    $false
}
function Read-Settings { try { Get-Content "$data\settings.json" -Raw | ConvertFrom-Json } catch { $null } }
$A = [Windows.Automation.AutomationElement]; $T = [Windows.Automation.TreeScope]
function Find($id) { $script:root.FindFirst($T::Descendants, [Windows.Automation.PropertyCondition]::new($A::AutomationIdProperty, $id)) }
function Get-Of($type) { $script:root.FindAll($T::Descendants, [Windows.Automation.PropertyCondition]::new($A::ControlTypeProperty, [Windows.Automation.ControlType]::$type)) }
function Press($e) { $e.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern).Invoke() }
function Switch-It($e) { $e.GetCurrentPattern([Windows.Automation.TogglePattern]::Pattern).Toggle() }
function Save-Picture($name, $window = $script:window) {
    # Long enough for the arrows of the expanders to stop turning.
    Start-Sleep -Milliseconds 700
    $size = [Ui]::Size($window)
    $bitmap = [Drawing.Bitmap]::new($size[0], $size[1])
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $dc = $graphics.GetHdc()
    [void][Ui]::PrintWindow($window, $dc, 2)
    $graphics.ReleaseHdc($dc); $graphics.Dispose()
    # Without the invisible frame around the window.
    $frame = [int](8 * [Ui]::GetDpiForWindow($window) / 96)
    $visible = $bitmap.Clone([Drawing.Rectangle]::new($frame, 0, $size[0] - 2 * $frame, $size[1] - $frame), $bitmap.PixelFormat)
    $visible.Save((Join-Path (Resolve-Path $Pictures) "$name-$Language-$Theme.png")); $visible.Dispose(); $bitmap.Dispose()
}
function Get-Settings { Get-Process Latchwright.Settings -ErrorAction Ignore | Where-Object Path -eq (Join-Path (Split-Path $Exe) 'Settings\Latchwright.Settings.exe') }
# Everything that can be operated needs a name for screen readers.
function Get-Nameless {
    foreach ($type in 'Button', 'ComboBox', 'Slider', 'Edit', 'Hyperlink') { foreach ($e in Get-Of $type) { if (-not $e.Current.Name -and $e.Current.IsKeyboardFocusable -and -not $e.Current.IsOffscreen) { "$type '$($e.Current.AutomationId)'" } } }
}
function Open-Window {
    # Windows lets only the program that got the last input open a window in front.
    [Ui]::Keys(0x87)
    $clock = [Diagnostics.Stopwatch]::StartNew()
    Start-Process $Exe '--dry-run'
    $ok = Until { $p = Get-Settings; if ($p) { $p.Refresh(); $script:window = $p.MainWindowHandle }; $p -and $script:window -ne 0 } 10
    if (-not $ok) { throw 'no window' }
    $script:root = $A::FromHandle($script:window)
    [void](Until { (Find 'LockButton') -or (Find 'NextButton') } 5)
    $clock.ElapsedMilliseconds
}

$Exe = (Resolve-Path $Exe).Path
try {
    function Get-Texts { @(Get-Of 'Text' | ForEach-Object { $_.Current.Name }) }
    # Ctrl+Alt+Shift+F24: no program reacts to it.
    $lockKeys = 0x11, 0x12, 0x10, 0x87
    function Get-Field($label) { @(Get-Of 'Button' | Where-Object { $_.Current.Name -like "${label}:*" })[0] }
    function Set-Hotkey($label, [byte[]]$keys) {
        $button = Get-Field $label
        $button.SetFocus(); Press $button; Start-Sleep -Milliseconds 250
        if ([Ui]::GetForegroundWindow() -ne $script:window) { throw 'the window is not in front' }
        [Ui]::Keys($keys); Start-Sleep -Milliseconds 250
    }
    $de = $Language -eq 'de'
    $lockLabel = $de ? 'Kürzel zum Sperren' : 'Hotkey to lock'
    $unlockLabel = $de ? 'Kürzel zum Freigeben' : 'Hotkey to unlock'
    $log = "$data\latchwright.log"

    'Setup'
    "  usable after $(Open-Window) ms (first start, agent included)"
    # Windows does not always let a script bring a window to the front; then another window has the focus.
    if ([Ui]::GetForegroundWindow() -eq $script:window) { Assert ($A::FocusedElement.Current.AutomationId -eq 'NextButton') 'Enter continues instead of skipping' }
    else { '  SKIP  focus: the window did not come to the front' }
    foreach ($step in 1..5) {
        if ($step -eq 2 -and -not $PicturesOnly) {
            Set-Hotkey $lockLabel 0x11, 0x43
            Assert ((Get-Field $lockLabel).Current.Name -match 'C$') 'Ctrl+C is recorded'
            Assert (@(Get-Texts | Where-Object { $_ -match 'vielen Programmen|many programs' }).Count) 'and causes a warning'
            Save-Picture 'setup2-warning'
            Set-Hotkey $lockLabel $lockKeys
        }
        if ($step -eq 4 -and -not $PicturesOnly) {
            Press (Find 'TryButton')
            Assert (Until { Select-String ' locked$' $log -Quiet } 6) 'trial starts after the countdown, before the setup is finished'
            Start-Sleep -Milliseconds 400
            Save-Picture 'setup4-running'
            [Ui]::Keys($lockKeys)
            Assert (Until { (Read-Settings).provenHotkey.key -eq 0x87 }) 'the new hotkey is saved after it released the trial'
        }
        Save-Picture "setup$step"
        $nameless = @(Get-Nameless); Assert (-not $nameless.Count) "step ${step}: everything has a name $nameless"
        if ($step -lt 5) { Press (Find 'NextButton'); Start-Sleep -Milliseconds 200 }
    }
    Assert (-not (Read-Settings).setupDone) 'not finished before the end'
    Press (Find 'NextButton')
    Assert (Until { (Read-Settings).setupDone }) 'setup finishes'
    Assert ((Read-Settings).autoUpdate -and (Until { (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run').'Latchwright.Test' })) 'updates and autostart are on by default'
    [void](Until { Find 'LockButton' })

    'Pages'
    foreach ($page in 0..5) {
        $items = @(Get-Of 'ListItem' | Where-Object { $_.Current.ClassName -match 'NavigationViewItem' })
        $items[$page].GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
        Save-Picture "page$($page + 1)"
        $nameless = @(Get-Nameless); Assert (-not $nameless.Count) "page $($page + 1) ($($items[$page].Current.Name)): everything has a name $nameless"
        if ($page -eq 1) {
            $script:root.FindAll($T::Descendants, [Windows.Automation.PropertyCondition]::new($A::IsScrollPatternAvailableProperty, $true)) |
                ForEach-Object { $_.GetCurrentPattern([Windows.Automation.ScrollPattern]::Pattern) } | Where-Object { $_.Current.VerticallyScrollable } |
                ForEach-Object { $_.SetScrollPercent(-1, 100); Save-Picture 'page2-end'; $_.SetScrollPercent(-1, 0) }
        }
        if ($PicturesOnly) { continue }
        if ($page -eq 1) {
            Switch-It (Find 'Mouse'); Assert (Until { -not (Read-Settings).lock.mouse }) 'switch is saved'
            Assert (Until { -not (Find 'Movement').Current.IsEnabled }) 'its sub-switches are disabled as well'
            Switch-It (Find 'Keyboard'); Assert (Until { -not (Read-Settings).lock.keyboard }) 'second switch is saved'
            Assert (Until { @(Get-Texts | Where-Object { $_ -match 'nichts ausgewählt|nothing is selected' }).Count }) 'the page says why locking is impossible'
            Save-Picture 'page2-nothing'
            [Ui]::Keys($lockKeys)
            Assert (Until { Select-String 'not locked: NothingToLock' $log -Quiet }) 'and the hotkey does not lock'
            Switch-It (Find 'Keyboard'); Switch-It (Find 'Mouse')
            Assert (Until { $l = (Read-Settings).lock; $l.keyboard -and $l.mouse }) 'both are on again'
        }
        if ($page -eq 2) {
            Set-Hotkey $lockLabel 0x11, 0x12, 0x10, 0x86
            Save-Picture 'page3-changed'
            Press (Find 'TryButton')
            Assert (Until { @(Select-String ' locked$' $log).Count -ge 2 } 6) 'trial of another hotkey starts'
            Assert (Until { Select-String 'released: TrialExpired' $log -Quiet } 12) 'without the hotkey it ends by itself'
            Assert ((Read-Settings).hotkey.key -eq 0x87) 'the old hotkey stays'
            Save-Picture 'page3-failed'
            $before = @(Select-String ' locked$' $log).Count
            Set-Hotkey $lockLabel $lockKeys
            Assert (@(Select-String ' locked$' $log).Count -eq $before) 'recording the current hotkey does not lock'
            [Ui]::Keys($lockKeys)
            Assert (Until { @(Select-String ' locked$' $log).Count -gt $before }) 'afterwards it locks again'
            Start-Sleep -Milliseconds 300; [Ui]::Keys($lockKeys)
            Assert (Until { "$(Get-Content $log -Tail 3)" -match 'released: Hotkey|hooks removed' }) 'and releases'
            $size = [Ui]::Size($script:window)
            $transform = $script:root.GetCurrentPattern([Windows.Automation.TransformPattern]::Pattern)
            $transform.Resize(540, 700); Save-Picture 'page3-narrow'; $transform.Resize($size[0], $size[1]); Start-Sleep -Milliseconds 300
        }
        if ($page -eq 3) {
            foreach ($choice in 2, 1) {
                $box = Find 'ThemeBox'
                $box.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern).Expand(); Start-Sleep -Milliseconds 300
                $boxItems = $box.FindAll($T::Descendants, [Windows.Automation.PropertyCondition]::new($A::ControlTypeProperty, [Windows.Automation.ControlType]::ListItem))
                $boxItems[$choice].GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
                Assert (Until { (Read-Settings).theme -eq ('', 'light', 'dark')[$choice] }) "appearance $(('', 'light', 'dark')[$choice]) is saved"
            }
        }
    }
    if ($PicturesOnly) { return }

    'Window and agent'
    $script:root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close()
    Assert (Until { -not (Get-Settings) } 5) 'the settings program ends with its window'
    $agents = @(Get-Process Latchwright -ErrorAction Ignore | Where-Object Path -eq $Exe).Count
    # One measurement varies too much with whatever else the computer does.
    $times = foreach ($i in 1..5) {
        if ($i -gt 1) { $script:root.GetCurrentPattern([Windows.Automation.WindowPattern]::Pattern).Close(); [void](Until { -not (Get-Settings) } 5) }
        Open-Window
    }
    Assert (($times | Sort-Object)[2] -lt 1000) "usable in less than a second, median of: $times ms (agent running)"
    Assert (@(Get-Process Latchwright | Where-Object Path -eq $Exe).Count -eq $agents) 'no second agent'
    Assert (Until { Find 'LockButton' }) 'the finished setup does not come back'
}
catch { "  FAIL  $($_.Exception.Message) (line $($_.InvocationInfo.ScriptLineNumber))"; $script:failed++ }
finally {
    # Also removes the autostart entry of the test copy.
    $code = (Start-Process $Exe '--uninstall' -PassThru -Wait).ExitCode
    Assert ($code -eq 0 -and (Until { -not (Get-Settings) } 5)) 'agent and window end'
    Assert (-not (Get-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run').'Latchwright.Test') 'no autostart entry left'
    if (Test-Path "$data\settings-window.log") { Get-Content "$data\settings-window.log" -TotalCount 12; $script:failed++ }
    if ($script:failed) { Get-Content "$data\latchwright.log" -Tail 25 }
    Remove-Item $data -Recurse -Force
}
if ($script:failed) { "$($script:failed) failed"; exit 1 }
'all passed'
