# Starts the agent for a test by hand, with its own settings. It really locks: the first lock lasts
# at most 10 s, every other one 60 s. Ctrl+Alt+Shift+L or Ctrl+Alt+Del releases.
$ErrorActionPreference = 'Stop'
$env:LATCHWRIGHT_DATA = Join-Path (Split-Path $PSScriptRoot) 'artifacts/try'
New-Item -ItemType Directory -Force $env:LATCHWRIGHT_DATA | Out-Null
'{ "setupDone": true }' | Set-Content (Join-Path $env:LATCHWRIGHT_DATA 'settings.json')
Start-Process (Join-Path (Split-Path $PSScriptRoot) 'artifacts/agent/Latchwright.exe') '--background'
