#Requires -Version 7
<#
Starts the agent for tests by hand, with its own settings. It really locks: the first lock lasts at
most 10 s, every other one at most 1 minute. Ctrl+Alt+Shift+L or Ctrl+Alt+Del releases.
-Crash waits for a lock and ends the agent the hard way 8 s later, as in a crash.
#>
param([string]$Exe = "$PSScriptRoot/../artifacts/release-x64/Latchwright.exe", [switch]$Proven, [switch]$Crash, [int]$WaitSeconds = 300)
$ErrorActionPreference = 'Stop'
$env:LATCHWRIGHT_DATA = Join-Path (Split-Path $PSScriptRoot) 'artifacts/try'
if (Test-Path $env:LATCHWRIGHT_DATA) { Remove-Item $env:LATCHWRIGHT_DATA -Recurse }
New-Item -ItemType Directory $env:LATCHWRIGHT_DATA | Out-Null
$settings = @{ setupDone = $true; autoUpdate = $false; autoRelease = 1 }
if ($Proven) { $settings.provenHotkey = @{ modifiers = 7; key = 0x4C } }
$settings | ConvertTo-Json | Set-Content "$env:LATCHWRIGHT_DATA/settings.json"
$agent = Start-Process (Resolve-Path $Exe) '--background' -PassThru
if (-not $Crash) { return }
$log = "$env:LATCHWRIGHT_DATA/latchwright.log"
$end = (Get-Date).AddSeconds($WaitSeconds)
while (-not ((Test-Path $log) -and (Select-String ' locked$' $log -Quiet))) {
    if ((Get-Date) -gt $end) { $agent.Kill(); 'nobody locked, agent ended'; exit 2 }
    Start-Sleep -Milliseconds 100
}
Start-Sleep 8
if (Select-String 'released' $log -Quiet) { $agent.Kill(); 'released before the crash, nothing proven'; exit 2 }
$agent.Kill(); $agent.WaitForExit()
"ended the hard way during a lock at $(Get-Date -Format HH:mm:ss)"
