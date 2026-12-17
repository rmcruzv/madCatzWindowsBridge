using System.Diagnostics;

/// <summary>
/// Safety: the force equation keeps running on the wheel even if the app is killed or crashes.
/// A small second process (--guard &lt;pid&gt;) waits for the app to end and zeroes the force.
/// </summary>
static class Guard
{
    public const string Option = "--guard";

    public static void Start()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, $"{Option} {Environment.ProcessId}")
            { UseShellExecute = false, CreateNoWindow = true });
        }
        catch (Exception e) { Program.Log($"Could not start the safety guard: {e.Message}"); }
    }

    public static int Run(int pid)
    {
        try { using var app = Process.GetProcessById(pid); app.WaitForExit(); }
        catch (ArgumentException) { } // already gone
        for (int attempt = 0; attempt < 5; attempt++)
        {
            Thread.Sleep(200);
            // A new instance takes care of the wheel itself.
            if (Mutex.TryOpenExisting(@"Local\MadCatzBridge", out var m)) { m.Dispose(); return 0; }
            try
            {
                if (WinUsbDevice.FindWheelPaths().Count == 0) return 0;
                using var gip = new GipSession();
                gip.SetMemory((0, 0f), (1, 0f), (2, 0f));
                gip.SetEquationStates(new Dictionary<int, GipSession.EqState> { [0] = GipSession.EqState.Unset });
                return 0;
            }
            catch { } // the handle may take a moment to be released
        }
        return 1;
    }
}
