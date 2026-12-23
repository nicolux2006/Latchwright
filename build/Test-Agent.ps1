#Requires -Version 7
<#
Integration test of the published agent. It runs dry: hooks, state machine, messages and rescue work
as usual, but no input is ever held back, so nothing gets locked. The simulated hotkey is
Ctrl+Alt+Shift+F24, which no program reacts to. This does not prove that real keys are locked.
#>
param([string]$Exe = "$PSScriptRoot/../artifacts/agent/Latchwright.exe", [int]$IdleSeconds = 5, [int]$MaxWaitSeconds = 60, [string]$Pictures)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Drawing
Add-Type @'
using System; using System.Runtime.InteropServices;
public static class Native {
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern short GetAsyncKeyState(int key);
  [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string n);
  [DllImport("user32.dll")] public static extern bool IsWindowVisible(IntPtr h);
  [DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr c);
  public struct RECT { public int L, T, R, B; }
  [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out RECT r);
  [StructLayout(LayoutKind.Sequential)] struct LII { public uint cb, time; }
  // Environment.TickCount leaves out standby since .NET 11, GetLastInputInfo does not.
  [DllImport("kernel32.dll")] static extern uint GetTickCount();
  [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LII i);
  public static double Idle() { var i = new LII { cb = 8 }; GetLastInputInfo(ref i); return unchecked(GetTickCount() - i.time) / 1000.0; }
}
'@
[void][Native]::SetProcessDpiAwarenessContext([IntPtr]-4)
$waited = [Diagnostics.Stopwatch]::StartNew()
while ([Native]::Idle() -lt $IdleSeconds) {
    if ($waited.Elapsed.TotalSeconds -gt $MaxWaitSeconds) { 'SKIPPED: the computer is in use'; exit 2 }
    Start-Sleep -Milliseconds 300
}

$data = Join-Path ([IO.Path]::GetTempPath()) "latchwright-test-$PID"
New-Item -ItemType Directory $data | Out-Null
$env:LATCHWRIGHT_DATA = $data
$log = Join-Path $data 'latchwright.log'
$script:failed = 0; $script:mark = 0; $script:agent = $null
function Assert($ok, $what) { if ($ok) { "  ok    $what" } else { "  FAIL  $what"; $script:failed++ } }
function Get-Log { if (Test-Path $log) { @(Get-Content $log) } else { @() } }
function Get-New { Get-Log | Select-Object -Skip $script:mark }
function Set-Mark { $script:mark = (Get-Log).Count }
function Wait-Log($pattern, $seconds) {
    $end = [DateTime]::UtcNow.AddSeconds($seconds)
    while ([DateTime]::UtcNow -lt $end) { if (@(Get-New | Select-String $pattern).Count) { return $true }; Start-Sleep -Milliseconds 20 }
    $false
}
function Write-Settings($proven, $language, $theme) {
    $hotkey = @{ modifiers = 7; key = 0x87 }
    @{ setupDone = $true; hotkey = $hotkey; provenHotkey = $(if ($proven) { $hotkey }); language = $language; theme = $theme
        lock = @{ keyboard = $true; mouse = $true; allowOtherPrograms = $false } } | ConvertTo-Json -Depth 5 | Set-Content (Join-Path $data 'settings.json')
}
# Left Ctrl, left Alt, left Shift, F24. Returns the time of the last key going up.
function Press-Hotkey {
    foreach ($k in 0xA2, 0xA4, 0xA0, 0x87) { [Native]::keybd_event($k, 0, 0, 0) }
    Start-Sleep -Milliseconds 30
    foreach ($k in 0x87, 0xA0, 0xA4, 0xA2) { [Native]::keybd_event($k, 0, 2, 0) }
    Get-Date
}
function Start-Agent([string[]]$arguments) {
    Set-Mark
    $script:agent = Start-Process $Exe (@('--background', '--dry-run') + $arguments) -PassThru
    if (-not (Wait-Log 'started' 5)) { throw 'the agent did not start' }
    Start-Sleep -Milliseconds 200
}
function Stop-Agent { $code = (Start-Process $Exe '--quit' -PassThru -Wait).ExitCode; [void]$script:agent.WaitForExit(3000); $code }
function Get-LogTime($pattern) { [DateTime]::ParseExact("$(Get-New | Select-String $pattern | Select-Object -Last 1)".Substring(0, 23), 'yyyy-MM-dd HH:mm:ss.fff', $null) }
function Save-Banner($name) {
    if (-not $Pictures) { return }
    Start-Sleep -Milliseconds 250
    $r = [Native+RECT]::new(); [void][Native]::GetWindowRect([Native]::FindWindow('LatchwrightBanner', $null), [ref]$r)
    $b = [Drawing.Bitmap]::new($r.R - $r.L, $r.B - $r.T); $g = [Drawing.Graphics]::FromImage($b)
    $g.CopyFromScreen($r.L, $r.T, 0, 0, $b.Size); $b.Save((Join-Path $Pictures "$name.png")); $g.Dispose(); $b.Dispose()
}

