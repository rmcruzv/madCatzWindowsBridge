using System.Runtime.InteropServices;

/// <summary>
/// Receives the FFB effects games send to vJoy and turns them into parameters of the
/// force equation loaded on the wheel:
///   mem[0] = "open" force (constant + periodic + ramps), computed here at ~500 Hz
///   mem[1] = -k  (spring, applied on the wheel as Ad * mem[1])
///   mem[2] = -b  (damper, applied on the wheel as Av * mem[2])
/// Friction, inertia and springs with dead band, saturation or unequal sides are computed here
/// from the wheel position and added to mem[0].
/// Wheel convention: positive force = clockwise (right), same as +X in DirectInput.
/// </summary>
public sealed unsafe class FfbEngine : IDisposable
{
    /// <summary>Code of equation 0 (GIP equation language, Microsoft doc H001443).</summary>
    public static readonly byte[] EquationCode =
    {
        0xA0, 0x00, 0x50,             // MOV 0 As          ; wheel axis
        0xA0, 0x14, 0x00, 0x53,       // MOV [0] Af+       ; open force
        0x12, 0x54, 0x14, 0x01, 0x53, // MUL Ad [1] Af+    ; spring
        0x12, 0x55, 0x14, 0x02, 0x53, // MUL Av [2] Af+    ; damper
    };

    sealed class Effect
    {
        public int Type;
        public int DurationMs = 0xFFFF;   // 0xFFFF = infinite
        public float Gain = 1f;           // 0..1
        public float DirFactor = 1f;      // projection of the direction on X
        public float Magnitude;           // constant: -1..1 ; periodic: 0..1
        public float Offset, PeriodMs = 100, PhaseDeg;
        public float RampStart, RampEnd;
        public float CondPos, CondNeg, CondCenter, CondPosSat, CondNegSat, DeadBand;
        public float AttackLevel, AttackMs, FadeLevel, FadeMs;
        public bool Running, EverStarted;
        public int LoopCount = 1;
        public long StartTicks;
    }

    volatile GipSession? _gip;
    readonly object _lock = new();
    readonly Dictionary<(int ebi, int type), Effect> _effects = new();
    readonly Dictionary<int, int> _lastType = new();
    int? _newType; // type of the effect being created, until its effect report arrives
    // Type that last received data, per index: the usual target of the next START.
    readonly Dictionary<int, int> _startType = new();
    // Effects just created and not started yet, oldest first: (index, type, time).
    readonly Queue<(int ebi, int type, long at)> _awaitingStart = new();
    long _lastConstLog;
    readonly Thread _thread;
    volatile bool _stop;
    float _deviceGain = 1f;
    bool _actuatorsOn = true, _paused;
    float _lastF = float.NaN, _lastK = float.NaN, _lastB = float.NaN;
    float _testForce; long _testUntil;
    // Wheel motion, for friction and inertia (FFB thread only).
    readonly System.Diagnostics.Stopwatch _motionClock = System.Diagnostics.Stopwatch.StartNew();
    float _pos, _vel, _acc;

    /// <summary>
    /// Pushes the wheel with a fixed force for a moment, without a game (testing).
    /// Positive = right. Not inverted; the user gain is applied.
    /// </summary>
    public void TestPulse(float force, int ms)
    {
        lock (_lock) { _testForce = force; _testUntil = Environment.TickCount64 + ms; }
    }
    readonly HashSet<int> _warned = new();

    // Can be changed live (read every cycle).
    public volatile float UserGain = 1f;
    public volatile bool Invert;
    public volatile float DamperScale = 0.15f;
    public bool Verbose;
    public Action<string>? Log;

    static FfbEngine? _instance;

    public FfbEngine()
    {
        _instance = this;
        _thread = new Thread(Loop) { IsBackground = true, Priority = ThreadPriority.AboveNormal, Name = "FFB" };
    }

    /// <summary>Starts receiving vJoy effects. The wheel is assigned with <see cref="Attach"/>.</summary>
    public void Start()
    {
        VJoy.FfbRegisterGenCB(&OnFfbPacket, IntPtr.Zero);
        _thread.Start();
    }

