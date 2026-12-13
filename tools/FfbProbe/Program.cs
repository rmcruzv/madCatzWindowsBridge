// FfbProbe: investiga los comandos de force feedback del volante Mad Catz por GIP/WinUSB.
// Detecta movimiento del motor leyendo el eje de giro: el volante debe estar SUELTO.
//
// Uso:
//   FfbProbe listen [seg]                          escucha mensajes no-INPUT
//   FfbProbe zeros                                 manda 0x0B..0x0E con payload en ceros (pidiendo ACK)
//   FfbProbe send <cmd> <opt> [bytes hex...] [--pad] [--watch ms]
//   FfbProbe sweep <cmd> [--val XX] [--opt XX]     prueba cada byte del payload con un valor
using System.Globalization;

var declared = new Dictionary<byte, int> { [0x0B] = 60, [0x0C] = 9, [0x0D] = 53, [0x0E] = 56 };
var capDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "captures"));
Directory.CreateDirectory(capDir);
var log = new StreamWriter(Path.Combine(capDir, $"ffb-{DateTime.Now:yyyyMMdd-HHmmss}.txt")) { AutoFlush = true };
var sw = System.Diagnostics.Stopwatch.StartNew();
void Log(string m) { lock (log) { var l = $"[{sw.ElapsedMilliseconds,6} ms] {m}"; Console.WriteLine(l); log.WriteLine(l); } }

string Opt(string name, string def) { int i = Array.IndexOf(args, name); return i >= 0 && i + 1 < args.Length ? args[i + 1] : def; }
byte HexB(string s) => byte.Parse(s, NumberStyles.HexNumber);

using var gip = new GipSession { Log = Log };
gip.Message += (cmd, opt, seq, p) =>
{
    if (cmd == 0x04) { Log($"<-- DESCRIPTOR ({p.Length} bytes) recibido: el volante está vivo."); return; }
    Log($"<-- CMD 0x{cmd:X2} opt={opt:X2} seq={seq:X2} len={p.Length}: {GipSession.Hex(p)}");
};
if (!gip.PowerOn()) { Log("El volante no respondió al encendido. Desconéctalo y vuelve a conectarlo."); return; }
Thread.Sleep(300);
Log($"Volante: giro={gip.State.Steering} acel={gip.State.Throttle} freno={gip.State.Brake}");

// Envía y observa el eje de giro durante 'ms'. Devuelve el desplazamiento máximo respecto al inicio.
int SendAndWatch(byte cmd, byte opt, byte[] payload, int ms)
{
    Thread.Sleep(150);
    // Si aún no llegó ningún INPUT (el volante solo informa cambios), la base es el primero que llegue.
    bool known = gip.State.Raw.Length > 0;
    int baseline = gip.State.Steering, min = baseline, max = baseline;
    void OnIn(WheelState s)
    {
        lock (log)
        {
            if (!known) { known = true; baseline = min = max = s.Steering; }
            min = Math.Min(min, s.Steering); max = Math.Max(max, s.Steering);
        }
    }
    gip.Input += OnIn;
    gip.SendRaw(cmd, opt, payload);
    Thread.Sleep(ms);
    gip.Input -= OnIn;
    int delta = Math.Max(baseline - min, max - baseline);
    Log($"    giro: base={baseline} min={min} max={max}  => desplazamiento {delta}{(delta > 400 ? "  <<< MOVIMIENTO" : "")}");
    return delta;
}

var mode = args.Length > 0 ? args[0].ToLowerInvariant() : "listen";
switch (mode)
{
    case "listen":
        Thread.Sleep(1000 * (args.Length > 1 && int.TryParse(args[1], out var s) ? s : 5));
        break;

    case "zeros":
        foreach (var (cmd, len) in declared)
        {
            Log($"== CMD 0x{cmd:X2}, {len} bytes en cero, pidiendo ACK");
            SendAndWatch(cmd, 0x10, new byte[len], 1000);
        }
        break;

    case "send":
    {
        byte cmd = HexB(args[1]), opt = HexB(args[2]);
        var bytes = args.Skip(3).TakeWhile(a => !a.StartsWith("--")).Select(HexB).ToList();
        if (args.Contains("--pad") && declared.TryGetValue(cmd, out var L)) while (bytes.Count < L) bytes.Add(0);
        SendAndWatch(cmd, opt, bytes.ToArray(), int.Parse(Opt("--watch", "1500")));
        break;
    }

    case "config":
        gip.RequestInitialReports();
        Thread.Sleep(800);
        break;

    case "eq":
    {
        // Fuerza constante leída de memoria[0]: MOV 0 As ; MOV [mem0] Af+
        float f = float.Parse(Opt("--force", "0.3"), CultureInfo.InvariantCulture);
        Log("== Configuración estática (0x21) y potencia al máximo");
        gip.RequestInitialReports();
        Thread.Sleep(500);
        gip.SetPowerLevel(255);
        Thread.Sleep(200);

        Log("== Cargando ecuación 0 = fuerza constante desde memoria[0]");
        gip.SetMemory((0, 0f));
        gip.SetEquation(0, new byte[] { 0xA0, 0x00, 0x50, 0xA0, 0x14, 0x00, 0x53 });
        gip.SetEquationStates(new Dictionary<int, GipSession.EqState> { [0] = GipSession.EqState.Start });
        Thread.Sleep(300);

        foreach (var v in new[] { f, -f })
        {
            Log($"== memoria[0] = {v:+0.00;-0.00}");
            var baseline = gip.State.Steering;
            int min = baseline, max = baseline;
            void OnIn(WheelState s) { min = Math.Min(min, s.Steering); max = Math.Max(max, s.Steering); }
            gip.Input += OnIn;
            gip.SetMemory((0, v));
            Thread.Sleep(1200);
            gip.Input -= OnIn;
            gip.SetMemory((0, 0f));
            Log($"    giro: base={baseline} min={min} max={max} => desplazamiento {Math.Max(baseline - min, max - baseline)}");
            Thread.Sleep(800);
        }
        Log("== Deteniendo y borrando ecuación 0");
        gip.SetEquationStates(new Dictionary<int, GipSession.EqState> { [0] = GipSession.EqState.Unset });
        break;
    }

    case "sweep":
    {
        byte cmd = HexB(args[1]);
        byte val = HexB(Opt("--val", "40"));
        byte opt = HexB(Opt("--opt", "00"));
        int len = declared[cmd];
        var hits = new List<string>();
        for (int i = 0; i < len; i++)
        {
            var p = new byte[len]; p[i] = val;
            Log($"== CMD 0x{cmd:X2} byte[{i}] = 0x{val:X2}");
            int d = SendAndWatch(cmd, opt, p, 700);
            if (d > 400) hits.Add($"byte[{i}] -> {d}");
            gip.SendRaw(cmd, opt, new byte[len]); // intentar neutralizar
            Thread.Sleep(400);
        }
        Log($"Resumen sweep 0x{cmd:X2}: {(hits.Count == 0 ? "sin movimiento" : string.Join(", ", hits))}");
        break;
    }
}
Thread.Sleep(300);
Log("Fin.");
