<img src="assets/generated/icon-256.png" width="96" alt="">

# Latchwright

A small Windows tray app that locks mouse and keyboard with a hotkey, for example while you clean them or when a child or a cat is nearby. The screen stays visible and programs keep running.

**Ctrl+Alt+Shift+L** locks, the same keys unlock. You can choose other keys.

**Emergency exit: Ctrl+Alt+Del** always ends the lock and cannot be turned off. You can close the Windows screen that appears with Esc.

**This is not access protection.** Latchwright protects against accidental input, not against other people. It does not replace locking Windows with Win+L.

**Your keys are never recorded:** not in the log, not on the disk, not in error reports. Latchwright only compares each key with your hotkey and then forgets it. There is no telemetry and no account. The only network access is the daily update check on GitHub, which you can turn off.

<img src="docs/images/overview.png" width="700" alt="Overview page of the settings window">

## What it does

- You choose what is locked: keyboard, volume and media keys, mouse movement, clicks and scrolling.
- Input from other programs, such as remote control or the on-screen keyboard, can stay allowed. Volume and media keys stay locked even then, because keyboard software sends them on behalf of the keyboard.
- There can be a separate hotkey to unlock, and the lock can end by itself after 1 to 120 minutes.
- A new hotkey is saved only after it has ended a trial lock of 10 seconds.
- The lock also ends when Windows asks for administrator permission, and with the lock screen, sign-out, standby or a change of session. Nothing is locked after a restart.
- If Latchwright crashes or hangs, the lock ends.
- No administrator rights, no driver, and no Windows settings are changed.

<img src="docs/images/lock.png" width="700" alt="Lock page of the settings window">

## What cannot be locked

| | |
|---|---|
| Programs with administrator rights | While one is in front, it still receives input. Latchwright then says that it is only partly locked. |
| Some games | Games that read the mouse directly may still react to it. |
| Touchscreen and pen | Not locked in this version. |
| Touchpad gestures with three or four fingers | Windows handles them itself. They may still work. |
| Power button, Ctrl+Alt+Del | Always work. Some Fn keys, for example for brightness, may work too. |

## Installing

Windows 10 (2004) or later. Download from the [latest release](https://github.com/nicolux2006/Latchwright/releases/latest):

- **`Latchwright-Setup-x64.exe`** (or `arm64`) installs only for you, without administrator rights.
- **`Latchwright-Portable-x64.zip`** is a portable copy: unpack it and start `Latchwright.exe`.

Both update by themselves if you allow it, but never during a lock, while the settings window is open or with the battery below 20 %. Updates are checked with Latchwright's own signature before they are installed. If a new version does not start, the previous one is restored.

The arm64 version is built automatically but has not been tested on a device yet.

### Warnings from Windows or your antivirus program

The files are not signed with a Windows certificate. SmartScreen may therefore warn you; choose **More info → Run anyway**.

To hold back input, Latchwright uses keyboard and mouse hooks (`WH_KEYBOARD_LL`, `WH_MOUSE_LL`). Keyloggers use the same technique, so an antivirus program may report it by mistake. The hooks exist only while something is locked, and for up to 5 seconds afterwards until the keys of the hotkey are released. The code that sees the keys is in [`InputLock.cs`](src/Latchwright.Agent/Locking/InputLock.cs) and [`InputFilter.cs`](src/Latchwright.Core/Locking/InputFilter.cs). Each release is scanned with Microsoft Defender before it is published. Latchwright never adds an exclusion to your antivirus program.

## Building

Requires the .NET 10 SDK, the Visual Studio C++ build tools (for Native AOT) and, for the installer, Inno Setup 6.

```powershell
dotnet run --project tests/Latchwright.Core.Tests
build/Build-Release.ps1 -Arch x64
build/Build-App.ps1        # only the programs, for the tests below
build/Test-Agent.ps1 -Exe artifacts/x64/Latchwright.exe
build/Test-SlowHook.ps1 -Exe artifacts/x64/Latchwright.exe    # with a slow hook of another program
build/Test-Settings.ps1
```

The tests start the program with `--dry-run`: everything works as usual, but no input is held back. `Latchwright.exe --kill` ends a running copy at once.

[Decisions](docs/decisions.md) · [Releasing](docs/releasing.md) · [MIT license](LICENSE)

## Contact

[contact@nicolux2006.at](mailto:contact@nicolux2006.at)
