/// <summary>
/// Bridge core: acquires the vJoy device, waits for the wheel, translates input and force
/// feedback, and reconnects automatically if the wheel is unplugged.
/// </summary>
public sealed class Bridge
{
    public enum State { Starting, VJoyMissing, VJoyConfig, VJoyBusy, NoDriver, Waiting, NoResponse, Connected }

    public readonly Settings Settings;
    public Action<string> Log = _ => { };
    public bool Verbose, Trace, RawLog, PaddleLog;
    public event Action<State, string>? StatusChanged;
    public State Status { get; private set; } = State.Starting;
    public string StatusText { get; private set; } = L.T("Iniciando...", "Starting...");
    public volatile WheelState Wheel = new();
    /// <summary>Xbox button state (it arrives in a separate message, not in the input report).</summary>
    public volatile bool GuidePressed;

    FfbEngine? _engine;

    /// <summary>false once it is known that vJoy has no Rz axis (needed for menu-safe pedals).</summary>
    public volatile bool HasRz = true;

    public Bridge(Settings settings) => Settings = settings;

    void SetStatus(State s, string text)
    {
        if (s == Status && text == StatusText) return;
        Status = s; StatusText = text;
        Log(text);
        StatusChanged?.Invoke(s, text);
    }

    /// <summary>Pushes the wheel without a game (test). Returns false if the wheel is not ready.</summary>
    public bool TestForce(float force, int ms)
    {
        var e = _engine;
        if (e == null || Status != State.Connected) return false;
        e.TestPulse(force, ms);
        return true;
    }

    /// <summary>Applies gain, invert and damper live.</summary>
    public void ApplySettings()
    {
        var e = _engine;
        if (e == null) return;
        e.UserGain = Settings.Gain;
        e.Invert = Settings.Invert;
        e.DamperScale = Settings.Damper;
    }

    // Button map: (vJoy button number, byte, bit) of input report 0x20.
    // The four paddles change meaning with the pedals (wheel firmware, verified):
    //   without pedals: LB / RB drive the brake / throttle axes, LSB / RSB arrive as byte 1 bits 4 / 5
    //   with pedals:    LB / RB arrive as byte 1 bits 4 / 5, LSB / RSB send nothing
    static readonly (byte vj, int b, int bit)[] ButtonMap =
    {
        (1, 0, 4), (2, 0, 5), (3, 0, 6), (4, 0, 7),     // A B X Y
        (5, 1, 4), (6, 1, 5),                           // LB / RB (LSB / RSB without pedals)
        (7, 0, 3), (8, 0, 2),                           // View / Menu
        (10, 1, 0), (11, 1, 1), (12, 1, 2), (13, 1, 3), // d-pad up / down / left / right
    };

    /// <summary>Checks the vJoy configuration. Returns the list of problems (empty = OK).</summary>
    public static List<string> CheckVJoy(uint id, Action<string>? log, out bool ffb, out int nBtn, out bool hasY, out bool hasZ)
    {
        ffb = false; nBtn = 0; hasY = hasZ = false;
        var problems = new List<string>();
        bool enabled;
        try { enabled = VJoy.vJoyEnabled(); }
        catch (DllNotFoundException) { problems.Add(L.T("vJoy no está instalado", "vJoy is not installed")); return problems; }
        if (!enabled) { problems.Add(L.T("vJoy no está instalado o está deshabilitado", "vJoy is not installed or is disabled")); return problems; }

        var status = VJoy.GetVJDStatus(id);
        if (status == VJoy.Status.Missing) { problems.Add(L.T($"el dispositivo vJoy {id} no existe", $"vJoy device {id} does not exist")); return problems; }
        bool hasX = VJoy.GetVJDAxisExist(id, VJoy.HID_X);
        hasY = VJoy.GetVJDAxisExist(id, VJoy.HID_Y); hasZ = VJoy.GetVJDAxisExist(id, VJoy.HID_Z);
        nBtn = VJoy.GetVJDButtonNumber(id);
        ffb = VJoy.IsDeviceFfb(id);
        bool f = ffb;
        var effUsages = new (string n, uint u)[] { ("constant", 0x26), ("ramp", 0x27), ("square", 0x30), ("sine", 0x31), ("triangle", 0x32),
            ("sawtooth+", 0x33), ("sawtooth-", 0x34), ("spring", 0x40), ("damper", 0x41), ("inertia", 0x42), ("friction", 0x43) };
        var effs = effUsages.Where(e => f && VJoy.IsDeviceFfbEffect(id, e.u)).Select(e => e.n).ToList();
        log?.Invoke($"vJoy 0x{VJoy.GetvJoyVersion():X}, device {id}: {status}");
        log?.Invoke($"Axes X={hasX} Y={hasY} Z={hasZ}, buttons={nBtn}, FFB={ffb} [{string.Join(", ", effs)}]");

        if (!hasX || !hasY || !hasZ) problems.Add(L.T("activa los ejes X, Y y Z", "enable axes X, Y and Z"));
        if (nBtn < 13) problems.Add(L.T("pon al menos 13 botones", "set at least 13 buttons"));
        if (!ffb || !effs.Contains("constant")) problems.Add(L.T("activa el force feedback (Enable Effects)", "enable force feedback (Enable Effects)"));
        return problems;
    }