    /// <summary>Assigns the wheel (or null when unplugged) and loads the force equation into it.</summary>
    public void Attach(GipSession? gip)
    {
        if (gip != null)
        {
            gip.SetPowerLevel(255);
            gip.SetMemory((0, 0f), (1, 0f), (2, 0f));
            gip.SetEquation(0, EquationCode);
            gip.SetEquationStates(new Dictionary<int, GipSession.EqState> { [0] = GipSession.EqState.Start });
        }
        lock (_lock) { _lastF = _lastK = _lastB = float.NaN; }
        _gip = gip;
    }

    [UnmanagedCallersOnly]
    static void OnFfbPacket(IntPtr packet, IntPtr user)
    {
        try { _instance?.Handle(packet); }
        catch (Exception e) { _instance?.Log?.Invoke($"FFB error: {e.Message}"); }
    }

    void Handle(IntPtr pkt)
    {
        if (VJoy.Ffb_h_Type(pkt, out int type) != 0) return;
        VJoy.Ffb_h_EBI(pkt, out int ebi);
        var buf = stackalloc byte[64];
        new Span<byte>(buf, 64).Clear();

        lock (_lock)
        {
            // vJoy 2.1.9 gives the same effect block index (#1) to every effect, so one effect is
            // kept per (index, type). Parameter packets go to the effect of their type;
            // START/STOP go to the last type configured for that index.
            int last = _lastType.TryGetValue(ebi, out var lt) ? lt : VJoy.ET_CONST;
            int current = _newType ?? last; // for parameter packets
            Effect E(int t) { if (!_effects.TryGetValue((ebi, t), out var e)) _effects[(ebi, t)] = e = new Effect { Type = t }; return e; }
            switch (type)
            {
                case VJoy.PT_NEWEFREP:
                    if (VJoy.Ffb_h_EffNew(pkt, out int newType) == 0)
                    {
                        // Announced with index 0, but its parameters follow with the real index
                        // (before the effect report), so the type is remembered separately.
                        _newType = newType;
                        foreach (var o in _effects.Values) if (o.Type == newType) o.AttackMs = o.FadeMs = 0;
                        V($"New effect type {newType}");
                    }
                    break;

                case VJoy.PT_EFFREP:
                    if (VJoy.Ffb_h_Eff_Report(pkt, buf) != 0) break;
                    {
                        int effType = *(int*)(buf + 4);
                        if (_newType == effType) _awaitingStart.Enqueue((ebi, effType, Environment.TickCount64));
                        _newType = null;
                        _lastType[ebi] = _startType[ebi] = effType;
                        var e = E(effType);
                        e.DurationMs = *(ushort*)(buf + 8);
                        e.Gain = buf[14] / 255f;
                        bool polar = *(int*)(buf + 16) != 0;
                        byte dir = buf[20];
                        if (polar)
                        {
                            // 0..255 = 0..360°, 0° = north; X component = sin(θ)
                            float f = MathF.Sin(dir * MathF.PI * 2f / 256f);
                            e.DirFactor = MathF.Abs(f) < 0.01f ? 1f : f;
                        }
                        else e.DirFactor = (sbyte)dir < 0 ? -1f : 1f;
                        V($"Effect #{ebi}: type={e.Type} dur={e.DurationMs} gain={buf[14]} polar={polar} dir={dir} -> factorX={e.DirFactor:0.00}");
                        if (e.Type == VJoy.ET_CSTM && _warned.Add(e.Type))
                            Log?.Invoke(L.T("Aviso: los efectos personalizados (custom) no están soportados; se ignoran.",
                                            "Warning: custom effects are not supported; ignored."));
                    }
                    break;

                case VJoy.PT_ENVREP:
                    if (VJoy.Ffb_h_Eff_Envlp(pkt, buf) == 0)
                    {
                        // The envelope belongs to the constant, ramp or periodic effect being set up.
                        var e = E(current is >= VJoy.ET_CONST and <= VJoy.ET_STDN ? current : VJoy.ET_CONST);
                        e.AttackLevel = Math.Min(*(uint*)(buf + 4), 10000u) / 10000f;
                        e.FadeLevel = Math.Min(*(uint*)(buf + 8), 10000u) / 10000f;
                        e.AttackMs = *(uint*)(buf + 12);
                        e.FadeMs = *(uint*)(buf + 16);
                        V($"Envelope #{ebi} type {e.Type}: attack {e.AttackLevel:0.00}/{e.AttackMs} ms, fade {e.FadeLevel:0.00}/{e.FadeMs} ms");
                    }
                    break;

                case VJoy.PT_CONSTREP:
                    if (VJoy.Ffb_h_Eff_Constant(pkt, buf) == 0)
                    {
                        var e = E(VJoy.ET_CONST);
                        e.Magnitude = S(*(int*)(buf + 4)) / 10000f;
                        _startType[ebi] = e.Type;
                        if (Verbose && Environment.TickCount64 - _lastConstLog > 250)
                        {
                            _lastConstLog = Environment.TickCount64;
                            V($"Constant #{ebi}: magnitude={e.Magnitude:+0.000;-0.000} (raw {*(int*)(buf + 4)}) {(e.Running ? "running" : "STOPPED")}");
                        }
                    }
                    break;

                case VJoy.PT_RAMPREP:
                    if (VJoy.Ffb_h_Eff_Ramp(pkt, buf) == 0) { var e = E(VJoy.ET_RAMP); _startType[ebi] = e.Type; e.RampStart = S(*(int*)(buf + 4)) / 10000f; e.RampEnd = S(*(int*)(buf + 8)) / 10000f; }
                    break;

                case VJoy.PT_PRIDREP:
                    if (VJoy.Ffb_h_Eff_Period(pkt, buf) == 0)
                    {
                        var e = E(current is >= VJoy.ET_SQR and <= VJoy.ET_STDN ? current : VJoy.ET_SINE);
                        _startType[ebi] = e.Type;
                        e.Magnitude = *(uint*)(buf + 4) / 10000f;
                        e.Offset = S(*(int*)(buf + 8)) / 10000f;
                        e.PhaseDeg = *(uint*)(buf + 12) / 100f;
                        e.PeriodMs = Math.Max(1, *(uint*)(buf + 16));
                    }
                    break;

                case VJoy.PT_CONDREP:
                    if (VJoy.Ffb_h_Eff_Cond(pkt, buf) == 0 && *(int*)(buf + 4) == 0) // X axis only
                    {
                        var e = E(current is >= VJoy.ET_SPRNG and <= VJoy.ET_FRCTN ? current : VJoy.ET_SPRNG);
                        _startType[ebi] = e.Type;
                        e.CondCenter = S(*(int*)(buf + 8)) / 10000f;
                        e.CondPos = S(*(int*)(buf + 12)) / 10000f;
                        e.CondNeg = S(*(int*)(buf + 16)) / 10000f;
                        e.CondPosSat = Math.Min(*(uint*)(buf + 20), 10000u) / 10000f;
                        e.CondNegSat = Math.Min(*(uint*)(buf + 24), 10000u) / 10000f;
                        e.DeadBand = Math.Clamp(S(*(int*)(buf + 28)), 0, 10000) / 10000f;
                        V($"Condition #{ebi} type {e.Type}: center {e.CondCenter:0.00} coeff {e.CondPos:0.00}/{e.CondNeg:0.00} sat {e.CondPosSat:0.00}/{e.CondNegSat:0.00} dead {e.DeadBand:0.00}");
                    }
                    break;

                case VJoy.PT_EFOPREP:
                    if (VJoy.Ffb_h_EffOp(pkt, buf) != 0) break;
                    {
                        int op = *(int*)(buf + 4);
                        int loops = buf[8];
                        // START / STOP carry no effect type. Effects created together and started right
                        // after are matched in creation order; otherwise START goes to the effect that
                        // received data last (games update an effect and start it), and STOP to the last
                        // one configured.
                        int target = op != VJoy.EFF_STOP && _startType.TryGetValue(ebi, out var st) ? st : last;
                        while (_awaitingStart.Count > 0 && Environment.TickCount64 - _awaitingStart.Peek().at > 100)
                            _awaitingStart.Dequeue();
                        if (op != VJoy.EFF_STOP && _awaitingStart.Count > 0 && _awaitingStart.Peek().ebi == ebi)
                            target = _awaitingStart.Dequeue().type;
                        var e = E(target);
                        if (op == VJoy.EFF_SOLO) foreach (var o in _effects.Values) o.Running = false;
                        if (op is VJoy.EFF_START or VJoy.EFF_SOLO)
                        {
                            // A START that lands on an effect already running was probably meant for one still
                            // waiting. Only constant and conditions: a periodic started by mistake would buzz.
                            if (e.Running)
                                foreach (var ((index, kind), o) in _effects)
                                    if (index == ebi && !o.EverStarted && kind is VJoy.ET_CONST or (>= VJoy.ET_SPRNG and <= VJoy.ET_FRCTN))
                                    {
                                        o.Running = o.EverStarted = true; o.LoopCount = 1; o.StartTicks = Environment.TickCount64;
                                        V($"Effect #{ebi} type {kind}: START (was waiting)");
                                    }
                            e.Running = e.EverStarted = true; e.LoopCount = loops == 0 ? 1 : loops; e.StartTicks = Environment.TickCount64;
                        }
                        else e.Running = false;
                        V($"Effect #{ebi} type {target}: {(op == VJoy.EFF_STOP ? "STOP" : "START")} loops={loops}");
                    }
                    break;

                case VJoy.PT_BLKFRREP:
                    _effects.Remove((ebi, last));
                    V($"Effect #{ebi} type {last}: freed");
                    break;

                case VJoy.PT_CTRLREP:
                    if (VJoy.Ffb_h_DevCtrl(pkt, out int ctrl) != 0) break;
                    V($"Device control: {ctrl}");
                    switch (ctrl)
                    {
                        case VJoy.CTRL_ENACT: _actuatorsOn = true; break;
                        case VJoy.CTRL_DISACT: _actuatorsOn = false; break;
                        case VJoy.CTRL_STOPALL: foreach (var o in _effects.Values) o.Running = false; break;
                        case VJoy.CTRL_DEVRST: _effects.Clear(); _lastType.Clear(); _startType.Clear(); _newType = null; _awaitingStart.Clear(); _paused = false; _actuatorsOn = true; break;
                        case VJoy.CTRL_DEVPAUSE: _paused = true; break;
                        case VJoy.CTRL_DEVCONT: _paused = false; break;
                    }
                    break;

                case VJoy.PT_GAINREP:
                    if (VJoy.Ffb_h_DevGain(pkt, out byte g) == 0) { _deviceGain = g / 255f; V($"Device gain: {g}"); }
                    break;
            }
        }
    }

