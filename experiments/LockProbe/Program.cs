using LockProbe;

if (args is ["--lock", var mode, ..]) { Locker.Run(mode, block: !args.Contains("--observe")); return; }
Application.EnableVisualStyles();
Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
Application.Run(new ProbeWindow(args is [var log, ..] ? log : Path.Combine(Path.GetTempPath(), "lockprobe.log")));
