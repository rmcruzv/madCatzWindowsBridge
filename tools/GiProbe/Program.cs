// GiProbe: comprueba si GameInput v4 (Microsoft) reconoce el volante como RacingWheel y si su FFB funciona.
// Requiere el driver original de Microsoft (dc1-controller), NO WinUSB.
// Uso: GiProbe info | live [seg] | ffb
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

unsafe
{
    var mode = args.Length > 0 ? args[0].ToLowerInvariant() : "info";

    var dllPath = Path.Combine(AppContext.BaseDirectory, "GameInputRedist.dll");
    var lib = NativeLibrary.Load(dllPath);
    var init = (delegate* unmanaged<Guid*, void**, int>)NativeLibrary.GetExport(lib, "GameInputInitialize");
    var iid = new Guid("F2DAAE4C-4D21-4250-8953-4F791E6279AB");
    void* gi;
    int hr = init(&iid, &gi);
    Console.WriteLine($"GameInputInitialize -> 0x{hr:X8}");
    if (hr < 0) return;

    // IGameInput::EnableBackgroundInput(true): consola sin ventana con foco.
    ((delegate* unmanaged<void*, byte, void>)V(gi, 13))(gi, 1);

    // IGameInput::RegisterDeviceCallback(null, kinds, ctx, cb, &token)
    // Incluye teclado (0x10) y mouse (0x20) como control: si estos aparecen, GameInput funciona.
    const uint KindAll = 0x0000000F | 0x00000010 | 0x00000020 | 0x00010000 | 0x00020000 | 0x00040000 | 0x00080000;
    ulong token;
    hr = ((delegate* unmanaged<void*, void*, uint, void*, delegate* unmanaged<ulong, void*, int, void*, void>, ulong*, int>)V(gi, 8))
        (gi, null, KindAll, null, &Callbacks.OnDevice, &token);
    Console.WriteLine($"RegisterDeviceCallback -> 0x{hr:X8}");
    Thread.Sleep(2500);

    var devices = Callbacks.Devices.ToList();
    Console.WriteLine($"Dispositivos de GameInput: {devices.Count}");
    void* wheel = null;
    foreach (var d in devices)
    {
        void* dev = (void*)d;
        ushort vid = ((delegate* unmanaged<void*, ushort>)V(dev, 3))(dev);
        ushort pid = ((delegate* unmanaged<void*, ushort>)V(dev, 4))(dev);
        uint kinds = ((delegate* unmanaged<void*, uint>)V(dev, 12))(dev);
        int family = ((delegate* unmanaged<void*, int>)V(dev, 11))(dev);
        var name = new byte[256];
        fixed (byte* p = name) ((delegate* unmanaged<void*, uint, byte*, uint>)V(dev, 18))(dev, 256, p);
        uint axes = ((delegate* unmanaged<void*, uint>)V(dev, 24))(dev);
        uint btns = ((delegate* unmanaged<void*, uint>)V(dev, 26))(dev);
        uint motors = ((delegate* unmanaged<void*, uint>)V(dev, 34))(dev);
        uint inRep = ((delegate* unmanaged<void*, uint>)V(dev, 36))(dev);
        uint outRep = ((delegate* unmanaged<void*, uint>)V(dev, 38))(dev);
        Console.WriteLine($"- VID={vid:X4} PID={pid:X4} familia={family} kinds=0x{kinds:X8} nombre='{System.Text.Encoding.UTF8.GetString(name).TrimEnd('\0')}'");
        Console.WriteLine($"    ejes={axes} botones={btns} motoresFFB={motors} reportesIN={inRep} reportesOUT={outRep}");

        if ((kinds & 0x00080000) != 0)
        {
            var info = new byte[128];
            fixed (byte* p = info) ((delegate* unmanaged<void*, byte*, byte>)V(dev, 33))(dev, p);
            Console.WriteLine($"    RacingWheel: clutch={info[76]} handbrake={info[77]} shifter={info[78]} maxAngle={BitConverter.ToSingle(info, 88)}°");
        }
        if (motors > 0)
        {
            var mi = new byte[16 * motors];
            fixed (byte* p = mi) ((delegate* unmanaged<void*, uint, byte*, uint>)V(dev, 35))(dev, motors, p);
            for (int m = 0; m < motors; m++)
            {
                var o = m * 16;
                string[] names = { "constante", "rampa", "seno", "cuadrada", "triangular", "sierra+", "sierra-", "resorte", "fricción", "amortiguación", "inercia" };
                var sup = string.Join(",", names.Where((_, i) => mi[o + 4 + i] != 0));
                Console.WriteLine($"    Motor {m}: ejes=0x{BitConverter.ToUInt32(mi, o):X2} efectos=[{sup}]");
            }
        }
        if (inRep + outRep > 0)
        {
            foreach (var (label, cntIdx, infoIdx, cnt) in new[] { ("IN", 36, 37, inRep), ("OUT", 38, 39, outRep) })
            {
                if (cnt == 0) continue;
                var ri = new uint[3 * cnt];
                fixed (uint* p = ri) ((delegate* unmanaged<void*, uint, uint*, uint>)V(dev, infoIdx))(dev, cnt, p);
                for (int r = 0; r < cnt; r++) Console.WriteLine($"    Reporte {label}: id=0x{ri[r * 3 + 1]:X2} tamaño={ri[r * 3 + 2]}");
            }
        }
        if (vid == 0x0738 && pid == 0x4503) wheel = dev;
    }

    if (wheel == null) { Console.WriteLine("\nEl volante Mad Catz NO aparece en GameInput."); return; }

    if (mode == "live")
    {
        int secs = args.Length > 1 && int.TryParse(args[1], out var s) ? s : 15;
        Console.WriteLine($"\nLectura RacingWheel en vivo {secs} s:");
        var end = DateTime.UtcNow.AddSeconds(secs);
        string last = "";
        while (DateTime.UtcNow < end)
        {
            void* reading;
            hr = ((delegate* unmanaged<void*, uint, void*, void**, int>)V(gi, 4))(gi, 0x00080000, wheel, &reading);
            if (hr >= 0)
            {
                var st = new byte[28];
                fixed (byte* p = st) ((delegate* unmanaged<void*, byte*, byte>)V(reading, 19))(reading, p);
                Release(reading);
                var line = $"giro={BitConverter.ToSingle(st, 8):+0.000;-0.000} acel={BitConverter.ToSingle(st, 12):0.00} freno={BitConverter.ToSingle(st, 16):0.00} botones=0x{BitConverter.ToUInt32(st, 0):X4}";
                if (line != last) { Console.WriteLine(line); last = line; }
            }
            else if (last != $"hr{hr}") { Console.WriteLine($"GetCurrentReading -> 0x{hr:X8}"); last = $"hr{hr}"; }
            Thread.Sleep(50);
        }
    }
    else if (mode == "ffb")
    {
        uint motors = ((delegate* unmanaged<void*, uint>)V(wheel, 34))(wheel);
        if (motors == 0) { Console.WriteLine("\nGameInput no expone motores FFB para el volante."); return; }
        var mi = new byte[16];
        fixed (byte* p = mi) ((delegate* unmanaged<void*, uint, byte*, uint>)V(wheel, 35))(wheel, 1, p);
        uint axesMask = BitConverter.ToUInt32(mi, 0);
        ((delegate* unmanaged<void*, uint, float, void>)V(wheel, 46))(wheel, 0, 1.0f);
        byte powered = ((delegate* unmanaged<void*, uint, byte>)V(wheel, 45))(wheel, 0);
        Console.WriteLine($"\nMotor 0 encendido={powered} ejes=0x{axesMask:X2}. Fuerza constante 40%: izquierda y luego derecha (0.7 s c/u).");

        foreach (var dir in new[] { -0.4f, 0.4f })
        {
            var prm = new byte[112];
            BitConverter.GetBytes(0).CopyTo(prm, 0);                 // kind = Constant
            BitConverter.GetBytes(700_000UL).CopyTo(prm, 8 + 8);     // sustainDuration (µs)
            BitConverter.GetBytes(1.0f).CopyTo(prm, 8 + 24);         // attackGain
            BitConverter.GetBytes(1.0f).CopyTo(prm, 8 + 28);         // sustainGain
            BitConverter.GetBytes(1.0f).CopyTo(prm, 8 + 32);         // releaseGain
            BitConverter.GetBytes(1u).CopyTo(prm, 8 + 36);           // playCount
            for (int a = 0; a < 7; a++)                               // magnitud en cada eje soportado
                if ((axesMask & (1u << a)) != 0) BitConverter.GetBytes(dir).CopyTo(prm, 8 + 48 + a * 4);
            void* effect;
            fixed (byte* p = prm) hr = ((delegate* unmanaged<void*, uint, byte*, void**, int>)V(wheel, 44))(wheel, 0, p, &effect);
            Console.WriteLine($"  CreateForceFeedbackEffect({(dir < 0 ? "izq" : "der")}) -> 0x{hr:X8}");
            if (hr < 0) continue;
            ((delegate* unmanaged<void*, int, void>)V(effect, 10))(effect, 1);   // Running
            Thread.Sleep(900);
            ((delegate* unmanaged<void*, int, void>)V(effect, 10))(effect, 0);   // Stopped
            Release(effect);
        }
        Console.WriteLine("Fin de la prueba de FFB.");
    }

    static void* V(void* obj, int index) => (*(void***)obj)[index];
    static void Release(void* obj) => ((delegate* unmanaged<void*, uint>)V(obj, 2))(obj);
}

static unsafe class Callbacks
{
    public static readonly List<nint> Devices = new();

    [UnmanagedCallersOnly]
    public static void OnDevice(ulong token, void* ctx, int ev, void* device)
    {
        lock (Devices)
        {
            if (ev == 0 && !Devices.Contains((nint)device))
            {
                ((delegate* unmanaged<void*, uint>)(*(void***)device)[1])(device); // AddRef
                Devices.Add((nint)device);
            }
        }
    }
}