    static bool VJoyInstalled()
    {
        try { return VJoy.vJoyEnabled(); } catch (DllNotFoundException) { return false; }
    }

    /// <summary>Is the wheel plugged in, even with another driver?</summary>
    static bool WheelPresentAnyDriver()
    {
        var usbDevice = new Guid("A5DCBF10-6530-11D2-901F-00C04FB951ED"); // GUID_DEVINTERFACE_USB_DEVICE
        return WinUsbDevice.FindPaths(usbDevice).Any(p => p.Contains(WheelIds.UsbKey, StringComparison.OrdinalIgnoreCase));
    }

    public void Run(CancellationToken ct)
    {
        uint id = Settings.Device;
        bool ffb, hasY, hasZ; int nBtn;
        DeviceName.Apply(Settings.RenameDevice);
        string runInstaller = L.T("Ejecuta el instalador de MadCatzBridge.", "Run the MadCatzBridge installer.");

        // ---------- vJoy ----------
        while (true)
        {
            var problems = CheckVJoy(id, Verbose ? Log : null, out ffb, out nBtn, out hasY, out hasZ);
            if (problems.Count == 0)
            {
                if (VJoy.AcquireVJD(id)) break;
                SetStatus(State.VJoyBusy, L.T($"El dispositivo vJoy {id} está en uso por otro programa ({VJoy.GetVJDStatus(id)}).",
                                              $"vJoy device {id} is in use by another program ({VJoy.GetVJDStatus(id)})."));
            }
            else if (!VJoyInstalled())
                SetStatus(State.VJoyMissing, $"{problems[0]}. {runInstaller}");
            else
                SetStatus(State.VJoyConfig, L.T("Falta configurar vJoy: ", "vJoy needs configuring: ") + $"{string.Join("; ", problems)}. {runInstaller}");
            if (ct.WaitHandle.WaitOne(3000)) return;
        }

        VJoy.ResetVJD(id);
        bool hasRz = VJoy.GetVJDAxisExist(id, VJoy.HID_RZ);
        HasRz = hasRz;
        // Throttle goes to Y, or to Rz with Y at center (menu-safe pedals). The unused one rests at center.
        void SetThrottle(int value, ref int lastY, ref int lastRz)
        {
            bool alt = hasRz && Settings.MenuSafePedals;
            int y = alt ? 16384 : value, rz = alt ? value : 16384;
            if (hasY && y != lastY) { VJoy.SetAxis(y, id, VJoy.HID_Y); lastY = y; }
            if (hasRz && rz != lastRz) { VJoy.SetAxis(rz, id, VJoy.HID_RZ); lastRz = rz; }
        }
        var btnState = new bool[129];
        void SetButton(byte vj, bool on)
        {
            if (vj > nBtn || btnState[vj] == on) return;
            btnState[vj] = on;
            VJoy.SetBtn(on, id, vj);
        }
        void Neutral()
        {
            VJoy.SetAxis(16384, id, VJoy.HID_X);
            int noY = -1, noRz = -1;
            SetThrottle(1, ref noY, ref noRz);
            if (hasZ) VJoy.SetAxis(1, id, VJoy.HID_Z);
            for (byte b = 1; b <= 13; b++) SetButton(b, false);
        }
        Neutral();

        _engine = new FfbEngine { Verbose = Verbose, Log = Log };
        ApplySettings();
        if (ffb) _engine.Start();

        try
        {
            // ---------- Wheel (with reconnection) ----------
            while (!ct.IsCancellationRequested)
            {
                GipSession? gip = null;
                try { if (WinUsbDevice.FindWheelPaths().Count > 0) gip = new GipSession(); }
                catch (Exception e) { if (Verbose) Log($"Could not open the wheel: {e.Message}"); }

                if (gip == null)
                {
                    if (WheelPresentAnyDriver())
                        SetStatus(State.NoDriver, L.T("El volante está conectado pero sin el driver WinUSB. ", "The wheel is plugged in but does not use the WinUSB driver. ") + runInstaller);
                    else
                        SetStatus(State.Waiting, L.T("Esperando el volante...", "Waiting for the wheel..."));
                    if (ct.WaitHandle.WaitOne(1000)) break;
                    continue;
                }

                using (gip)
                {
                    gip.LogTraffic = Trace;
                    if (Verbose || Trace) gip.Log = Log;
                    int lastX = -1, lastY = -1, lastZ = -1, lastRz = -1;
                    bool dpadTrusted = false; // the wheel reports the d-pad as 0x0A at power-up until it is used

                    byte[] lastOther = Array.Empty<byte>();
                    int lastRawT = -99999, lastRawB = -99999, minT = 65535, maxT = 0, minB = 65535, maxB = 0;
                    gip.Input += s =>
                    {
                        Wheel = s;
                        if (s.Raw.Length < 8) return;
                        if (RawLog) LogRaw(s, ref lastOther, ref lastRawT, ref lastRawB, ref minT, ref maxT, ref minB, ref maxB);
                        if (PaddleLog) LogPaddles(s);

                        int x = s.Steering / 2 + 1; // vJoy: 1..32768
                        int y = (int)(Settings.MapPedal(s.Throttle, Settings.ThrottleCurve) * 32767) + 1;
                        int z = (int)(Settings.MapPedal(s.Brake, Settings.BrakeCurve) * 32767) + 1;
                        if (x != lastX) { VJoy.SetAxis(x, id, VJoy.HID_X); lastX = x; }
                        SetThrottle(y, ref lastY, ref lastRz);
                        if (hasZ && z != lastZ) { VJoy.SetAxis(z, id, VJoy.HID_Z); lastZ = z; }
                        if ((s.Raw[1] & 0x0F) == 0) dpadTrusted = true;
                        foreach (var (vj, b, bit) in ButtonMap)
                        {
                            if (b == 1 && bit < 4 && !dpadTrusted) continue;
                            SetButton(vj, (s.Raw[b] >> bit & 1) != 0);
                        }
                    };
                    gip.Message += (cmd, opt, seq, p) =>
                    {
                        if (RawLog) Log($"message 0x{cmd:X2}: {GipSession.Hex(p)}");
                        if (cmd == 0x07 && p.Length > 0) { GuidePressed = p[0] != 0; SetButton(9, GuidePressed); } // Xbox button
                    };

                    if (!gip.PowerOn())
                    {
                        SetStatus(State.NoResponse, L.T("El volante no responde. Desconéctalo y vuelve a conectarlo.",
                                                        "The wheel does not respond. Unplug it and plug it back in."));
                        if (ct.WaitHandle.WaitOne(2000)) break;
                        continue;
                    }

                    if (ffb) _engine.Attach(gip);
                    SetStatus(State.Connected, L.T("Volante conectado.", "Wheel connected."));

                    WaitHandle.WaitAny(new[] { ct.WaitHandle, gip.Disconnected.WaitHandle });

                    if (ct.IsCancellationRequested) { Log(L.T("Cerrando: fuerzas a cero.", "Closing: forces to zero.")); _engine.Release(); }
                    else { _engine.Attach(null); GuidePressed = false; Neutral(); }
                }
            }
        }
        finally
        {
            _engine.Dispose();
            _engine = null;
            Neutral();
            VJoy.RelinquishVJD(id);
        }
    }