    void V(string m) { if (Verbose) Log?.Invoke(m); }

    /// <summary>
    /// vJoy 2.1.9 delivers signed values (-10000..10000) as 16 bits without sign extension
    /// (e.g. -3000 arrives as 62536). Recover the sign.
    /// </summary>
    static int S(int v) => v > 32767 && v <= 65535 ? (short)v : v;

    void Loop()
    {
        while (!_stop)
        {
            float force = 0, k = 0, b = 0;
            float local = 0;   // position-dependent forces computed here (never inverted)
            float kCenter = 0; // k * center of the springs that run on the wheel
            UpdateMotion();
            lock (_lock)
            {
                long now = Environment.TickCount64;
                if (!_paused && _actuatorsOn)
                {
                    foreach (var e in _effects.Values)
                    {
                        if (!e.Running) continue;
                        float t = now - e.StartTicks;
                        if (e.DurationMs != 0xFFFF && e.DurationMs > 0)
                        {
                            if (t >= (float)e.DurationMs * e.LoopCount) { e.Running = false; continue; }
                            t %= e.DurationMs;
                        }
                        float g = e.Gain;
                        float Env(float level) => FfbMath.Envelope(level, t, e.DurationMs == 0xFFFF ? 0 : e.DurationMs,
                                                                   e.AttackLevel, e.AttackMs, e.FadeLevel, e.FadeMs);
                        switch (e.Type)
                        {
                            case VJoy.ET_CONST: force += MathF.CopySign(Env(MathF.Abs(e.Magnitude)), e.Magnitude) * g * e.DirFactor; break;
                            case VJoy.ET_RAMP:
                            {
                                float frac = e.DurationMs is > 0 and < 0xFFFF ? t / e.DurationMs : 0f;
                                float v = e.RampStart + (e.RampEnd - e.RampStart) * frac;
                                force += MathF.CopySign(Env(MathF.Abs(v)), v) * g * e.DirFactor;
                                break;
                            }
                            case VJoy.ET_SINE or VJoy.ET_SQR or VJoy.ET_TRNGL or VJoy.ET_STUP or VJoy.ET_STDN:
                            {
                                float ph = ((t / e.PeriodMs) + e.PhaseDeg / 360f) % 1f;
                                float w = e.Type switch
                                {
                                    VJoy.ET_SINE => MathF.Sin(ph * MathF.PI * 2f),
                                    VJoy.ET_SQR => ph < 0.5f ? 1f : -1f,
                                    VJoy.ET_TRNGL => ph < 0.5f ? 4f * ph - 1f : 3f - 4f * ph,
                                    VJoy.ET_STUP => 2f * ph - 1f,
                                    _ => 1f - 2f * ph,
                                };
                                force += (e.Offset + Env(e.Magnitude) * w) * g * e.DirFactor;
                                break;
                            }
                            case VJoy.ET_SPRNG:
                            {
                                bool plain = e.CondPos == e.CondNeg && e.DeadBand == 0
                                             && e.CondPosSat is 0 or >= 1 && e.CondNegSat is 0 or >= 1;
                                if (plain) { k += e.CondPos * g; kCenter += e.CondPos * g * e.CondCenter; }
                                else local += FfbMath.Condition(_pos, e.CondCenter, e.CondPos, e.CondNeg,
                                                                e.CondPosSat, e.CondNegSat, e.DeadBand) * g;
                                break;
                            }
                            case VJoy.ET_DMPR: b += (e.CondPos + e.CondNeg) * 0.5f * g; break;
                            case VJoy.ET_FRCTN:
                                local += FfbMath.Condition(Math.Clamp(_vel / FfbMath.FrictionSpeed, -1f, 1f), 0,
                                             e.CondPos, e.CondNeg, e.CondPosSat, e.CondNegSat, 0) * g * FfbMath.FrictionScale;
                                break;
                            case VJoy.ET_INRT:
                                local += FfbMath.Condition(Math.Clamp(_acc / FfbMath.InertiaAccel, -1f, 1f), 0,
                                             e.CondPos, e.CondNeg, e.CondPosSat, e.CondNegSat, 0) * g * FfbMath.InertiaScale;
                                break;
                        }
                    }
                }
            }

            float scale = _deviceGain * UserGain * (Invert ? -1f : 1f);
            force = Math.Clamp(force * scale + (local + kCenter) * Math.Abs(scale), -1f, 1f);
            if (Environment.TickCount64 < _testUntil) force = Math.Clamp(_testForce * UserGain, -1f, 1f);
            float memK = -k * Math.Abs(scale) + 0f;              // "+ 0f" turns -0 into 0
            float memB = -b * DamperScale * Math.Abs(scale) + 0f;
            force += 0f;

            var gip = _gip;
            if (gip != null && (Changed(force, _lastF) || Changed(memK, _lastK) || Changed(memB, _lastB)))
            {
                try
                {
                    gip.SetMemory((0, force), (1, memK), (2, memB));
                    _lastF = force; _lastK = memK; _lastB = memB;
                }
                catch (Exception e) { V($"FFB: send failed ({e.Message})"); Thread.Sleep(100); }
            }
            Thread.Sleep(2);
        }
    }

