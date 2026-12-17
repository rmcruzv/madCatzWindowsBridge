// MadCatzBridge: Mad Catz Xbox One wheel (WinUSB/GIP) -> vJoy (DirectInput + FFB) for ACC, LMU, etc.
//
// No arguments: system tray icon (normal use).
// Console mode (diagnostics): MadCatzBridge --console [--verbose] [--trace] [--raw] [--paddles] [--seconds N]
//   [--device 1] [--gain 1.0] [--no-invert] [--damper 0.15]     (not saved)
// MadCatzBridge --check : checks vJoy and the wheel; exit code 0 = all good.
// MadCatzBridge --autostart on|off : enables or removes start with Windows.
// MadCatzBridge --lang es|en : forces the language for this run.
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows.Forms;

static class Program
{
    public static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MadCatzBridge", "bridge.log");
    static readonly object LogLock = new();
    static StreamWriter? _logFile;
    static bool _console;
    /// <summary>A second instance sets it so the running one shows its window.</summary>
    public static readonly EventWaitHandle ShowSignal = new(false, EventResetMode.AutoReset, @"Local\MadCatzBridge.Show");

    public static void Log(string m)
    {
        string line = $"[{DateTime.Now:HH:mm:ss}] {m}";
        lock (LogLock)
        {
            try
            {
                if (_logFile != null && _logFile.BaseStream.Length > 5_000_000) { _logFile.BaseStream.SetLength(0); }
                _logFile?.WriteLine(line);
            }
            catch { }
            if (_console) Console.WriteLine("\r" + line.PadRight(60)); // overwrite the status line
        }
    }

    [DllImport("kernel32.dll")] static extern bool AllocConsole();

    [STAThread]
    static int Main(string[] args)
    {
        // Safety guard process: nothing else to set up.
        if (args.Length == 2 && args[0] == Guard.Option && int.TryParse(args[1], out int appPid))
            return Guard.Run(appPid);

        string Opt(string name, string def) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : def; }

        if (args.Contains("--autostart"))
        {
            TrayApp.SetAutostart(Opt("--autostart", "on") != "off");
            return 0;
        }

        var settings = Settings.Load();
        L.Init(Opt("--lang", settings.Language));

        _console = args.Contains("--console") || args.Contains("--check") || args.Contains("--verbose") || args.Contains("--trace") || args.Contains("--raw") || args.Contains("--paddles");
        if (_console)
        {
            AllocConsole();
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true });
            Console.OutputEncoding = System.Text.Encoding.UTF8;
        }

        if (args.Contains("--check"))
        {
            var problems = Bridge.CheckVJoy(settings.Device, Console.WriteLine, out _, out _, out _, out _);
            bool wheel = WinUsbDevice.FindWheelPaths().Count > 0;
            Console.WriteLine(problems.Count == 0 ? "vJoy: OK" : "vJoy: " + string.Join("; ", problems));
            Console.WriteLine(L.T("Volante (WinUSB): ", "Wheel (WinUSB): ") + (wheel ? "OK" : L.T("no encontrado", "not found")));
            int code = problems.Count == 0 && wheel ? 0 : 2;
            Console.WriteLine(L.T("\nPresiona una tecla para cerrar.", "\nPress a key to close."));
            Console.ReadKey(true);
            return code;
        }

        // Single instance: two bridges would fight over vJoy.
        using var mutex = new Mutex(true, @"Local\MadCatzBridge", out bool first);
        if (!first && args.Contains("--restart"))
        {
            // Restart: wait for the previous instance to exit (it releases the wheel and vJoy first).
            try { first = mutex.WaitOne(10000); } catch (AbandonedMutexException) { first = true; }
        }
        if (!first)
        {
            if (_console)
            {
                Console.WriteLine(L.T("MadCatzBridge ya está en ejecución (mira el icono junto al reloj).",
                                      "MadCatzBridge is already running (look for the icon next to the clock)."));
                Thread.Sleep(3000);
            }
            else ShowSignal.Set(); // opens the settings window of the running instance
            return 1;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
        try { _logFile = new StreamWriter(new FileStream(LogPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true }; } catch { }
        Log($"MadCatzBridge {typeof(Program).Assembly.GetName().Version?.ToString(3)} " + L.T("iniciado.", "started."));

        Guard.Start();

        var bridge = new Bridge(settings)
        {
            Log = Log,
            Verbose = args.Contains("--verbose"),
            Trace = args.Contains("--trace"),
            RawLog = args.Contains("--raw"),
            PaddleLog = args.Contains("--paddles"),
        };

        if (!_console)
        {
            Application.EnableVisualStyles();
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.Run(new TrayApp(bridge));
            return 0;
        }

        // ---------- Console mode ----------
        // Command-line settings apply to this run only.
        settings.Device = uint.Parse(Opt("--device", settings.Device.ToString()));
        settings.Gain = float.Parse(Opt("--gain", settings.Gain.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);
        settings.Damper = float.Parse(Opt("--damper", settings.Damper.ToString(CultureInfo.InvariantCulture)), CultureInfo.InvariantCulture);
        if (args.Contains("--no-invert")) settings.Invert = false;
        if (args.Contains("--invert")) settings.Invert = true;
        Log(L.T($"Fuerza {settings.Gain * 100:0} %, amortiguación {settings.Damper:0.##}, invertir {(settings.Invert ? "sí" : "no")}. Ctrl+C para salir.",
                $"Force {settings.Gain * 100:0} %, damper {settings.Damper:0.##}, invert {(settings.Invert ? "yes" : "no")}. Ctrl+C to exit."));

        var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        if (int.TryParse(Opt("--seconds", ""), out var secs)) cts.CancelAfter(secs * 1000);
        var worker = new Thread(() => bridge.Run(cts.Token)) { Name = "Bridge" };
        worker.Start();
        string steerL = L.T("giro", "steer"), thrL = L.T("acel", "throttle"), brkL = L.T("freno", "brake");
        while (!worker.Join(500))
        {
            if (bridge.Status != Bridge.State.Connected || bridge.Verbose) continue;
            var s = bridge.Wheel;
            lock (LogLock)
                Console.Write($"\r  {steerL} {s.Steering * 100.0 / 65535 - 50,6:+0.0;-0.0}%  {thrL} {s.Throttle * 100.0 / 65535,5:0}%  {brkL} {s.Brake * 100.0 / 65535,5:0}%   ");
        }
        Console.WriteLine();
        if (bridge.PaddleLog) Log(bridge.PaddleSummary());
        return 0;
    }
}