    readonly System.Diagnostics.Stopwatch _paddleClock = System.Diagnostics.Stopwatch.StartNew();
    readonly bool[] _paddleDown = new bool[2];
    readonly long[] _paddlePress = new long[2], _paddleRelease = { -10000, -10000 };
    readonly int[] _paddleCount = new int[2], _paddleSuspect = new int[2];

    /// <summary>
    /// --paddles diagnostics: logs every paddle press/release with milliseconds, to tell a
    /// bouncing switch (one press arriving as two) from a game setting.
    /// </summary>
    void LogPaddles(WheelState s)
    {
        long now = _paddleClock.ElapsedMilliseconds;
        for (int i = 0; i < 2; i++)
        {
            bool down = (s.Raw[1] >> (4 + i) & 1) != 0;
            if (down == _paddleDown[i]) continue;
            _paddleDown[i] = down;
            string name = i == 0 ? L.T("Leva izq. (bajar)", "L paddle (down)") : L.T("Leva der. (subir)", "R paddle (up)");
            if (down)
            {
                long gap = now - _paddleRelease[i];
                _paddlePress[i] = now; _paddleCount[i]++;
                bool bounce = gap < 60;
                if (bounce) _paddleSuspect[i]++;
                Log($"{now,8} ms  {name} #{_paddleCount[i]} " + L.T("presionada", "pressed") +
                    (gap < 10000 ? $"  ({gap} ms " + L.T("desde que se soltó", "since release") + ")" : "") +
                    (bounce ? L.T("   <-- ¿REBOTE?", "   <-- BOUNCE?") : ""));
            }
            else
            {
                long held = now - _paddlePress[i];
                _paddleRelease[i] = now;
                bool tooShort = held < 25;
                if (tooShort) _paddleSuspect[i]++;
                Log($"{now,8} ms  {name} " + L.T("soltada", "released") + $" ({held} ms)" +
                    (tooShort ? L.T("   <-- ¿PULSO FANTASMA?", "   <-- GHOST PULSE?") : ""));
            }
        }
    }