    /// <summary>Smoothed wheel speed and acceleration from the input reports (about 100 Hz).</summary>
    void UpdateMotion()
    {
        var gip = _gip;
        float dt = (float)_motionClock.Elapsed.TotalSeconds;
        if (dt < 0.01f) return;
        _motionClock.Restart();
        if (gip == null || gip.State.Raw.Length < 8) { _vel = _acc = 0; return; }
        float pos = gip.State.Steering / 32767.5f - 1f;
        if (dt > 0.2f) { _pos = pos; _vel = _acc = 0; return; }
        float a = dt / (dt + 0.025f); // low-pass, ~25 ms
        float vel = _vel + ((pos - _pos) / dt - _vel) * a;
        _acc += ((vel - _vel) / dt - _acc) * a;
        _vel = vel; _pos = pos;
    }

    static bool Changed(float a, float b) => float.IsNaN(b) || MathF.Abs(a - b) > 0.002f || (a == 0 && b != 0);

    public void Dispose()
    {
        _stop = true;
        _instance = null;
        try { if (_thread.IsAlive) _thread.Join(500); } catch { }
        Release();
    }

    /// <summary>Leaves the wheel without force and unloads the equation (on exit or when releasing the wheel).</summary>
    public void Release()
    {
        var gip = _gip;
        _gip = null;
        if (gip == null) return;
        try
        {
            gip.SetMemory((0, 0f), (1, 0f), (2, 0f));
            gip.SetEquationStates(new Dictionary<int, GipSession.EqState> { [0] = GipSession.EqState.Unset });
        }
        catch { }
    }
}
