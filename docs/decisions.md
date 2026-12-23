# Technical decisions

1. **A lock ends only through the release hotkey**, not through the tray icon, even if the mouse is free. Exceptions that nobody can switch off: Ctrl+Alt+Del and everything else that makes Windows switch to its secure desktop (UAC prompts included), lock screen, sign-out, standby and session change.
2. **Default hotkey Ctrl+Alt+Shift+L.** Four keys are hard to hit by accident, and Windows does not use them. Known overlap: JetBrains programs use it to reformat code.
3. **Two pure parts without Win32.** `InputFilter` decides about single events inside the hooks; `LockMachine` controls the course of a lock with virtual time. Tests drive both through a simulated desk that compares the keys really down with those Windows believes to be down.
4. **The filter releases by itself.** It runs on the hook thread and stops discarding as soon as it sees the hotkey, whatever the rest of the program does.
5. **A press and its release share their fate.** Keys pressed before the lock are released visibly, keys pressed during the lock invisibly. So no key stays down for Windows. An unknown release always gets through.
6. **The hooks stay after the release** until the keys of the hotkey are up, at most 5 s.
7. **A hotkey is saved only after it released a trial of 10 s.** If the setup was skipped, the first lock is that trial.
8. **AltGr counts as Ctrl+Alt**, as in `RegisterHotKey`. Combinations that type a character with it cause a warning.
9. **Touch and pen are not locked in version 1.** There was no device to test it with.
10. **Releases are signed on the maintainer's computer** with a key of their own, as in Dockwright and Pixelwright. Access to the GitHub account alone is not enough to push an update.
11. **"Exit" in the tray menu is disabled while something is locked**, because ending the program would release the lock. Task Manager and the installer can still end it, and that always releases.
12. **Lost hooks are found by asking, not by guessing.** If Windows reports input that no hook saw, the agent sends an event without effect through the hooks. If it does not arrive, the hooks are installed again.
13. **A second thread watches every lock** once a second. If the window or the hook thread hangs, or a lock lasts longer than it should, it ends the program. While nothing is locked it sleeps.
14. **`--dry-run` runs everything without holding input back.** `build/Test-Agent.ps1` uses it, so the automatic test never locks the computer. It does not prove that real keys are locked; that takes tests by hand.
15. **Volume and media keys are locked even if a program sends them.** Keyboard software such as Logi Options+ sends them on behalf of the keyboard, and Windows does not tell the difference. Remote control therefore cannot use these keys during a lock.
16. **The installer works only for the current user.** That needs no administrator rights and updates can install by themselves.
17. **From the start of an update until the restart nothing can lock**, because ending the program would release the lock.
18. **Test builds for updates are separate builds.** Only they accept a local source and another key; the release script stops if it finds that code.
19. **Microsoft Defender scans every release in the workflow.** A finding stops the release.
20. **A slow hook of another program must not end a lock.** Windows calls the hooks one after the other, so our thread waits for the other program with every event it lets through. It therefore does its own work inside the hook calls too, and lost hooks end a lock only if it happens more than three times in quick succession. `build/Test-SlowHook.ps1` tests this.