    public string PaddleSummary() =>
        L.T($"Levas: izquierda {_paddleCount[0]} pulsaciones ({_paddleSuspect[0]} sospechosas), derecha {_paddleCount[1]} ({_paddleSuspect[1]} sospechosas).",
            $"Paddles: left {_paddleCount[0]} presses ({_paddleSuspect[0]} suspicious), right {_paddleCount[1]} ({_paddleSuspect[1]} suspicious).");

    /// <summary>--raw diagnostics: logs button/extra bytes on change and pedal readings.</summary>
    void LogRaw(WheelState s, ref byte[] lastOther, ref int lastT, ref int lastB, ref int minT, ref int maxT, ref int minB, ref int maxB)
    {
        // Everything that is not steering/throttle/brake (bytes 0-1 and 8 onwards)
        var other = s.Raw[..2].Concat(s.Raw[8..]).ToArray();
        if (!other.AsSpan().SequenceEqual(lastOther))
        {
            Log($"buttons byte0={Convert.ToString(s.Raw[0], 2).PadLeft(8, '0')} byte1={Convert.ToString(s.Raw[1], 2).PadLeft(8, '0')}  bytes8-{s.Raw.Length - 1}={GipSession.Hex(s.Raw[8..])}");
            lastOther = other;
        }
        if (Math.Abs(s.Throttle - lastT) > 400 || Math.Abs(s.Brake - lastB) > 400 || s.Throttle is 0 or 65535 && s.Throttle != lastT)
        {
            minT = Math.Min(minT, s.Throttle); maxT = Math.Max(maxT, s.Throttle);
            minB = Math.Min(minB, s.Brake); maxB = Math.Max(maxB, s.Brake);
            Log($"raw throttle={s.Throttle,5} brake={s.Brake,5}  (throttle {minT}..{maxT}, brake {minB}..{maxB})");
            lastT = s.Throttle; lastB = s.Brake;
        }
    }
}