try {
    'Lock and release'
    Write-Settings $true 'de' 'dark'
    Start-Agent
    Start-Sleep 2
    $front = [Native]::GetForegroundWindow()
    $cpu = $script:agent.TotalProcessorTime; Start-Sleep 3; $script:agent.Refresh()
    Assert (($script:agent.TotalProcessorTime - $cpu).TotalMilliseconds -eq 0) 'no CPU time while free (3 s)'
    $up = Press-Hotkey
    Assert (Wait-Log ' locked$' 2) 'the hotkey locks'
    $ms = ((Get-LogTime ' locked$') - $up).TotalMilliseconds
    Assert ($ms -lt 100) ("locked {0:0} ms after the last key went up" -f $ms)
    Start-Sleep -Milliseconds 200
    Assert ([Native]::IsWindowVisible([Native]::FindWindow('LatchwrightBanner', $null))) 'message is visible'
    Assert ([Native]::GetForegroundWindow() -eq $front) 'message does not take the focus'
    Save-Banner 'locked-de-dark'
    Start-Sleep 3
    Assert (-not [Native]::IsWindowVisible([Native]::FindWindow('LatchwrightBanner', $null))) 'message disappears'
    $script:agent.Refresh(); $cpu = $script:agent.TotalProcessorTime; Start-Sleep 4; $script:agent.Refresh()
    'info  CPU time locked, 4 s: {0:0} ms{1}' -f ($script:agent.TotalProcessorTime - $cpu).TotalMilliseconds, $(if ([Native]::Idle() -lt 4) { ', somebody used the computer meanwhile' })
    $down = Get-Date
    [void](Press-Hotkey)
    Assert (Wait-Log 'released: Hotkey' 2) 'the hotkey releases'
    'info  released {0:0} ms after the first key went down' -f ((Get-LogTime 'released: Hotkey') - $down).TotalMilliseconds
    Assert (Wait-Log 'hooks removed' 2) 'the hooks are gone'
    Start-Sleep -Milliseconds 700
    Assert (@(Get-New | Select-String ' locked$').Count -eq 1) 'one press acts once'
    Assert (-not (0xA0..0xA5 + 0x5B, 0x5C | Where-Object { [Native]::GetAsyncKeyState($_) -lt 0 })) 'no modifier is stuck'
    $counter = (Get-Counter "\Process V2(Latchwright:$($script:agent.Id))\Working Set - Private" -ErrorAction SilentlyContinue).CounterSamples
    if (-not $counter) { $counter = (Get-CimInstance Win32_PerfRawData_PerfProc_Process -Filter "IDProcess=$($script:agent.Id)" | ForEach-Object { [pscustomobject]@{ CookedValue = $_.WorkingSetPrivate } }) }
    $mb = $counter[0].CookedValue / 1MB
    Assert ($mb -lt 15) ("private working set {0:0.0} MB" -f $mb)
    Assert ((Stop-Agent) -eq 0) 'exits when asked to'

    'Trial and lost hook'
    Write-Settings $false 'en' 'light'
    Start-Agent '--test-unhook'
    [void](Press-Hotkey)
    Assert (Wait-Log ' locked$' 2) 'locks'
    Save-Banner 'trial-en-light'
    [void](Wait-Log 'test: hooks removed' 2)
    # Input directly after the last call of the hook could still have been reported.
    Start-Sleep -Milliseconds 900
    [Native]::keybd_event(0x86, 0, 2, 0)
    Assert (Wait-Log 'installing it again' 5) 'a removed hook is noticed'
    Assert (Wait-Log 'released: TrialExpired' 11) 'a trial ends by itself'
    Save-Banner 'expired-en-light'
    $lasted = ((Get-LogTime 'TrialExpired') - (Get-LogTime ' locked$')).TotalSeconds
    Assert ([Math]::Abs($lasted - 10) -lt 0.3) ("after {0:0.0} s" -f $lasted)
    Assert ((Stop-Agent) -eq 0) 'exits'

    foreach ($thread in 'main', 'hook') {
        "Hanging $thread thread"
        Write-Settings $true 'de' 'light'
        Start-Agent "--test-hang=$thread"
        [void](Press-Hotkey)
        Assert (Wait-Log 'test: hanging now' 3) 'hangs while locked'
        Assert (Wait-Log 'rescue: .* ending the process' 12) 'rescue notices it'
        Assert ($script:agent.WaitForExit(2000)) 'process has ended'
        'info  after {0:0.0} s' -f ((Get-LogTime 'rescue:') - (Get-LogTime 'hanging')).TotalSeconds
    }
}
finally {
    if ($script:agent -and -not $script:agent.HasExited) { $script:agent.Kill() }
    $env:LATCHWRIGHT_DATA = $null
    '--- log'; Get-Log
    Remove-Item $data -Recurse -Force
}
if ($script:failed) { "$script:failed checks failed"; exit 1 } else { 'all checks passed' }
