using System.Runtime.InteropServices;

/// <summary>
/// Receives the FFB effects games send to vJoy and turns them into parameters of the
/// force equation loaded on the wheel:
///   mem[0] = "open" force (constant + periodic + ramps), computed here at ~500 Hz
///   mem[1] = -k  (spring, applied on the wheel as Ad * mem[1])
///   mem[2] = -b  (damper, applied on the wheel as Av * mem[2])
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
        public float CondPos, CondNeg, CondCenter;
        public bool Running;
        public int LoopCount = 1;
        public long StartTicks;
    }

    volatile GipSession? _gip;
    readonly object _lock = new();
    readonly Dictionary<(int ebi, int type), Effect> _effects = new();
    readonly Dictionary<int, int> _lastType = new();
    long _lastConstLog;
    readonly Thread _thread;
    volatile bool _stop;
    float _deviceGain = 1f;
    bool _actuatorsOn = true, _paused;
    float _lastF = float.NaN, _lastK = float.NaN, _lastB = float.NaN;
    float _testForce; long _testUntil;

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
            Effect E(int t) { if (!_effects.TryGetValue((ebi, t), out var e)) _effects[(ebi, t)] = e = new Effect { Type = t }; return e; }
            switch (type)
            {
                case VJoy.PT_NEWEFREP:
                    if (VJoy.Ffb_h_EffNew(pkt, out int newType) == 0) { _lastType[ebi] = newType; E(newType); V($"New effect #{ebi} type {newType}"); }
                    break;

                case VJoy.PT_EFFREP:
                    if (VJoy.Ffb_h_Eff_Report(pkt, buf) != 0) break;
                    {
                        int effType = *(int*)(buf + 4);
                        _lastType[ebi] = effType;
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
                        if (e.Type is VJoy.ET_INRT or VJoy.ET_FRCTN or VJoy.ET_CSTM && _warned.Add(e.Type))
                            Log?.Invoke(L.T($"Aviso: efecto tipo {e.Type} (inercia/fricción/custom) todavía no soportado; se ignora.",
                                            $"Warning: effect type {e.Type} (inertia/friction/custom) not supported yet; ignored."));
                    }
                    break;

                case VJoy.PT_CONSTREP:
                    if (VJoy.Ffb_h_Eff_Constant(pkt, buf) == 0)
                    {
                        var e = E(VJoy.ET_CONST);
                        e.Magnitude = S(*(int*)(buf + 4)) / 10000f;
                        if (Verbose && Environment.TickCount64 - _lastConstLog > 250)
                        {
                            _lastConstLog = Environment.TickCount64;
                            V($"Constant #{ebi}: magnitude={e.Magnitude:+0.000;-0.000} (raw {*(int*)(buf + 4)}) {(e.Running ? "running" : "STOPPED")}");
                        }
                    }
                    break;

                case VJoy.PT_RAMPREP:
                    if (VJoy.Ffb_h_Eff_Ramp(pkt, buf) == 0) { var e = E(VJoy.ET_RAMP); e.RampStart = S(*(int*)(buf + 4)) / 10000f; e.RampEnd = S(*(int*)(buf + 8)) / 10000f; }
                    break;

                case VJoy.PT_PRIDREP:
                    if (VJoy.Ffb_h_Eff_Period(pkt, buf) == 0)
                    {
                        var e = E(last is >= VJoy.ET_SQR and <= VJoy.ET_STDN ? last : VJoy.ET_SINE);
                        e.Magnitude = *(uint*)(buf + 4) / 10000f;
                        e.Offset = S(*(int*)(buf + 8)) / 10000f;
                        e.PhaseDeg = *(uint*)(buf + 12) / 100f;
                        e.PeriodMs = Math.Max(1, *(uint*)(buf + 16));
                    }
                    break;

                case VJoy.PT_CONDREP:
                    if (VJoy.Ffb_h_Eff_Cond(pkt, buf) == 0 && *(int*)(buf + 4) == 0) // X axis only
                    {
                        var e = E(last is >= VJoy.ET_SPRNG and <= VJoy.ET_FRCTN ? last : VJoy.ET_SPRNG);
                        e.CondCenter = S(*(int*)(buf + 8)) / 10000f;
                        e.CondPos = S(*(int*)(buf + 12)) / 10000f;
                        e.CondNeg = S(*(int*)(buf + 16)) / 10000f;
                    }
                    break;

                case VJoy.PT_EFOPREP:
                    if (VJoy.Ffb_h_EffOp(pkt, buf) != 0) break;
                    {
                        int op = *(int*)(buf + 4);
                        int loops = buf[8];
                        var e = E(last);
                        if (op == VJoy.EFF_SOLO) foreach (var o in _effects.Values) o.Running = false;
                        if (op is VJoy.EFF_START or VJoy.EFF_SOLO)
                        {
                            e.Running = true; e.LoopCount = loops == 0 ? 1 : loops; e.StartTicks = Environment.TickCount64;
                        }
                        else e.Running = false;
                        V($"Effect #{ebi} type {last}: {(op == VJoy.EFF_STOP ? "STOP" : "START")} loops={loops}");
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
                        case VJoy.CTRL_DEVRST: _effects.Clear(); _lastType.Clear(); _paused = false; _actuatorsOn = true; break;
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
                        switch (e.Type)
                        {
                            case VJoy.ET_CONST: force += e.Magnitude * g * e.DirFactor; break;
                            case VJoy.ET_RAMP:
                            {
                                float frac = e.DurationMs is > 0 and < 0xFFFF ? t / e.DurationMs : 0f;
                                force += (e.RampStart + (e.RampEnd - e.RampStart) * frac) * g * e.DirFactor;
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
                                force += (e.Offset + e.Magnitude * w) * g * e.DirFactor;
                                break;
                            }
                            case VJoy.ET_SPRNG: k += (e.CondPos + e.CondNeg) * 0.5f * g; break;
                            case VJoy.ET_DMPR: b += (e.CondPos + e.CondNeg) * 0.5f * g; break;
                        }
                    }
                }
            }

            float scale = _deviceGain * UserGain * (Invert ? -1f : 1f);
            force = Math.Clamp(force * scale, -1f, 1f);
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
