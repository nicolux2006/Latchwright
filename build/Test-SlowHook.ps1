#Requires -Version 7
<#
Another program with a slow input hook must not make the rescue thread believe that ours hangs.
The slow hook only delays events that this script sends (the mouse moves by one pixel and back). The agent runs dry.
#>
param([string]$Exe = "$PSScriptRoot/../artifacts/release-x64/Latchwright.exe", [int]$Seconds = 7, [int]$DelayMs = 150)
$ErrorActionPreference = 'Stop'
Add-Type @'
using System; using System.Runtime.InteropServices; using System.Threading;
public static class Slow {
  delegate IntPtr Proc(int code, IntPtr w, IntPtr l);
  [StructLayout(LayoutKind.Sequential)] struct MS { public int x, y; public uint data, flags, time; public UIntPtr extra; }
  [StructLayout(LayoutKind.Sequential)] struct MSG { public IntPtr h; public uint m; public IntPtr w, l; public uint t; public int x, y; }
  [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, Proc p, IntPtr module, uint thread);
  [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
  [DllImport("user32.dll")] static extern int GetMessage(out MSG m, IntPtr h, uint a, uint b);
  [DllImport("user32.dll")] static extern bool PostThreadMessage(uint t, uint m, IntPtr w, IntPtr l);
  [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
  [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string n);
  [DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, uint d, UIntPtr extra);
  [DllImport("user32.dll")] public static extern void keybd_event(byte vk, byte scan, uint flags, IntPtr extra);
  static readonly UIntPtr Mark = (UIntPtr)0x534C4F57;
  static Proc proc; static uint id; public static int Delayed, Delay = 150;
  public static bool Install() {
    var ok = false; var ready = new ManualResetEventSlim();
    new Thread(() => {
      id = GetCurrentThreadId();
      proc = (c, w, l) => { if (c >= 0 && Marshal.PtrToStructure<MS>(l).extra == Mark) { Interlocked.Increment(ref Delayed); Thread.Sleep(Delay); } return CallNextHookEx(IntPtr.Zero, c, w, l); };
      var h = SetWindowsHookEx(14, proc, GetModuleHandle(null), 0); ok = h != IntPtr.Zero; ready.Set();
      while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
      UnhookWindowsHookEx(h);
    }) { IsBackground = true }.Start();
    ready.Wait(); return ok;
  }
  public static void Remove() { PostThreadMessage(id, 0x12, IntPtr.Zero, IntPtr.Zero); }
  // Several senders, so the next event is always waiting already.
  public static void Send(int seconds) {
    var end = DateTime.UtcNow.AddSeconds(seconds); var threads = new Thread[4];
    for (var i = 0; i < threads.Length; i++) { threads[i] = new Thread(() => { while (DateTime.UtcNow < end) { mouse_event(1, 1, 0, 0, Mark); mouse_event(1, -1, 0, 0, Mark); } }) { IsBackground = true }; threads[i].Start(); }
    foreach (var t in threads) t.Join(seconds * 1000 + 5000);
  }
}
'@
$data = Join-Path ([IO.Path]::GetTempPath()) "latchwright-slow-$PID"; New-Item -ItemType Directory $data | Out-Null
$env:LATCHWRIGHT_DATA = $data; $log = "$data/latchwright.log"
$hotkey = @{ modifiers = 7; key = 0x87 }
# The mouse stays free, as it may in a real lock: its events go on to the other program.
@{ setupDone = $true; autoUpdate = $false; hint = $false; hotkey = $hotkey; provenHotkey = $hotkey; lock = @{ keyboard = $true; mouse = $true; movement = $false } } | ConvertTo-Json -Depth 4 | Set-Content "$data/settings.json"
function Toggle { foreach ($k in 0xA2, 0xA4, 0xA0, 0x87) { [Slow]::keybd_event($k, 0, 0, 0) }; foreach ($k in 0x87, 0xA0, 0xA4, 0xA2) { [Slow]::keybd_event($k, 0, 2, 0) } }
$failed = 0; [Slow]::Delay = $DelayMs
function Assert($ok, $what) { if ($ok) { "  ok    $what" } else { "  FAIL  $what"; $script:failed++ } }
try {
    # Installed first, so it is called after ours.
    if (-not [Slow]::Install()) { throw 'no hook' }
    $agent = Start-Process (Resolve-Path $Exe) '--background', '--dry-run' -PassThru; Start-Sleep 2
    Toggle; Start-Sleep 1
    Assert (Select-String ' locked$' $log -Quiet) 'locks'
    [Slow]::Send($Seconds)
    "info  $([Slow]::Delayed) events delayed"
    Assert (-not $agent.HasExited -and -not (Select-String 'rescue:' $log -Quiet)) 'the agent stays although another hook is slow'
    # At this delay Windows leads some events past our hook, so installing it again is right.
    "info  installed again $(@(Select-String 'installing it again' $log).Count) times"
    if (-not $agent.HasExited) { Toggle; Start-Sleep 1; Assert (Select-String 'released: Hotkey' $log -Quiet) 'the hotkey releases' }
}
finally {
    [Slow]::Remove()
    if (-not $agent.HasExited) { Start-Process (Resolve-Path $Exe) '--quit' -Wait }
    Get-Content $log; Remove-Item $data -Recurse
}
if ($failed) { "$failed failed"; exit 1 }
'all passed'
